// libsodium (https://libsodium.org), the encryption library KUDUPASS uses: called directly, nothing of our own in its
// place. Argon2id turns a password into a key, XChaCha20-Poly1305 locks and checks, BLAKE2b mixes keys, and the
// keys are kept in memory Windows doesn't write to the page file.
// lang.py: only Lang.T texts
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Kudupass.Core
{
    /// <summary>The parts of libsodium KUDUPASS uses.</summary>
    public static class Sodium
    {
        /// <summary>Key length (256 bits).</summary>
        public const int KeyBytes = 32;
        /// <summary>XChaCha20-Poly1305's random number per lock (192 bits: safe to pick at random every time).</summary>
        public const int NonceBytes = 24;
        /// <summary>The check added to everything locked (Poly1305).</summary>
        public const int TagBytes = 16;
        /// <summary>Argon2id's salt length.</summary>
        public const int SaltBytes = 16;
        /// <summary>libsodium's number for Argon2id (version 1.3).</summary>
        public const int Argon2id = 2;

        private const string Lib = "libsodium";
        private static bool _ready;
        private static readonly object Gate = new object();

        /// <summary>Starts libsodium (loading the right file for this PC's processor). Safe to call many times.</summary>
        public static void Init()
        {
            lock (Gate)
            {
                if (_ready) return;
                LoadForThisProcessor();
                if (sodium_init() < 0) throw new InvalidOperationException("The encryption library couldn't start.");
                _ready = true;
            }
        }

        /// <summary>libsodium's version, for About.</summary>
        public static string Version
        {
            get
            {
                Init();
                return Marshal.PtrToStringAnsi(sodium_version_string());
            }
        }

        /// <summary>
        /// On Windows the app carries libsodium for x64, ARM64 and x86 PCs (libsodium\&lt;kind&gt;\libsodium.dll); the one for
        /// this processor is loaded before first use. Elsewhere (the tests) the package's own file is found as usual.
        /// </summary>
        private static void LoadForThisProcessor()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            string kind;
            switch (RuntimeInformation.ProcessArchitecture)
            {
                case Architecture.Arm64: kind = "arm64"; break;
                case Architecture.X86: kind = "x86"; break;
                default: kind = "x64"; break;
            }
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "libsodium", kind, "libsodium.dll");
            if (File.Exists(path) && LoadLibraryW(path) == IntPtr.Zero)
                throw new InvalidOperationException("The encryption library couldn't be loaded: " + path);
        }

        // ------------------------------------------------------------------ random numbers

        /// <summary>Random bytes from the system's secure source.</summary>
        public static byte[] Random(int count)
        {
            Init();
            var b = new byte[count];
            randombytes_buf(b, (UIntPtr)count);
            return b;
        }

        /// <summary>A random whole number from 0 to below <paramref name="upper"/>, every value equally likely.</summary>
        public static int Uniform(int upper)
        {
            Init();
            if (upper <= 0) throw new ArgumentOutOfRangeException(nameof(upper));
            return (int)randombytes_uniform((uint)upper);
        }

        // ------------------------------------------------------------------ password to key

        /// <summary>
        /// Argon2id: a key from a password, made slow and memory-hungry on purpose (opsLimit passes over memLimit bytes) so
        /// guessing passwords costs an attacker as much as it costs us to unlock once.
        /// </summary>
        public static void PasswordToKey(byte[] output, byte[] password, byte[] salt, long opsLimit, long memLimit)
        {
            Init();
            if (salt == null || salt.Length != SaltBytes) throw new ArgumentException("salt");
            if (crypto_pwhash(output, (ulong)output.Length, password, (ulong)password.Length, salt, (ulong)opsLimit, (UIntPtr)(ulong)memLimit, Argon2id) != 0)
                throw new OutOfMemoryException("Not enough memory to unlock: the file asks for " + (memLimit >> 20) + " MB.");
        }

        // ------------------------------------------------------------------ locking and checking

        /// <summary>Locks a message with XChaCha20-Poly1305: the result is the message plus a 16-byte check.</summary>
        public static byte[] Lock(byte[] message, byte[] associated, byte[] nonce, byte[] key)
        {
            Init();
            Check(nonce, NonceBytes, nameof(nonce));
            Check(key, KeyBytes, nameof(key));
            var c = new byte[message.Length + TagBytes];
            if (crypto_aead_xchacha20poly1305_ietf_encrypt(c, out var clen, message, (ulong)message.Length, associated, (ulong)(associated?.Length ?? 0), IntPtr.Zero, nonce, key) != 0 || clen != (ulong)c.Length)
                throw new InvalidOperationException("Locking failed.");
            return c;
        }

        /// <summary>
        /// Unlocks what <see cref="Lock"/> made with the same key, number and associated bytes; null when anything differs
        /// (the wrong key, or a single byte changed): nothing is ever returned that wasn't locked exactly so.
        /// </summary>
        public static byte[] Unlock(byte[] locked, byte[] associated, byte[] nonce, byte[] key)
        {
            Init();
            Check(nonce, NonceBytes, nameof(nonce));
            Check(key, KeyBytes, nameof(key));
            if (locked == null || locked.Length < TagBytes) return null;
            var m = new byte[locked.Length - TagBytes];
            if (crypto_aead_xchacha20poly1305_ietf_decrypt(m, out var mlen, IntPtr.Zero, locked, (ulong)locked.Length, associated, (ulong)(associated?.Length ?? 0), nonce, key) != 0)
                return null;
            return mlen == (ulong)m.Length ? m : null;
        }

        // ------------------------------------------------------------------ mixing

        /// <summary>BLAKE2b: a hash of <paramref name="data"/> (with a key, when given), <paramref name="length"/> bytes long.</summary>
        public static byte[] Hash(byte[] data, byte[] key = null, int length = 32)
        {
            Init();
            var o = new byte[length];
            if (crypto_generichash(o, (UIntPtr)length, data, (ulong)data.Length, key, (UIntPtr)(key?.Length ?? 0)) != 0)
                throw new InvalidOperationException("Hashing failed.");
            return o;
        }

        /// <summary>A key made from another key for one purpose (BLAKE2b keyed with the key, over the purpose's name).</summary>
        public static byte[] Derive(byte[] key, string purpose, byte[] extra = null)
        {
            var name = Encoding.UTF8.GetBytes("KUDUPASS " + purpose);
            var data = new byte[name.Length + (extra?.Length ?? 0)];
            Buffer.BlockCopy(name, 0, data, 0, name.Length);
            if (extra != null) Buffer.BlockCopy(extra, 0, data, name.Length, extra.Length);
            return Hash(data, key);
        }

        /// <summary>ChaCha20 (12-byte number, counter from <paramref name="counter"/>): for writing KeePass files.</summary>
        public static byte[] ChaCha20(byte[] data, byte[] nonce12, uint counter, byte[] key)
        {
            Init();
            Check(nonce12, 12, nameof(nonce12));
            Check(key, KeyBytes, nameof(key));
            var o = new byte[data.Length];
            if (crypto_stream_chacha20_ietf_xor_ic(o, data, (ulong)data.Length, nonce12, counter, key) != 0)
                throw new InvalidOperationException("ChaCha20 failed.");
            return o;
        }

        // ------------------------------------------------------------------ memory

        /// <summary>Overwrites with zeros (in a way the compiler can't skip).</summary>
        public static void Wipe(byte[] data)
        {
            if (data == null || data.Length == 0) return;
            Init();
            sodium_memzero(data, (UIntPtr)data.Length);
        }

        /// <summary>Asks Windows to keep this memory out of the page file (best effort).</summary>
        internal static void Pin(IntPtr address, int length)
        {
            Init();
            sodium_mlock(address, (UIntPtr)length);
        }

        /// <summary>Lets Windows page the memory again, after wiping it.</summary>
        internal static void Unpin(IntPtr address, int length)
        {
            Init();
            sodium_munlock(address, (UIntPtr)length);
        }

        /// <summary>Compares two secrets in the same time whatever they hold.</summary>
        public static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            Init();
            return sodium_memcmp(a, b, (UIntPtr)a.Length) == 0;
        }

        private static void Check(byte[] b, int length, string name)
        {
            if (b == null || b.Length != length) throw new ArgumentException(name + " must be " + length + " bytes");
        }

        // ------------------------------------------------------------------ libsodium itself

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern int sodium_init();
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sodium_version_string();
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern void randombytes_buf(byte[] buf, UIntPtr size);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern uint randombytes_uniform(uint upperBound);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int crypto_pwhash(byte[] output, ulong outlen, byte[] passwd, ulong passwdlen, byte[] salt, ulong opslimit, UIntPtr memlimit, int alg);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int crypto_aead_xchacha20poly1305_ietf_encrypt(byte[] c, out ulong clen, byte[] m, ulong mlen, byte[] ad, ulong adlen, IntPtr nsec, byte[] npub, byte[] k);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int crypto_aead_xchacha20poly1305_ietf_decrypt(byte[] m, out ulong mlen, IntPtr nsec, byte[] c, ulong clen, byte[] ad, ulong adlen, byte[] npub, byte[] k);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int crypto_generichash(byte[] output, UIntPtr outlen, byte[] input, ulong inlen, byte[] key, UIntPtr keylen);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int crypto_stream_chacha20_ietf_xor_ic(byte[] c, byte[] m, ulong mlen, byte[] n, uint ic, byte[] k);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern void sodium_memzero(byte[] pnt, UIntPtr len);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern int sodium_memcmp(byte[] a, byte[] b, UIntPtr len);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern int sodium_mlock(IntPtr addr, UIntPtr len);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern int sodium_munlock(IntPtr addr, UIntPtr len);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string path);
    }

    /// <summary>
    /// A secret (a key) in memory that stays in one place, is kept out of the page file, and is wiped when it's no longer
    /// needed.
    /// </summary>
    public sealed class SecretBytes : IDisposable
    {
        private GCHandle _handle;
        private bool _pinned;

        /// <summary>The secret.</summary>
        public byte[] Bytes { get; private set; }

        /// <summary>A copy of <paramref name="source"/> kept safely (the source is wiped).</summary>
        public SecretBytes(byte[] source)
        {
            Bytes = new byte[source.Length];
            _handle = GCHandle.Alloc(Bytes, GCHandleType.Pinned);
            Sodium.Pin(_handle.AddrOfPinnedObject(), Bytes.Length);
            _pinned = true;
            Buffer.BlockCopy(source, 0, Bytes, 0, source.Length);
            Sodium.Wipe(source);
        }

        /// <summary>Wipes the secret.</summary>
        public void Dispose()
        {
            if (Bytes == null) return;
            Sodium.Wipe(Bytes);
            if (_pinned) Sodium.Unpin(_handle.AddrOfPinnedObject(), Bytes.Length);
            if (_handle.IsAllocated) _handle.Free();
            Bytes = null;
        }
    }
}
