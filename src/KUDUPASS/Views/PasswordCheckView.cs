// The password check page: weak, reused and old passwords, and (when asked) passwords found in leaks, looked up without
// sending them: only the first 5 characters of each password's SHA-1 go to the Have I Been Pwned service.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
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
        private readonly StackPanel _panel = new StackPanel { Margin = new Thickness(28, 22, 28, 28), MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left };

        /// <summary>The rows shown (for the self-test).</summary>
        public List<CheckedLogin> Found { get; private set; }

        public PasswordCheckView(MainWindow main, VaultStore store)
        {
            _main = main;
            _store = store;
            if (!ReferenceEquals(_leaksFor, store)) _leaks = null;
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            Focusable = false;
            Content = _panel;
            Fill();
        }

        private void Fill()
        {
            _panel.Children.Clear();
            var leaks = _leaks;
            Found = PasswordCheck.Run(_store.Data, DateTime.UtcNow, leaks == null ? (Func<string, int?>)null : pw => leaks.TryGetValue(pw, out var n) ? n : 0);
            _panel.Children.Add(Ui.Heading("Password check", 22));
            var logins = _store.Data.Live.Count(e => e.Kind == EntryKind.Login && e.Password.Length > 0);
            _panel.Children.Add(Ui.Subtle(Found.Count == 0
                ? Lang.T("All {0} passwords look fine.", logins)
                : Lang.T("{0} of {1} passwords could be better. Change them on the website first, then here.", Found.Count, logins), 13).Margin(0, 6, 0, 14));

            var stats = Ui.Row(
                Ui.Stat(Found.Count(c => (c.Issues & PasswordIssue.Weak) != 0).ToString(CultureInfo.CurrentCulture), Lang.T("Weak"), "BadText"),
                Ui.Stat(Found.Count(c => (c.Issues & PasswordIssue.Reused) != 0).ToString(CultureInfo.CurrentCulture), Lang.T("Used more than once"), "WarnText").Margin(32, 0, 0, 0),
                Ui.Stat(Found.Count(c => (c.Issues & PasswordIssue.Old) != 0).ToString(CultureInfo.CurrentCulture), Lang.T("Not changed for 3 years"), "Text").Margin(32, 0, 0, 0),
                Ui.Stat(leaks == null ? "–" : Found.Count(c => (c.Issues & PasswordIssue.Leaked) != 0).ToString(CultureInfo.CurrentCulture), Lang.T("Found in leaks"), "BadText").Margin(32, 0, 0, 0));
            _panel.Children.Add(Ui.Card(stats, 16));

            var leakRow = Ui.Columns(Ui.Star(), Ui.Auto);
            leakRow.Children.Add(Ui.Subtle(leaks == null
                ? "Look for passwords that were found in leaks of other websites. Your passwords aren't sent: only the first 5 characters of a scrambled form of each one go to the Have I Been Pwned service, which sends back hundreds of matches to compare here."
                : "Looked for leaks while this file is open. Leaked passwords are known to attackers: change them first.", 12.5).At(0, 0));
            var look = Ui.Button(leaks == null ? "Look for leaks" : "Look again", "IconGlobe", "SecondaryButton");
            look.Click += async (s, e) => await LookForLeaks(look);
            leakRow.Children.Add(look.Margin(14, 0, 0, 0).At(0, 1));
            _panel.Children.Add(leakRow.Margin(0, 14, 0, 18));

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

        /// <summary>Forgets the counts (when locking).</summary>
        public static void Forget()
        {
            _leaks = null;
            _leaksFor = null;
        }
    }
}
