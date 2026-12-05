// Settings: locking, Windows Hello, the master password and emergency sheet, bringing passwords in and saving a copy
// out, spare copies, the look, language and updates. And the About window.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Kudupass.Controls;
using Kudupass.Core;

namespace Kudupass.Views
{
    public sealed class SettingsWindow : Window
    {
        private readonly MainWindow _main;
        private VaultStore Store => _main.Store;
        private readonly ScrollViewer _scroll;

        /// <summary>The sections' scroller (for the self-test).</summary>
        public ScrollViewer Sections => _scroll;

        public SettingsWindow(MainWindow owner)
        {
            _main = owner;
            Width = 640;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Dialogs.Prepare(this, Lang.T("Settings · KUDUPASS"), owner);
            MaxHeight = SystemParameters.WorkArea.Height - 24;

            var root = new StackPanel { Margin = new Thickness(26, 22, 26, 4) };
            root.Children.Add(Ui.Heading("Settings", 20).Margin(0, 0, 0, 14));

            root.Children.Add(Ui.Heading("Locking", 14).Margin(0, 0, 0, 8));
            root.Children.Add(Choice("Lock when the PC isn't used for", new[] { 1, 2, 5, 10, 15, 30, 60 }, Settings.LockMinutes,
                m => Lang.T(m == 1 ? "1 minute" : "{0} minutes", m), v => Settings.LockMinutes = v));
            root.Children.Add(Ui.Subtle("KUDUPASS also locks when Windows is locked (Windows key + L) and before the PC sleeps.", 12).Margin(0, 4, 0, 10));
            root.Children.Add(Choice("Take copied passwords off the clipboard after", new[] { 10, 20, 30, 45, 60, 90 }, Settings.ClipboardSeconds,
                s => Lang.T("{0} seconds", s), v => Settings.ClipboardSeconds = v));
            root.Children.Add(Ui.Subtle("Copied passwords are also kept out of Windows' clipboard history and the clipboard shared with your other devices.", 12).Margin(0, 4, 0, 0));

            if (Store != null && !Store.NeedsNewPassword)
            {
                root.Children.Add(Ui.Heading("Windows Hello", 14).Margin(0, 18, 0, 6));
                var hello = new CheckBox { Content = "Unlock this file with my face, fingerprint or Windows PIN on this PC", IsChecked = Hello.IsOn(Store.Path) };
                hello.Click += async (s, e) =>
                {
                    if (hello.IsChecked == true)
                    {
                        hello.IsEnabled = false;
                        var problem = await Hello.TurnOn(Store);
                        hello.IsEnabled = true;
                        if (problem != null)
                        {
                            hello.IsChecked = false;
                            Dialogs.Error(this, problem);
                        }
                    }
                    else Hello.TurnOff(Store.Path);
                };
                root.Children.Add(hello);
                root.Children.Add(Ui.Subtle("Quicker, and the master password is still needed on other PCs and after it's changed. The key Windows Hello keeps never leaves this PC.", 12).Margin(26, 0, 0, 0));

                root.Children.Add(Ui.Heading("Master password and emergency sheet", 14).Margin(0, 18, 0, 8));
                root.Children.Add(Buttons(
                    Ui.Button("Change the master password…", "IconKey", "SecondaryButton", (s, e) => ChangePassword()),
                    Ui.Button("Print a new emergency sheet…", "IconPrint", "SecondaryButton", (s, e) => NewSheet())));
                root.Children.Add(Ui.Subtle(Store.Keys.UsesKeyFile ? "This file also needs its key file." : "The file is locked with the master password only (a key file can be added when changing it).", 12));

                root.Children.Add(Ui.Heading("Bring in and save out", 14).Margin(0, 18, 0, 8));
                root.Children.Add(Buttons(
                    Ui.Button("Bring in passwords…", "IconImport", "SecondaryButton", (s, e) => ImportFrom(this)),
                    Ui.Button("Save a copy for KeePass…", "IconExport", "SecondaryButton", (s, e) => SaveKeePass()),
                    Ui.Button("Save as a CSV file…", "IconExport", "SecondaryButton", (s, e) => SaveCsv())));
                root.Children.Add(Ui.Subtle("Bring in the CSV file saved by Chrome, Edge, Firefox, Bitwarden, KeePass, KeePassXC, LastPass or 1Password. A copy for KeePass is locked with a password of its own; a CSV file isn't locked at all.", 12));

                root.Children.Add(Ui.Heading("Spare copies", 14).Margin(0, 18, 0, 6));
                var spares = Store.Spares();
                root.Children.Add(Ui.Subtle(Lang.T("KUDUPASS keeps the last {0} versions of the file, locked like it, in a “{1}” folder next to it. {2} kept now.", VaultStore.KeepSpares, VaultStore.SpareFolderName, spares.Count), 12));
                root.Children.Add(Ui.Row(
                    Ui.Button("Go back to a spare copy…", "IconHistory", "SecondaryButton", (s, e) => GoBack()),
                    Ui.Button("Open the folder", "IconFolder", "GhostButton", (s, e) =>
                    {
                        var folder = VaultStore.SpareFolder(Store.Path);
                        Directory.CreateDirectory(folder);
                        AppInfo.OpenFolder(folder);
                    }).Margin(8, 0, 0, 0)).Margin(0, 8, 0, 0));
                root.Children.Add(Ui.Subtle(Lang.T("The file: {0}", Store.Path), 12).Margin(0, 10, 0, 0));
            }

            root.Children.Add(Ui.Heading("Appearance", 14).Margin(0, 18, 0, 8));
            var themes = new WrapPanel();
            foreach (var mode in new[] { ThemeMode.System, ThemeMode.Light, ThemeMode.Dark })
            {
                var chip = new RadioButton { Content = mode == ThemeMode.System ? "Same as Windows" : mode.ToString(), GroupName = "theme", IsChecked = Settings.Theme == mode }.Styled("ChipRadio");
                chip.Checked += (s, e) =>
                {
                    Settings.Theme = mode;
                    ThemeManager.Apply(mode);
                };
                themes.Children.Add(chip);
            }
            root.Children.Add(themes);
            root.Children.Add(Ui.Heading("Language", 14).Margin(0, 16, 0, 6));
            root.Children.Add(LangUi.Picker());

            root.Children.Add(Ui.Heading("Updates", 14).Margin(0, 18, 0, 4));
            var updates = new CheckBox { Content = "Check for a new KUDUPASS version when it starts", IsChecked = Settings.CheckForUpdates };
            updates.Click += (s, e) => Settings.CheckForUpdates = updates.IsChecked == true;
            root.Children.Add(updates);
            root.Children.Add(Ui.Subtle("Only asks GitHub for the latest version number. Nothing about you or your passwords is ever sent.", 12).Margin(26, 0, 0, 0));

            var foot = new StackPanel { Margin = new Thickness(26, 0, 26, 22) };
            foot.Children.Add(Ui.Divider().Margin(0, 14, 0, 0));
            var bottom = Ui.Columns(Ui.Star(), Ui.Auto);
            bottom.Children.Add(Ui.Link("About KUDUPASS", (s, e) => About.Show(this)).At(0, 0));
            var close = Ui.Button("Close", null, "PrimaryButton");
            close.IsCancel = true;
            close.Click += (s, e) => Close();
            bottom.Children.Add(close.At(0, 1));
            foot.Children.Add(bottom.Margin(0, 14, 0, 0));
            _scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var page = new Grid();
            page.RowDefinitions.Add(new RowDefinition());
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.Children.Add(_scroll.At(0));
            page.Children.Add(foot.At(1));
            Content = page;
        }

        /// <summary>A label and a drop-down list of numbers.</summary>
        private static UIElement Choice(string label, int[] values, int current, Func<int, string> text, Action<int> set)
        {
            var g = Ui.Columns(Ui.Star(), Ui.Px(170));
            g.Children.Add(Ui.Text(label, 13).At(0, 0));
            ((FrameworkElement)g.Children[0]).VerticalAlignment = VerticalAlignment.Center;
            var box = new ComboBox { MinHeight = 32 };
            System.Windows.Automation.AutomationProperties.SetName(box, label);
            foreach (var v in values.Union(new[] { current }).OrderBy(v => v))
                box.Items.Add(new ComboBoxItem { Content = text(v), Tag = v, IsSelected = v == current });
            box.SelectionChanged += (s, e) =>
            {
                if (box.SelectedItem is ComboBoxItem item) set((int)item.Tag);
            };
            g.Children.Add(box.At(0, 1));
            return g;
        }

        // ================================================================== the master password and the emergency sheet

        private void ChangePassword()
        {
            var form = new MasterPasswordForm(this);
            var problem = Ui.Text(string.Empty, 12.5, "BadText", wrap: true);
            var content = Ui.Column(Ui.Heading("Change the master password", 18),
                Ui.Subtle("The file and its spare copies are locked again with the new one: the old master password opens none of them. On your other PCs, KUDUPASS asks for the new one. The emergency sheet keeps working.", 12.5).Margin(0, 6, 0, 14),
                form, problem.Margin(0, 8, 0, 0));
            var ok = Ui.Button("Change it", null, "PrimaryButton");
            var cancel = Ui.Button("Cancel");
            cancel.IsCancel = true;
            var w = Dialogs.Dialog(this, Lang.T("Change the master password"), content, 520, cancel, ok);
            async Task Go()
            {
                problem.Text = form.Problem(out var keyFile) ?? string.Empty;
                if (problem.Text.Length > 0) return;
                ok.IsEnabled = false;
                problem.Res(TextBlock.ForegroundProperty, "SubtleText");
                problem.Text = Lang.T("Locking it again…");
                var password = form.Password.Value;
                var cost = SelfTest.Running ? KdfCost.Quick : KdfCost.Usual;
                var store = Store;
                try
                {
                    await Task.Run(() => store.ChangePassword(password, keyFile, cost));
                    form.Clear();
                    await Hello.Renew(store);
                    w.DialogResult = true;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    problem.Res(TextBlock.ForegroundProperty, "BadText");
                    problem.Text = Lang.T("Couldn't save the password file: {0}", ex.Message);
                    ok.IsEnabled = true;
                }
            }
            ok.Click += async (s, e) => await Go();
            form.Entered += async (s, e) => await Go();
            if (w.ShowDialog() == true) Dialogs.Info(this, Lang.T("The master password was changed."));
        }

        private void NewSheet()
        {
            if (!Dialogs.Confirm(this, Lang.T("Make a new emergency key? The sheet you have now stops working, here and in the spare copies, so print the new one straight away."))) return;
            var key = Store.NewEmergencyKey();
            var w = new Window { Width = 720, Height = 640, ShowInTaskbar = false };
            Dialogs.Prepare(w, Lang.T("New emergency sheet"), this);
            w.Content = EmergencySheet.Page(w, Store.Path, key, Lang.T("Your new emergency sheet"), () => w.Close());
            w.ShowDialog();
        }

        // ================================================================== spare copies

        private void GoBack()
        {
            var list = new ListBox { MaxHeight = 320, MinHeight = 160 }.Styled("TableList");
            foreach (var f in Store.Spares())
            {
                var t = VaultStore.SpareTime(f);
                list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = t?.ToString("f", CultureInfo.CurrentCulture) ?? Path.GetFileName(f), Margin = new Thickness(10, 8, 10, 8) }, Tag = f });
            }
            var problem = Ui.Text(string.Empty, 12.5, "BadText", wrap: true);
            var content = Ui.Column(Ui.Heading("Go back to a spare copy", 18),
                Ui.Subtle("Everything in the file becomes as it was then. The file as it is now is kept as a spare copy first, so this can be undone.", 12.5).Margin(0, 6, 0, 12),
                list.Items.Count == 0 ? (UIElement)Ui.Subtle("No spare copies yet. One is kept before saving, at most once an hour.", 12.5) : list,
                problem.Margin(0, 8, 0, 0));
            var ok = Ui.Button("Go back to it", null, "PrimaryButton");
            var cancel = Ui.Button("Cancel");
            cancel.IsCancel = true;
            var w = Dialogs.Dialog(this, Lang.T("Spare copies"), content, 480, cancel, ok);
            ok.Click += (s, e) =>
            {
                if (!(list.SelectedItem is ListBoxItem item)) return;
                VaultData spare;
                try
                {
                    spare = Store.OpenSpare((string)item.Tag);
                }
                catch (Exception ex) when (ex is IOException || ex is VaultOpenException || ex is UnauthorizedAccessException)
                {
                    problem.Text = Lang.T(ex.Message);
                    return;
                }
                if (spare == null)
                {
                    problem.Text = Lang.T("That copy is locked with an earlier master password. Open it on its own with that password.");
                    return;
                }
                Store.UseSpare(spare, DateTime.UtcNow);
                w.DialogResult = true;
            };
            if (w.ShowDialog() == true)
            {
                _main.Changed();
                Dialogs.Info(this, Lang.T("Done: the file is as it was then."));
            }
        }

        // ================================================================== bringing in and saving out

        /// <summary>Brings in a CSV file of passwords from another app or browser.</summary>
        public static void ImportFrom(Window owner)
        {
            var main = owner as MainWindow ?? (owner as SettingsWindow)?._main;
            if (main?.Store == null) return;
            var help = Ui.Column(
                Ui.Heading("Bring in passwords", 18),
                Ui.Subtle("First save your passwords as a CSV file from the other app:", 12.5).Margin(0, 6, 0, 8),
                Step("Chrome: Google Password Manager › Settings › Export passwords."),
                Step("Edge: Settings › Passwords › … › Export passwords."),
                Step("Firefox: Passwords › … › Export passwords."),
                Step("Bitwarden: Tools › Export vault, as .csv."),
                Step("KeePass or KeePassXC: Database › Export to CSV."),
                Ui.Banner("IconWarn", Ui.Subtle("That file isn't locked: anyone can read it. Delete it (and empty the Recycle Bin) once your passwords are in KUDUPASS.", 12.5), "WarnBg", "WarnText").Margin(0, 12, 0, 0));
            var choose = Ui.Button("Choose the CSV file…", "IconFolder", "PrimaryButton");
            var cancel = Ui.Button("Cancel");
            cancel.IsCancel = true;
            var w = Dialogs.Dialog(owner, Lang.T("Bring in passwords"), help, 520, cancel, choose);
            string file = null;
            choose.Click += (s, e) =>
            {
                file = Dialogs.PickFile(w, "Choose the CSV file", "CSV files|*.csv|All files|*.*");
                if (file != null) w.DialogResult = true;
            };
            if (w.ShowDialog() != true || file == null) return;
            try
            {
                var entries = Import.ReadCsv(File.ReadAllText(file, Encoding.UTF8), DateTime.UtcNow);
                var result = Import.AddTo(main.Store.Data, entries);
                main.Changed();
                var said = Lang.T("{0} items brought in.", result.Added);
                if (result.AlreadyThere > 0) said += " " + Lang.T("{0} were already there.", result.AlreadyThere);
                if (Dialogs.Confirm(owner, said + "\n\n" + Lang.T("Delete the CSV file now? It isn't locked, so anyone could read it. (It goes straight away, not to the Recycle Bin.)")))
                {
                    try { File.Delete(file); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialogs.Error(owner, Lang.T("Couldn't delete it: {0}", ex.Message)); }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                Dialogs.Error(owner, Lang.T(ex.Message));
            }
        }

        private static UIElement Step(string text)
        {
            var g = Ui.Columns(Ui.Auto, Ui.Star());
            g.Children.Add(Ui.Text("•", 12.5).Margin(4, 0, 8, 0).At(0, 0));
            g.Children.Add(Ui.Text(text, 12.5, wrap: true).At(0, 1));
            return g.Margin(0, 0, 0, 4);
        }

        /// <summary>Buttons side by side, going onto the next line when the window is too narrow (or the words long).</summary>
        private static UIElement Buttons(params FrameworkElement[] buttons)
        {
            var w = new WrapPanel();
            foreach (var b in buttons) w.Children.Add(b.Margin(0, 0, 8, 8));
            return w;
        }

        private void SaveKeePass()
        {
            var password = new SecretBox("Password for the copy");
            var again = new SecretBox("Password for the copy again");
            var problem = Ui.Text(string.Empty, 12.5, "BadText", wrap: true);
            var content = Ui.Column(Ui.Heading("Save a copy for KeePass", 18),
                Ui.Subtle("A .kdbx file that KeePass, KeePassXC and other apps open (logins, old passwords, sign-in codes and folders; cards go in as notes). It's locked with the password you choose here.", 12.5).Margin(0, 6, 0, 12),
                Ui.Text("Password for the copy", 12.5, bold: true), password.Margin(0, 6, 0, 0),
                Ui.Text("Type it again", 12.5, bold: true).Margin(0, 10, 0, 0), again.Margin(0, 6, 0, 0), problem.Margin(0, 8, 0, 0));
            var ok = Ui.Button("Save…", null, "PrimaryButton");
            var cancel = Ui.Button("Cancel");
            cancel.IsCancel = true;
            var w = Dialogs.Dialog(this, Lang.T("Save a copy for KeePass"), content, 500, cancel, ok);
            ok.Click += async (s, e) =>
            {
                problem.Text = Strength.MasterProblem(password.Value) is string p ? Lang.T(p)
                    : password.Value != again.Value ? Lang.T("The two passwords aren't the same.") : string.Empty;
                if (problem.Text.Length > 0) return;
                var file = Dialogs.SaveFile(w, "Save a copy for KeePass", Path.GetFileNameWithoutExtension(Store.Path) + ".kdbx", "KeePass files|*.kdbx");
                if (file == null) return;
                ok.IsEnabled = false;
                var pw = password.Value;
                var data = Store.Data;
                var name = Path.GetFileNameWithoutExtension(Store.Path);
                try
                {
                    var bytes = await Task.Run(() => Export.KeePass(data, pw, name));
                    File.WriteAllBytes(file, bytes);
                    w.DialogResult = true;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    problem.Text = Lang.T("Couldn't save it: {0}", ex.Message);
                    ok.IsEnabled = true;
                }
            };
            if (w.ShowDialog() == true) Dialogs.Info(this, Lang.T("Saved."));
        }

        private void SaveCsv()
        {
            if (!Dialogs.Confirm(this, Lang.T("A CSV file isn't locked: anyone who gets it can read every password in it. Only save one to bring your passwords into another app, then delete it. Go ahead?"))) return;
            var file = Dialogs.SaveFile(this, "Save as a CSV file", Path.GetFileNameWithoutExtension(Store.Path) + ".csv", "CSV files|*.csv");
            if (file == null) return;
            try
            {
                File.WriteAllText(file, Export.Csv(Store.Data), new UTF8Encoding(false));
                Dialogs.Info(this, Lang.T("Saved. Delete it once it's in the other app."));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Dialogs.Error(this, Lang.T("Couldn't save it: {0}", ex.Message));
            }
        }
    }

    /// <summary>The About window.</summary>
    public static class About
    {
        /// <summary>Makes the About window.</summary>
        public static Window Build(Window owner)
        {
            var header = Ui.Row(LogoTile.Create(64), Ui.Column(Ui.Text("KUDUPASS", 20, bold: true), Ui.Subtle(Lang.T("Version {0}", AppInfo.VersionText) + " · " + Lang.T("Your passwords, locked on your own PC"), 12.5))
                .Margin(16, 0, 0, 0));
            ((FrameworkElement)header.Children[1]).VerticalAlignment = VerticalAlignment.Center;

            var rows = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
            void Row(string label, UIElement value)
            {
                var g = Ui.Columns(Ui.Px(120), Ui.Star());
                g.Children.Add(Ui.Subtle(label, 12.5, false).At(0, 0));
                g.Children.Add(value.At(0, 1));
                rows.Children.Add(new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 7, 0, 7), Child = g }.Res(Border.BorderBrushProperty, "BorderBrush"));
            }
            var madeBy = Ui.Text("Azeem, with Claude and ", 12.5);
            var heart = new Run("♥");
            heart.SetResourceReference(TextElement.ForegroundProperty, "Accent");
            madeBy.Inlines.Add(heart);
            Row("Made by", madeBy);
            Row("Licence", Ui.Row(Ui.Text("MIT · free and open source  ", 12.5), Ui.Link("View", (s, e) => OpenLocal("LICENSE.txt"))));
            Row("Source code", Ui.Link("github.com/" + AppInfo.RepoOwner + "/" + AppInfo.RepoName, (s, e) => AppInfo.OpenUrl(AppInfo.RepoUrl)));
            Row("Encryption", Ui.Text(Lang.T("XChaCha20-Poly1305 and Argon2id, by libsodium {0}", Sodium.Version), 12.5, wrap: true));
            Row("Third-party", Ui.Link("Third-party notices", (s, e) => OpenLocal("THIRD-PARTY-NOTICES.txt")));
            rows.Children.Add(Ui.Divider());

            var content = Ui.Column(header, rows,
                Ui.Subtle("KUDUPASS has no account and no server. Your password file stays where you keep it, and nothing about you or your passwords is ever sent anywhere.", 11.5).Margin(0, 14, 0, 0));

            Window window = null;
            var updates = Ui.Button("Check for updates");
            var close = Ui.Button("Close", null, "PrimaryButton");
            close.IsCancel = true;
            close.IsDefault = true;
            window = Dialogs.Dialog(owner, Lang.T("About KUDUPASS"), content, 560, updates, close);
            close.Click += (s, e) => window.Close();
            updates.Click += async (s, e) =>
            {
                updates.IsEnabled = false;
                try
                {
                    var info = await UpdateChecker.CheckAsync();
                    if (info == null) Dialogs.Info(window, Lang.T("Couldn't find any published version yet."));
                    else if (info.IsNewer)
                    {
                        if (Dialogs.Confirm(window, Lang.T("KUDUPASS {0} is available. Open the download page?", info.Latest.ToString(3)))) AppInfo.OpenUrl(info.Url);
                    }
                    else Dialogs.Info(window, Lang.T("You have the latest version."));
                }
                catch
                {
                    Dialogs.Error(window, Lang.T("Couldn't check for updates. Check your internet connection and try again."));
                }
                finally
                {
                    updates.IsEnabled = true;
                }
            };
            return window;
        }

        /// <summary>Shows the About window.</summary>
        public static void Show(Window owner) => Build(owner).ShowDialog();

        /// <summary>Opens a file that came with the app (the licence...), or the app's page online when it isn't there.</summary>
        private static void OpenLocal(string name)
        {
            var path = Path.Combine(Path.GetDirectoryName(AppInfo.ExePath) ?? string.Empty, name);
            if (File.Exists(path)) AppInfo.OpenFile(path);
            else AppInfo.OpenUrl(AppInfo.RepoUrl);
        }
    }
}
