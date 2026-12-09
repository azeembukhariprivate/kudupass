// The password check page: weak, reused and old passwords, and (when asked) passwords found in leaks, looked up without
// sending them: only the first 5 characters of each password's SHA-1 go to the Have I Been Pwned service; and passwords
// in a word list the user picks on this PC (Core/WordList.cs), as they are or slightly changed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Kudupass.Controls;
using Kudupass.Core;

namespace Kudupass.Views
{
    /// <summary>What needs changing, worst first.</summary>
    public sealed class PasswordCheckView : ScrollViewer
    {
        private readonly MainWindow _main;
        private readonly VaultStore _store;
        /// <summary>Leak counts by password, kept while unlocked (never saved).</summary>
        private static Dictionary<string, int> _leaks;
        /// <summary>The store the counts are for.</summary>
        private static VaultStore _leaksFor;
        /// <summary>What the last word list check found, kept while unlocked (never saved), and the list's name.</summary>
        private static WordListResult _wordList;
        private static string _wordListName;
        private static VaultStore _wordListFor;
        /// <summary>Stops a word list check that is under way (also when the file is locked).</summary>
        private static CancellationTokenSource _reading;
        /// <summary>Goes up when the file is locked, so a check that finishes afterwards is thrown away.</summary>
        private static int _locks;
        private readonly StackPanel _panel = new StackPanel { Margin = new Thickness(28, 22, 28, 28), MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left };

        /// <summary>The rows shown (for the self-test).</summary>
        public List<CheckedLogin> Found { get; private set; }

        public PasswordCheckView(MainWindow main, VaultStore store)
        {
            _main = main;
            _store = store;
            if (!ReferenceEquals(_leaksFor, store)) _leaks = null;
            if (!ReferenceEquals(_wordListFor, store)) _wordList = null;
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            Focusable = false;
            Content = _panel;
            Fill();
        }

        private void Fill()
        {
            _panel.Children.Clear();
            var leaks = _leaks;
            var words = _wordList;
            Found = PasswordCheck.Run(_store.Data, DateTime.UtcNow, leaks == null ? (Func<string, int?>)null : pw => leaks.TryGetValue(pw, out var n) ? n : 0,
                words == null ? (Func<string, WordMatch>)null : pw => words.Found.TryGetValue(pw, out var m) ? m : WordMatch.None);
            _panel.Children.Add(Ui.Heading("Password check", 22));
            var logins = _store.Data.Live.Count(e => e.Kind == EntryKind.Login && e.Password.Length > 0);
            _panel.Children.Add(Ui.Subtle(Found.Count == 0
                ? Lang.T("All {0} passwords look fine.", logins)
                : Lang.T("{0} of {1} passwords could be better. Change them on the website first, then here.", Found.Count, logins), 13).Margin(0, 6, 0, 14));

            // A wrapping row, so the five fit in a narrow window too.
            var stats = new WrapPanel { Margin = new Thickness(0, 0, 0, -8) };
            foreach (var stat in new[]
            {
                Ui.Stat(Found.Count(c => (c.Issues & PasswordIssue.Weak) != 0).ToString(CultureInfo.CurrentCulture), Lang.T("Weak"), "BadText"),
                Ui.Stat(Found.Count(c => (c.Issues & PasswordIssue.Reused) != 0).ToString(CultureInfo.CurrentCulture), Lang.T("Used more than once"), "WarnText"),
                Ui.Stat(Found.Count(c => (c.Issues & PasswordIssue.Old) != 0).ToString(CultureInfo.CurrentCulture), Lang.T("Not changed for 3 years"), "Text"),
                Ui.Stat(leaks == null ? "–" : Found.Count(c => (c.Issues & PasswordIssue.Leaked) != 0).ToString(CultureInfo.CurrentCulture), Lang.T("Found in leaks"), "BadText"),
                Ui.Stat(words == null ? "–" : Found.Count(c => (c.Issues & PasswordIssue.InWordList) != 0).ToString(CultureInfo.CurrentCulture), Lang.T("In your word list"), "BadText")
            })
                stats.Children.Add(stat.Margin(0, 0, 32, 8));
            _panel.Children.Add(Ui.Card(stats, 16));

            var leakRow = Ui.Columns(Ui.Star(), Ui.Auto);
            leakRow.Children.Add(Ui.Subtle(leaks == null
                ? "Look for passwords that were found in leaks of other websites. Your passwords aren't sent: only the first 5 characters of a scrambled form of each one go to the Have I Been Pwned service, which sends back hundreds of matches to compare here."
                : "Looked for leaks while this file is open. Leaked passwords are known to attackers: change them first.", 12.5).At(0, 0));
            var look = Ui.Button(leaks == null ? "Look for leaks" : "Look again", "IconGlobe", "SecondaryButton");
            look.Click += async (s, e) => await LookForLeaks(look);
            leakRow.Children.Add(look.Margin(14, 0, 0, 0).At(0, 1));
            _panel.Children.Add(leakRow.Margin(0, 14, 0, 0));

            var listRow = Ui.Columns(Ui.Star(), Ui.Auto);
            var listNote = Ui.Subtle(string.Empty, 12.5);
            listNote.Visibility = Visibility.Collapsed;
            listRow.Children.Add(Ui.Subtle(words == null
                ? Lang.T("Check your passwords against a word list on this PC, such as a list of common or leaked passwords (a text file with one password per line). Attackers try those words first, also with capitals, numbers or symbols added and look-alike letters, like 0 for o. Nothing is sent and nothing is kept.")
                : Lang.T("Checked against {0} ({1} words) while this file is open. Attackers try these first: change them.", _wordListName, words.Words.ToString("N0", CultureInfo.CurrentCulture)), 12.5).At(0, 0));
            var pick = Ui.Button(words == null ? "Check a word list" : "Check another list", "IconSearch", "SecondaryButton");
            pick.Click += async (s, e) =>
            {
                if (_reading != null) { _reading.Cancel(); return; }
                var path = Dialogs.PickFile(_main, "Choose a word list", "Text files|*.txt;*.lst;*.dic|All files|*.*");
                if (path != null) await CheckWordList(path, pick, listNote);
            };
            listRow.Children.Add(pick.Margin(14, 0, 0, 0).At(0, 1));
            _panel.Children.Add(listRow.Margin(0, 12, 0, 0));
            _panel.Children.Add(listNote.Margin(0, 6, 0, 0));
            _panel.Children.Add(new Border { Height = 18 });

            foreach (var c in Found) _panel.Children.Add(Row(c));
        }

        private UIElement Row(CheckedLogin c)
        {
            var g = Ui.Columns(Ui.Star(), Ui.Auto);
            var chips = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            void Chip(PasswordIssue issue, string text, Tone tone)
            {
                if ((c.Issues & issue) != 0) chips.Children.Add(Ui.Chip(text, tone).Margin(0, 0, 6, 0));
            }
            Chip(PasswordIssue.Leaked, Lang.T("Found in leaks {0} times", c.LeakCount.ToString("N0", CultureInfo.CurrentCulture)), Tone.Bad);
            Chip(PasswordIssue.InWordList, c.ListMatch == WordMatch.Exact ? Lang.T("In your word list") : Lang.T("A word from your list, slightly changed"),
                c.ListMatch == WordMatch.Exact ? Tone.Bad : Tone.Warn);
            Chip(PasswordIssue.Weak, Lang.T("Weak"), Tone.Bad);
            Chip(PasswordIssue.Reused, c.SameAs == 1 ? Lang.T("Also used for 1 other login") : Lang.T("Also used for {0} other logins", c.SameAs), Tone.Warn);
            Chip(PasswordIssue.Old, Lang.T("Not changed since {0}", PasswordCheck.PasswordSince(c.Entry).ToLocalTime().ToString("Y", CultureInfo.CurrentCulture)), Tone.Neutral);
            var name = new TextBlock { Text = c.Entry.Shown, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            var sub = new TextBlock { Text = c.Entry.UserName, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis }.Res(TextBlock.ForegroundProperty, "SubtleText");
            g.Children.Add(Ui.Column(name, sub, chips).At(0, 0));
            var buttons = Ui.Row();
            var open = Sites.OpenAddress(c.Entry.Url);
            if (open != null) buttons.Children.Add(Ui.Small(Ui.Button("Open website", "IconExternal", "GhostButton", (s, e) => AppInfo.OpenUrl(open))));
            buttons.Children.Add(Ui.Small(Ui.Button("Change", "IconEdit", "SecondaryButton", (s, e) =>
            {
                _main.Edit(c.Entry);
            })).Margin(6, 0, 0, 0));
            buttons.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(buttons.At(0, 1));
            return new Border { Child = g, Padding = new Thickness(0, 10, 0, 10), BorderThickness = new Thickness(0, 0, 0, 1) }.Res(Border.BorderBrushProperty, "BorderBrush");
        }

        /// <summary>Looks each password up, sending only the first 5 characters of its SHA-1.</summary>
        private async Task LookForLeaks(Button look)
        {
            if (_leaks == null && !Dialogs.Confirm(_main, Lang.T("KUDUPASS will look up your passwords in the Have I Been Pwned service, over the internet. Your passwords aren't sent: only the first 5 characters of a scrambled form of each one. Go ahead?"))) return;
            look.IsEnabled = false;
            var passwords = _store.Data.Live.Where(e => e.Kind == EntryKind.Login && e.Password.Length > 0).Select(e => e.Password).Distinct(StringComparer.Ordinal).ToList();
            try
            {
                var found = await Task.Run(() => LookUp(passwords));
                _leaks = found;
                _leaksFor = _store;
                Fill();
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is WebException)
            {
                Dialogs.Error(_main, Lang.T("Couldn't reach the Have I Been Pwned service. Check your internet connection and try again."));
                look.IsEnabled = true;
            }
        }

        /// <summary>Asks for each SHA-1 start once; the answer lists every leaked password starting the same way.</summary>
        public static Dictionary<string, int> LookUp(IList<string> passwords)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var answers = new Dictionary<string, string>(StringComparer.Ordinal);
            using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("KUDUPASS/" + AppInfo.VersionText);
                http.DefaultRequestHeaders.Add("Add-Padding", "true"); // every answer about the same size
                foreach (var pw in passwords)
                {
                    var sha = LeakCheck.Sha1Hex(pw);
                    var prefix = sha.Substring(0, 5);
                    if (!answers.TryGetValue(prefix, out var answer))
                    {
                        answer = http.GetStringAsync(LeakCheck.Address(sha)).GetAwaiter().GetResult();
                        answers[prefix] = answer;
                    }
                    counts[pw] = LeakCheck.Count(sha, answer);
                }
            }
            return counts;
        }

        /// <summary>
        /// Reads the word list at <paramref name="path"/> (in the background, any size) and shows which passwords are in
        /// it. While it reads, the button stops it and the note shows how far it is.
        /// </summary>
        public async Task CheckWordList(string path, Button pick = null, TextBlock note = null)
        {
            var passwords = _store.Data.Live.Where(e => e.Kind == EntryKind.Login && e.Password.Length > 0).Select(e => e.Password).Distinct(StringComparer.Ordinal).ToList();
            _reading = new CancellationTokenSource();
            var cancel = _reading.Token;
            var locks = _locks;
            if (pick != null) pick.Content = Ui.Label("IconClose", Lang.T("Stop"));
            void Show(string text)
            {
                if (note == null) return;
                note.Text = text;
                note.Visibility = Visibility.Visible;
            }
            Show(Lang.T("Reading the word list…"));
            try
            {
                var result = await Task.Run(() =>
                {
                    using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, FileOptions.SequentialScan))
                        return WordList.Check(passwords, file, cancel, done => Dispatcher.BeginInvoke(new Action(() =>
                            Show(Lang.T("Reading the word list… {0}%", ((int)(done * 100)).ToString(CultureInfo.CurrentCulture))))));
                });
                _reading = null;
                if (locks != _locks) return; // locked while reading: nothing is kept
                _wordList = result;
                _wordListName = Path.GetFileName(path);
                _wordListFor = _store;
                Fill();
            }
            catch (OperationCanceledException)
            {
                _reading = null;
                if (locks == _locks) Fill();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _reading = null;
                if (locks != _locks) return;
                Dialogs.Error(_main, Lang.T("Couldn't read the word list: {0}", ex.Message));
                Fill();
            }
        }

        /// <summary>Forgets the counts and the word list check (when locking).</summary>
        public static void Forget()
        {
            _locks++;
            _reading?.Cancel();
            _reading = null;
            _leaks = null;
            _leaksFor = null;
            _wordList = null;
            _wordListName = null;
            _wordListFor = null;
        }
    }
}
