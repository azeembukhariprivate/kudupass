// What a password file holds once unlocked: logins, cards and notes, the passwords each login had before, what was
// deleted (so another PC's copy doesn't bring it back), and the emergency key. Written as compact bytes, padded so
// the file's size says little about how much is in it.
// lang.py: only Lang.T texts
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Kudupass.Core
{
    /// <summary>The kinds of things kept.</summary>
    public enum EntryKind { Login = 0, Card = 1, Note = 2 }

    /// <summary>A password a login had before it was changed.</summary>
    public sealed class OldPassword
    {
        public DateTime Until { get; set; }
        public string Password { get; set; }
    }

    /// <summary>A login, a card or a note.</summary>
    public sealed class Entry
    {
        // The fields, by name (kept as text, so new kinds of field can be added without a new file format).
        public const string TitleField = "title", UserField = "user", PasswordField = "password", UrlField = "url",
            NotesField = "notes", CodeField = "code", FolderField = "folder",
            CardNumberField = "card.number", CardNameField = "card.name", CardExpiryField = "card.expiry",
            CardCodeField = "card.cvc", CardPinField = "card.pin";

        /// <summary>The longest a password's history gets.</summary>
        public const int MaxHistory = 10;

        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public EntryKind Kind { get; set; }
        public DateTime Created { get; set; } = DateTime.UtcNow;
        public DateTime Modified { get; set; } = DateTime.UtcNow;
        /// <summary>When it was put in Deleted (kept there 30 days), or null.</summary>
        public DateTime? Deleted { get; set; }
        public bool Favourite { get; set; }
        public Dictionary<string, string> Fields { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Passwords it had before, newest first.</summary>
        public List<OldPassword> History { get; } = new List<OldPassword>();

        public string Get(string field) => Fields.TryGetValue(field, out var v) ? v : string.Empty;

        public void Set(string field, string value)
        {
            if (string.IsNullOrEmpty(value)) Fields.Remove(field);
            else Fields[field] = value;
        }

        public string Title { get => Get(TitleField); set => Set(TitleField, value); }
        public string UserName { get => Get(UserField); set => Set(UserField, value); }
        public string Password { get => Get(PasswordField); set => Set(PasswordField, value); }
        public string Url { get => Get(UrlField); set => Set(UrlField, value); }
        public string Notes { get => Get(NotesField); set => Set(NotesField, value); }
        /// <summary>The two-step sign-in key (a setup key or an otpauth:// link).</summary>
        public string CodeKey { get => Get(CodeField); set => Set(CodeField, value); }
        public string Folder { get => Get(FolderField); set => Set(FolderField, value); }

        /// <summary>Changes the password, keeping the old one in the history.</summary>
        public void ChangePassword(string password, DateTime nowUtc)
        {
            var old = Password;
            if (old == (password ?? string.Empty)) return;
            if (old.Length > 0)
            {
                History.Insert(0, new OldPassword { Until = nowUtc, Password = old });
                if (History.Count > MaxHistory) History.RemoveRange(MaxHistory, History.Count - MaxHistory);
            }
            Password = password;
        }

        /// <summary>The name to show: the title, else the site's name, else the user name.</summary>
        public string Shown
        {
            get
            {
                if (Title.Length > 0) return Title;
                var host = Sites.Host(Url);
                if (host.Length > 0) return host;
                return UserName;
            }
        }

        /// <summary>A copy (for editing without changing the original until saved).</summary>
        public Entry Clone()
        {
            var e = new Entry { Id = Id, Kind = Kind, Created = Created, Modified = Modified, Deleted = Deleted, Favourite = Favourite };
            foreach (var f in Fields) e.Fields[f.Key] = f.Value;
            e.History.AddRange(History.Select(h => new OldPassword { Until = h.Until, Password = h.Password }));
            return e;
        }

        /// <summary>True when both hold the same (not counting when they were changed).</summary>
        public bool SameAs(Entry o) =>
            o != null && Kind == o.Kind && Favourite == o.Favourite && Deleted == o.Deleted &&
            Fields.Count == o.Fields.Count && Fields.All(f => o.Fields.TryGetValue(f.Key, out var v) && v == f.Value);
    }

    /// <summary>Everything a password file holds.</summary>
    public sealed class VaultData
    {
        /// <summary>How long deleted things stay in Deleted.</summary>
        public static readonly TimeSpan KeepDeleted = TimeSpan.FromDays(30);
        /// <summary>How long the note that something was deleted for good is kept (for other PCs' copies).</summary>
        public static readonly TimeSpan KeepGone = TimeSpan.FromDays(365);

        public List<Entry> Entries { get; } = new List<Entry>();
        /// <summary>Things deleted for good: their id and when.</summary>
        public Dictionary<string, DateTime> Gone { get; } = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        /// <summary>The emergency key (on the printed sheet), kept so the file can be locked again with it after changes.</summary>
        public byte[] RecoveryKey { get; set; }
        public DateTime Created { get; set; } = DateTime.UtcNow;

        /// <summary>The ones not in Deleted.</summary>
        public IEnumerable<Entry> Live => Entries.Where(e => e.Deleted == null);

        public Entry Find(string id) => Entries.FirstOrDefault(e => e.Id == id);

        /// <summary>Deletes for good (and notes it, so other copies of the file drop it too).</summary>
        public void Forget(Entry e, DateTime nowUtc)
        {
            Entries.Remove(e);
            Gone[e.Id] = nowUtc;
        }

        /// <summary>Empties Deleted of what's been there 30 days, and forgets old notes of things deleted for good.</summary>
        public int Tidy(DateTime nowUtc)
        {
            var old = Entries.Where(e => e.Deleted.HasValue && nowUtc - e.Deleted.Value > KeepDeleted).ToList();
            foreach (var e in old) Forget(e, nowUtc);
            foreach (var g in Gone.Where(g => nowUtc - g.Value > KeepGone).Select(g => g.Key).ToList()) Gone.Remove(g);
            return old.Count;
        }

        // ------------------------------------------------------------------ two copies of the file

        /// <summary>
        /// Puts in what another copy of the same file has (changed on another PC, through OneDrive or a USB stick): each
        /// login, card and note in its newest version, old passwords from both, and deletions from both.
        /// Returns how many changed here.
        /// </summary>
        public int Merge(VaultData other)
        {
            var changed = 0;
            foreach (var g in other.Gone)
                if (!Gone.TryGetValue(g.Key, out var mine) || mine < g.Value) Gone[g.Key] = g.Value;
            foreach (var theirs in other.Entries)
            {
                var mine = Find(theirs.Id);
                if (mine == null)
                {
                    if (Gone.TryGetValue(theirs.Id, out var goneAt) && goneAt >= theirs.Modified) continue;
                    Entries.Add(theirs.Clone());
                    changed++;
                    continue;
                }
                var newer = theirs.Modified > mine.Modified ? theirs : mine;
                var older = newer == theirs ? mine : theirs;
                if (newer == theirs && !theirs.SameAs(mine))
                {
                    var copy = theirs.Clone();
                    Entries[Entries.IndexOf(mine)] = copy;
                    mine = copy;
                    changed++;
                }
                // Old passwords from both, newest first; the one in use isn't history.
                var all = mine.History.Concat(older.History).Concat(newer.History)
                    .Where(h => h.Password != mine.Password)
                    .GroupBy(h => h.Password).Select(g => g.OrderByDescending(h => h.Until).First())
                    .OrderByDescending(h => h.Until).Take(Entry.MaxHistory).ToList();
                if (older.Password.Length > 0 && older.Password != mine.Password && all.All(h => h.Password != older.Password))
                {
                    all.Insert(0, new OldPassword { Until = newer.Modified, Password = older.Password });
                    if (all.Count > Entry.MaxHistory) all.RemoveAt(all.Count - 1);
                }
                if (!all.Select(h => h.Password).SequenceEqual(mine.History.Select(h => h.Password)))
                {
                    mine.History.Clear();
                    mine.History.AddRange(all);
                    changed++;
                }
            }
            foreach (var e in Entries.Where(e => Gone.TryGetValue(e.Id, out var at) && at >= e.Modified).ToList())
            {
                Entries.Remove(e);
                changed++;
            }
            return changed;
        }

        // ------------------------------------------------------------------ as bytes

        private const string Magic = "KPV1";
        /// <summary>What the size is rounded up to.</summary>
        public const int PadTo = 4096;

        /// <summary>The bytes that are locked in the file (padded with zeros to a multiple of 4 KB).</summary>
        public byte[] ToBytes()
        {
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms, Encoding.UTF8, true))
                {
                    w.Write(Encoding.ASCII.GetBytes(Magic));
                    w.Write(Created.Ticks);
                    w.Write(RecoveryKey?.Length ?? 0);
                    if (RecoveryKey != null) w.Write(RecoveryKey);
                    w.Write(Entries.Count);
                    foreach (var e in Entries)
                    {
                        w.Write(e.Id);
                        w.Write((byte)e.Kind);
                        w.Write(e.Created.Ticks);
                        w.Write(e.Modified.Ticks);
                        w.Write(e.Deleted?.Ticks ?? 0L);
                        w.Write(e.Favourite);
                        w.Write(e.Fields.Count);
                        foreach (var f in e.Fields)
                        {
                            w.Write(f.Key);
                            w.Write(f.Value);
                        }
                        w.Write(e.History.Count);
                        foreach (var h in e.History)
                        {
                            w.Write(h.Until.Ticks);
                            w.Write(h.Password);
                        }
                    }
                    w.Write(Gone.Count);
                    foreach (var g in Gone)
                    {
                        w.Write(g.Key);
                        w.Write(g.Value.Ticks);
                    }
                }
                var length = (int)ms.Length;
                var padded = new byte[(length / PadTo + 1) * PadTo];
                var raw = ms.GetBuffer();
                Buffer.BlockCopy(raw, 0, padded, 0, length);
                Array.Clear(raw, 0, raw.Length);
                return padded;
            }
        }

        /// <summary>Reads what <see cref="ToBytes"/> wrote.</summary>
        public static VaultData FromBytes(byte[] bytes)
        {
            using (var r = new BinaryReader(new MemoryStream(bytes, false), Encoding.UTF8))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != Magic) throw new InvalidDataException("Not a KUDUPASS password list.");
                var d = new VaultData { Created = new DateTime(r.ReadInt64(), DateTimeKind.Utc) };
                var keyLength = r.ReadInt32();
                if (keyLength < 0 || keyLength > 64) throw new InvalidDataException("Damaged.");
                d.RecoveryKey = keyLength > 0 ? r.ReadBytes(keyLength) : null;
                var count = Count(r);
                for (var i = 0; i < count; i++)
                {
                    var e = new Entry
                    {
                        Id = r.ReadString(),
                        Kind = (EntryKind)r.ReadByte(),
                        Created = new DateTime(r.ReadInt64(), DateTimeKind.Utc),
                        Modified = new DateTime(r.ReadInt64(), DateTimeKind.Utc)
                    };
                    var deleted = r.ReadInt64();
                    e.Deleted = deleted == 0 ? (DateTime?)null : new DateTime(deleted, DateTimeKind.Utc);
                    e.Favourite = r.ReadBoolean();
                    var fields = Count(r);
                    for (var f = 0; f < fields; f++) e.Fields[r.ReadString()] = r.ReadString();
                    var history = Count(r);
                    for (var h = 0; h < history; h++) e.History.Add(new OldPassword { Until = new DateTime(r.ReadInt64(), DateTimeKind.Utc), Password = r.ReadString() });
                    d.Entries.Add(e);
                }
                var gone = Count(r);
                for (var g = 0; g < gone; g++) d.Gone[r.ReadString()] = new DateTime(r.ReadInt64(), DateTimeKind.Utc);
                return d;
            }
        }

        private static int Count(BinaryReader r)
        {
            var n = r.ReadInt32();
            if (n < 0 || n > 10_000_000) throw new InvalidDataException("Damaged.");
            return n;
        }
    }
}
