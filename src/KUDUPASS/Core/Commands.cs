// KUDUPASS's command for scripts (no window): making new passwords, with the same maker as the app. The command line
// never opens a password file, and no password is ever given to it. What this writes stays in English.
// lang.py: only Lang.T texts
using System;
using System.Globalization;
using System.Linq;

namespace Kudupass.Core
{
    public static class Commands
    {
        /// <summary>What --help shows.</summary>
        public const string HelpText =
@"Commands for scripts (they open no window, and never open or change a password file):

  kudupass --generate [options]
      Makes new passwords from random characters, one a line, as the app's password maker does.
      --length <8-128>       how many characters (the usual: 20)
      --no-symbols           leave out symbols such as ! # $ %
      --no-digits            leave out digits
      --no-upper             leave out capital letters
      --no-lower             leave out small letters
      --look-alikes          keep characters that look alike (l 1 I, O 0 o), left out as usual
      --count <1-100>        how many passwords (the usual: 1)
      --strength             also write how strong they are, after the passwords

  kudupass --generate --passphrase [options]
      Makes passphrases from random words instead (easier to type and remember; as strong when long enough).
      --words <3-12>         how many words (the usual: 5)
      --separator <text>     what goes between the words (the usual: -; """" for nothing)
      --lowercase            no capital letter at the start of each word
      --no-number            no digit added to one of the words
      --count, --strength    as above

  kudupass --help | --version";

        /// <summary>True when the command line asks for a script command rather than a window.</summary>
        public static bool IsScript(string[] args)
        {
            var first = args.FirstOrDefault(a => a.StartsWith("--", StringComparison.Ordinal))?.ToLowerInvariant();
            return first == "--generate" || first == "--help" || first == "--version" || args.Any(a => a == "-h" || a == "/?");
        }

        /// <summary>Runs a script command and returns its exit code.</summary>
        public static int Run(string[] args) => ScriptOutput.Run(() =>
        {
            if (args.Any(a => a == "-h" || a == "/?")) return ScriptOutput.Help(HelpText);
            var cmd = ScriptArgs.Parse(args, "passphrase", "no-symbols", "no-digits", "no-upper", "no-lower", "look-alikes",
                "lowercase", "no-number", "strength");
            if (cmd.Plain.Count > 0) throw new ScriptUsageException($"--{cmd.Command} doesn't take \"{cmd.Plain[0]}\" (see --help).");
            switch (cmd.Command)
            {
                case "help": return ScriptOutput.Help(HelpText);
                case "version":
                    ScriptOutput.Line($"{AppInfo.Name} {AppInfo.VersionText}");
                    return ScriptExit.Done;
                case "generate": return Generate(cmd);
                default: throw new ScriptUsageException($"Unknown command --{cmd.Command}.");
            }
        });

        /// <summary>The options a --generate command line asks for.</summary>
        public static GeneratorOptions Options(ScriptArgs cmd)
        {
            var words = cmd.Has("passphrase");
            var o = new GeneratorOptions { Words = words };
            if (words)
            {
                o.WordCount = cmd.Number("words", 5, Generator.MinWords, Generator.MaxWords);
                o.Separator = cmd.Value("separator", "-");
                if (o.Separator.Length > 10) throw new ScriptUsageException("--separator can be at most 10 characters.");
                o.CapitalWords = !cmd.Has("lowercase");
                o.AddNumber = !cmd.Has("no-number");
                foreach (var name in new[] { "length", "no-symbols", "no-digits", "no-upper", "no-lower", "look-alikes" })
                    if (cmd.Has(name)) throw new ScriptUsageException($"--{name} is for passwords of characters, not with --passphrase.");
            }
            else
            {
                o.Length = cmd.Number("length", 20, Generator.MinLength, Generator.MaxLength);
                o.Symbols = !cmd.Has("no-symbols");
                o.Digits = !cmd.Has("no-digits");
                o.Upper = !cmd.Has("no-upper");
                o.Lower = !cmd.Has("no-lower");
                o.NoLookAlikes = !cmd.Has("look-alikes");
                if (!o.Symbols && !o.Digits && !o.Upper && !o.Lower)
                    throw new ScriptUsageException("Leave in at least one kind of character.");
                foreach (var name in new[] { "words", "separator", "lowercase", "no-number" })
                    if (cmd.Has(name)) throw new ScriptUsageException($"--{name} is for passphrases: add --passphrase.");
            }
            return o;
        }

        /// <summary>--generate: new passwords, one a line.</summary>
        private static int Generate(ScriptArgs cmd)
        {
            var o = Options(cmd);
            var count = cmd.Number("count", 1, 1, 100);
            var strength = cmd.Has("strength");
            cmd.NothingElse();
            try
            {
                Sodium.Init();
            }
            catch (Exception ex) when (!(ex is ScriptUsageException))
            {
                throw new InvalidOperationException("The encryption part (libsodium) couldn't be loaded: " + ex.Message);
            }
            for (var i = 0; i < count; i++) ScriptOutput.Line(Generator.Make(o));
            if (strength)
            {
                var bits = Generator.Bits(o);
                ScriptOutput.Line($"Strength: {Math.Floor(bits).ToString(CultureInfo.InvariantCulture)} bits ({Strength.Words(Strength.LevelOf(bits))}).");
            }
            return ScriptExit.Done;
        }
    }
}
