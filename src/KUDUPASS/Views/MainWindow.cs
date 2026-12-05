// The main window: the start pages (welcome, unlock, a new password file) and, once unlocked, the list. Locking (by hand,
// after the minutes chosen, when Windows locks or sleeps) wipes the keys and goes back to the unlock page. Changes the
// file gets from another PC (OneDrive) are taken in as they come.
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Kudupass.Controls;
using Kudupass.Core;

namespace Kudupass.Views
{
    /// <summary>The main window.</summary>
    public sealed partial class MainWindow : Window
    {
        /// <summary>Where the page shown is.</summary>
        private readonly ContentControl _page = new ContentControl { Focusable = false };
        /// <summary>The header's buttons that only make sense while unlocked.</summary>
        private readonly StackPanel _unlockedButtons;
        /// <summary>The file's name, in the header.</summary>
        private readonly TextBlock _fileName = Ui.Subtle(string.Empty, 12.5, false);
        /// <summary>"A new version is out", shown when there is one.</summary>
        private readonly Button _update = Ui.Link(string.Empty, (s, e) => AppInfo.OpenUrl(AppInfo.ReleasesUrl + "/latest"));
        /// <summary>The open (unlocked) file, or null.</summary>
        private VaultStore _store;
        /// <summary>Locks by itself.</summary>
        private AutoLock _autoLock;
        /// <summary>Notices the file changing on disk (another PC saved it).</summary>
        private FileSystemWatcher _watcher;
        /// <summary>Looks at the file again a moment after it changed (OneDrive writes in steps).</summary>
        private readonly DispatcherTimer _reload = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        /// <summary>Makes the main window.</summary>
        public MainWindow()
        {
            Width = 1180;
            Height = 760;
            MinWidth = 900;
            MinHeight = 580;
            Dialogs.Prepare(this, "KUDUPASS");

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());

            var header = Ui.Columns(Ui.Auto, Ui.Star(), Ui.Auto, Ui.Auto, Ui.Auto, Ui.Auto);
            header.Margin = new Thickness(16, 10, 12, 10);
            var brand = Ui.Row(LogoTile.Create(26), Ui.Text("KUDUPASS", 15, bold: true).Margin(10, 0, 0, 0), _fileName.Margin(12, 0, 0, 0));
            header.Children.Add(brand.At(0, 0));
            _update.Visibility = Visibility.Collapsed;
            header.Children.Add(_update.Margin(0, 0, 14, 0).At(0, 2));
            _unlockedButtons = Ui.Row(
                Ui.Button("Password maker", "IconDice", "GhostButton", (s, e) => new GeneratorWindow(this, null).ShowDialog()),
                Ui.Button("Lock", "IconLock", "GhostButton", (s, e) => Lock()));
            _unlockedButtons.Visibility = Visibility.Collapsed;
            header.Children.Add(_unlockedButtons.At(0, 3));
            header.Children.Add(Ui.Button("Settings", "IconSettings", "GhostButton", (s, e) => new SettingsWindow(this).ShowDialog()).At(0, 4));
            header.Children.Add(Ui.Button("About", "IconInfo", "GhostButton", (s, e) => About.Show(this)).At(0, 5));
            root.Children.Add(new Border { Child = header, BorderThickness = new Thickness(0, 0, 0, 1) }
                .Res(Border.BackgroundProperty, "SurfaceBg").Res(Border.BorderBrushProperty, "BorderBrush").At(0));
            root.Children.Add(_page.At(1));
            Content = root;

            _reload.Tick += (s, e) =>
            {
                _reload.Stop();
                TakeInChanges();
            };
            PreviewKeyDown += OnKey;
            Loaded += async (s, e) => await CheckForUpdates();
            Closing += (s, e) => Lock(false);
        }

        /// <summary>The open file (for the self-test), or null while locked.</summary>
        public VaultStore Store => _store;
        /// <summary>The page shown ("welcome", "unlock", "new", "list", "check"...), for the self-test.</summary>
        public string PageName { get; private set; }

        /// <summary>Shows a page.</summary>
        private void SetPage(UIElement page, string name)
        {
            _page.Content = page;
            PageName = name;
        }

        /// <summary>Looks for a new version once (unless switched off) and shows the link when there is one.</summary>
        private async Task CheckForUpdates()
        {
            if (!Settings.CheckForUpdates || SelfTest.Running) return;
            try
            {
                var info = await UpdateChecker.CheckAsync();
                if (info == null || !info.IsNewer || Settings.SkippedVersion == info.Latest.ToString(3)) return;
                _update.Content = Lang.T("KUDUPASS {0} is available", info.Latest.ToString(3));
                _update.Visibility = Visibility.Visible;
            }
            catch
            {
                // No internet: try again next time.
            }
        }

        // ================================================================== opening and locking

        /// <summary>Opened: shows the list and starts watching for locking and for changes from other PCs.</summary>
        internal void Unlocked(VaultStore store)
        {
            _store = store;
            Settings.Opened(store.Path);
            _fileName.Text = Path.GetFileNameWithoutExtension(store.Path);
            _unlockedButtons.Visibility = Visibility.Visible;
            if (store.Data.Tidy(DateTime.UtcNow) > 0) Save();
            if (store.NeedsNewPassword)
            {
                ShowNewPassword();
                return;
            }
            _autoLock = new AutoLock(() => Lock());
            Watch(store.Path);
            ShowList();
        }

        /// <summary>
        /// Locks: the keys are wiped, the list let go, a copied password taken off the clipboard, and the unlock page
        /// shown (unless closing).
        /// </summary>
        public void Lock(bool showUnlock = true)
        {
            var path = _store?.Path;
            CloseOtherWindows();
            _autoLock?.Dispose();
            _autoLock = null;
            _watcher?.Dispose();
            _watcher = null;
            _reload.Stop();
            _codeTimer.Stop();
            _store?.Dispose();
            _store = null;
            _details = null;
            _list.ItemsSource = null;
            SecretClipboard.ClearIfStillOurs();
            PasswordCheckView.Forget();
            _unlockedButtons.Visibility = Visibility.Collapsed;
            GC.Collect();
            if (showUnlock && path != null) ShowUnlock(path);
        }

        /// <summary>Closes the dialogs over the window (an open editor holds passwords too).</summary>
        private void CloseOtherWindows()
        {
            foreach (Window w in Application.Current.Windows)
                if (w != this && w.Owner == this) w.Close();
        }

        /// <summary>Saves, saying so when another PC's changes were joined in or the file had to be saved next to it.</summary>
        internal bool Save()
        {
            if (_store == null || _store.NeedsNewPassword) return false;
            try
            {
                var result = _store.Save();
                if (result.SavedAsCopy != null)
                    Dialogs.Info(this, Lang.T("The password file was changed on another PC with another master password, so your changes were saved next to it, as {0}. Open that file there, or open the other one with its new master password.", Path.GetFileName(result.SavedAsCopy)));
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Dialogs.Error(this, Lang.T("Couldn't save the password file: {0}", ex.Message));
                return false;
            }
        }

        /// <summary>Watches the file for changes made elsewhere.</summary>
        private void Watch(string path)
        {
            try
            {
                _watcher = new FileSystemWatcher(Path.GetDirectoryName(path) ?? ".", Path.GetFileName(path))
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
                };
                FileSystemEventHandler changed = (s, e) => Dispatcher.BeginInvoke(new Action(() => { _reload.Stop(); _reload.Start(); }));
                _watcher.Changed += changed;
                _watcher.Created += changed;
                _watcher.Renamed += (s, e) => changed(s, e);
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException)
            {
                _watcher = null; // a place that can't be watched: changes are still joined in when saving
            }
        }

        /// <summary>Takes in what another PC saved.</summary>
        internal void TakeInChanges()
        {
            if (_store == null) return;
            try
            {
                var n = _store.Reload();
                if (n < 0)
                {
                    Dialogs.Info(this, Lang.T("The master password of this file was changed on another PC. KUDUPASS locks now: open it with the new master password."));
                    Lock();
                }
                else if (n > 0) RefreshList();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is VaultOpenException)
            {
                // Being written: looked at again at the next change or when saving.
            }
        }

        /// <summary>Keys: Ctrl+F search, Ctrl+N new login, Ctrl+L lock, Ctrl+B / Ctrl+C copy user name / password.</summary>
        private void OnKey(object sender, KeyEventArgs e)
        {
            if (_store == null || Keyboard.Modifiers != ModifierKeys.Control) return;
            if (e.Key == Key.L) { Lock(); e.Handled = true; }
            else if (PageName != "list") return;
            else if (e.Key == Key.F) { _search.Focus(); _search.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.N) { NewEntry(EntryKind.Login); e.Handled = true; }
            else if (e.Key == Key.B && Selected != null && !(Keyboard.FocusedElement is TextBox)) { CopySecret(Selected.UserName, false); e.Handled = true; }
            else if (e.Key == Key.C && Selected != null && !(Keyboard.FocusedElement is TextBox)) { CopySecret(Selected.Password, true); e.Handled = true; }
        }

        /// <summary>Copies (a password so that it doesn't linger) and says so at the bottom.</summary>
        internal void CopySecret(string text, bool secret)
        {
            if (string.IsNullOrEmpty(text)) return;
            SecretClipboard.ClearAfter = TimeSpan.FromSeconds(Math.Max(5, Settings.ClipboardSeconds));
            if (secret ? SecretClipboard.Copy(text) : CopyPlain(text))
                Status(secret ? Lang.T("Copied. It's taken off the clipboard in {0} seconds.", Settings.ClipboardSeconds) : Lang.T("Copied."));
            else Status(Lang.T("The clipboard is busy. Try again."));
        }

        private static bool CopyPlain(string text)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                return false;
            }
        }
    }
}
