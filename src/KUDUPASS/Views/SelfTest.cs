// KUDUPASS.exe --self-test: drives the real app on Windows with a password file of its own (in a temporary folder,
// with settings under a registry key of its own), keeping screenshots of every page and window.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Kudupass.Core;

namespace Kudupass.Views
{
    /// <summary>
    /// The self-test: makes a password file, adds logins, a card and a note, searches, copies, checks the passwords,
    /// locks and unlocks (also with the emergency key), takes in another PC's changes, changes the master password, and
    /// shows every window in both themes and in other languages. Writes self-test.log next to the exe; exits with 0 when
    /// everything passed.
    /// </summary>
    public static class SelfTest
    {
        /// <summary>True while the self-test runs (errors are kept instead of shown).</summary>
        public static bool Running { get; private set; }
        /// <summary>Errors that weren't expected.</summary>
        public static List<string> Errors { get; } = new List<string>();

        private static StringBuilder _log;
        private static string _temp;
        private static MainWindow _main;
        private const string Master = "Mango-Rickshaw-Teapot-Lantern-42";

        /// <summary>Runs every step and returns 0 when all passed.</summary>
        public static int Run()
        {
            Running = true;
            _log = new StringBuilder();
            _temp = Path.Combine(Path.GetTempPath(), "kudupass-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_temp);
            Settings.KeyPath = @"Software\KUDUPASS\SelfTest";
            Hello.Folder = Path.Combine(_temp, "Hello");
            var path = Path.Combine(_temp, "Passwords" + VaultFile.Extension);
            byte[] recovery = null;

            Step("libsodium loads", () =>
            {
                Expect(!string.IsNullOrEmpty(Sodium.Version), "a version");
                Note("libsodium " + Sodium.Version + " (" + RuntimeInformation.ProcessArchitecture + ")");
                var key = new byte[32];
                Sodium.PasswordToKey(key, new byte[0], Enumerable.Range(0, 16).Select(i => (byte)i).ToArray(), 1, 8L << 20);
                Expect(Hex(key) == "50445b64a362cf432d175b0fbd484f23f51d3f1f797b60bd490532c2add1d65a", "Argon2id gives the known answer");
            });
            Step("A strong master password takes time to try", () =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var key = new byte[32];
                var usual = KdfCost.Usual;
                Sodium.PasswordToKey(key, Encoding.UTF8.GetBytes("x"), new byte[16], usual.Passes, usual.Memory);
                Note($"one try with the usual settings (3 passes over 256 MB): {clock.ElapsedMilliseconds} ms");
                Expect(clock.ElapsedMilliseconds > 100, "at least a tenth of a second per try");
            });
            Step("Load themes and styles", () =>
            {
                ThemeManager.Init(ThemeMode.Light);
                foreach (var k in new[] { "WindowBg", "SurfaceBg", "Text", "SubtleText", "Accent", "ChipBg", "ChipText", "PresetRadio", "ChipRadio", "TableList", "PrimaryButton",
                                          "IconLock", "IconUnlock", "IconKey", "IconCard", "IconNote", "IconDice", "IconKeyboard", "IconGlobe", "IconPrint", "IconFingerprint" })
                    Application.Current.FindResource(k);
            });
            Step("Welcome page", () =>
            {
                _main = new MainWindow { Width = 1180, Height = 760 };
                Application.Current.MainWindow = _main;
                _main.Show();
                _main.ShowStart();
                Pump();
                Expect(_main.PageName == "welcome", "the welcome page when there's no file yet, not " + _main.PageName);
            });
            Step("A new password file", () =>
            {
                _main.ShowNewFile();
                Pump();
                _main.NewPath = path;
                _main.NewForm.Password.Value = "short";
                _main.NewForm.Repeat.Value = "short";
                Wait(_main.MakeNewFile(), 10, "checking");
                Expect(!File.Exists(path), "a short master password is refused");
                _main.NewForm.Password.Value = Master;
                _main.NewForm.Repeat.Value = Master;
                Pump();
                Screenshots.One(_main, "New password file");
                Wait(_main.MakeNewFile(), 60, "making the file");
                Expect(File.Exists(path), "the file is made");
                Expect(_main.PageName == "sheet", "the emergency sheet is shown, not " + _main.PageName);
                recovery = (byte[])_main.SheetKey.Clone();
            });
            Step("The printed emergency sheet", () =>
            {
                var sheet = EmergencySheet.Sheet(path, EmergencyKey.Format(recovery), 794, 1123);
                var bmp = new RenderTargetBitmap(794, 1123, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(sheet);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmp));
                Directory.CreateDirectory(Screenshots.Folder);
                using (var f = File.Create(Path.Combine(Screenshots.Folder, "emergency-sheet-printed.png"))) encoder.Save(f);
                _main.SheetDone();
                Pump();
                Expect(_main.PageName == "list" && _main.Store != null, "unlocked and showing the list");
            });
            Step("Add logins, a card and a note", () =>
            {
                Add(EntryKind.Login, ("title", "Bank"), ("user", "azeem@example.com"), ("password", "Correct-Horse-Battery-Staple-77"), ("url", "https://bank.example.com"), ("code", "JBSWY3DPEHPK3PXP"));
                Add(EntryKind.Login, ("title", "Old forum"), ("user", "azeem"), ("password", "password1"), ("url", "forum.example.org"));
                Add(EntryKind.Login, ("title", "Shop"), ("user", "azeem"), ("password", "password1"), ("url", "shop.example.net"), ("folder", "Shopping"));
                Add(EntryKind.Card, ("title", "Visa"), ("card.name", "AZEEM B"), ("card.number", "4111 1111 1111 1111"), ("card.expiry", "12/29"), ("card.cvc", "123"));
                Add(EntryKind.Note, ("title", "Wi-Fi at home"), ("notes", "Network: Kudu\nPassword: tea-and-biscuits"));
                Expect(_main.Store.Data.Live.Count() == 5, "five items");
                var onDisk = VaultStore.Open(path, Master, null);
                Expect(onDisk.Data.Live.Count() == 5, "all saved to the file");
                onDisk.Dispose();
                Expect(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("azeem"), "nothing readable in the file");
            });
            Step("A login's details and its sign-in code", () =>
            {
                _main.SearchBox.Text = "bank";
                Pump();
                Expect(_main.Shown.Count() == 1 && _main.Selected?.Title == "Bank", "the search finds the bank");
                Expect(FindText(_main, t => t.Length == 7 && t[3] == ' ' && t.Replace(" ", string.Empty).All(char.IsDigit)), "a 6-digit code is shown");
            });
            Step("Copying a password keeps it out of the clipboard history", () =>
            {
                _main.CopySecret(_main.Selected.Password, true);
                var data = Clipboard.GetDataObject();
                Expect(Clipboard.GetText() == "Correct-Horse-Battery-Staple-77", "the password is on the clipboard");
                Expect(data.GetDataPresent(SecretClipboard.NotInHistory) && data.GetDataPresent(SecretClipboard.NotInCloud), "marked to stay out of the history and the shared clipboard");
                SecretClipboard.ClearIfStillOurs();
                Expect(!Clipboard.ContainsText(), "taken off again");
                _main.SearchBox.Text = string.Empty;
            });
            Step("Change a login (old password kept)", () =>
            {
                var shop = _main.Store.Data.Live.First(e => e.Title == "Shop");
                _main.ShowEditor = editor => Fill(editor, ("password", "Brand-New-Shop-Password-2026"));
                _main.Edit(shop);
                Expect(shop.Password == "Brand-New-Shop-Password-2026" && shop.History.Single().Password == "password1", "changed, with the old one kept");
            });
            Step("Password check", () =>
            {
                _main.ShowList("check");
                Pump();
                var view = FindAll<PasswordCheckView>(_main).Single();
                Expect(view.Found.Any(c => c.Entry.Title == "Old forum" && (c.Issues & PasswordIssue.Weak) != 0), "the weak password is found");
                Expect(view.Found.All(c => c.Entry.Title != "Bank"), "the strong one isn't");
            });
            Step("Password check against a word list", () =>
            {
                var view = FindAll<PasswordCheckView>(_main).Single();
                var list = Path.Combine(Path.GetTempPath(), "kudupass-self-test-words.txt");
                File.WriteAllText(list, "123456\npassword1\nqwerty\nbrand-new-shop-password\n");
                try { Wait(view.CheckWordList(list), 30, "reading the word list"); }
                finally { File.Delete(list); }
                Pump();
                Expect(view.Found.Any(c => c.Entry.Title == "Old forum" && c.ListMatch == WordMatch.Exact), "a password in the list as it is");
                Expect(view.Found.Any(c => c.Entry.Title == "Shop" && c.ListMatch == WordMatch.Close), "a list word with small changes");
                Expect(view.Found.All(c => c.Entry.Title != "Bank"), "the strong one still isn't");
                Screenshots.One(_main, "Password check (word list)");
            });
            Step("Cards, notes, favourites and folders", () =>
            {
                foreach (var v in new[] { "card", "note", MainWindow.FolderView + "Shopping", "favourites", "all" })
                {
                    _main.ShowList(v);
                    Pump();
                    Screenshots.One(_main, "List " + v.Replace(":", " "));
                }
                Expect(_main.Shown.Count() == 5, "five in All items");
            });
            Step("Move to Deleted and put back", () =>
            {
                var note = _main.Store.Data.Live.First(e => e.Kind == EntryKind.Note);
                _main.MoveToDeleted(note);
                Expect(_main.Store.Data.Live.Count() == 4, "moved");
                _main.ShowList("deleted");
                Pump();
                Expect(_main.Shown.Single().Id == note.Id, "in Deleted");
                note.Deleted = null;
                _main.Changed();
                _main.ShowList("all");
            });
            Step("Password maker", () =>
            {
                var g = new GeneratorWindow(_main, null);
                OffScreen(g);
                g.Show();
                Pump();
                Expect(g.Made.Length >= 8, "a password is made");
                Screenshots.One(g, "Password maker");
                g.ChooseWords();
                Pump();
                Expect(g.Options.Words && g.Made.Split('-').Length >= 3, "words: " + g.Made);
                Screenshots.One(g, "Password maker (words)");
                g.Close();
            });
            Step("Commands for scripts (kudupass --generate)", () =>
            {
                var output = new System.IO.StringWriter();
                ScriptOutput.Capture = output;
                int code;
                try { code = Commands.Run(new[] { "--generate", "--count", "3", "--length", "16" }); }
                finally { ScriptOutput.Capture = null; }
                var lines = output.ToString().Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
                Expect(code == 0 && lines.Length == 3 && lines.All(l => l.Length == 16), "three passwords of 16 characters");
                Note("three passwords made (not written here)");
            });
            Step("Portable mode: settings kept next to the app, and brought from this PC by a new portable copy", () =>
            {
                // What this PC has in the registry goes into a new portable copy's settings file.
                Settings.Theme = Settings.Theme; // so there's one to bring
                var copy = Path.Combine(_temp, "Portable copy");
                Portable.BringIn(Path.Combine(_temp, "no files"), copy, Settings.KeyPath); // the self-test's own key
                var brought = File.Exists(Path.Combine(copy, "settings.txt")) ? File.ReadAllText(Path.Combine(copy, "settings.txt")) : string.Empty;
                Expect(brought.Contains("\tTheme\t"), "the settings came along: " + brought.Replace("\n", " | "));
                // In portable mode settings go to the file, not the registry.
                var before = Settings.Theme;
                Portable.UseForTests(Path.Combine(_temp, "Portable data"));
                try
                {
                    Settings.Theme = ThemeMode.Dark;
                    Expect(Settings.Theme == ThemeMode.Dark && File.ReadAllText(Portable.SettingsFile).Contains("\tTheme\tDark"), "kept in the Data folder");
                }
                finally { Portable.UseForTests(null); }
                Expect(Settings.Theme == before, "the registry's own setting untouched");
            });
            Step("Settings and About", () =>
            {
                var s = new SettingsWindow(_main);
                OffScreen(s);
                s.Show();
                Pump();
                Expect(s.ActualHeight <= SystemParameters.WorkArea.Height, "fits the screen");
                Screenshots.One(s, "Settings");
                s.Sections.ScrollToEnd();
                Pump();
                Screenshots.One(s, "Settings (end)");
                s.Close();
                ShowAndClose(About.Build(_main));
            });
            Step("Another PC's change comes in", () =>
            {
                var other = VaultStore.Open(path, Master, null);
                other.Data.Entries.Add(new Entry { Kind = EntryKind.Login, Title = "From the laptop", UserName = "me", Password = "Laptop-Pass-Word-1234" });
                other.Save();
                other.Dispose();
                WaitFor(() => _main.Store.Data.Live.Any(e => e.Title == "From the laptop"), 15, "the change from the other PC");
                Pump();
                Expect(_main.Shown.Any(e => e.Title == "From the laptop"), "shown in the list");
            });
            Step("Lock and unlock", () =>
            {
                _main.Lock();
                Pump();
                Expect(_main.PageName == "unlock" && _main.Store == null, "locked");
                _main.UnlockBox.Value = "not the password";
                _main.UnlockBox.FocusBox();
                RaiseEnter();
                WaitFor(() => _main.UnlockProblem.Text.Length > 0 && !_main.UnlockProblem.Text.EndsWith("…"), 30, "the wrong password refused");
                Screenshots.One(_main, "Unlock (wrong password)");
                _main.UnlockBox.Value = Master;
                RaiseEnter();
                WaitFor(() => _main.Store != null, 60, "unlocking");
                Expect(_main.Store.Data.Live.Count() == 6, "everything is there");
            });
            Step("A new master password", () =>
            {
                _main.Store.ChangePassword("Second-Master-Password-Pineapple", null, KdfCost.Quick);
                _main.Lock();
                Pump();
                _main.UnlockBox.Value = Master;
                RaiseEnter();
                WaitFor(() => _main.UnlockProblem.Text.Length > 0 && !_main.UnlockProblem.Text.EndsWith("…"), 30, "the old one refused");
                _main.UnlockBox.Value = "Second-Master-Password-Pineapple";
                RaiseEnter();
                WaitFor(() => _main.Store != null, 60, "unlocking with the new one");
            });
            Step("Forgot it: the emergency sheet", () =>
            {
                _main.Lock();
                _main.ShowEmergencyKey(path);
                Pump();
                _main.EmergencyBox.Text = EmergencyKey.Format(recovery).ToLowerInvariant().Replace("-", " ");
                Screenshots.One(_main, "Emergency key");
                _main.OpenWithEmergencyKey();
                Pump();
                Expect(_main.PageName == "newpassword", "asks for a new master password, not " + _main.PageName);
                _main.NewForm.Password.Value = "Third-Master-Password-Coconut";
                _main.NewForm.Repeat.Value = "Third-Master-Password-Coconut";
                Wait(_main.SetNewPassword(), 60, "saving the new password");
                Expect(_main.PageName == "list" && _main.Store.Data.Live.Count() == 6, "open again with everything");
                Expect(VaultStore.Open(path, "Third-Master-Password-Coconut", null).Data.Live.Count() == 6, "the new password opens the file");
            });
            Step("Typing into another window: the keys", () =>
            {
                Expect(Marshal.SizeOf(typeof(AutoType.Input)) == (IntPtr.Size == 8 ? 40 : 28), "the size Windows expects");
                var keys = AutoType.Keys("aé\tx\n");
                Expect(keys.Count == 10, "two key presses for each of 5 characters");
            });
            Step("Windows Hello is asked about safely", () =>
            {
                var t = Hello.IsAvailable();
                Wait(t, 20, "asking Windows");
                Note("Windows Hello set up on this PC: " + t.Result);
                Expect(!Hello.IsOn(path), "off until switched on");
            });
            Step("Locks itself", () =>
            {
                Expect(AutoLock.IdleFor() >= TimeSpan.Zero, "reads how long the PC hasn't been used");
            });
            Step("Dark theme", () =>
            {
                ThemeManager.Apply(ThemeMode.Dark);
                _main.ShowList("all");
                Pump();
                Screenshots.One(_main, "List (dark)");
                ThemeManager.Apply(ThemeMode.Light);
            });
            foreach (var code in new[] { "ml", "ta", "ar" })
            {
                Step("Language " + code, () =>
                {
                    LangUi.Use(code);
                    var w = new MainWindow { Width = 1180, Height = 760 };
                    OffScreen(w);
                    w.Show();
                    w.Unlocked(VaultStore.Open(path, "Third-Master-Password-Coconut", null));
                    Pump();
                    Thread.Sleep(300);
                    Pump();
                    Screenshots.One(w, "List " + code);
                    w.Close();
                    LangUi.Use("en");
                });
            }
            Step("Close", () =>
            {
                _main.Close();
                Pump();
                Expect(_main.Store == null, "locked when closing");
            });

            _log.AppendLine(Errors.Count == 0 ? "SELF-TEST PASSED" : $"SELF-TEST FAILED ({Errors.Count})");
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(AppInfo.ExePath) ?? ".", "self-test.log"), _log.ToString()); }
            catch { /* read-only folder */ }
            SettingsStore.DeleteKey(Settings.KeyPath);
            try { Directory.Delete(_temp, true); }
            catch { /* ignore */ }
            return Errors.Count == 0 ? 0 : 1;
        }

        // ================================================================== helpers

        /// <summary>Adds an item through the real editor, filling its boxes.</summary>
        private static void Add(EntryKind kind, params (string Field, string Value)[] values)
        {
            _main.ShowEditor = editor => Fill(editor, values);
            _main.NewEntry(kind);
            Pump();
        }

        /// <summary>Shows the editor, types into its boxes, and saves.</summary>
        private static bool Fill(EntryEditor editor, params (string Field, string Value)[] values)
        {
            OffScreen(editor);
            editor.Show();
            Pump();
            foreach (var (field, value) in values)
            {
                if (field == Entry.PasswordField) editor.PasswordBox.Value = value;
                else if (field == Entry.FolderField) FindAll<ComboBox>(editor).Single().Text = value;
                else editor.Boxes[field].Text = value;
            }
            Pump();
            Screenshots.One(editor, editor.Title);
            editor.SaveNow();
            Pump();
            if (editor.IsVisible) editor.Close();
            return editor.Saved;
        }

        private static void RaiseEnter()
        {
            _main.UnlockBox.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(_main), 0, System.Windows.Input.Key.Enter)
            { RoutedEvent = UIElement.KeyDownEvent });
            Pump();
        }

        private static string Hex(byte[] b) => string.Concat(b.Select(x => x.ToString("x2")));

        private static bool FindText(DependencyObject root, Func<string, bool> test) =>
            FindAll<TextBlock>(root).Any(t => t.Text != null && test(t.Text));

        /// <summary>Every element of a kind in a window, as drawn.</summary>
        private static List<T> FindAll<T>(DependencyObject root) where T : DependencyObject
        {
            var found = new List<T>();
            void Walk(DependencyObject d)
            {
                if (d is T t) found.Add(t);
                var n = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(d) : 0;
                for (var i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i));
            }
            Walk(root);
            return found;
        }

        /// <summary>Runs one step, writing to the log whether it passed.</summary>
        private static void Step(string name, Action action)
        {
            var before = Errors.Count;
            var started = DateTime.UtcNow;
            try
            {
                action();
                Pump();
                Screenshots.All(name);
                if (Errors.Count > before) throw new Exception(string.Join(" | ", Errors.Skip(before)));
                _log.AppendLine($"ok    {name} ({(DateTime.UtcNow - started).TotalSeconds:0.0}s)");
            }
            catch (Exception ex)
            {
                if (Errors.Count == before) Errors.Add(name + ": " + ex.Message);
                _log.AppendLine("FAIL  " + name + ": " + ex);
            }
        }

        private static void Note(string text) => _log.AppendLine("      " + text);

        private static void Expect(bool condition, string what)
        {
            if (!condition) throw new Exception("expected " + what);
        }

        private static void WaitFor(Func<bool> condition, int seconds, string what)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (!condition())
            {
                if (DateTime.UtcNow > until) throw new Exception("timed out waiting for " + what);
                Pump();
                Thread.Sleep(50);
            }
        }

        private static void Wait(Task task, int seconds, string what)
        {
            WaitFor(() => task.IsCompleted, seconds, what);
            if (task.IsFaulted) throw task.Exception.InnerException ?? task.Exception;
        }

        private static void Pump()
        {
            foreach (Window w in Application.Current.Windows) w.UpdateLayout();
            Application.Current.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            Thread.Sleep(20);
            Application.Current.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        }

        private static void OffScreen(Window w)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.WindowState = WindowState.Normal;
            w.Left = -20000;
            w.Top = -20000;
            w.ShowActivated = false;
            w.ShowInTaskbar = false;
        }

        private static void ShowAndClose(Window w)
        {
            OffScreen(w);
            w.Show();
            Pump();
            Screenshots.One(w, w.Title);
            w.Close();
        }
    }
}
