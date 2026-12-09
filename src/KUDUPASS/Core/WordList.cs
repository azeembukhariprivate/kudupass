// The word list check: which saved passwords are in a word list the user picks (one password per line, such as a list
// of common or leaked passwords), as they are or with the small changes attackers' tools try on every word: capitals,
// numbers or symbols at the start or end, and look-alike letters (0 for o, @ for a). Everything happens on this PC.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Kudupass.Core
{
    /// <summary>How a password was found in a word list.</summary>
    public enum WordMatch { None = 0, Close = 1, Exact = 2 }

    /// <summary>What a word list check found.</summary>
    public sealed class WordListResult
    {
        /// <summary>The passwords found, and how (never saved; kept in memory while the file is open).</summary>
        public Dictionary<string, WordMatch> Found { get; } = new Dictionary<string, WordMatch>(StringComparer.Ordinal);
        /// <summary>How many words the list had.</summary>
        public long Words { get; set; }
    }

    /// <summary>Compares passwords with a word list.</summary>
    public static class WordList
    {
        /// <summary>A plain word shorter than this isn't counted (one or two letters would match far too much).</summary>
        public const int ShortestWord = 4;

        /// <summary>Lines longer than this are skipped unread (no password is that long; a file that isn't a list could be one huge line).</summary>
        public const int LongestLine = 1024;

        /// <summary>Look-alike characters and the letter each usually stands for.</summary>
        private static readonly Dictionary<char, char> LookAlikes = new Dictionary<char, char>
        {
            ['0'] = 'o', ['1'] = 'i', ['3'] = 'e', ['4'] = 'a', ['5'] = 's', ['7'] = 't', ['8'] = 'b', ['9'] = 'g',
            ['@'] = 'a', ['$'] = 's', ['!'] = 'i', ['|'] = 'l', ['+'] = 't', ['€'] = 'e', ['£'] = 'l'
        };

        /// <summary>
        /// The plain words an attacker's tool could have turned into this password, in lower case: the password itself,
        /// without numbers and symbols at its start and end, and with look-alike characters turned back into letters
        /// (1 as i and as l). Words shorter than <see cref="ShortestWord"/> are left out.
        /// </summary>
        public static HashSet<string> PlainWords(string password)
        {
            var words = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(password)) return words;
            var lower = password.ToLowerInvariant();
            foreach (var form in new[] { lower, Trim(lower) })
            {
                Add(words, form);
                foreach (var one in new[] { 'i', 'l' })
                {
                    var back = Back(form, one);
                    Add(words, back);
                    Add(words, Trim(back));
                }
            }
            return words;
        }

        private static void Add(HashSet<string> words, string word)
        {
            if (word.Length >= ShortestWord) words.Add(word);
        }

        /// <summary>The word without numbers and symbols at its start and end.</summary>
        private static string Trim(string s)
        {
            int a = 0, b = s.Length;
            while (a < b && !char.IsLetter(s[a])) a++;
            while (b > a && !char.IsLetter(s[b - 1])) b--;
            return s.Substring(a, b - a);
        }

        /// <summary>The word with look-alike characters turned back into letters (`one` for 1).</summary>
        private static string Back(string s, char one)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var c in s) sb.Append(c == '1' ? one : LookAlikes.TryGetValue(c, out var letter) ? letter : c);
            return sb.ToString();
        }

        /// <summary>
        /// Reads the word list once, a line at a time (so a list of any size is fine), and says which passwords are in it:
        /// <see cref="WordMatch.Exact"/> when a line is the password itself, <see cref="WordMatch.Close"/> when a line is
        /// one of its <see cref="PlainWords"/> (upper and lower case alike). <paramref name="progress"/> is told how far
        /// through the list it is (0 to 1) when the list's length is known.
        /// </summary>
        public static WordListResult Check(IEnumerable<string> passwords, Stream list, CancellationToken cancel = default(CancellationToken), Action<double> progress = null)
        {
            var result = new WordListResult();
            var exact = new HashSet<string>(passwords.Where(p => !string.IsNullOrEmpty(p)), StringComparer.Ordinal);
            // Each plain word, and the passwords it could have become.
            var plain = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var pw in exact)
                foreach (var w in PlainWords(pw))
                {
                    if (!plain.TryGetValue(w, out var those)) plain[w] = those = new List<string>();
                    those.Add(pw);
                }
            // Only lines as long as a password or a plain word can match, so most lines are skipped without any work.
            var lengths = new HashSet<int>(exact.Select(p => p.Length).Concat(plain.Keys.Select(w => w.Length)));
            if (exact.Count == 0) return result;

            long size = 0;
            try { size = list.CanSeek ? list.Length : 0; } catch (NotSupportedException) { }
            var lastShown = -1;
            using (var reader = new StreamReader(list, new UTF8Encoding(false, false), true, 1 << 16))
            {
                foreach (var line in Lines(reader))
                {
                    result.Words++;
                    if ((result.Words & 0xFFFF) == 0)
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (progress != null && size > 0)
                        {
                            var now = (int)(Math.Min(1.0, (double)list.Position / size) * 100);
                            if (now != lastShown) progress(now / 100.0);
                            lastShown = now;
                        }
                    }
                    var word = line.Trim();
                    if (!lengths.Contains(line.Length) && !lengths.Contains(word.Length)) continue;
                    if (exact.Contains(line)) result.Found[line] = WordMatch.Exact;
                    if (word.Length >= ShortestWord && plain.TryGetValue(word.ToLowerInvariant(), out var matches))
                        foreach (var pw in matches)
                            if (!result.Found.ContainsKey(pw)) result.Found[pw] = WordMatch.Close;
                }
            }
            progress?.Invoke(1);
            return result;
        }

        /// <summary>The list's lines (line breaks of any kind), leaving out empty lines and lines over <see cref="LongestLine"/>.</summary>
        private static IEnumerable<string> Lines(TextReader reader)
        {
            var buffer = new char[1 << 16];
            var line = new StringBuilder();
            var tooLong = false;
            int read;
            while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
            {
                for (var i = 0; i < read; i++)
                {
                    var c = buffer[i];
                    if (c == '\n' || c == '\r')
                    {
                        if (!tooLong && line.Length > 0) yield return line.ToString();
                        line.Clear();
                        tooLong = false;
                    }
                    else if (!tooLong)
                    {
                        if (line.Length < LongestLine) line.Append(c);
                        else { tooLong = true; line.Clear(); }
                    }
                }
            }
            if (!tooLong && line.Length > 0) yield return line.ToString();
        }
    }
}
