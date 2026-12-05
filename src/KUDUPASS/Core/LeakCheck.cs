// "Has this password leaked?": Have I Been Pwned's Pwned Passwords, asked the private way. Only the first 5 characters
// of the password's SHA-1 are sent (hundreds of passwords share them); the answer lists the rest of every leaked one
// starting that way, and the match is looked for here. The password itself never leaves the PC.
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Kudupass.Core
{
    public static class LeakCheck
    {
        /// <summary>The service asked.</summary>
        public const string Service = "https://api.pwnedpasswords.com/range/";

        /// <summary>The SHA-1 of the password in capitals (only its first 5 characters are sent).</summary>
        public static string Sha1Hex(string password)
        {
            using (var sha = SHA1.Create())
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(password ?? string.Empty)).Select(b => b.ToString("X2")));
        }

        /// <summary>The address asked for one password.</summary>
        public static string Address(string sha1Hex) => Service + sha1Hex.Substring(0, 5);

        /// <summary>How many times the password was seen in leaks, from the service's answer (0: not seen).</summary>
        public static int Count(string sha1Hex, string answer)
        {
            var rest = sha1Hex.Substring(5);
            foreach (var line in (answer ?? string.Empty).Split('\n'))
            {
                var parts = line.Trim().Split(':');
                if (parts.Length == 2 && string.Equals(parts[0], rest, StringComparison.OrdinalIgnoreCase) && int.TryParse(parts[1], out var n)) return n;
            }
            return 0;
        }
    }
}
