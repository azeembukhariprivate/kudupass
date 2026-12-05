// The password file that's open: unlocking, saving (with spare copies kept next to it), joining in changes made to the
// same file on another PC (OneDrive, a USB stick), and new keys when the master password or the emergency sheet changes.
// lang.py: only Lang.T texts
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Kudupass.Core
{
    /// <summary>What saving did.</summary>
    public sealed class SaveResult
    {
        /// <summary>Changes from another PC's copy that were joined in.</summary>
        public int Joined { get; set; }
        /// <summary>
        /// Set when the file on disk was changed on another PC with another master password: ours was saved next to it
        /// under this name instead.
        /// </summary>
        public string SavedAsCopy { get; set; }
    }

    /// <summary>An open (unlocked) password file.</summary>
    public sealed class VaultStore : IDisposable
    {
        /// <summary>The folder of spare copies, next to the file.</summary>
        public const string SpareFolderName = "KUDUPASS spare copies";
        /// <summary>How many spare copies are kept.</summary>
        public static int KeepSpares = 10;
        /// <summary>A spare copy is made before saving when the newest is older than this.</summary>
        public static TimeSpan SpareEvery = TimeSpan.FromHours(1);

        /// <summary>Where the file is.</summary>
        public string Path { get; }
        public VaultKeys Keys { get; private set; }
        public VaultData Data { get; private set; }
        /// <summary>Opened with the emergency sheet: a new master password must be chosen before anything else.</summary>
        public bool NeedsNewPassword => Keys?.PasswordKey == null;
        /// <summary>The SHA-256 of the file as last read or written (to notice changes from elsewhere).</summary>
        private byte[] _onDisk;

        private VaultStore(string path, VaultKeys keys, VaultData data, byte[] onDisk)
        {
            Path = System.IO.Path.GetFullPath(path);
            Keys = keys;
            Data = data;
            _onDisk = onDisk;
        }

        // ------------------------------------------------------------------ making and opening

        /// <summary>Makes a new password file. The emergency key to print is in <see cref="VaultData.RecoveryKey"/>.</summary>
        public static VaultStore Create(string path, string password, byte[] keyFile, KdfCost cost = null)
        {
            if (File.Exists(path)) throw new IOException(Lang.T("There's already a file with that name."));
            var data = new VaultData();
            var keys = VaultFile.Create(password, keyFile, data, cost);
            var store = new VaultStore(path, keys, data, null);
            store.Write(VaultFile.ToBytes(keys, data));
            return store;
        }

        /// <summary>Opens a password file with the master password (and its key file).</summary>
        public static VaultStore Open(string path, string password, byte[] keyFile)
        {
            var bytes = File.ReadAllBytes(path);
            var (keys, data) = VaultFile.Open(bytes, password, keyFile);
            return new VaultStore(path, keys, data, Sha(bytes));
        }

        /// <summary>Opens a password file with its master password's key (from Windows Hello).</summary>
        public static VaultStore OpenWithPasswordKey(string path, byte[] passwordKey)
        {
            var bytes = File.ReadAllBytes(path);
            var (keys, data) = VaultFile.OpenWithPasswordKey(bytes, passwordKey);
            return new VaultStore(path, keys, data, Sha(bytes));
        }

        /// <summary>Opens a password file with the emergency key; a new master password must then be set.</summary>
        public static VaultStore OpenWithEmergencyKey(string path, byte[] recoveryKey)
        {
            var bytes = File.ReadAllBytes(path);
            var (keys, data) = VaultFile.OpenWithEmergencyKey(bytes, recoveryKey);
            return new VaultStore(path, keys, data, Sha(bytes));
        }

        /// <summary>True when a file needs a key file too.</summary>
        public static bool NeedsKeyFile(string path) => VaultFile.NeedsKeyFile(File.ReadAllBytes(path));

        // ------------------------------------------------------------------ saving

        /// <summary>
        /// Saves. When the file was changed elsewhere since it was read (another PC, through OneDrive), that copy's
        /// changes are joined in first. A spare copy of the file as it was is kept now and then.
        /// </summary>
        public SaveResult Save()
        {
            if (Keys?.FileKey == null) throw new InvalidOperationException("The file is locked.");
            if (NeedsNewPassword) throw new InvalidOperationException(Lang.T("Choose a new master password first."));
            var result = new SaveResult();
            var current = ReadIfThere();
            if (current != null && !Sha(current).SequenceEqual(_onDisk ?? new byte[0]))
            {
                var theirs = TryOpen(current);
                if (theirs == null)
                {
                    // Changed elsewhere with another master password: ours goes next to it, nothing is lost.
                    var copy = CopyName(Path, "this PC");
                    VaultFile.Write(copy, VaultFile.ToBytes(Keys, Data));
                    result.SavedAsCopy = copy;
                    return result;
                }
                result.Joined = Join(theirs.Value);
            }
            KeepSpare(current, false);
            Write(VaultFile.ToBytes(Keys, Data));
            return result;
        }

        /// <summary>
        /// Looks at the file again (it changed on disk: another PC saved it). Joins in its changes; saves only when this
        /// PC has something the other copy hasn't, so two PCs don't keep saving after each other. Returns how many
        /// changes came in, or -1 when the other copy has another master password.
        /// </summary>
        public int Reload()
        {
            var current = ReadIfThere();
            if (current == null || Sha(current).SequenceEqual(_onDisk ?? new byte[0])) return 0;
            var theirs = TryOpen(current);
            if (theirs == null) return -1;
            var joined = Join(theirs.Value);
            // Does ours have anything theirs hasn't?
            var check = VaultData.FromBytes(theirs.Value.Data.ToBytes());
            if (check.Merge(Data) > 0) Save();
            else _onDisk = Sha(current);
            return joined;
        }

        /// <summary>Joins in another copy's changes, taking on its keys when that PC made new ones.</summary>
        private int Join((VaultKeys Keys, VaultData Data) theirs)
        {
            if (!ReferenceEquals(theirs.Keys, Keys))
            {
                Keys.Dispose();
                Keys = theirs.Keys;
                if (theirs.Data.RecoveryKey != null) Data.RecoveryKey = theirs.Data.RecoveryKey;
            }
            return Data.Merge(theirs.Data);
        }

        private (VaultKeys Keys, VaultData Data)? TryOpen(byte[] file)
        {
            try
            {
                return VaultFile.OpenWith(file, Keys);
            }
            catch (VaultOpenException)
            {
                return null;
            }
        }

        private byte[] ReadIfThere()
        {
            try
            {
                return File.Exists(Path) ? File.ReadAllBytes(Path) : null;
            }
            catch (IOException)
            {
                return null; // being written by OneDrive right now: looked at again next time
            }
        }

        private void Write(byte[] bytes)
        {
            VaultFile.Write(Path, bytes);
            _onDisk = Sha(bytes);
        }

        // ------------------------------------------------------------------ new keys

        /// <summary>
        /// Sets a new master password (and key file, or none): new keys for the file and for every spare copy, so the
        /// old password opens none of them. Also used after opening with the emergency sheet.
        /// </summary>
        public void ChangePassword(string password, byte[] keyFile, KdfCost cost = null)
        {
            var current = ReadIfThere();
            KeepSpare(current, true);
            var keys = VaultFile.Rekey(password, keyFile, Data, cost ?? KdfCost.Usual);
            Relock(keys);
        }

        /// <summary>A new emergency key (the old sheet stops working). Returns the new key, to print.</summary>
        public byte[] NewEmergencyKey()
        {
            if (NeedsNewPassword) throw new InvalidOperationException(Lang.T("Choose a new master password first."));
            KeepSpare(ReadIfThere(), true);
            Data.RecoveryKey = Sodium.Random(Sodium.KeyBytes);
            Relock(VaultFile.RekeyKeepingPassword(Keys, Data));
            return Data.RecoveryKey;
        }

        /// <summary>Locks the file and its spare copies again with new keys.</summary>
        private void Relock(VaultKeys keys)
        {
            foreach (var spare in Spares())
            {
                try
                {
                    var bytes = File.ReadAllBytes(spare);
                    var opened = VaultFile.OpenWith(bytes, Keys);
                    if (opened == null) continue; // already locked with other keys
                    var data = opened.Value.Data;
                    data.RecoveryKey = Data.RecoveryKey;
                    VaultFile.Write(spare, VaultFile.ToBytes(keys, data));
                    if (!ReferenceEquals(opened.Value.Keys, Keys)) opened.Value.Keys.Dispose();
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is VaultOpenException)
                {
                    // A spare copy that can't be read stays as it is.
                }
            }
            Keys.Dispose();
            Keys = keys;
            Write(VaultFile.ToBytes(Keys, Data));
        }

        // ------------------------------------------------------------------ spare copies

        /// <summary>The folder of spare copies for a file.</summary>
        public static string SpareFolder(string path) => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) ?? ".", SpareFolderName);

        /// <summary>This file's spare copies, newest first.</summary>
        public List<string> Spares()
        {
            var folder = SpareFolder(Path);
            if (!Directory.Exists(folder)) return new List<string>();
            var prefix = System.IO.Path.GetFileNameWithoutExtension(Path) + " ";
            return Directory.GetFiles(folder, "*" + VaultFile.Extension)
                .Where(f => System.IO.Path.GetFileName(f).StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && SpareTime(f).HasValue)
                .OrderByDescending(f => SpareTime(f)).ToList();
        }

        /// <summary>When a spare copy was made (from its name), or null when the name isn't a spare copy's.</summary>
        public static DateTime? SpareTime(string spare)
        {
            var name = System.IO.Path.GetFileNameWithoutExtension(spare);
            if (name.Length < 20) return null;
            return DateTime.TryParseExact(name.Substring(name.Length - 19), "yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var t)
                ? t : (DateTime?)null;
        }

        /// <summary>Keeps the file as it is now as a spare copy (when the newest is old enough, or always), keeping the last 10.</summary>
        private void KeepSpare(byte[] current, bool always)
        {
            if (current == null) return;
            try
            {
                var spares = Spares();
                var newest = spares.Count > 0 ? SpareTime(spares[0]) : null;
                if (!always && newest.HasValue && DateTime.Now - newest.Value < SpareEvery) return;
                var folder = SpareFolder(Path);
                Directory.CreateDirectory(folder);
                var name = System.IO.Path.Combine(folder, System.IO.Path.GetFileNameWithoutExtension(Path) + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + VaultFile.Extension);
                if (!File.Exists(name)) File.WriteAllBytes(name, current);
                foreach (var old in Spares().Skip(KeepSpares)) File.Delete(old);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // A spare copy is a help, never a reason not to save.
            }
        }

        /// <summary>Opens a spare copy with the keys open now (null when it's locked with other keys).</summary>
        public VaultData OpenSpare(string spare)
        {
            var opened = VaultFile.OpenWith(File.ReadAllBytes(spare), Keys);
            if (opened == null) return null;
            if (!ReferenceEquals(opened.Value.Keys, Keys)) opened.Value.Keys.Dispose();
            return opened.Value.Data;
        }

        /// <summary>
        /// Goes back to a spare copy: what it holds becomes the list again (the file as it is now is kept as a spare copy
        /// first). Other PCs' copies follow, because everything restored counts as changed now.
        /// </summary>
        public void UseSpare(VaultData spare, DateTime nowUtc)
        {
            KeepSpare(ReadIfThere(), true);
            foreach (var e in Data.Entries.Where(e => spare.Find(e.Id) == null).ToList()) Data.Forget(e, nowUtc);
            foreach (var e in spare.Entries)
            {
                var copy = e.Clone();
                copy.Modified = nowUtc;
                var mine = Data.Find(e.Id);
                if (mine == null) Data.Entries.Add(copy);
                else Data.Entries[Data.Entries.IndexOf(mine)] = copy;
                Data.Gone.Remove(e.Id);
            }
            Save();
        }

        // ------------------------------------------------------------------ the rest

        /// <summary>A name next to the file for another copy: "Passwords (this PC 2026-12-05 21-30).kudupass".</summary>
        public static string CopyName(string path, string what)
        {
            var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) ?? ".";
            var name = System.IO.Path.GetFileNameWithoutExtension(path);
            return System.IO.Path.Combine(folder, $"{name} ({what} {DateTime.Now.ToString("yyyy-MM-dd HH-mm", CultureInfo.InvariantCulture)}){VaultFile.Extension}");
        }

        private static byte[] Sha(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(bytes);
        }

        /// <summary>Locks: the keys are wiped and the list is let go.</summary>
        public void Dispose()
        {
            Keys?.Dispose();
            Keys = null;
            Data = null;
        }
    }
}
