// How hard a password is to guess, roughly: what it's made of and how long it is, less what makes it predictable
// (a common password, a word with digits on the end, repeats, runs like "abcd" or "1234", keyboard rows, years).
using System;
using System.Collections.Generic;
using System.Linq;

namespace Kudupass.Core
{
    /// <summary>A password's strength in five steps.</summary>
    public enum StrengthLevel { VeryWeak = 0, Weak = 1, Fair = 2, Strong = 3, VeryStrong = 4 }

    public static class Strength
    {
        /// <summary>Some of the most used passwords (anything close to these is guessed first).</summary>
        private static readonly HashSet<string> Common = new HashSet<string>(StringComparer.Ordinal)
        {
            "password", "passw0rd", "p@ssword", "p@ssw0rd", "123456", "1234567", "12345678", "123456789", "1234567890", "qwerty",
            "qwertyuiop", "asdfgh", "asdfghjkl", "zxcvbnm", "abc123", "111111", "000000", "123123", "654321", "666666",
            "letmein", "welcome", "iloveyou", "admin", "administrator", "monkey", "dragon", "football", "baseball", "cricket",
            "sunshine", "princess", "master", "shadow", "superman", "batman", "trustno1", "freedom", "whatever", "qazwsx",
            "michael", "jennifer", "jordan", "hunter", "ranger", "buster", "soccer", "hockey", "killer", "charlie",
            "computer", "internet", "starwars", "pokemon", "secret", "summer", "winter", "spring", "autumn", "hello",
            "love", "loveme", "lovely", "flower", "google", "facebook", "india", "kerala", "pakistan", "london",
            "changeme", "default", "guest", "login", "access", "test", "test123", "root", "toor", "pass",
            "mustang", "ginger", "pepper", "cheese", "banana", "chocolate", "orange", "purple", "angel", "family"
        };

        private const string Rows = "qwertyuiopasdfghjklzxcvbnm1234567890";

        /// <summary>The rough number of bits (each one doubles the guesses needed).</summary>
        public static double Bits(string p)
        {
            if (string.IsNullOrEmpty(p)) return 0;
            var lower = p.ToLowerInvariant();
            var core = lower.Trim("0123456789!@#$%^&*.?_-+= ".ToCharArray());
            if (Common.Contains(lower) || Common.Contains(Unleet(lower))) return 8;
            var pool = 0;
            if (p.Any(c => c >= 'a' && c <= 'z')) pool += 26;
            if (p.Any(c => c >= 'A' && c <= 'Z')) pool += 26;
            if (p.Any(char.IsDigit)) pool += 10;
            if (p.Any(c => c < 128 && !char.IsLetterOrDigit(c))) pool += 33;
            if (p.Any(c => c >= 128)) pool += 100;
            // Characters that follow from the one before (repeats, runs, keyboard rows) count for a quarter.
            var effective = 1.0;
            for (var i = 1; i < lower.Length; i++)
            {
                char a = lower[i - 1], b = lower[i];
                var predictable = a == b || b == a + 1 || b == a - 1 || Rows.Contains(new string(new[] { a, b }));
                effective += predictable ? 0.25 : 1;
            }
            var bits = effective * Math.Log(Math.Max(pool, 2), 2);
            // A common password with something added ("Password123!") is little better than the common one.
            if (core.Length > 0 && (Common.Contains(core) || Common.Contains(Unleet(core)))) bits = Math.Min(bits, 8 + 3.3 * (p.Length - core.Length));
            // A year (1900-2039) is one of 140 guesses, not four random digits.
            for (var i = 0; i + 4 <= lower.Length; i++)
                if ((lower.Substring(i, 2) == "19" || lower.Substring(i, 2) == "20") && lower.Skip(i).Take(4).All(char.IsDigit)) { bits -= 6; break; }
            return Math.Max(0, bits);
        }

        private static string Unleet(string s) =>
            new string(s.Select(c => c == '0' ? 'o' : c == '1' ? 'i' : c == '3' ? 'e' : c == '4' || c == '@' ? 'a' : c == '5' || c == '$' ? 's' : c == '7' ? 't' : c).ToArray());

        /// <summary>The level for a number of bits.</summary>
        public static StrengthLevel LevelOf(double bits) =>
            bits < 28 ? StrengthLevel.VeryWeak : bits < 40 ? StrengthLevel.Weak : bits < 60 ? StrengthLevel.Fair : bits < 80 ? StrengthLevel.Strong : StrengthLevel.VeryStrong;

        public static StrengthLevel Level(string p) => LevelOf(Bits(p));

        /// <summary>The level in words.</summary>
        public static string Words(StrengthLevel level)
        {
            switch (level)
            {
                case StrengthLevel.VeryWeak: return "Very weak";
                case StrengthLevel.Weak: return "Weak";
                case StrengthLevel.Fair: return "Fair";
                case StrengthLevel.Strong: return "Strong";
                default: return "Very strong";
            }
        }

        /// <summary>The shortest a master password may be.</summary>
        public const int MasterMinLength = 10;

        /// <summary>
        /// Why this can't be the master password (null when it can): at least 10 characters and Fair or better, since
        /// everything else depends on it.
        /// </summary>
        public static string MasterProblem(string p)
        {
            if (string.IsNullOrEmpty(p) || p.Length < MasterMinLength) return "The master password needs at least 10 characters.";
            if (Level(p) < StrengthLevel.Fair) return "That master password would be too easy to guess. Four or more random words make a strong one that's easy to remember.";
            return null;
        }
    }
}
