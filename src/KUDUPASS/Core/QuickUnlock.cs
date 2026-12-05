// Windows Hello quick unlock, the part that doesn't need Windows: the key made from the master password, kept locked
// with a key that only Windows Hello on this PC can make (its signature of a challenge made from the file's own salt).
// lang.py: only Lang.T texts
using System;
using System.Linq;
using System.Text;

namespace Kudupass.Core
{
    /// <summary>The master password's key, locked for Windows Hello.</summary>
    public static class QuickUnlock
    {
        private const byte Version = 1;

        /// <summary>
        /// What Windows Hello signs for a file: made from its salt, so it changes when the master password changes.
        /// </summary>
        public static byte[] Challenge(byte[] salt) => Sodium.Hash(Encoding.ASCII.GetBytes("KUDUPASS Windows Hello").Concat(salt).ToArray(), null, 32);

        /// <summary>Locks the master password's key with the key made from Windows Hello's signature.</summary>
        public static byte[] Lock(byte[] passwordKey, byte[] salt, byte[] signature)
        {
            var key = KeyFrom(signature);
            try
            {
                var nonce = Sodium.Random(Sodium.NonceBytes);
                var locked = Sodium.Lock(passwordKey, salt, nonce, key);
                return new[] { Version }.Concat(salt).Concat(nonce).Concat(locked).ToArray();
            }
            finally
            {
                Sodium.Wipe(key);
            }
        }

        /// <summary>The master password's key, or null when it can't be unlocked (another file, password or PC).</summary>
        public static byte[] Unlock(byte[] stored, byte[] salt, byte[] signature)
        {
            if (stored == null || stored.Length != 1 + Sodium.SaltBytes + Sodium.NonceBytes + Sodium.KeyBytes + Sodium.TagBytes || stored[0] != Version) return null;
            if (!stored.Skip(1).Take(Sodium.SaltBytes).SequenceEqual(salt)) return null; // made for the master password before
            var key = KeyFrom(signature);
            try
            {
                var nonce = stored.Skip(1 + Sodium.SaltBytes).Take(Sodium.NonceBytes).ToArray();
                var locked = stored.Skip(1 + Sodium.SaltBytes + Sodium.NonceBytes).ToArray();
                return Sodium.Unlock(locked, salt, nonce, key);
            }
            finally
            {
                Sodium.Wipe(key);
            }
        }

        /// <summary>Windows Hello's signature (the same each time for the same challenge) made into a key.</summary>
        private static byte[] KeyFrom(byte[] signature)
        {
            if (signature == null || signature.Length < 64) throw new ArgumentException("Windows Hello's answer is too short.");
            return Sodium.Hash(Encoding.ASCII.GetBytes("KUDUPASS Windows Hello key").Concat(signature).ToArray(), null, 32);
        }
    }
}
