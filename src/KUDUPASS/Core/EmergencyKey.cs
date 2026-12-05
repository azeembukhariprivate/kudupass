// The emergency key on the printed sheet: 256 random bits written as 56 letters and digits in 14 groups of four, with
// a check so a mistyped key is caught at once. Digits and capital letters only, without I, L, O and U, which look like
// other characters (Crockford's base 32); typing i, l or o is read as 1, 1 or 0.
using System;
using System.Linq;
using System.Text;

namespace Kudupass.Core
{
    public static class EmergencyKey
    {
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        private const int CheckBytes = 3;

        /// <summary>The key as it's printed: "ABCD-EFGH-..." (14 groups of 4).</summary>
        public static string Format(byte[] key)
        {
            if (key == null || key.Length != Sodium.KeyBytes) throw new ArgumentException(nameof(key));
            var all = key.Concat(Check(key)).ToArray(); // 35 bytes = 280 bits = 56 characters
            var text = new StringBuilder();
            int buffer = 0, bits = 0;
            foreach (var b in all)
            {
                buffer = (buffer << 8) | b;
                bits += 8;
                while (bits >= 5)
                {
                    bits -= 5;
                    text.Append(Alphabet[(buffer >> bits) & 31]);
                }
                buffer &= (1 << bits) - 1;
            }
            var groups = Enumerable.Range(0, text.Length / 4).Select(i => text.ToString(i * 4, 4));
            return string.Join("-", groups);
        }

        /// <summary>The key from what was typed (spaces, dashes and case don't matter); null when it isn't a whole, correct key.</summary>
        public static byte[] Parse(string typed)
        {
            var clean = new StringBuilder();
            foreach (var c in (typed ?? string.Empty).ToUpperInvariant())
            {
                if (char.IsWhiteSpace(c) || c == '-') continue;
                var d = c == 'I' || c == 'L' ? '1' : c == 'O' ? '0' : c;
                if (Alphabet.IndexOf(d) < 0) return null;
                clean.Append(d);
            }
            if (clean.Length != 56) return null;
            var bytes = new byte[35];
            int buffer = 0, bits = 0, at = 0;
            foreach (var c in clean.ToString())
            {
                buffer = (buffer << 5) | Alphabet.IndexOf(c);
                bits += 5;
                if (bits >= 8)
                {
                    bits -= 8;
                    bytes[at++] = (byte)(buffer >> bits);
                    buffer &= (1 << bits) - 1;
                }
            }
            var key = bytes.Take(Sodium.KeyBytes).ToArray();
            return Check(key).SequenceEqual(bytes.Skip(Sodium.KeyBytes)) ? key : null;
        }

        private static byte[] Check(byte[] key) => Sodium.Hash(key, null, 16).Take(CheckBytes).ToArray();
    }
}
