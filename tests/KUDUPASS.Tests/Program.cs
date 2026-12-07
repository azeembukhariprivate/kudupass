// The tests for everything that doesn't need Windows: the encryption (checked against answers worked out with other,
// separate libraries), the password file and what it refuses, saving with spare copies, joining two PCs' copies, new
// keys, the emergency key, the password maker and checks, sign-in codes, and bringing in and saving out.
// Run with "dotnet run".
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Kudupass.Core;

namespace Kudupass.Tests
{
    public static partial class Program
    {
        private static int _failed;
        private static int _passed;
        private static string _root;

        public static int Main()
        {
            _root = Path.Combine(Path.GetTempPath(), "kudupass-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_root);
            try
            {
                foreach (var m in typeof(Program).GetMethods(BindingFlags.NonPublic | BindingFlags.Static).Where(m => m.Name.StartsWith("Test")))
                {
                    try
                    {
                        m.Invoke(null, null);
                        _passed++;
                        Console.WriteLine("PASS " + m.Name);
                    }
                    catch (TargetInvocationException ex)
                    {
                        _failed++;
                        Console.WriteLine("FAIL " + m.Name + ": " + ex.InnerException);
                    }
                }
            }
            finally
            {
                try { Directory.Delete(_root, true); }
                catch { /* ignore */ }
            }
            Console.WriteLine($"{_passed} passed, {_failed} failed");
            return _failed == 0 ? 0 : 1;
        }

        private static void TestLanguages() => LangTests.Run();

        /// <summary>Portable mode: settings and files next to the app.</summary>

        private static void TestPortable() => PortableTests.Run();


        private static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception("Check failed: " + what);
        }

        private static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected \"{expected}\", got \"{actual}\"");
        }

        private static void Throws<T>(Action a, string what, Func<T, bool> test = null) where T : Exception
        {
            try
            {
                a();
            }
            catch (T ex)
            {
                if (test != null && !test(ex)) throw new Exception(what + ": the wrong kind of problem: " + ex.Message);
                return;
            }
            throw new Exception(what + ": expected " + typeof(T).Name);
        }

        private static byte[] Hex(string h) => Enumerable.Range(0, h.Length / 2).Select(i => Convert.ToByte(h.Substring(i * 2, 2), 16)).ToArray();
        private static string Hex(byte[] b) => string.Concat(b.Select(x => x.ToString("x2")));
        private static string Folder(string name)
        {
            var d = Path.Combine(_root, name + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(d);
            return d;
        }

        private static Entry Login(string title, string user, string password, string url = "")
            => new Entry { Kind = EntryKind.Login, Title = title, UserName = user, Password = password, Url = url };

        // ================================================================== the encryption

        /// <summary>libsodium gives the same answers as other libraries (the reference Argon2, PyCryptodome, Python's BLAKE2b).</summary>
        private static void TestEncryptionMatchesOtherLibraries()
        {
            var salt = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
            var key = new byte[32];
            Sodium.PasswordToKey(key, Encoding.UTF8.GetBytes("correct horse battery staple"), salt, 2, 64L << 20);
            Equal("c05ce4c4dd7e0e45ee6011cc59d068ade47df1b01fc0cf9cd4678bdf68a5b7b0", Hex(key), "Argon2id, 2 passes over 64 MB");
            Sodium.PasswordToKey(key, new byte[0], salt, 1, 8L << 20);
            Equal("50445b64a362cf432d175b0fbd484f23f51d3f1f797b60bd490532c2add1d65a", Hex(key), "Argon2id, an empty password");

            // XChaCha20-Poly1305: the example in its standard (draft-irtf-cfrg-xchacha, A.3.1).
            var k = Enumerable.Range(0x80, 32).Select(i => (byte)i).ToArray();
            var nonce = Enumerable.Range(0x40, 24).Select(i => (byte)i).ToArray();
            var ad = Hex("50515253c0c1c2c3c4c5c6c7");
            var msg = Encoding.ASCII.GetBytes("Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.");
            var locked = Sodium.Lock(msg, ad, nonce, k);
            Equal("bd6d179d3e83d43b9576579493c0e939572a1700252bfaccbed2902c21396cbb731c7f1b0b4aa6440bf3a82f4eda7e39ae64c6708c54c216cb96b72e1213b4522f8c9ba40db5d945b11b69b982c1bb9e3f3fac2bc369488f76b2383565d3fff921f9664c97637da9768812f615c68b13b52ec0875924c1c7987947deafd8780acf49",
                Hex(locked), "XChaCha20-Poly1305");
            Check(Sodium.Unlock(locked, ad, nonce, k).SequenceEqual(msg), "unlocks");
            for (var i = 0; i < locked.Length; i += 7)
            {
                var bad = (byte[])locked.Clone();
                bad[i] ^= 1;
                Check(Sodium.Unlock(bad, ad, nonce, k) == null, "a changed byte is refused (" + i + ")");
            }
            Check(Sodium.Unlock(locked, Hex("50515253c0c1c2c3c4c5c6c8"), nonce, k) == null, "changed associated bytes are refused");
            var otherKey = (byte[])k.Clone();
            otherKey[0] ^= 1;
            Check(Sodium.Unlock(locked, ad, nonce, otherKey) == null, "another key is refused");

            var k32 = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
            Equal("cafcf5e340124c15fe88e92d2526e4b3361b55963a7c9f313fe11fc83403f036", Hex(Sodium.Derive(k32, "password")), "BLAKE2b with a key");
            Equal("cf4ab791c62b8d2b2109c90275287816", Hex(Sodium.Hash(Encoding.ASCII.GetBytes("abc"), null, 16)), "BLAKE2b");
            Equal("839102896944b6949bda9f476af1deeef502a4d616c97ca91b667d6c1562b956272f5918f73df055",
                Hex(Sodium.ChaCha20(new byte[40], Enumerable.Range(0, 12).Select(i => (byte)i).ToArray(), 5, k32)), "ChaCha20 from block 5");

            var a = Sodium.Random(32);
            var b = Sodium.Random(32);
            Check(!a.SequenceEqual(b) && a.Any(x => x != 0), "random bytes");
            var counts = new int[6];
            for (var i = 0; i < 6000; i++) counts[Sodium.Uniform(6)]++;
            Check(counts.All(c => c > 800 && c < 1200), "random numbers spread evenly: " + string.Join(",", counts));
            var secret = new byte[] { 1, 2, 3 };
            Sodium.Wipe(secret);
            Check(secret.All(x => x == 0), "wiped");
            using (var s = new SecretBytes(new byte[] { 9, 9 }))
                Check(s.Bytes.SequenceEqual(new byte[] { 9, 9 }), "kept secret");
        }

        // ================================================================== the password file

        /// <summary>A file opens with its master password only, and refuses anything changed.</summary>
        private static void TestPasswordFile()
        {
            var data = new VaultData();
            data.Entries.Add(Login("Bank", "azeem", "s3cret pässword ☺", "https://bank.example"));
            var keys = VaultFile.Create("my long master password", null, data, KdfCost.Quick);
            var file = VaultFile.ToBytes(keys, data);
            Check(file.Length % 4096 == (208 + 16) % 4096, "padded to 4 KB steps");
            Check(Encoding.UTF8.GetString(file).IndexOf("azeem", StringComparison.Ordinal) < 0 && Encoding.UTF8.GetString(file).IndexOf("Bank", StringComparison.Ordinal) < 0, "nothing readable in the file");
            Check(!VaultFile.NeedsKeyFile(file), "no key file");

            var (k2, d2) = VaultFile.Open(file, "my long master password", null);
            Equal("s3cret pässword ☺", d2.Entries.Single().Password, "the password back");
            Check(d2.RecoveryKey.SequenceEqual(data.RecoveryKey), "the emergency key kept inside");
            Equal(1L, k2.Cost.Passes, "the cost kept");
            // The same password typed as separate letters and accents (NFD) opens it too.
            VaultFile.Open(file, "my long master password".Normalize(NormalizationForm.FormD), null);

            Throws<VaultOpenException>(() => VaultFile.Open(file, "My long master password", null), "wrong password", e => e.Problem == OpenProblem.WrongPassword);
            Throws<VaultOpenException>(() => VaultFile.Open(file, "", null), "empty password", e => e.Problem == OpenProblem.WrongPassword);
            Throws<VaultOpenException>(() => VaultFile.Open(new byte[300], "x", null), "not a file", e => e.Problem == OpenProblem.NotAPasswordFile);
            Throws<VaultOpenException>(() => VaultFile.Open(file.Take(220).ToArray(), "x", null), "cut short", e => e.Problem == OpenProblem.NotAPasswordFile);
            var newer = (byte[])file.Clone();
            newer[8] = 2;
            Throws<VaultOpenException>(() => VaultFile.Open(newer, "my long master password", null), "a newer format", e => e.Problem == OpenProblem.NewerVersion);
            var greedy = (byte[])file.Clone();
            greedy[22] = 0x7F; // asks for far too much memory
            Throws<VaultOpenException>(() => VaultFile.Open(greedy, "my long master password", null), "too much memory asked for", e => e.Problem == OpenProblem.Damaged);

            // Every changed byte is refused, wherever it is (header, locked keys, number, list).
            foreach (var at in new[] { 11, 23, 30, 39, 45, 70, 115, 150, 186, 200, 208, 300, file.Length - 1 })
            {
                var bad = (byte[])file.Clone();
                bad[at] ^= 0x10;
                Throws<VaultOpenException>(() => VaultFile.Open(bad, "my long master password", null), "changed byte " + at,
                    e => e.Problem == OpenProblem.WrongPassword || e.Problem == OpenProblem.Damaged);
            }

            // Every save is locked with a new random number.
            Check(!VaultFile.ToBytes(keys, data).SequenceEqual(file), "a new number each save");

            // The emergency key opens it, and only the right one.
            var (k3, d3) = VaultFile.OpenWithEmergencyKey(file, data.RecoveryKey);
            Equal("Bank", d3.Entries.Single().Title, "opened with the emergency key");
            Check(k3.PasswordKey == null, "a new master password is needed then");
            var wrong = (byte[])data.RecoveryKey.Clone();
            wrong[5] ^= 1;
            Throws<VaultOpenException>(() => VaultFile.OpenWithEmergencyKey(file, wrong), "wrong emergency key");
            keys.Dispose();
            Check(keys.FileKey == null, "keys wiped on locking");
            Throws<InvalidOperationException>(() => VaultFile.ToBytes(keys, data), "a locked file can't be saved");
        }

        /// <summary>A file with a key file needs both.</summary>
        private static void TestKeyFile()
        {
            var dir = Folder("keyfile");
            var keyPath = Path.Combine(dir, "photo.jpg");
            File.WriteAllBytes(keyPath, Sodium.Random(5000));
            var data = new VaultData();
            data.Entries.Add(Login("Mail", "me", "pw"));
            var keys = VaultFile.Create("my long master password", VaultFile.ReadKeyFile(keyPath), data, KdfCost.Quick);
            var file = VaultFile.ToBytes(keys, data);
            Check(VaultFile.NeedsKeyFile(file), "needs its key file");
            Throws<VaultOpenException>(() => VaultFile.Open(file, "my long master password", null), "no key file", e => e.Problem == OpenProblem.NeedsKeyFile);
            Throws<VaultOpenException>(() => VaultFile.Open(file, "my long master password", Sodium.Random(5000)), "another file", e => e.Problem == OpenProblem.WrongPassword);
            Throws<VaultOpenException>(() => VaultFile.Open(file, "another password!!", VaultFile.ReadKeyFile(keyPath)), "the key file without the password", e => e.Problem == OpenProblem.WrongPassword);
            Equal("pw", VaultFile.Open(file, "my long master password", VaultFile.ReadKeyFile(keyPath)).Data.Entries[0].Password, "both open it");
            File.WriteAllBytes(Path.Combine(dir, "empty"), new byte[0]);
            Throws<InvalidDataException>(() => VaultFile.ReadKeyFile(Path.Combine(dir, "empty")), "an empty key file");
        }

        /// <summary>The list as bytes: everything comes back, padding is ignored.</summary>
        private static void TestListBytes()
        {
            var d = new VaultData { RecoveryKey = Sodium.Random(32) };
            var e = Login("Shop", "a@b.c", "one", "shop.example");
            e.CodeKey = "JBSWY3DPEHPK3PXP";
            e.Folder = "Shopping";
            e.Favourite = true;
            e.ChangePassword("two", DateTime.UtcNow);
            d.Entries.Add(e);
            var card = new Entry { Kind = EntryKind.Card, Title = "Visa" };
            card.Set(Entry.CardNumberField, "4111 1111 1111 1111");
            card.Deleted = DateTime.UtcNow;
            d.Entries.Add(card);
            d.Gone["abc"] = DateTime.UtcNow;
            var bytes = d.ToBytes();
            Equal(0, bytes.Length % VaultData.PadTo, "padded");
            var back = VaultData.FromBytes(bytes);
            Equal(2, back.Entries.Count, "both");
            var e2 = back.Find(e.Id);
            Check(e2.SameAs(e) && e2.Modified == e.Modified && e2.Created == e.Created, "the login as it was");
            Equal("one", e2.History.Single().Password, "its old password");
            Check(back.Find(card.Id).Deleted.HasValue, "in Deleted");
            Check(back.Gone.ContainsKey("abc"), "deleted for good noted");
            Throws<InvalidDataException>(() => VaultData.FromBytes(new byte[100]), "not a list");
        }

        // ================================================================== saving and copies

        /// <summary>Saving, spare copies, a new master password and a new emergency sheet.</summary>
        private static void TestStore()
        {
            var dir = Folder("store");
            var path = Path.Combine(dir, "Passwords.kudupass");
            VaultStore.SpareEvery = TimeSpan.Zero;
            try
            {
                var s = VaultStore.Create(path, "first master password", null, KdfCost.Quick);
                var recovery = s.Data.RecoveryKey;
                s.Data.Entries.Add(Login("A", "a", "1"));
                s.Save();
                Throws<IOException>(() => VaultStore.Create(path, "x", null, KdfCost.Quick), "never over an existing file");
                Check(!File.Exists(path + ".saving"), "no half-written file left");

                for (var i = 0; i < 14; i++)
                {
                    s.Data.Entries.Add(Login("E" + i, "u", "p" + i));
                    System.Threading.Thread.Sleep(1050); // spare copies are named to the second
                    s.Save();
                }
                Equal(10, s.Spares().Count, "the last 10 spare copies kept");
                Equal(15, VaultStore.Open(path, "first master password", null).Data.Entries.Count, "saved");
                var spare = s.OpenSpare(s.Spares()[0]);
                Equal(14, spare.Entries.Count, "the newest spare copy is the file before the last save");

                // A new master password: neither the file nor its spare copies open with the old one.
                s.ChangePassword("second master password", null, KdfCost.Quick);
                Throws<VaultOpenException>(() => VaultStore.Open(path, "first master password", null), "the old password");
                Equal(15, VaultStore.Open(path, "second master password", null).Data.Entries.Count, "the new password");
                foreach (var f in s.Spares())
                {
                    Throws<VaultOpenException>(() => VaultFile.Open(File.ReadAllBytes(f), "first master password", null), "the old password on a spare copy");
                    VaultFile.Open(File.ReadAllBytes(f), "second master password", null);
                }
                Check(VaultStore.OpenWithEmergencyKey(path, recovery).Data.Entries.Count == 15, "the emergency sheet still works");

                // A new emergency sheet: the old one stops working, everywhere.
                var newKey = s.NewEmergencyKey();
                Check(!newKey.SequenceEqual(recovery), "a new key");
                Throws<VaultOpenException>(() => VaultStore.OpenWithEmergencyKey(path, recovery), "the old sheet");
                foreach (var f in s.Spares()) Throws<VaultOpenException>(() => VaultFile.OpenWithEmergencyKey(File.ReadAllBytes(f), recovery), "the old sheet on a spare copy");
                Equal(15, VaultStore.OpenWithEmergencyKey(path, newKey).Data.Entries.Count, "the new sheet");
                Equal(15, VaultStore.Open(path, "second master password", null).Data.Entries.Count, "the password still works");

                // Opened with the emergency sheet: a new password first.
                var r = VaultStore.OpenWithEmergencyKey(path, newKey);
                Check(r.NeedsNewPassword, "needs a new password");
                Throws<InvalidOperationException>(() => r.Save(), "can't save before");
                r.ChangePassword("third master password", null, KdfCost.Quick);
                Check(!r.NeedsNewPassword, "set");
                Equal(15, VaultStore.Open(path, "third master password", null).Data.Entries.Count, "the third password");
                Throws<VaultOpenException>(() => VaultStore.Open(path, "second master password", null), "the second password no longer");

                // Going back to a spare copy.
                var t = VaultStore.Open(path, "third master password", null);
                var old = t.Spares().Select(t.OpenSpare).First(d => d != null && d.Entries.Count < 15);
                t.UseSpare(old, DateTime.UtcNow);
                Equal(old.Entries.Count, VaultStore.Open(path, "third master password", null).Data.Live.Count(), "back to the spare copy");
                s.Dispose();
                Check(s.Keys == null && s.Data == null, "locked");
            }
            finally
            {
                VaultStore.SpareEvery = TimeSpan.FromHours(1);
            }
        }

        /// <summary>Two PCs with the same file (OneDrive): each one's changes are kept.</summary>
        private static void TestTwoPcs()
        {
            var dir = Folder("twopcs");
            var path = Path.Combine(dir, "Passwords.kudupass");
            var a = VaultStore.Create(path, "shared master password", null, KdfCost.Quick);
            var shared = Login("Shared", "s", "old");
            a.Data.Entries.Add(shared);
            var gone = Login("Gone", "g", "g");
            a.Data.Entries.Add(gone);
            a.Save();
            var b = VaultStore.Open(path, "shared master password", null);

            System.Threading.Thread.Sleep(20);
            a.Data.Entries.Add(Login("From A", "a", "a"));
            a.Data.Find(shared.Id).ChangePassword("new from A", DateTime.UtcNow);
            a.Data.Find(shared.Id).Modified = DateTime.UtcNow;
            a.Data.Forget(a.Data.Find(gone.Id), DateTime.UtcNow);
            a.Save();

            b.Data.Entries.Add(Login("From B", "b", "b"));
            var result = b.Save();
            Check(result.Joined > 0 && result.SavedAsCopy == null, "B joined A's changes when saving");
            var both = VaultStore.Open(path, "shared master password", null).Data;
            Check(both.Live.Any(e => e.Title == "From A") && both.Live.Any(e => e.Title == "From B"), "both new logins");
            Equal("new from A", both.Find(shared.Id).Password, "A's newer password");
            Equal("old", both.Find(shared.Id).History.Single().Password, "the old one in its history");
            Check(both.Find(gone.Id) == null, "deleted on A stays deleted");

            // A sees B's save by looking again; nothing to save back (no saving back and forth).
            var before = File.GetLastWriteTimeUtc(path);
            System.Threading.Thread.Sleep(20);
            Check(a.Reload() > 0, "A took in B's change");
            Check(a.Data.Live.Any(e => e.Title == "From B"), "A has B's login");
            Equal(before, File.GetLastWriteTimeUtc(path), "A didn't save again");
            Equal(0, a.Reload(), "nothing new");

            // B makes a new emergency sheet; A takes on the new keys rather than undoing them.
            var sheet = b.NewEmergencyKey();
            a.Data.Entries.Add(Login("Later on A", "a", "a"));
            a.Save();
            Check(VaultStore.OpenWithEmergencyKey(path, sheet).Data.Live.Any(e => e.Title == "Later on A"), "B's new sheet still opens A's save");

            // B changes the master password; A's next save goes next to the file, not over it.
            b.Reload();
            b.ChangePassword("brand new password", null, KdfCost.Quick);
            a.Data.Entries.Add(Login("Lonely", "l", "l"));
            var r = a.Save();
            Check(r.SavedAsCopy != null && File.Exists(r.SavedAsCopy), "saved next to it: " + r.SavedAsCopy);
            Check(VaultStore.Open(path, "brand new password", null).Data.Live.All(e => e.Title != "Lonely"), "the file kept B's");
            Check(VaultStore.Open(r.SavedAsCopy, "shared master password", null).Data.Live.Any(e => e.Title == "Lonely"), "A's change in the copy");
            Equal(-1, a.Reload(), "A is told the password changed");
        }

        /// <summary>Joining copies: newest version wins, deletions spread, history from both.</summary>
        private static void TestMerge()
        {
            var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var mine = new VaultData();
            var e = Login("X", "x", "p1");
            e.Modified = t0;
            mine.Entries.Add(e);
            var theirs = VaultData.FromBytes(mine.ToBytes());
            var t = theirs.Find(e.Id);
            t.ChangePassword("p2", t0.AddHours(1));
            t.Modified = t0.AddHours(1);
            Check(mine.Merge(theirs) > 0, "their newer version and its history");
            Equal("p2", mine.Find(e.Id).Password, "newer wins");
            Equal("p1", mine.Find(e.Id).History[0].Password, "history");
            Equal(0, mine.Merge(theirs), "nothing more");

            // Older changes don't win.
            var stale = VaultData.FromBytes(mine.ToBytes());
            stale.Find(e.Id).Title = "Old title";
            stale.Find(e.Id).Modified = t0;
            mine.Merge(stale);
            Equal("X", mine.Find(e.Id).Title, "an older change loses");

            // Deleted for good on one side, changed earlier on the other: stays deleted; changed later: comes back.
            var a = VaultData.FromBytes(mine.ToBytes());
            var b = VaultData.FromBytes(mine.ToBytes());
            a.Forget(a.Find(e.Id), t0.AddHours(2));
            b.Merge(a);
            Check(b.Find(e.Id) == null, "deletion spreads");
            var c = VaultData.FromBytes(mine.ToBytes());
            c.Find(e.Id).Modified = t0.AddHours(3);
            c.Find(e.Id).Notes = "edited after";
            a.Merge(c);
            Check(a.Find(e.Id) != null, "changed after it was deleted elsewhere: kept");

            // Tidy: 30 days in Deleted, then gone.
            var d = new VaultData();
            var old = Login("Old", "o", "o");
            old.Deleted = DateTime.UtcNow.AddDays(-31);
            d.Entries.Add(old);
            d.Entries.Add(new Entry { Title = "Recent", Deleted = DateTime.UtcNow.AddDays(-2) });
            Equal(1, d.Tidy(DateTime.UtcNow), "one emptied");
            Check(d.Gone.ContainsKey(old.Id), "noted as gone");
        }

        // ================================================================== the emergency key

        private static void TestEmergencyKey()
        {
            var key = Sodium.Random(32);
            var text = EmergencyKey.Format(key);
            Equal(14, text.Split('-').Length, "14 groups");
            Check(text.Split('-').All(g => g.Length == 4), "of four");
            Check(text.IndexOfAny("ILOU".ToCharArray()) < 0, "no letters that look like others");
            Check(EmergencyKey.Parse(text).SequenceEqual(key), "read back");
            Check(EmergencyKey.Parse(" " + text.ToLowerInvariant().Replace("-", " ") + " ").SequenceEqual(key), "spaces and small letters");
            var withLookAlikes = text.Replace('1', 'l').Replace('0', 'O');
            Check(EmergencyKey.Parse(withLookAlikes).SequenceEqual(key), "l for 1 and O for 0");
            for (var i = 0; i < text.Length; i += 5)
            {
                if (text[i] == '-') continue;
                var c = text[i] == 'A' ? 'B' : 'A';
                var typo = text.Substring(0, i) + c + text.Substring(i + 1);
                Check(EmergencyKey.Parse(typo) == null, "a mistyped character is caught (" + i + ")");
            }
            Check(EmergencyKey.Parse(text.Substring(0, 60)) == null, "cut short");
            Check(EmergencyKey.Parse("") == null && EmergencyKey.Parse(null) == null, "nothing");
        }

        // ================================================================== making and checking passwords

        private static void TestGenerator()
        {
            var o = new GeneratorOptions { Length = 24 };
            for (var i = 0; i < 200; i++)
            {
                var p = Generator.Make(o);
                Equal(24, p.Length, "length");
                Check(p.Any(char.IsLower) && p.Any(char.IsUpper) && p.Any(char.IsDigit) && p.Any(c => Generator.SymbolSet.IndexOf(c) >= 0), "every kind: " + p);
                Check(p.IndexOfAny("lI1O0o".ToCharArray()) < 0, "no look-alikes: " + p);
            }
            var digits = Generator.Make(new GeneratorOptions { Length = 8, Lower = false, Upper = false, Symbols = false, NoLookAlikes = false });
            Check(digits.All(char.IsDigit) && digits.Length == 8, "digits only: " + digits);
            Equal(Generator.MinLength, Generator.Make(new GeneratorOptions { Length = 2 }).Length, "never shorter than 8");
            Check(Generator.Bits(o) > 140, "24 characters are very strong: " + Generator.Bits(o));

            Equal(7776, Generator.Words.Length, "the EFF word list");
            var w = new GeneratorOptions { Words = true, WordCount = 5 };
            var phrase = Generator.Make(w);
            Equal(5, phrase.Split('-').Length, "five words: " + phrase);
            Check(phrase.Any(char.IsDigit) && phrase.Split('-').All(x => char.IsUpper(x[0])), "a digit and capitals: " + phrase);
            Check(Generator.Bits(w) > 64, "five words: " + Generator.Bits(w));
            var seen = new HashSet<string>();
            for (var i = 0; i < 100; i++) seen.Add(Generator.Make(o));
            Equal(100, seen.Count, "never the same twice");
        }

        private static void TestStrength()
        {
            Equal(StrengthLevel.VeryWeak, Strength.Level("password"), "password");
            Equal(StrengthLevel.VeryWeak, Strength.Level("P@ssw0rd"), "P@ssw0rd");
            Check(Strength.Level("Password123!") <= StrengthLevel.Weak, "Password123!");
            Check(Strength.Level("12345678901") <= StrengthLevel.Weak, "runs of digits");
            Check(Strength.Level("aaaaaaaaaaaaaaaa") <= StrengthLevel.Weak, "repeats");
            Check(Strength.Level("qwertyuiopasdf") <= StrengthLevel.Weak, "keyboard rows");
            Check(Strength.Level("Fido1987") <= StrengthLevel.Weak, "name and year");
            Check(Strength.Level("Correct-Horse-Battery-Staple-9") >= StrengthLevel.Strong, "four words");
            Equal(StrengthLevel.VeryStrong, Strength.Level(Generator.Make(new GeneratorOptions { Length = 20 })), "a made one");
            Check(Strength.MasterProblem("short") != null, "too short for a master password");
            Check(Strength.MasterProblem("password1234") != null, "too easy");
            Check(Strength.MasterProblem("Mango-Rickshaw-Teapot-Lantern") == null, "a good one");
        }

        private static void TestSignInCodes()
        {
            // RFC 6238, appendix B.
            var sha1 = new SignInKey { Secret = Encoding.ASCII.GetBytes("12345678901234567890"), Digits = 8 };
            var sha256 = new SignInKey { Secret = Encoding.ASCII.GetBytes("12345678901234567890123456789012"), Digits = 8, Algorithm = "SHA256" };
            var sha512 = new SignInKey { Secret = Encoding.ASCII.GetBytes("1234567890123456789012345678901234567890123456789012345678901234"), Digits = 8, Algorithm = "SHA512" };
            foreach (var (time, a, b, c) in new[] { (59L, "94287082", "46119246", "90693936"), (1111111109L, "07081804", "68084774", "25091201"), (2000000000L, "69279037", "90698825", "38618901") })
            {
                var at = DateTimeOffset.FromUnixTimeSeconds(time);
                Equal(a, SignInCodes.Code(sha1, at), "SHA1 at " + time);
                Equal(b, SignInCodes.Code(sha256, at), "SHA256 at " + time);
                Equal(c, SignInCodes.Code(sha512, at), "SHA512 at " + time);
            }
            var link = SignInCodes.Parse("otpauth://totp/Example:me?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=Example");
            Equal("287082", SignInCodes.Code(link, DateTimeOffset.FromUnixTimeSeconds(59)), "from a link");
            Check(SignInCodes.Parse("not a key!") == null, "not a key");
        }

        private static void TestLeakCheck()
        {
            var sha = LeakCheck.Sha1Hex("password");
            Equal("5BAA61E4C9B93F3F0682250B6CF8331B7EE68FD8", sha, "SHA-1");
            Equal("https://api.pwnedpasswords.com/range/5BAA6", LeakCheck.Address(sha), "only 5 characters sent");
            Equal(3861493, LeakCheck.Count(sha, "1E4C9B93F3F0682250B6CF8331B7EE68FD7:3\r\n1E4C9B93F3F0682250B6CF8331B7EE68FD8:3861493\r\n"), "found");
            Equal(0, LeakCheck.Count(sha, "0000000000000000000000000000000000:0\r\n"), "not found (padding lines)");
        }

        private static void TestSites()
        {
            Equal("example.com", Sites.Host("https://www.example.com/login?x=1"), "host");
            Equal("mail.example.com", Sites.Host("mail.example.com"), "without https");
            Equal("", Sites.Host("not an address"), "not an address");
            Equal("https://example.com/", Sites.OpenAddress("example.com"), "address to open");
            Check(Sites.OpenAddress("javascript:alert(1)") == null && Sites.OpenAddress("file:///c:/x") == null, "only web addresses open");
        }

        // ================================================================== bringing in and saving out

        private static void TestImport()
        {
            var now = DateTime.UtcNow;
            var chrome = Import.ReadCsv("name,url,username,password,note\r\nexample.com,https://example.com/,me@x.com,\"pa,ss\"\"word\",\"two\nlines\"\r\n", now);
            Equal(1, chrome.Count, "Chrome");
            Equal("pa,ss\"word", chrome[0].Password, "quoted password");
            Equal("two\nlines", chrome[0].Notes, "note over two lines");

            var firefox = Import.ReadCsv("\"url\",\"username\",\"password\",\"httpRealm\",\"formActionOrigin\",\"guid\"\n\"https://shop.example\",\"bob\",\"pw\",,\"\",\"{1}\"\n", now);
            Equal("shop.example", firefox[0].Title, "Firefox: title from the site");
            Equal("bob", firefox[0].UserName, "Firefox user");

            var bitwarden = Import.ReadCsv("folder,favorite,type,name,notes,fields,reprompt,login_uri,login_username,login_password,login_totp\n" +
                "Work,1,login,Mail,,,0,https://mail.example,me,pw,JBSWY3DPEHPK3PXP\n" +
                ",,note,Wifi,The code is 1234,,0,,,,\n", now);
            Equal(2, bitwarden.Count, "Bitwarden");
            Check(bitwarden[0].Favourite && bitwarden[0].Folder == "Work" && bitwarden[0].CodeKey == "JBSWY3DPEHPK3PXP", "Bitwarden's folder, favourite and code");
            Equal(EntryKind.Note, bitwarden[1].Kind, "a Bitwarden note");

            var keepass = Import.ReadCsv("\"Group\",\"Title\",\"Username\",\"Password\",\"URL\",\"Notes\",\"TOTP\"\n\"Root\",\"Bank\",\"u\",\"p\",\"https://bank.example\",\"\",\"\"\n", now);
            Equal("Bank", keepass[0].Title, "KeePassXC");
            var lastpass = Import.ReadCsv("url,username,password,totp,extra,name,grouping,fav\nhttps://a.example,u,p,,,A,Personal,0\n", now);
            Equal("Personal", lastpass[0].Folder, "LastPass");
            Throws<InvalidDataException>(() => Import.ReadCsv("a,b,c\n1,2,3\n", now), "not a passwords file");

            var data = new VaultData();
            var r = Import.AddTo(data, chrome.Concat(bitwarden));
            Equal(3, r.Added, "added");
            r = Import.AddTo(data, Import.ReadCsv("name,url,username,password,note\r\nexample.com,https://example.com/,me@x.com,\"pa,ss\"\"word\",\r\n", now));
            Equal(1, r.AlreadyThere, "already there");
            Equal(0, r.Added, "nothing new");
        }

        private static void TestCsvExport()
        {
            var data = new VaultData();
            data.Entries.Add(Login("Bank, mine", "me", "p\"w,1", "https://bank.example"));
            var card = new Entry { Kind = EntryKind.Card, Title = "Visa" };
            card.Set(Entry.CardNumberField, "4111111111111111");
            data.Entries.Add(card);
            data.Entries.Add(new Entry { Title = "In Deleted", Deleted = DateTime.UtcNow });
            var csv = Export.Csv(data);
            Check(!csv.Contains("In Deleted"), "Deleted left out");
            var back = Import.ReadCsv(csv, DateTime.UtcNow);
            Equal(2, back.Count, "read back");
            Equal("p\"w,1", back.First(e => e.Title == "Bank, mine").Password, "the password exactly");
            Check(back.First(e => e.Title == "Visa").Notes.Contains("4111111111111111"), "card details in the note");
        }

        /// <summary>
        /// The KeePass copy: its header's checks are right, and unlocking it as KeePass does (with the steps written out
        /// here separately) gives the passwords back. (Also checked by hand with pykeepass, a separate KeePass reader.)
        /// </summary>
        private static void TestKeePassExport()
        {
            var data = new VaultData();
            var e = Login("Bank", "azeem", "pässword ☺", "https://bank.example");
            e.ChangePassword("newer", DateTime.UtcNow);
            e.Folder = "Money";
            e.CodeKey = "JBSWY3DPEHPK3PXP";
            data.Entries.Add(e);
            data.Entries.Add(Login("Mail", "me", "second"));
            var bytes = Export.KeePass(data, "copy password", "My passwords", KdfCost.Quick);
            File.WriteAllBytes(Path.Combine(_root, "copy.kdbx"), bytes);
            var keep = Environment.GetEnvironmentVariable("KUDUPASS_KEEP_KDBX");
            if (!string.IsNullOrEmpty(keep)) File.WriteAllBytes(keep, bytes);

            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                Equal(0x9AA2D903u, r.ReadUInt32(), "signature 1");
                Equal(0xB54BFB67u, r.ReadUInt32(), "signature 2");
                Equal(0x00040000u, r.ReadUInt32(), "version 4.0");
                var fields = new Dictionary<byte, byte[]>();
                while (true)
                {
                    var id = r.ReadByte();
                    var v = r.ReadBytes(r.ReadInt32());
                    fields[id] = v;
                    if (id == 0) break;
                }
                var headerLength = (int)r.BaseStream.Position;
                var header = bytes.Take(headerLength).ToArray();
                using (var sha = SHA256.Create()) Check(sha.ComputeHash(header).SequenceEqual(r.ReadBytes(32)), "header checksum");
                var hmac = r.ReadBytes(32);

                // The Argon2id settings, read back.
                var kdf = fields[11];
                byte[] salt = null;
                ulong mem = 0, passes = 0;
                using (var k = new BinaryReader(new MemoryStream(kdf)))
                {
                    Equal((ushort)0x0100, k.ReadUInt16(), "dictionary version");
                    while (true)
                    {
                        var type = k.ReadByte();
                        if (type == 0) break;
                        var name = Encoding.UTF8.GetString(k.ReadBytes(k.ReadInt32()));
                        var value = k.ReadBytes(k.ReadInt32());
                        if (name == "S") salt = value;
                        if (name == "M") mem = BitConverter.ToUInt64(value, 0);
                        if (name == "I") passes = BitConverter.ToUInt64(value, 0);
                    }
                }
                byte[] composite;
                using (var sha = SHA256.Create()) composite = sha.ComputeHash(sha.ComputeHash(Encoding.UTF8.GetBytes("copy password")));
                var transformed = new byte[32];
                Sodium.PasswordToKey(transformed, composite, salt, (long)passes, (long)mem);
                var seed = fields[4];
                byte[] cipherKey, hmacBase;
                using (var sha = SHA256.Create()) cipherKey = sha.ComputeHash(seed.Concat(transformed).ToArray());
                using (var sha = SHA512.Create()) hmacBase = sha.ComputeHash(seed.Concat(transformed).Concat(new byte[] { 1 }).ToArray());
                byte[] BlockKey(ulong i) { using (var sha = SHA512.Create()) return sha.ComputeHash(BitConverter.GetBytes(i).Concat(hmacBase).ToArray()); }
                using (var mac = new HMACSHA256(BlockKey(ulong.MaxValue))) Check(mac.ComputeHash(header).SequenceEqual(hmac), "header check with the password's key");

                var locked = new List<byte>();
                for (ulong i = 0; ; i++)
                {
                    var blockMac = r.ReadBytes(32);
                    var length = r.ReadInt32();
                    var block = r.ReadBytes(length);
                    using (var mac = new HMACSHA256(BlockKey(i)))
                        Check(mac.ComputeHash(BitConverter.GetBytes(i).Concat(BitConverter.GetBytes(length)).Concat(block).ToArray()).SequenceEqual(blockMac), "block " + i + " check");
                    if (length == 0) break;
                    locked.AddRange(block);
                }
                var plain = Sodium.ChaCha20(locked.ToArray(), fields[7], 0, cipherKey);
                using (var p = new BinaryReader(new MemoryStream(plain)))
                {
                    byte[] innerKey = null;
                    while (true)
                    {
                        var id = p.ReadByte();
                        var v = p.ReadBytes(p.ReadInt32());
                        if (id == 1) Equal(3u, BitConverter.ToUInt32(v, 0), "inner ChaCha20");
                        if (id == 2) innerKey = v;
                        if (id == 0) break;
                    }
                    var xml = XDocument.Parse(Encoding.UTF8.GetString(p.ReadBytes(plain.Length)));
                    byte[] ik, inonce;
                    using (var sha = SHA512.Create())
                    {
                        var h = sha.ComputeHash(innerKey);
                        ik = h.Take(32).ToArray();
                        inonce = h.Skip(32).Take(12).ToArray();
                    }
                    var protectedValues = xml.Descendants("Value").Where(v => (string)v.Attribute("Protected") == "True").Select(v => Convert.FromBase64String(v.Value)).ToList();
                    var stream = Sodium.ChaCha20(new byte[protectedValues.Sum(v => v.Length)], inonce, 0, ik);
                    var at = 0;
                    var passwords = protectedValues.Select(v => Encoding.UTF8.GetString(v.Select(b => (byte)(b ^ stream[at++])).ToArray())).ToList();
                    Check(passwords.Contains("newer") && passwords.Contains("pässword ☺") && passwords.Contains("second"), "the passwords and old ones: " + string.Join(", ", passwords));
                    Check(xml.Descendants("Group").Any(g => (string)g.Element("Name") == "Money"), "the folder as a group");
                    Check(xml.Descendants("String").Any(s => (string)s.Element("Key") == "otp" && ((string)s.Element("Value")).StartsWith("otpauth://totp/")), "the sign-in code key");
                }
            }
        }

        // ================================================================== Windows Hello and the password check

        /// <summary>The key kept for Windows Hello opens only with the same signature and the same file salt.</summary>
        private static void TestQuickUnlock()
        {
            var data = new VaultData();
            var keys = VaultFile.Create("my long master password", null, data, KdfCost.Quick);
            var file = VaultFile.ToBytes(keys, data);
            var salt = VaultFile.SaltOf(keys.Header);
            Check(salt.SequenceEqual(file.Skip(23).Take(16)), "the salt from the header");
            var signature = Sodium.Random(256);
            var stored = QuickUnlock.Lock(keys.PasswordKey.Bytes, salt, signature);
            var back = QuickUnlock.Unlock(stored, salt, signature);
            Check(back.SequenceEqual(keys.PasswordKey.Bytes), "the key back");
            var opened = VaultFile.OpenWithPasswordKey(file, back);
            Check(opened.Data.RecoveryKey.SequenceEqual(data.RecoveryKey), "opens the file");
            var other = (byte[])signature.Clone();
            other[10] ^= 1;
            Check(QuickUnlock.Unlock(stored, salt, other) == null, "another signature (another PC) can't");
            Check(QuickUnlock.Unlock(stored, Sodium.Random(16), signature) == null, "after a new master password it can't");
            Check(!QuickUnlock.Challenge(salt).SequenceEqual(QuickUnlock.Challenge(Sodium.Random(16))), "each file its own challenge");
            Throws<VaultOpenException>(() => VaultFile.OpenWithPasswordKey(file, Sodium.Random(32)), "a wrong key");
        }

        private static void TestPasswordCheck()
        {
            var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            var d = new VaultData();
            var strong = Login("Strong", "a", "Correct-Horse-Battery-Staple-9");
            strong.Created = now.AddDays(-10);
            var weak1 = Login("Weak 1", "a", "password1");
            var weak2 = Login("Weak 2", "b", "password1");
            var old = Login("Old", "c", "Ancient-Rhubarb-Saddle-Comet-3");
            old.Created = now.AddYears(-5);
            var changed = Login("Changed", "d", "Fresh-Violin-Harbour-Spoon-8");
            changed.Created = now.AddYears(-5);
            changed.History.Add(new OldPassword { Until = now.AddDays(-30), Password = "x" });
            d.Entries.AddRange(new[] { strong, weak1, weak2, old, changed });
            var r = PasswordCheck.Run(d, now);
            Equal(3, r.Count, "three to look at");
            Check(r.First(c => c.Entry == weak1).Issues == (PasswordIssue.Weak | PasswordIssue.Reused), "weak and reused");
            Equal(1, r.First(c => c.Entry == weak1).SameAs, "used once more");
            Equal(PasswordIssue.Old, r.First(c => c.Entry == old).Issues, "old");
            var leaked = PasswordCheck.Run(d, now, pw => pw == "Correct-Horse-Battery-Staple-9" ? 12 : 0);
            Check(leaked[0].Entry == strong && leaked[0].LeakCount == 12, "leaked ones first");
        }
    }
}
