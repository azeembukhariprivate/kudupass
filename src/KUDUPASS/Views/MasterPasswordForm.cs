// Choosing a master password (a new file, a new password, after using the emergency sheet): typed twice, a strength
// line, "Make one for me" (five random words), and an optional key file.
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Kudupass.Controls;
using Kudupass.Core;

namespace Kudupass.Views
{
    /// <summary>The master password and key file boxes.</summary>
    public sealed class MasterPasswordForm : StackPanel
    {
        private readonly Window _owner;
        public SecretBox Password { get; } = new SecretBox("Master password");
        public SecretBox Repeat { get; } = new SecretBox("Master password again");
        private readonly TextBlock _strength = Ui.Subtle(string.Empty, 12, true);
        private readonly CheckBox _useKeyFile = new CheckBox { Content = "Also need a key file to open it (for extra safety)" };
        private readonly TextBlock _keyFileName = Ui.Subtle(string.Empty, 12, false);
        private readonly StackPanel _keyFileRow;
        /// <summary>The key file chosen (when ticked).</summary>
        private string _keyFile;

        /// <summary>Raised when Enter is pressed in the second box.</summary>
        public event EventHandler Entered;

        public MasterPasswordForm(Window owner, bool offerKeyFile = true)
        {
            _owner = owner;
            Children.Add(Ui.Text("Master password", 12.5, bold: true));
            Children.Add(Password.Margin(0, 6, 0, 0));
            Children.Add(_strength.Margin(0, 6, 0, 0));
            Children.Add(Ui.Text("Type it again", 12.5, bold: true).Margin(0, 12, 0, 0));
            Children.Add(Repeat.Margin(0, 6, 0, 0));
            var make = Ui.Link("Make one for me (five random words)", (s, e) =>
            {
                var p = Generator.Make(new GeneratorOptions { Words = true, WordCount = 5, CapitalWords = true, AddNumber = true });
                Password.Value = p;
                Repeat.Value = p;
                Password.Show = true;
            });
            Children.Add(make.Margin(0, 8, 0, 0));
            ((FrameworkElement)Children[Children.Count - 1]).HorizontalAlignment = HorizontalAlignment.Left;
            Children.Add(Ui.Subtle("It's the one password to remember, and it can't be looked up anywhere: not even KUDUPASS can open the file without it (or the emergency sheet). Four or more random words are strong and easy to remember.", 12).Margin(0, 8, 0, 0));

            _keyFileRow = Ui.Row(
                Ui.Small(Ui.Button("Choose a file…", "IconFile", "SecondaryButton", (s, e) => PickKeyFile())),
                Ui.Small(Ui.Button("Make a new key file…", "IconPlus", "SecondaryButton", (s, e) => MakeKeyFile())).Margin(8, 0, 0, 0),
                _keyFileName.Margin(10, 0, 0, 0));
            _keyFileRow.Visibility = Visibility.Collapsed;
            if (offerKeyFile)
            {
                Children.Add(_useKeyFile.Margin(0, 14, 0, 0));
                Children.Add(_keyFileRow.Margin(26, 8, 0, 0));
                Children.Add(Ui.Subtle("A key file is any file that never changes, such as one on a USB stick. Without it the file can't be opened, so keep a copy of it somewhere safe.", 12).Margin(26, 6, 0, 0));
                ((FrameworkElement)Children[Children.Count - 1]).Visibility = Visibility.Collapsed;
                var note = (FrameworkElement)Children[Children.Count - 1];
                _useKeyFile.Click += (s, e) =>
                {
                    _keyFileRow.Visibility = note.Visibility = _useKeyFile.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                };
            }
            Password.Changed += (s, e) => ShowStrength();
            Repeat.Entered += (s, e) => Entered?.Invoke(this, EventArgs.Empty);
            Password.Entered += (s, e) => Repeat.FocusBox();
            ShowStrength();
        }

        private void ShowStrength()
        {
            var p = Password.Value;
            if (p.Length == 0)
            {
                _strength.Text = Lang.T("At least {0} characters.", Strength.MasterMinLength);
                _strength.Res(TextBlock.ForegroundProperty, "SubtleText");
                return;
            }
            var level = Strength.Level(p);
            _strength.Text = Lang.T("Strength: {0}", Lang.T(Strength.Words(level)));
            _strength.Res(TextBlock.ForegroundProperty, level <= StrengthLevel.Weak ? "BadText" : level == StrengthLevel.Fair ? "WarnText" : "OkText");
        }

        private void PickKeyFile()
        {
            var f = Dialogs.PickFile(_owner, "Choose the key file", "All files|*.*");
            if (f == null) return;
            if (f.EndsWith(VaultFile.Extension, StringComparison.OrdinalIgnoreCase))
            {
                Dialogs.Error(_owner, Lang.T("A password file can't be its own key file: it changes each time it's saved. Choose a file that never changes."));
                return;
            }
            SetKeyFile(f);
        }

        private void MakeKeyFile()
        {
            var f = Dialogs.SaveFile(_owner, "Make a new key file", "KUDUPASS key.key", "Key files|*.key|All files|*.*");
            if (f == null) return;
            File.WriteAllBytes(f, Sodium.Random(64));
            SetKeyFile(f);
        }

        /// <summary>Uses this key file (the self-test sets it directly).</summary>
        public void SetKeyFile(string path)
        {
            _keyFile = path;
            _useKeyFile.IsChecked = true;
            _keyFileName.Text = Path.GetFileName(path);
        }

        /// <summary>
        /// What's wrong (said to the user), or null when the boxes are fine. <paramref name="keyFile"/> is the key file's
        /// bytes, or null when none was asked for.
        /// </summary>
        public string Problem(out byte[] keyFile)
        {
            keyFile = null;
            var problem = Strength.MasterProblem(Password.Value);
            if (problem != null) return Lang.T(problem);
            if (Password.Value != Repeat.Value) return Lang.T("The two passwords aren't the same.");
            if (_useKeyFile.IsChecked == true)
            {
                if (_keyFile == null) return Lang.T("Choose the key file, or untick it.");
                try
                {
                    keyFile = VaultFile.ReadKeyFile(_keyFile);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
                {
                    return Lang.T("Couldn't read the key file: {0}", ex.Message);
                }
            }
            return null;
        }

        /// <summary>Empties the boxes.</summary>
        public void Clear()
        {
            Password.Clear();
            Repeat.Clear();
        }
    }
}
