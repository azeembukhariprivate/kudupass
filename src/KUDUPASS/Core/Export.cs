// Saving a copy for another app: a CSV file (not locked: anyone who gets the file can read every password), or a
// KeePass file (KDBX 4, locked with Argon2id and ChaCha20 as KeePass, KeePassXC and the KeePass apps for phones open
// them). Things in Deleted are left out.
// lang.py: only Lang.T texts
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace Kudupass.Core
{
    public static class Export
    {
        // ------------------------------------------------------------------ CSV

        /// <summary>A CSV file with the columns most apps read: name, url, username, password, note, totp, folder.</summary>
        public static string Csv(VaultData data)
        {
            var sb = new StringBuilder("name,url,username,password,note,totp,folder\r\n");
            foreach (var e in data.Live.OrderBy(e => e.Shown, StringComparer.CurrentCultureIgnoreCase))
            {
                var fields = new[] { e.Shown, e.Url, e.UserName, e.Password, NotesWithCard(e), e.CodeKey, e.Folder };
                sb.Append(string.Join(",", fields.Select(Quote))).Append("\r\n");
            }
            return sb.ToString();
        }

        private static string Quote(string s)
        {
            s = s ?? string.Empty;
            return s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 || s.StartsWith(" ") || s.EndsWith(" ") ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        /// <summary>A card's details written into its notes (other apps have no place for them).</summary>
        public static string NotesWithCard(Entry e)
        {
            if (e.Kind != EntryKind.Card) return e.Notes;
            var lines = new List<string>();
            void Add(string label, string field) { var v = e.Get(field); if (v.Length > 0) lines.Add(label + ": " + v); }
            Add("Card number", Entry.CardNumberField);
            Add("Name on card", Entry.CardNameField);
            Add("Expires", Entry.CardExpiryField);
            Add("Security code", Entry.CardCodeField);
            Add("PIN", Entry.CardPinField);
            if (e.Notes.Length > 0) lines.Add(e.Notes);
            return string.Join("\n", lines);
        }

        // ------------------------------------------------------------------ KeePass (KDBX 4)

        private static readonly byte[] ChaCha20Cipher = { 0xD6, 0x03, 0x8A, 0x2B, 0x8B, 0x6F, 0x4C, 0xB5, 0xA5, 0x24, 0x33, 0x9A, 0x31, 0xDB, 0xB5, 0x9A };
        private static readonly byte[] Argon2idKdf = { 0x9E, 0x29, 0x8B, 0x19, 0x56, 0xDB, 0x47, 0x73, 0xB2, 0x3D, 0xFC, 0x3E, 0xC6, 0xF0, 0xA1, 0xE6 };

        /// <summary>A KeePass file (KDBX 4.0) of everything not deleted, locked with this password.</summary>
        public static byte[] KeePass(VaultData data, string password, string name, KdfCost cost = null)
        {
            cost = cost ?? KdfCost.Usual;
            var masterSeed = Sodium.Random(32);
            var iv = Sodium.Random(12);
            var salt = Sodium.Random(Sodium.SaltBytes);
            var innerKey = Sodium.Random(64);

            // The outer header.
            byte[] header;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(0x9AA2D903u);
                w.Write(0xB54BFB67u);
                w.Write((ushort)0); // version 4.0
                w.Write((ushort)4);
                void Field(byte id, byte[] value) { w.Write(id); w.Write(value.Length); w.Write(value); }
                Field(2, ChaCha20Cipher);
                Field(3, BitConverter.GetBytes(0u)); // not compressed
                Field(4, masterSeed);
                Field(7, iv);
                Field(11, KdfParameters(salt, cost));
                Field(0, new byte[] { 0x0D, 0x0A, 0x0D, 0x0A });
                w.Flush();
                header = ms.ToArray();
            }

            // The keys.
            byte[] composite;
            using (var sha = SHA256.Create())
            {
                var pw = Encoding.UTF8.GetBytes(password ?? string.Empty);
                composite = sha.ComputeHash(sha.ComputeHash(pw));
                Sodium.Wipe(pw);
            }
            var transformed = new byte[32];
            Sodium.PasswordToKey(transformed, composite, salt, cost.Passes, cost.Memory);
            byte[] cipherKey, hmacBase;
            using (var sha = SHA256.Create()) cipherKey = sha.ComputeHash(masterSeed.Concat(transformed).ToArray());
            using (var sha = SHA512.Create()) hmacBase = sha.ComputeHash(masterSeed.Concat(transformed).Concat(new byte[] { 1 }).ToArray());
            Sodium.Wipe(transformed);
            Sodium.Wipe(composite);

            // What's locked: the inner header, then the list as KeePass XML.
            byte[] payload;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)1); w.Write(4); w.Write(3u); // passwords inside protected with ChaCha20
                w.Write((byte)2); w.Write(innerKey.Length); w.Write(innerKey);
                w.Write((byte)0); w.Write(0);
                var xml = Xml(data, name, new InnerStream(innerKey));
                w.Write(xml);
                w.Flush();
                payload = ms.ToArray();
                Sodium.Wipe(xml);
            }
            var locked = Sodium.ChaCha20(payload, iv, 0, cipherKey);
            Sodium.Wipe(payload);
            Sodium.Wipe(cipherKey);

            using (var output = new MemoryStream())
            using (var w = new BinaryWriter(output))
            {
                w.Write(header);
                using (var sha = SHA256.Create()) w.Write(sha.ComputeHash(header));
                using (var mac = new HMACSHA256(BlockKey(ulong.MaxValue, hmacBase))) w.Write(mac.ComputeHash(header));
                const int blockSize = 1 << 20;
                ulong index = 0;
                for (var at = 0; ; at += blockSize, index++)
                {
                    var length = Math.Max(0, Math.Min(blockSize, locked.Length - at));
                    var block = new byte[length];
                    Buffer.BlockCopy(locked, Math.Min(at, locked.Length), block, 0, length);
                    using (var mac = new HMACSHA256(BlockKey(index, hmacBase)))
                        w.Write(mac.ComputeHash(BitConverter.GetBytes(index).Concat(BitConverter.GetBytes(length)).Concat(block).ToArray()));
                    w.Write(length);
                    w.Write(block);
                    if (length == 0) break;
                }
                Sodium.Wipe(hmacBase);
                w.Flush();
                return output.ToArray();
            }
        }

        private static byte[] BlockKey(ulong index, byte[] hmacBase)
        {
            using (var sha = SHA512.Create()) return sha.ComputeHash(BitConverter.GetBytes(index).Concat(hmacBase).ToArray());
        }

        /// <summary>KeePass's list of Argon2id settings (a "variant dictionary").</summary>
        private static byte[] KdfParameters(byte[] salt, KdfCost cost)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((ushort)0x0100);
                void Item(byte type, string key, byte[] value)
                {
                    var k = Encoding.UTF8.GetBytes(key);
                    w.Write(type); w.Write(k.Length); w.Write(k); w.Write(value.Length); w.Write(value);
                }
                Item(0x42, "$UUID", Argon2idKdf);
                Item(0x42, "S", salt);
                Item(0x04, "P", BitConverter.GetBytes(1u));
                Item(0x05, "M", BitConverter.GetBytes((ulong)cost.Memory));
                Item(0x05, "I", BitConverter.GetBytes((ulong)cost.Passes));
                Item(0x04, "V", BitConverter.GetBytes(0x13u));
                w.Write((byte)0);
                w.Flush();
                return ms.ToArray();
            }
        }

        /// <summary>ChaCha20 bytes in order, for the passwords inside the XML (KeePass's "protected" values).</summary>
        private sealed class InnerStream
        {
            private readonly byte[] _key, _nonce;
            private byte[] _block = new byte[0];
            private int _used;
            private uint _counter;

            public InnerStream(byte[] innerKey)
            {
                using (var sha = SHA512.Create())
                {
                    var h = sha.ComputeHash(innerKey);
                    _key = h.Take(32).ToArray();
                    _nonce = h.Skip(32).Take(12).ToArray();
                }
            }

            public string Protect(string value)
            {
                var b = Encoding.UTF8.GetBytes(value);
                for (var i = 0; i < b.Length; i++)
                {
                    if (_used >= _block.Length)
                    {
                        _block = Sodium.ChaCha20(new byte[64], _nonce, _counter++, _key);
                        _used = 0;
                    }
                    b[i] ^= _block[_used++];
                }
                return Convert.ToBase64String(b);
            }
        }

        private static byte[] Xml(VaultData data, string name, InnerStream inner)
        {
            var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true };
            using (var ms = new MemoryStream())
            {
                using (var x = XmlWriter.Create(ms, settings))
                {
                    x.WriteStartDocument(true);
                    x.WriteStartElement("KeePassFile");
                    x.WriteStartElement("Meta");
                    x.WriteElementString("Generator", "KUDUPASS");
                    x.WriteElementString("DatabaseName", name);
                    x.WriteStartElement("MemoryProtection");
                    x.WriteElementString("ProtectTitle", "False");
                    x.WriteElementString("ProtectUserName", "False");
                    x.WriteElementString("ProtectPassword", "True");
                    x.WriteElementString("ProtectURL", "False");
                    x.WriteElementString("ProtectNotes", "False");
                    x.WriteEndElement();
                    x.WriteEndElement(); // Meta
                    x.WriteStartElement("Root");
                    x.WriteStartElement("Group");
                    x.WriteElementString("UUID", Convert.ToBase64String(Guid.NewGuid().ToByteArray()));
                    x.WriteElementString("Name", name);
                    var live = data.Live.OrderBy(e => e.Shown, StringComparer.CurrentCultureIgnoreCase).ToList();
                    foreach (var e in live.Where(e => e.Folder.Length == 0)) EntryXml(x, e, inner);
                    foreach (var folder in live.Where(e => e.Folder.Length > 0).GroupBy(e => e.Folder, StringComparer.CurrentCultureIgnoreCase))
                    {
                        x.WriteStartElement("Group");
                        x.WriteElementString("UUID", Convert.ToBase64String(Guid.NewGuid().ToByteArray()));
                        x.WriteElementString("Name", folder.Key);
                        foreach (var e in folder) EntryXml(x, e, inner);
                        x.WriteEndElement();
                    }
                    x.WriteEndElement(); // Group
                    x.WriteEndElement(); // Root
                    x.WriteEndElement(); // KeePassFile
                }
                return ms.ToArray();
            }
        }

        private static void EntryXml(XmlWriter x, Entry e, InnerStream inner, string password = null, DateTime? modified = null, bool history = true)
        {
            x.WriteStartElement("Entry");
            var id = Guid.TryParseExact(e.Id, "N", out var g) ? g : Guid.NewGuid();
            x.WriteElementString("UUID", Convert.ToBase64String(id.ToByteArray()));
            x.WriteStartElement("Times");
            x.WriteElementString("CreationTime", Time(e.Created));
            x.WriteElementString("LastModificationTime", Time(modified ?? e.Modified));
            x.WriteElementString("LastAccessTime", Time(modified ?? e.Modified));
            x.WriteElementString("ExpiryTime", Time(e.Modified));
            x.WriteElementString("Expires", "False");
            x.WriteElementString("UsageCount", "0");
            x.WriteElementString("LocationChanged", Time(e.Modified));
            x.WriteEndElement();
            void Str(string key, string value, bool protect = false)
            {
                x.WriteStartElement("String");
                x.WriteElementString("Key", key);
                x.WriteStartElement("Value");
                if (protect)
                {
                    x.WriteAttributeString("Protected", "True");
                    x.WriteString(inner.Protect(value ?? string.Empty));
                }
                else x.WriteString(value ?? string.Empty);
                x.WriteEndElement();
                x.WriteEndElement();
            }
            Str("Title", e.Shown);
            Str("UserName", e.UserName);
            Str("Password", password ?? e.Password, true);
            Str("URL", e.Url);
            Str("Notes", NotesWithCard(e));
            if (e.CodeKey.Length > 0) Str("otp", e.CodeKey.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase) ? e.CodeKey : "otpauth://totp/" + Uri.EscapeDataString(e.Shown) + "?secret=" + Uri.EscapeDataString(e.CodeKey.Replace(" ", string.Empty)));
            if (history && e.History.Count > 0)
            {
                x.WriteStartElement("History");
                foreach (var h in e.History.OrderBy(h => h.Until)) EntryXml(x, e, inner, h.Password, h.Until, false);
                x.WriteEndElement();
            }
            x.WriteEndElement();
        }

        /// <summary>KeePass 4's time: seconds since the year 1, as 8 bytes in base64.</summary>
        private static string Time(DateTime utc) => Convert.ToBase64String(BitConverter.GetBytes(utc.Ticks / TimeSpan.TicksPerSecond));
    }
}
