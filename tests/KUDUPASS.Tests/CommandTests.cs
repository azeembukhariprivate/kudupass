// The command for scripts: new passwords and passphrases with the app's own maker, and mistakes in the command line.
using System;
using System.IO;
using System.Linq;
using Kudupass.Core;

namespace Kudupass.Tests
{
    public static partial class Program
    {
        /// <summary>Runs a command as a script would: its exit code and what it wrote.</summary>
        private static (int Code, string[] Lines) Script(params string[] args)
        {
            var output = new StringWriter();
            ScriptOutput.Capture = output;
            try
            {
                var code = Commands.Run(args);
                return (code, output.ToString().Replace("\r\n", "\n").TrimEnd('\n').Split('\n'));
            }
            finally
            {
                ScriptOutput.Capture = null;
            }
        }

        private static void TestScriptCommands()
        {
            var one = Script("--generate");
            Equal(ScriptExit.Done, one.Code, "made: 0");
            Equal(1, one.Lines.Length, "one password, alone on its line");
            Equal(20, one.Lines[0].Length, "20 characters as usual");
            Check(one.Lines[0].Any(char.IsLower) && one.Lines[0].Any(char.IsUpper) && one.Lines[0].Any(char.IsDigit)
                  && one.Lines[0].Any(c => Generator.SymbolSet.IndexOf(c) >= 0) && !one.Lines[0].Any(c => "lI1O0o".IndexOf(c) >= 0), "every kind, no look-alikes: " + one.Lines[0]);

            var many = Script("--generate", "--count", "10", "--length", "12", "--no-symbols");
            Equal(10, many.Lines.Length, "--count");
            Equal(10, many.Lines.Distinct().Count(), "all different");
            Check(many.Lines.All(p => p.Length == 12 && p.All(char.IsLetterOrDigit)), "--length and --no-symbols: " + string.Join(" ", many.Lines));

            var digits = Script("--generate", "--length", "8", "--no-upper", "--no-lower", "--no-symbols", "--look-alikes");
            Check(digits.Lines[0].Length == 8 && digits.Lines[0].All(char.IsDigit), "only digits: " + digits.Lines[0]);

            var phrase = Script("--generate", "--passphrase", "--words", "4", "--separator", " ", "--strength");
            Equal(2, phrase.Lines.Length, "the passphrase, then its strength");
            var words = phrase.Lines[0].Split(' ');
            Equal(4, words.Length, "--words 4");
            Check(words.All(w => char.IsUpper(w[0])) && words.Count(w => char.IsDigit(w[w.Length - 1])) == 1, "capitals and one number: " + phrase.Lines[0]);
            Equal("Strength: 57 bits (Fair).", phrase.Lines[1], "--strength");
            var plain = Script("--generate", "--passphrase", "--lowercase", "--no-number", "--separator", "");
            Check(plain.Lines[0].All(char.IsLower), "--lowercase --no-number, nothing between: " + plain.Lines[0]);
            Equal("Strength: 139 bits (Very strong).", Script("--generate", "--strength", "--length", "24", "--no-symbols").Lines.Last(), "characters' strength");

            // Mistakes.
            Equal(ScriptExit.WrongUse, Script("--generate", "--length", "4").Code, "too short");
            Equal(ScriptExit.WrongUse, Script("--generate", "--length", "200").Code, "too long");
            Equal(ScriptExit.WrongUse, Script("--generate", "--count", "0").Code, "no passwords");
            Equal(ScriptExit.WrongUse, Script("--generate", "--words", "6").Code, "--words without --passphrase");
            Equal(ScriptExit.WrongUse, Script("--generate", "--passphrase", "--no-symbols").Code, "--no-symbols with --passphrase");
            Equal(ScriptExit.WrongUse, Script("--generate", "--no-upper", "--no-lower", "--no-digits", "--no-symbols").Code, "nothing left");
            Equal(ScriptExit.WrongUse, Script("--generate", "my-vault.kudupass").Code, "no file is ever opened");
            Equal(ScriptExit.WrongUse, Script("--generate", "--password", "x").Code, "an option that isn't there");
            Check(Script("--help").Lines.Any(l => l.Contains("--generate")), "--help");
            Check(Commands.IsScript(new[] { "--generate" }) && !Commands.IsScript(new[] { "C:\\a.kudupass" }) && !Commands.IsScript(new[] { "--self-test" }), "only these start a command");
        }
    }
}
