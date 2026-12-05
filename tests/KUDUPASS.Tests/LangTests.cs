// The tests for the language files: every text there, with the same {0} places.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Kudupass.Core;

namespace Kudupass.Tests
{
    /// <summary>The app in other languages: every language file is whole, and texts are looked up as they should be.</summary>
    public static class LangTests
    {
        private static string LangDir
        {
            get
            {
                var dir = AppContext.BaseDirectory;
                while (dir != null && !Directory.Exists(Path.Combine(dir, "src", "KUDUPASS", "Lang"))) dir = Path.GetDirectoryName(dir);
                if (dir == null) throw new Exception("src/KUDUPASS/Lang wasn't found");
                return Path.Combine(dir, "src", "KUDUPASS", "Lang");
            }
        }

        private static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception("Check failed: " + what);
        }

        /// <summary>The {0} places in a text, for comparing.</summary>
        private static string Holes(string s) => string.Join(",", Regex.Matches(s, @"\{\d\}").Cast<Match>().Select(m => m.Value).Distinct().OrderBy(x => x));

        /// <summary>Runs the language tests.</summary>
        public static void Run()
        {
            var counts = Lang.All.Where(l => l.Code != "en").Select(l => File.ReadAllLines(Path.Combine(LangDir, l.Code + ".txt")).Length).ToList();
            Check(counts.All(c => c == counts[0] && c > 50), "every language has every text: " + string.Join(", ", counts));
            foreach (var (code, _) in Lang.All.Where(l => l.Code != "en"))
                foreach (var line in File.ReadAllLines(Path.Combine(LangDir, code + ".txt")))
                {
                    var tab = line.IndexOf('\t');
                    Check(tab > 0 && tab < line.Length - 1 && line.IndexOf('\t', tab + 1) < 0, code + ": one English text and one translation: " + line);
                    Check(Holes(line.Substring(0, tab)) == Holes(line.Substring(tab + 1)), code + ": the same places to fill in: " + line);
                    if (line.StartsWith("Made by\t") || line.StartsWith("Azeem, with Claude and\t"))
                        Check(line.Substring(0, tab) == line.Substring(tab + 1), code + ": the credit stays in English");
                }
            try
            {
                foreach (var (code, settings) in new[] { ("ml", "ക്രമീകരണങ്ങൾ"), ("hi", "सेटिंग्स"), ("es", "Ajustes"), ("fr", "Paramètres"), ("ar", "الإعدادات"), ("de", "Einstellungen"), ("ta", "அமைப்புகள்") })
                {
                    Lang.Load(code, new[] { File.ReadAllText(Path.Combine(LangDir, code + ".txt")) });
                    Check(Lang.Current == code, code + " loaded");
                    Check(Lang.T("Settings") == settings, code + ": Settings is " + Lang.T("Settings"));
                    Check(Lang.T("Copied. It's taken off the clipboard in {0} seconds.", 30).Contains("30"), code + ": filled in");
                    Check(Lang.T("Something nobody wrote down") == "Something nobody wrote down", code + ": unknown text stays as it is");
                }
                Check(Lang.RightToLeft == false, "Tamil is left to right");
                Lang.Load("ar", new[] { File.ReadAllText(Path.Combine(LangDir, "ar.txt")) });
                Check(Lang.RightToLeft, "Arabic is right to left");
            }
            finally
            {
                Lang.Load("en", null);
            }
            Check(Lang.T("Settings") == "Settings", "English unchanged");
        }
    }
}
