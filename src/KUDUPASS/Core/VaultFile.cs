// The password file (.kudupass): how it's locked.
//
//   The list is locked with a random 256-bit file key (XChaCha20-Poly1305). The file key itself is kept in the file
//   twice, each time locked with another key: once with the key made from the master password (Argon2id, then BLAKE2b
//   with the key file when there is one), and once with the emergency key from the printed sheet. Everything before
//   the list (the settings, the salt, both locked file keys) is checked with the list, so changing any byte of the file
//   makes it refuse to open.
//
//   0    "KUDUPASS"                    8 bytes
//   8    format (1)                    2
//   10   Argon2id (2)                  1
//   11   passes                        4
//   15   memory in bytes               8
//   23   salt                          16
//   39   flags (1: a key file too)     1
//   40   number, file key locked with the password key            24 + 48
//   112  number, file key locked with the emergency key           24 + 48
//   184  number for the list                                      24
//   208  the list, locked with the file key (all of 0-207 checked with it)
// lang.py: only Lang.T texts
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Kudupass.Core
{
    /// <summary>How hard the master password is made to guess: Argon2id's passes and memory.</summary>
    public sealed class KdfCost
    {
        public long Passes { get; set; }
        public long Memory { get; set; }

        /// <summary>The usual: 3 passes over 256 MB (about a second on most PCs; libsodium's "moderate").</summary>
        public static KdfCost Usual => new KdfCost { Passes = 3, Memory = 256L << 20 };
        /// <summary>Quick, for the tests only.</summary>
        public static KdfCost Quick => new KdfCost { Passes = 1, Memory = 8L << 20 };

        /// <summary>Limits on what a file may ask for (a damaged or made-up file can't make the PC run out of memory).</summary>
        public bool Sensible => Passes >= 1 && Passes <= 20 && Memory >= (8L << 10) && Memory <= (4L << 30);
    }

    /// <summary>Why a file didn't open.</summary>
    public enum OpenProblem { None, NotAPasswordFile, NewerVersion, WrongPassword, NeedsKeyFile, Damaged }

    /// <summary>A file that couldn't be opened, and why.</summary>
    public sealed class VaultOpenException : Exception
    {
        public OpenProblem Problem { get; }
        public VaultOpenException(OpenProblem problem, string message) : base(message) { Problem = problem; }
    }

    /// <summary>
    /// The keys of an open file: the file key (which locks the list) and the header that holds it locked twice. Kept in
    /// memory only while the file is unlocked; <see cref="Dispose"/> wipes them.
    /// </summary>
    public sealed class VaultKeys : IDisposable
    {
        internal SecretBytes FileKey;
        internal SecretBytes PasswordKey;
        /// <summary>Bytes 0-183 of the file: the same for every save until the master password or the emergency key changes.</summary>
        internal byte[] Header;

        public bool UsesKeyFile => (Header[39] & 1) != 0;
        public KdfCost Cost => VaultFile.CostOf(Header);

        public void Dispose()
        {
            FileKey?.Dispose();
            PasswordKey?.Dispose();
            FileKey = PasswordKey = null;
        }
    }

    /// <summary>Making, opening and saving password files.</summary>
    public static class VaultFile
    {
        public const string Extension = ".kudupass";
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("KUDUPASS");
        private const ushort Format = 1;
        private const int HeaderLength = 184;
        private const int ListStart = 208;
        /// <summary>The most of a key file that's read (a key file is any file; its first 64 MB count).</summary>
        public const int KeyFileMax = 64 << 20;

        // ------------------------------------------------------------------ making

        /// <summary>
        /// Makes the keys for a new file. Returns them with the emergency key (256 random bits) to print; the key is also
        /// kept in <paramref name="data"/>.
        /// </summary>
        public static VaultKeys Create(string password, byte[] keyFile, VaultData data, KdfCost cost = null)
        {
            data.RecoveryKey = Sodium.Random(Sodium.KeyBytes);
            return MakeKeys(password, keyFile, data.RecoveryKey, cost ?? KdfCost.Usual, null);
        }

        /// <summary>
        /// New keys for the same list: a new file key, salt and master password (or the same one again, given), locked
        /// with the emergency key in <paramref name="data"/>. Used when the master password, the key file or the
        /// emergency sheet changes, so copies with the old keys can't open the new file.
        /// </summary>
        public static VaultKeys Rekey(string password, byte[] keyFile, VaultData data, KdfCost cost)
        {
            if (data.RecoveryKey == null) data.RecoveryKey = Sodium.Random(Sodium.KeyBytes);
            return MakeKeys(password, keyFile, data.RecoveryKey, cost, null);
        }

        /// <summary>New keys, keeping the master password (the password key is reused with the same salt).</summary>
        public static VaultKeys RekeyKeepingPassword(VaultKeys old, VaultData data)
        {
            data.RecoveryKey = data.RecoveryKey ?? Sodium.Random(Sodium.KeyBytes);
            return MakeKeys(null, null, data.RecoveryKey, old.Cost, old);
        }

        private static VaultKeys MakeKeys(string password, byte[] keyFile, byte[] recoveryKey, KdfCost cost, VaultKeys keepPassword)
        {
            var header = new byte[HeaderLength];
            Buffer.BlockCopy(Magic, 0, header, 0, 8);
            WriteU16(header, 8, Format);
            header[10] = (byte)Sodium.Argon2id;
            byte[] passwordKey;
            if (keepPassword != null)
            {
                Buffer.BlockCopy(keepPassword.Header, 10, header, 10, 30); // the same settings, salt and flags
                passwordKey = (byte[])keepPassword.PasswordKey.Bytes.Clone();
            }
            else
            {
                WriteU32(header, 11, (uint)cost.Passes);
                WriteU64(header, 15, (ulong)cost.Memory);
                Buffer.BlockCopy(Sodium.Random(Sodium.SaltBytes), 0, header, 23, Sodium.SaltBytes);
                header[39] = (byte)(keyFile != null ? 1 : 0);
                passwordKey = PasswordKey(password, keyFile, header);
            }
            var fileKey = Sodium.Random(Sodium.KeyBytes);
            var settings = header.Take(40).ToArray();
            Wrap(header, 40, fileKey, passwordKey, settings);
            var recovery = Sodium.Derive(recoveryKey, "emergency sheet");
            Wrap(header, 112, fileKey, recovery, settings);
            Sodium.Wipe(recovery);
            return new VaultKeys { FileKey = new SecretBytes(fileKey), PasswordKey = new SecretBytes(passwordKey), Header = header };
        }

        /// <summary>Locks the file key at <paramref name="at"/>: a random number, then the locked key.</summary>
        private static void Wrap(byte[] header, int at, byte[] fileKey, byte[] key, byte[] settings)
        {
            var nonce = Sodium.Random(Sodium.NonceBytes);
            var locked = Sodium.Lock(fileKey, settings, nonce, key);
            Buffer.BlockCopy(nonce, 0, header, at, 24);
            Buffer.BlockCopy(locked, 0, header, at + 24, 48);
        }

        /// <summary>The key made from the master password (and the key file): Argon2id, then BLAKE2b.</summary>
        private static byte[] PasswordKey(string password, byte[] keyFile, byte[] header)
        {
            var cost = CostOf(header);
            var salt = new byte[Sodium.SaltBytes];
            Buffer.BlockCopy(header, 23, salt, 0, salt.Length);
            // The same password typed on any keyboard gives the same bytes.
            var bytes = Encoding.UTF8.GetBytes((password ?? string.Empty).Normalize(NormalizationForm.FormC));
            var stretched = new byte[Sodium.KeyBytes];
            try
            {
                Sodium.PasswordToKey(stretched, bytes, salt, cost.Passes, cost.Memory);
            }
            finally
            {
                Sodium.Wipe(bytes);
            }
            var key = keyFile != null
                ? Sodium.Derive(stretched, "password and key file", Sodium.Hash(keyFile))
                : Sodium.Derive(stretched, "password");
            Sodium.Wipe(stretched);
            return key;
        }

        /// <summary>The Argon2id settings a header asks for.</summary>
        internal static KdfCost CostOf(byte[] header) => new KdfCost { Passes = ReadU32(header, 11), Memory = (long)ReadU64(header, 15) };

        /// <summary>Reads a key file (any file: its first 64 MB).</summary>
        public static byte[] ReadKeyFile(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var length = (int)Math.Min(f.Length, KeyFileMax);
                var b = new byte[length];
                var read = 0;
                while (read < length)
                {
                    var n = f.Read(b, read, length - read);
                    if (n <= 0) break;
                    read += n;
                }
                if (read == 0) throw new InvalidDataException(Lang.T("An empty file can't be a key file."));
                return read == length ? b : b.Take(read).ToArray();
            }
        }

        // ------------------------------------------------------------------ opening

        /// <summary>The bytes of a password file, read; throws <see cref="VaultOpenException"/> when it isn't one.</summary>
        public static byte[] Check(byte[] file)
        {
            if (file == null || file.Length < ListStart + Sodium.TagBytes || !file.Take(8).SequenceEqual(Magic))
                throw new VaultOpenException(OpenProblem.NotAPasswordFile, Lang.T("This isn't a KUDUPASS password file."));
            if (ReadU16(file, 8) > Format)
                throw new VaultOpenException(OpenProblem.NewerVersion, Lang.T("This file was made by a newer KUDUPASS. Update KUDUPASS to open it."));
            if (ReadU16(file, 8) != Format || file[10] != Sodium.Argon2id || !CostOf(file).Sensible)
                throw new VaultOpenException(OpenProblem.Damaged, Lang.T("This password file is damaged."));
            return file;
        }

        /// <summary>True when the file needs a key file as well as the master password.</summary>
        public static bool NeedsKeyFile(byte[] file) => (Check(file)[39] & 1) != 0;

        /// <summary>Opens a file with the master password (and its key file, when it has one).</summary>
        public static (VaultKeys Keys, VaultData Data) Open(byte[] file, string password, byte[] keyFile)
        {
            Check(file);
            if (NeedsKeyFile(file) && keyFile == null)
                throw new VaultOpenException(OpenProblem.NeedsKeyFile, Lang.T("This file also needs its key file."));
            var header = file.Take(HeaderLength).ToArray();
            var passwordKey = PasswordKey(password, NeedsKeyFile(file) ? keyFile : null, header);
            var fileKey = Unwrap(header, 40, passwordKey);
            if (fileKey == null)
            {
                Sodium.Wipe(passwordKey);
                throw new VaultOpenException(OpenProblem.WrongPassword, NeedsKeyFile(file)
                    ? Lang.T("That isn't the master password, or not the right key file.")
                    : Lang.T("That isn't the master password."));
            }
            return Finish(file, header, fileKey, passwordKey);
        }

        /// <summary>
        /// Opens a file with the key made from its master password, kept by Windows Hello on this PC. A copy of the key is
        /// taken: the caller wipes its own.
        /// </summary>
        public static (VaultKeys Keys, VaultData Data) OpenWithPasswordKey(byte[] file, byte[] passwordKey)
        {
            Check(file);
            var header = file.Take(HeaderLength).ToArray();
            var fileKey = Unwrap(header, 40, passwordKey);
            if (fileKey == null) throw new VaultOpenException(OpenProblem.WrongPassword, Lang.T("The master password was changed. Type it in."));
            return Finish(file, header, fileKey, (byte[])passwordKey.Clone());
        }

        /// <summary>The file's own random salt, from its header (it changes with the master password).</summary>
        public static byte[] SaltOf(byte[] header) => header.Skip(23).Take(Sodium.SaltBytes).ToArray();

        /// <summary>Opens a file with the emergency key from the printed sheet (then a new master password must be set).</summary>
        public static (VaultKeys Keys, VaultData Data) OpenWithEmergencyKey(byte[] file, byte[] recoveryKey)
        {
            Check(file);
            var header = file.Take(HeaderLength).ToArray();
            var recovery = Sodium.Derive(recoveryKey, "emergency sheet");
            var fileKey = Unwrap(header, 112, recovery);
            Sodium.Wipe(recovery);
            if (fileKey == null) throw new VaultOpenException(OpenProblem.WrongPassword, Lang.T("That emergency key doesn't open this file."));
            return Finish(file, header, fileKey, null);
        }

        /// <summary>
        /// Opens another copy of the same file (changed on another PC) with the keys already open: with the file key when
        /// its keys are the same, else with the master password's key (when the other PC made a new emergency sheet).
        /// Returns the keys that copy uses (the same object when nothing changed), or null when the other copy has
        /// another master password.
        /// </summary>
        public static (VaultKeys Keys, VaultData Data)? OpenWith(byte[] file, VaultKeys keys)
        {
            Check(file);
            var header = file.Take(HeaderLength).ToArray();
            if (header.SequenceEqual(keys.Header)) return (keys, ReadList(file, header, keys.FileKey.Bytes));
            if (keys.PasswordKey == null) return null;
            var fileKey = Unwrap(header, 40, keys.PasswordKey.Bytes);
            if (fileKey == null) return null;
            var data = ReadList(file, header, fileKey);
            return (new VaultKeys
            {
                FileKey = new SecretBytes(fileKey),
                PasswordKey = new SecretBytes((byte[])keys.PasswordKey.Bytes.Clone()),
                Header = header
            }, data);
        }

        private static (VaultKeys, VaultData) Finish(byte[] file, byte[] header, byte[] fileKey, byte[] passwordKey)
        {
            var data = ReadList(file, header, fileKey);
            return (new VaultKeys
            {
                FileKey = new SecretBytes(fileKey),
                PasswordKey = passwordKey != null ? new SecretBytes(passwordKey) : null,
                Header = header
            }, data);
        }

        private static byte[] Unwrap(byte[] header, int at, byte[] key)
        {
            if (key == null) return null;
            var nonce = header.Skip(at).Take(24).ToArray();
            var locked = header.Skip(at + 24).Take(48).ToArray();
            var fileKey = Sodium.Unlock(locked, header.Take(40).ToArray(), nonce, key);
            return fileKey != null && fileKey.Length == Sodium.KeyBytes ? fileKey : null;
        }

        private static VaultData ReadList(byte[] file, byte[] header, byte[] fileKey)
        {
            var associated = file.Take(ListStart).ToArray();
            var nonce = file.Skip(HeaderLength).Take(24).ToArray();
            var locked = new byte[file.Length - ListStart];
            Buffer.BlockCopy(file, ListStart, locked, 0, locked.Length);
            var plain = Sodium.Unlock(locked, associated, nonce, fileKey);
            if (plain == null) throw new VaultOpenException(OpenProblem.Damaged, Lang.T("This password file is damaged or was changed by something other than KUDUPASS. Use a spare copy."));
            try
            {
                return VaultData.FromBytes(plain);
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is EndOfStreamException || ex is ArgumentException)
            {
                throw new VaultOpenException(OpenProblem.Damaged, Lang.T("This password file is damaged. Use a spare copy."));
            }
            finally
            {
                Sodium.Wipe(plain);
            }
        }

        // ------------------------------------------------------------------ saving

        /// <summary>The file's bytes: the header, a new random number, and the list locked with the file key.</summary>
        public static byte[] ToBytes(VaultKeys keys, VaultData data)
        {
            if (keys?.FileKey == null) throw new InvalidOperationException("The file is locked.");
            var plain = data.ToBytes();
            try
            {
                var nonce = Sodium.Random(Sodium.NonceBytes);
                var associated = new byte[ListStart];
                Buffer.BlockCopy(keys.Header, 0, associated, 0, HeaderLength);
                Buffer.BlockCopy(nonce, 0, associated, HeaderLength, 24);
                var locked = Sodium.Lock(plain, associated, nonce, keys.FileKey.Bytes);
                var file = new byte[ListStart + locked.Length];
                Buffer.BlockCopy(associated, 0, file, 0, ListStart);
                Buffer.BlockCopy(locked, 0, file, ListStart, locked.Length);
                return file;
            }
            finally
            {
                Sodium.Wipe(plain);
            }
        }

        /// <summary>
        /// Writes the file safely: to a new file next to it first (flushed to the disk), which then takes the old one's
        /// place, so a crash or a full disk never leaves a half-written password file.
        /// </summary>
        public static void Write(string path, byte[] bytes)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            var temp = path + ".saving";
            using (var f = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                f.Write(bytes, 0, bytes.Length);
                f.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temp, path, null, true);
            else File.Move(temp, path);
        }

        // ------------------------------------------------------------------ numbers in the header

        private static void WriteU16(byte[] b, int at, ushort v) { b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); }
        private static void WriteU32(byte[] b, int at, uint v) { for (var i = 0; i < 4; i++) b[at + i] = (byte)(v >> (8 * i)); }
        private static void WriteU64(byte[] b, int at, ulong v) { for (var i = 0; i < 8; i++) b[at + i] = (byte)(v >> (8 * i)); }
        private static ushort ReadU16(byte[] b, int at) => (ushort)(b[at] | (b[at + 1] << 8));
        private static uint ReadU32(byte[] b, int at) => (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24));
        private static ulong ReadU64(byte[] b, int at) { ulong v = 0; for (var i = 7; i >= 0; i--) v = (v << 8) | b[at + i]; return v; }
    }
}
