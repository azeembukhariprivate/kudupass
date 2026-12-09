// The word list check: exact and slightly changed passwords found, everything else left alone, big lists read once.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Kudupass.Core;

namespace Kudupass.Tests
{
    public static partial class Program
    {
        private static Stream ListOf(params string[] lines) => new MemoryStream(Encoding.UTF8.GetBytes(string.Join("\r\n", lines) + "\n"));

        private static void TestWordListPlainWords()
        {
            void Has(string password, string word) => Check(WordList.PlainWords(password).Contains(word), password + " comes from " + word);
            Has("sunshine", "sunshine");
            Has("Sunshine", "sunshine");
            Has("SUNSHINE", "sunshine");
            Has("sunshine2024!", "sunshine");
            Has("!!Sunshine99", "sunshine");
            Has("5un5h1ne", "sunshine");
            Has("p@ssw0rd", "password");
            Has("P@ssw0rd123!", "password");
            Has("c00l", "cool");
            Has("1ollipop", "lollipop");
            Has("letmein", "letmein");
            Check(!WordList.PlainWords("ab12").Contains("ab"), "words under 4 letters are left out");
            Check(WordList.PlainWords("Correct-Horse-Battery-Staple-77").All(w => w.Length > 20), "a long passphrase stays whole");
            Check(WordList.PlainWords("").Count == 0 && WordList.PlainWords(null).Count == 0, "nothing for no password");
        }

        private static void TestWordListCheck()
        {
            var passwords = new[] { "password1", "Sunshine2024!", "5un5h1ne", "dragon", "Correct-Horse-Battery-Staple-77", "x1", "monkey" };
            var r = WordList.Check(passwords, ListOf("123456", "password1", "sunshine", " Dragon ", "x1", "MONKEY", "", "qwerty"));
            Equal(WordMatch.Exact, r.Found["password1"], "in the list as it is");
            Equal(WordMatch.Close, r.Found["Sunshine2024!"], "a capital and numbers and a symbol added");
            Equal(WordMatch.Close, r.Found["5un5h1ne"], "look-alike letters");
            Equal(WordMatch.Close, r.Found["dragon"], "spaces around the line and capitals don't matter");
            Equal(WordMatch.Exact, r.Found["x1"], "a short password in the list as it is still counts");
            Equal(WordMatch.Close, r.Found["monkey"], "the list in capitals");
            Check(!r.Found.ContainsKey("Correct-Horse-Battery-Staple-77"), "a strong passphrase isn't found");
            Equal(7L, r.Words, "seven words (empty lines don't count)");

            // Exact wins over close, whichever comes first in the list.
            r = WordList.Check(new[] { "Dragon" }, ListOf("dragon", "Dragon"));
            Equal(WordMatch.Exact, r.Found["Dragon"], "exact wins");
            r = WordList.Check(new[] { "Dragon" }, ListOf("Dragon", "dragon"));
            Equal(WordMatch.Exact, r.Found["Dragon"], "exact stays");

            // A list with a byte order mark, other letters, and no passwords to look for.
            var bom = new MemoryStream(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("ñandú\nsommerferien\n")).ToArray());
            r = WordList.Check(new[] { "Ñandú2023", "Sommerferien!" }, bom);
            Equal(WordMatch.Close, r.Found["Ñandú2023"], "letters outside English");
            Equal(WordMatch.Close, r.Found["Sommerferien!"], "the first line after the byte order mark");
            Equal(0, WordList.Check(new string[0], ListOf("a")).Found.Count, "nothing to look for");

            // A file that isn't a list (one huge line) is read without trouble, and the lines after it still count.
            var huge = new MemoryStream(Encoding.UTF8.GetBytes(new string('z', 5_000_000) + "\rletmein\r\n" + new string('y', WordList.LongestLine + 1) + "\n"));
            r = WordList.Check(new[] { "LetMeIn!" }, huge);
            Equal(WordMatch.Close, r.Found["LetMeIn!"], "a line after a huge one, with old Mac line breaks");
            Equal(1L, r.Words, "lines too long to be passwords are skipped");
        }

        private static void TestWordListBigList()
        {
            // A million-line list is read once, quickly, with progress, and can be stopped.
            var sb = new StringBuilder();
            for (var i = 0; i < 1_000_000; i++) sb.Append("word").Append(i).Append('\n');
            sb.Append("hunter\n");
            var bytes = Encoding.UTF8.GetBytes(sb.ToString());
            var seen = new List<double>();
            var watch = Stopwatch.StartNew();
            var r = WordList.Check(new[] { "Hunter2!" }, new MemoryStream(bytes), default(CancellationToken), seen.Add);
            watch.Stop();
            Equal(1_000_001L, r.Words, "every line read");
            Equal(WordMatch.Close, r.Found["Hunter2!"], "found at the very end");
            Check(seen.Count > 2 && seen.Last() == 1.0, "progress shown up to the end");
            Check(watch.Elapsed < TimeSpan.FromSeconds(10), "quick (" + watch.ElapsedMilliseconds + " ms)");

            var stop = new CancellationTokenSource();
            stop.Cancel();
            var stopped = false;
            try { WordList.Check(new[] { "x" }, new MemoryStream(bytes), stop.Token); }
            catch (OperationCanceledException) { stopped = true; }
            Check(stopped, "stopped when asked");
        }

        private static void TestPasswordCheckWordList()
        {
            var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            var d = new VaultData();
            var strong = Login("Strong", "a", "Correct-Horse-Battery-Staple-9");
            strong.Created = now.AddDays(-10);
            var exact = Login("Exact", "b", "Unusual-Long-Words-Here-4");
            exact.Created = now.AddDays(-10);
            var close = Login("Close", "c", "Dragonfly-Meadow-2026!");
            close.Created = now.AddDays(-10);
            d.Entries.AddRange(new[] { strong, exact, close });
            var r = PasswordCheck.Run(d, now, null, pw => pw == exact.Password ? WordMatch.Exact : pw == close.Password ? WordMatch.Close : WordMatch.None);
            Equal(2, r.Count, "two found in the list");
            Check(r[0].Entry == exact && r[0].ListMatch == WordMatch.Exact && r[0].Issues == PasswordIssue.InWordList, "exact first");
            Check(r[1].Entry == close && r[1].ListMatch == WordMatch.Close, "then the slightly changed one");
        }
    }
}
