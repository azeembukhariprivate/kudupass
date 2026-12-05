// The start pages: welcome (no password file yet), unlock, a new password file and its emergency sheet, the emergency
// key, and choosing a new master password after using it.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Kudupass.Controls;
using Kudupass.Core;

namespace Kudupass.Views
{
    public sealed partial class MainWindow
    {
        /// <summary>The usual place for a new password file.</summary>
        public static string UsualPath()
        {
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var path = Path.Combine(docs, "Passwords" + VaultFile.Extension);
            for (var i = 2; File.Exists(path); i++) path = Path.Combine(docs, "Passwords " + i + VaultFile.Extension);
            return path;
        }

        /// <summary>The first page: the file given, else the last one opened, else the welcome page.</summary>
        public void ShowStart(string file = null)
        {
            var path = file ?? Settings.Recent.FirstOrDefault(File.Exists);
            if (path != null) ShowUnlock(path);
            else ShowWelcome();
        }

        /// <summary>A narrow column in the middle of the page.</summary>
        private static ScrollViewer Middle(UIElement content, double width = 460) =>
            new ScrollViewer
            {
                Content = new Border { Child = content, MaxWidth = width, Margin = new Thickness(24, 40, 24, 30), HorizontalAlignment = HorizontalAlignment.Center },
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Focusable = false
            };

        // ================================================================== welcome

        public void ShowWelcome()
        {
            _fileName.Text = string.Empty;
            var p = new StackPanel();
            p.Children.Add(LogoTile.Create(64).Margin(0, 0, 0, 18));
            ((FrameworkElement)p.Children[0]).HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(Ui.Heading("Your passwords, locked on your own PC", 24));
            p.Children.Add(Ui.Subtle("KUDUPASS keeps your passwords, sign-in codes, cards and notes in one file, locked with a master password only you know. No account, no server: nothing is ever sent anywhere.", 13.5).Margin(0, 10, 0, 18));
            foreach (var line in new[]
            {
                "Locked with the strongest kind of encryption there is today, safe even against future quantum computers",
                "Keep the file in your OneDrive folder to have it on all your PCs",
                "Bring in passwords from Chrome, Edge, Firefox, Bitwarden or KeePass",
                "Locks itself when you leave the PC"
            })
            {
                // A grid, not a row, so a long line wraps instead of running off the page.
                var g = Ui.Columns(Ui.Auto, Ui.Star());
                g.Children.Add(Ui.Icon("IconCheck", 14).Margin(0, 2, 8, 0).At(0, 0));
                g.Children.Add(Ui.Text(line, 13, wrap: true).At(0, 1));
                p.Children.Add(g.Margin(0, 0, 0, 8));
            }
            var make = Ui.Button("Make a new password file", "IconPlus", "PrimaryButton", (s, e) => ShowNewFile());
            var open = Ui.Button("Open a password file…", "IconFolder", "SecondaryButton", (s, e) => OpenOther());
            p.Children.Add(Ui.Row(make, open.Margin(10, 0, 0, 0)).Margin(0, 18, 0, 0));
            SetPage(Middle(p, 600), "welcome");
        }

        /// <summary>Asks for a password file to open.</summary>
        private void OpenOther()
        {
            var f = Dialogs.PickFile(this, "Open a password file", "KUDUPASS password files|*" + VaultFile.Extension);
            if (f != null) ShowUnlock(f);
        }

        // ================================================================== unlock

        /// <summary>The unlock page's password box (for the self-test).</summary>
        public SecretBox UnlockBox { get; private set; }
        /// <summary>The unlock page's message (for the self-test).</summary>
        public TextBlock UnlockProblem { get; private set; }
        /// <summary>The key file chosen on the unlock page (the self-test sets it).</summary>
        public string UnlockKeyFile { get; set; }

        public void ShowUnlock(string path)
        {
            _fileName.Text = string.Empty;
            bool needsKeyFile;
            try
            {
                needsKeyFile = VaultStore.NeedsKeyFile(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is VaultOpenException)
            {
                Dialogs.Error(this, ex is VaultOpenException ? Lang.T(ex.Message) : Lang.T("Couldn't open {0}: {1}", path, ex.Message));
                ShowWelcome();
                return;
            }
            UnlockKeyFile = null;
            var p = new StackPanel();
            p.Children.Add(LogoTile.Create(56));
            ((FrameworkElement)p.Children[0]).HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(Ui.Heading(Path.GetFileNameWithoutExtension(path), 22).Margin(0, 16, 0, 0));
            p.Children.Add(Ui.Subtle(path, 12).Margin(0, 2, 0, 18));
            p.Children.Add(Ui.Text("Master password", 12.5, bold: true));
            var box = new SecretBox("Master password");
            UnlockBox = box;
            p.Children.Add(box.Margin(0, 6, 0, 0));
            var keyName = Ui.Subtle("No key file chosen", 12, false);
            if (needsKeyFile)
            {
                p.Children.Add(Ui.Text("Key file", 12.5, bold: true).Margin(0, 12, 0, 0));
                p.Children.Add(Ui.Row(Ui.Small(Ui.Button("Choose the key file…", "IconFile", "SecondaryButton", (s, e) =>
                {
                    var f = Dialogs.PickFile(this, "Choose the key file", "All files|*.*");
                    if (f == null) return;
                    UnlockKeyFile = f;
                    keyName.Text = Path.GetFileName(f);
                })), keyName.Margin(10, 0, 0, 0)).Margin(0, 6, 0, 0));
            }
            var problem = Ui.Text(string.Empty, 12.5, "BadText", wrap: true);
            UnlockProblem = problem;
            p.Children.Add(problem.Margin(0, 8, 0, 0));
            var unlock = Ui.Button("Unlock", "IconUnlock", "PrimaryButton");
            var hello = Ui.Button("Windows Hello", "IconFingerprint", "SecondaryButton");
            hello.Visibility = Hello.IsOn(path) ? Visibility.Visible : Visibility.Collapsed;
            p.Children.Add(Ui.Row(unlock, hello.Margin(10, 0, 0, 0)).Margin(0, 10, 0, 0));
            p.Children.Add(Ui.Divider().Margin(0, 22, 0, 12));
            p.Children.Add(Ui.Link("Forgot it? Use the emergency sheet", (s, e) => ShowEmergencyKey(path)));
            p.Children.Add(Ui.Link("Open another password file…", (s, e) => OpenOther()).Margin(0, 6, 0, 0));
            p.Children.Add(Ui.Link("Make a new password file", (s, e) => ShowNewFile()).Margin(0, 6, 0, 0));
            foreach (var l in p.Children.OfType<Button>()) l.HorizontalAlignment = HorizontalAlignment.Left;
            foreach (var other in Settings.Recent.Where(r => !string.Equals(r, path, StringComparison.OrdinalIgnoreCase) && File.Exists(r)).Take(3))
            {
                var link = Ui.Link(Lang.T("Open {0}", Path.GetFileNameWithoutExtension(other)), (s, e) => ShowUnlock(other)).Tip(other);
                link.HorizontalAlignment = HorizontalAlignment.Left;
                p.Children.Add(link.Margin(0, 6, 0, 0));
            }

            async void TryUnlock()
            {
                problem.Text = string.Empty;
                if (box.Value.Length == 0) { box.FocusBox(); return; }
                if (needsKeyFile && UnlockKeyFile == null) { problem.Text = Lang.T("Choose the key file too."); return; }
                unlock.IsEnabled = false;
                problem.Res(TextBlock.ForegroundProperty, "SubtleText");
                problem.Text = Lang.T("Unlocking…");
                var password = box.Value;
                var keyFile = UnlockKeyFile;
                try
                {
                    var store = await Task.Run(() => VaultStore.Open(path, password, keyFile != null ? VaultFile.ReadKeyFile(keyFile) : null));
                    box.Clear();
                    Unlocked(store);
                }
                catch (Exception ex) when (ex is VaultOpenException || ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
                {
                    problem.Res(TextBlock.ForegroundProperty, "BadText");
                    problem.Text = Lang.T(ex.Message);
                    unlock.IsEnabled = true;
                    box.FocusBox();
                }
            }
            unlock.Click += (s, e) => TryUnlock();
            box.Entered += (s, e) => TryUnlock();
            hello.Click += async (s, e) =>
            {
                hello.IsEnabled = false;
                problem.Text = string.Empty;
                try
                {
                    var store = await Hello.Open(path);
                    if (store != null) Unlocked(store);
                    else
                    {
                        problem.Text = Hello.IsOn(path) ? Lang.T("Windows Hello didn't confirm it was you.") : Lang.T("The master password was changed. Type it in.");
                        hello.Visibility = Hello.IsOn(path) ? Visibility.Visible : Visibility.Collapsed;
                    }
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    problem.Text = Lang.T("Windows Hello didn't work: {0}", ex.Message);
                }
                finally
                {
                    hello.IsEnabled = true;
                }
            };
            SetPage(Middle(p), "unlock");
            Dispatcher.BeginInvoke(new Action(() => box.FocusBox()), System.Windows.Threading.DispatcherPriority.Input);
        }

        // ================================================================== a new file

        /// <summary>The new-file page's form (for the self-test).</summary>
        public MasterPasswordForm NewForm { get; private set; }
        /// <summary>Where the new file goes (the self-test sets it).</summary>
        public string NewPath { get; set; }
        /// <summary>The emergency key shown after making a file (for the self-test).</summary>
        public byte[] SheetKey { get; private set; }
        /// <summary>Goes on from the emergency sheet (for the self-test; the page's button does the same).</summary>
        public Action SheetDone { get; private set; }
        /// <summary>Makes the file (for the self-test; the page's button does the same).</summary>
        public Func<Task> MakeNewFile { get; private set; }

        public void ShowNewFile()
        {
            _fileName.Text = string.Empty;
            NewPath = UsualPath();
            var p = new StackPanel();
            p.Children.Add(Ui.Heading("A new password file", 22));
            p.Children.Add(Ui.Subtle("Your passwords are kept in this one file, locked. To have them on all your PCs, keep it in your OneDrive folder (or another folder that's kept in step).", 13).Margin(0, 6, 0, 16));
            p.Children.Add(Ui.Text("Where to keep it", 12.5, bold: true));
            var where = Ui.Subtle(NewPath, 12.5, true);
            var change = Ui.Link("Change…", (s, e) =>
            {
                var f = Dialogs.SaveFile(this, "Where to keep the password file", Path.GetFileName(NewPath), "KUDUPASS password files|*" + VaultFile.Extension);
                if (f == null) return;
                NewPath = f;
                where.Text = f;
            });
            var row = Ui.Columns(Ui.Star(), Ui.Auto);
            row.Children.Add(where.At(0, 0));
            row.Children.Add(change.Margin(10, 0, 0, 0).At(0, 1));
            p.Children.Add(row.Margin(0, 4, 0, 16));
            var form = new MasterPasswordForm(this);
            NewForm = form;
            p.Children.Add(form);
            var problem = Ui.Text(string.Empty, 12.5, "BadText", wrap: true);
            p.Children.Add(problem.Margin(0, 10, 0, 0));
            var make = Ui.Button("Make the password file", "IconLock", "PrimaryButton");
            var back = Ui.Button("Back");
            back.Click += (s, e) => ShowStart();
            p.Children.Add(Ui.Row(make, back.Margin(10, 0, 0, 0)).Margin(0, 12, 0, 0));

            async Task Make()
            {
                problem.Res(TextBlock.ForegroundProperty, "BadText");
                problem.Text = form.Problem(out var keyFile) ?? string.Empty;
                if (problem.Text.Length > 0) return;
                if (File.Exists(NewPath))
                {
                    problem.Text = Lang.T("There's already a file with that name. Choose another place or name.");
                    return;
                }
                make.IsEnabled = false;
                problem.Res(TextBlock.ForegroundProperty, "SubtleText");
                problem.Text = Lang.T("Locking the new file…");
                var password = form.Password.Value;
                var path = NewPath;
                try
                {
                    var cost = SelfTest.Running ? KdfCost.Quick : KdfCost.Usual;
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
                    var store = await Task.Run(() => VaultStore.Create(path, password, keyFile, cost));
                    form.Clear();
                    Settings.Opened(store.Path);
                    SheetKey = store.Data.RecoveryKey;
                    SheetDone = () => Unlocked(store);
                    SetPage(EmergencySheet.Page(this, store.Path, store.Data.RecoveryKey, Lang.T("Your emergency sheet"), SheetDone), "sheet");
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    problem.Res(TextBlock.ForegroundProperty, "BadText");
                    problem.Text = Lang.T("Couldn't make the file: {0}", ex.Message);
                    make.IsEnabled = true;
                }
            }
            MakeNewFile = Make;
            make.Click += async (s, e) => await Make();
            form.Entered += async (s, e) => await Make();
            SetPage(Middle(p, 520), "new");
        }

        // ================================================================== the emergency key

        /// <summary>The emergency key box (for the self-test).</summary>
        public TextBox EmergencyBox { get; private set; }
        /// <summary>Opens with the key typed (for the self-test; the page's button does the same).</summary>
        public Action OpenWithEmergencyKey { get; private set; }

        public void ShowEmergencyKey(string path)
        {
            var p = new StackPanel();
            p.Children.Add(Ui.Heading("Open with the emergency sheet", 22));
            p.Children.Add(Ui.Subtle(Lang.T("Type the key from the emergency sheet you printed when you made {0}. Upper or lower case, with or without the dashes.", Path.GetFileName(path)), 13).Margin(0, 6, 0, 16));
            var box = new TextBox { MinHeight = 80, AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, FontSize = 15, VerticalContentAlignment = VerticalAlignment.Top }
                .Res(Control.FontFamilyProperty, "MonoFont");
            EmergencyBox = box;
            p.Children.Add(box);
            var problem = Ui.Text(string.Empty, 12.5, "BadText", wrap: true);
            p.Children.Add(problem.Margin(0, 8, 0, 0));
            var open = Ui.Button("Open", "IconUnlock", "PrimaryButton");
            var back = Ui.Button("Back", null, "SecondaryButton", (s, e) => ShowUnlock(path));
            p.Children.Add(Ui.Row(open, back.Margin(10, 0, 0, 0)).Margin(0, 10, 0, 0));
            void Open()
            {
                var key = EmergencyKey.Parse(box.Text);
                if (key == null)
                {
                    problem.Text = Lang.T("That isn't a whole emergency key, or a letter is mistyped. Check it against the sheet.");
                    return;
                }
                try
                {
                    var store = VaultStore.OpenWithEmergencyKey(path, key);
                    box.Clear();
                    Unlocked(store);
                }
                catch (Exception ex) when (ex is VaultOpenException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    problem.Text = Lang.T(ex.Message);
                }
                finally
                {
                    Sodium.Wipe(key);
                }
            }
            OpenWithEmergencyKey = Open;
            open.Click += (s, e) => Open();
            SetPage(Middle(p, 560), "emergency");
            Dispatcher.BeginInvoke(new Action(() => box.Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }

        /// <summary>Saves the new master password (for the self-test; the page's button does the same).</summary>
        public Func<Task> SetNewPassword { get; private set; }

        /// <summary>After opening with the emergency sheet: a new master password before anything else.</summary>
        private void ShowNewPassword()
        {
            var store = _store;
            var p = new StackPanel();
            p.Children.Add(Ui.Heading("Choose a new master password", 22));
            p.Children.Add(Ui.Subtle("The emergency sheet opened the file. Choose a new master password for it now; the emergency sheet keeps working.", 13).Margin(0, 6, 0, 16));
            var form = new MasterPasswordForm(this);
            NewForm = form;
            p.Children.Add(form);
            var problem = Ui.Text(string.Empty, 12.5, "BadText", wrap: true);
            p.Children.Add(problem.Margin(0, 10, 0, 0));
            var save = Ui.Button("Save the new master password", "IconLock", "PrimaryButton");
            var cancel = Ui.Button("Cancel", null, "SecondaryButton", (s, e) => Lock());
            p.Children.Add(Ui.Row(save, cancel.Margin(10, 0, 0, 0)).Margin(0, 12, 0, 0));
            async Task Set()
            {
                problem.Text = form.Problem(out var keyFile) ?? string.Empty;
                if (problem.Text.Length > 0) return;
                save.IsEnabled = false;
                var password = form.Password.Value;
                var cost = SelfTest.Running ? KdfCost.Quick : KdfCost.Usual;
                try
                {
                    await Task.Run(() => store.ChangePassword(password, keyFile, cost));
                    form.Clear();
                    Hello.TurnOff(store.Path);
                    Unlocked(store);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    problem.Text = Lang.T("Couldn't save the password file: {0}", ex.Message);
                    save.IsEnabled = true;
                }
            }
            SetNewPassword = Set;
            save.Click += async (s, e) => await Set();
            SetPage(Middle(p, 520), "newpassword");
        }
    }
}
