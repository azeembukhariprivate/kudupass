// A box for a password: dots, with an eye button to show what was typed.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Kudupass.Controls;

namespace Kudupass.Views
{
    /// <summary>A password box that can show what's in it.</summary>
    public sealed class SecretBox : Grid
    {
        private readonly PasswordBox _hidden = new PasswordBox { MinHeight = 36, VerticalContentAlignment = VerticalAlignment.Center };
        private readonly TextBox _shown = new TextBox { MinHeight = 36, VerticalContentAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        private readonly Button _eye;
        private bool _syncing;

        /// <summary>Raised when what's typed changes.</summary>
        public event EventHandler Changed;
        /// <summary>Raised when Enter is pressed in it.</summary>
        public event EventHandler Entered;

        public SecretBox(string name = null)
        {
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _shown.Res(Control.FontFamilyProperty, "MonoFont");
            Children.Add(_hidden.At(0, 0));
            Children.Add(_shown.At(0, 0));
            _eye = Ui.Button(null, "IconEye", "GhostButton", (s, e) => Show = !Show).Tip("Show or hide");
            _eye.Focusable = false;
            Children.Add(_eye.Margin(4, 0, 0, 0).At(0, 1));
            if (name != null)
            {
                System.Windows.Automation.AutomationProperties.SetName(_hidden, name);
                System.Windows.Automation.AutomationProperties.SetName(_shown, name);
            }
            _hidden.PasswordChanged += (s, e) =>
            {
                if (_syncing) return;
                _syncing = true;
                _shown.Text = _hidden.Password;
                _syncing = false;
                Changed?.Invoke(this, EventArgs.Empty);
            };
            _shown.TextChanged += (s, e) =>
            {
                if (_syncing) return;
                _syncing = true;
                _hidden.Password = _shown.Text;
                _syncing = false;
                Changed?.Invoke(this, EventArgs.Empty);
            };
            KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Entered?.Invoke(this, EventArgs.Empty);
            };
        }

        /// <summary>What's typed.</summary>
        public string Value
        {
            get => _hidden.Password;
            set
            {
                _hidden.Password = value ?? string.Empty; // the other box follows
            }
        }

        /// <summary>True while the password is shown.</summary>
        public bool Show
        {
            get => _shown.Visibility == Visibility.Visible;
            set
            {
                _shown.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                _hidden.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
                FocusBox();
            }
        }

        /// <summary>Puts the cursor in the box.</summary>
        public void FocusBox()
        {
            if (Show)
            {
                _shown.Focus();
                _shown.CaretIndex = _shown.Text.Length;
            }
            else _hidden.Focus();
        }

        /// <summary>Empties it.</summary>
        public void Clear() => Value = string.Empty;
    }
}
