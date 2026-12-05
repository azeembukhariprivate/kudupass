// Making passwords: random characters, or random words (easier to type and remember, as strong when long enough).
// Every choice comes from libsodium's secure random numbers.
// lang.py: only Lang.T texts
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Kudupass.Core
{
    /// <summary>What a new password is made of.</summary>
    public sealed class GeneratorOptions
    {
        /// <summary>Words instead of characters.</summary>
        public bool Words { get; set; }
        public int Length { get; set; } = 20;
        public bool Lower { get; set; } = true;
        public bool Upper { get; set; } = true;
        public bool Digits { get; set; } = true;
        public bool Symbols { get; set; } = true;
        /// <summary>Leave out characters that look alike (l 1 I, O 0).</summary>
        public bool NoLookAlikes { get; set; } = true;
        public int WordCount { get; set; } = 5;
        public string Separator { get; set; } = "-";
        public bool CapitalWords { get; set; } = true;
        public bool AddNumber { get; set; } = true;
    }

    public static class Generator
    {
        public const string LowerSet = "abcdefghijklmnopqrstuvwxyz", UpperSet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ", DigitSet = "0123456789",
            SymbolSet = "!#$%&*+-=?@^_~.,:;/()[]{}";
        private const string LookAlikes = "lI1O0o";
        public const int MinLength = 8, MaxLength = 128, MinWords = 3, MaxWords = 12;

        private static string[] _words;

        /// <summary>The 7,776 words of the EFF's long word list (every word easy to spell, none a part of another).</summary>
        public static string[] Words
        {
            get
            {
                if (_words != null) return _words;
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Kudupass.Assets.words.txt"))
                using (var r = new StreamReader(s ?? throw new InvalidOperationException("The word list is missing."), Encoding.UTF8))
                    _words = r.ReadToEnd().Split('\n').Select(w => w.Trim()).Where(w => w.Length > 0).ToArray();
                return _words;
            }
        }

        /// <summary>The characters a password is picked from.</summary>
        public static List<string> Sets(GeneratorOptions o)
        {
            var sets = new List<string>();
            void Add(bool on, string set)
            {
                if (!on) return;
                var s = o.NoLookAlikes ? new string(set.Where(c => LookAlikes.IndexOf(c) < 0).ToArray()) : set;
                if (s.Length > 0) sets.Add(s);
            }
            Add(o.Lower, LowerSet);
            Add(o.Upper, UpperSet);
            Add(o.Digits, DigitSet);
            Add(o.Symbols, SymbolSet);
            if (sets.Count == 0) sets.Add(o.NoLookAlikes ? "abcdefghijkmnpqrstuvwxyz" : LowerSet);
            return sets;
        }

        /// <summary>A new password.</summary>
        public static string Make(GeneratorOptions o) => o.Words ? Passphrase(o) : Characters(o);

        private static string Characters(GeneratorOptions o)
        {
            var length = Math.Max(MinLength, Math.Min(MaxLength, o.Length));
            var sets = Sets(o);
            var all = string.Concat(sets);
            while (true)
            {
                var chars = new char[length];
                for (var i = 0; i < length; i++) chars[i] = all[Sodium.Uniform(all.Length)];
                // At least one of each kind chosen (picked again otherwise, so every password is equally likely).
                if (sets.All(set => chars.Any(c => set.IndexOf(c) >= 0))) return new string(chars);
            }
        }

        private static string Passphrase(GeneratorOptions o)
        {
            var count = Math.Max(MinWords, Math.Min(MaxWords, o.WordCount));
            var words = Words;
            var picked = new List<string>();
            for (var i = 0; i < count; i++)
            {
                var w = words[Sodium.Uniform(words.Length)];
                if (o.CapitalWords) w = char.ToUpperInvariant(w[0]) + w.Substring(1);
                picked.Add(w);
            }
            if (o.AddNumber)
            {
                var at = Sodium.Uniform(count);
                picked[at] += Sodium.Uniform(10).ToString();
            }
            return string.Join(o.Separator ?? string.Empty, picked);
        }

        /// <summary>How strong passwords made this way are, in bits (each bit doubles the guesses needed).</summary>
        public static double Bits(GeneratorOptions o)
        {
            if (o.Words)
            {
                var count = Math.Max(MinWords, Math.Min(MaxWords, o.WordCount));
                return count * Math.Log(Words.Length, 2) + (o.AddNumber ? Math.Log(10 * count, 2) : 0);
            }
            var length = Math.Max(MinLength, Math.Min(MaxLength, o.Length));
            return length * Math.Log(string.Concat(Sets(o)).Length, 2);
        }
    }
}
