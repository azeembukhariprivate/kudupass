// The password maker: random characters or random words, with how strong the result is.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Kudupass.Controls;
using Kudupass.Core;

namespace Kudupass.Views
{
    /// <summary>Makes a password; "Use this" gives it back to the editor, else it can be copied.</summary>
    public sealed class GeneratorWindow : Window
    {
        private readonly GeneratorOptions _o = Settings.Generator;
        private readonly TextBox _result = new TextBox { IsReadOnly = true, FontSize = 17, MinHeight = 44, VerticalContentAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _strength = Ui.Subtle(string.Empty, 12, false);
        private readonly StackPanel _charOptions = new StackPanel();
        private readonly StackPanel _wordOptions = new StackPanel();

        /// <summary>The password made (when "Use this" was pressed).</summary>
        public string Chosen { get; private set; }
        /// <summary>The options (for the self-test).</summary>
        public GeneratorOptions Options => _o;
        /// <summary>The password shown (for the self-test).</summary>
        public string Made => _result.Text;
        /// <summary>Makes another (for the self-test).</summary>
        public void MakeAnother() => Make();
        /// <summary>Chooses words, as a click on its chip does (for the self-test).</summary>
        public void ChooseWords() => _words.IsChecked = true;
        private RadioButton _words;

        public GeneratorWindow(Window owner, string current)
        {
            Width = 540;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Dialogs.Prepare(this, Lang.T("Password maker"), owner);
            var forEditor = owner is EntryEditor;
            _result.Res(Control.FontFamilyProperty, "MonoFont");

            var p = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
            p.Children.Add(Ui.Heading("Password maker", 20).Margin(0, 0, 0, 14));
            var again = Ui.Button(null, "IconRefresh", "SecondaryButton", (s, e) => Make()).Tip("Make another");
            var copy = Ui.Button(null, "IconCopy", "SecondaryButton", (s, e) =>
            {
                SecretClipboard.ClearAfter = TimeSpan.FromSeconds(Math.Max(5, Settings.ClipboardSeconds));
                SecretClipboard.Copy(_result.Text);
                _strength.Text = Lang.T("Copied. It's taken off the clipboard in {0} seconds.", Settings.ClipboardSeconds);
            }).Tip("Copy");
            var row = Ui.Columns(Ui.Star(), Ui.Auto, Ui.Auto);
            row.Children.Add(_result.At(0, 0));
            row.Children.Add(again.Margin(8, 0, 0, 0).At(0, 1));
            row.Children.Add(copy.Margin(6, 0, 0, 0).At(0, 2));
            p.Children.Add(row);
            p.Children.Add(_strength.Margin(0, 6, 0, 14));

            var kinds = new WrapPanel();
            var chars = new RadioButton { Content = "Letters, numbers and symbols", GroupName = "kind", IsChecked = !_o.Words }.Styled("ChipRadio");
            var words = new RadioButton { Content = "Words (easy to type)", GroupName = "kind", IsChecked = _o.Words }.Styled("ChipRadio");
            chars.Checked += (s, e) => { _o.Words = false; Make(); };
            words.Checked += (s, e) => { _o.Words = true; Make(); };
            kinds.Children.Add(chars);
            kinds.Children.Add(words);
            _words = words;
            p.Children.Add(kinds);

            _charOptions.Children.Add(SliderRow("Length", Generator.MinLength, 64, _o.Length, v => _o.Length = v));
            _charOptions.Children.Add(Tick("Small letters (a-z)", _o.Lower, v => _o.Lower = v));
            _charOptions.Children.Add(Tick("Capital letters (A-Z)", _o.Upper, v => _o.Upper = v));
            _charOptions.Children.Add(Tick("Numbers (0-9)", _o.Digits, v => _o.Digits = v));
            _charOptions.Children.Add(Tick("Symbols (!@#…)", _o.Symbols, v => _o.Symbols = v));
            _charOptions.Children.Add(Tick("Leave out look-alikes (l, I, 1, O, 0)", _o.NoLookAlikes, v => _o.NoLookAlikes = v));
            _wordOptions.Children.Add(SliderRow("Words", Generator.MinWords, Generator.MaxWords, _o.WordCount, v => _o.WordCount = v));
            _wordOptions.Children.Add(Tick("Capital first letters", _o.CapitalWords, v => _o.CapitalWords = v));
            _wordOptions.Children.Add(Tick("Add a number", _o.AddNumber, v => _o.AddNumber = v));
            p.Children.Add(_charOptions.Margin(0, 6, 0, 0));
            p.Children.Add(_wordOptions.Margin(0, 6, 0, 0));

            var buttons = Ui.Row();
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            var close = Ui.Button(forEditor ? "Cancel" : "Close");
            close.IsCancel = true;
            close.Click += (s, e) => Close();
            buttons.Children.Add(close);
            if (forEditor)
            {
                var use = Ui.Button("Use this", null, "PrimaryButton", (s, e) =>
                {
                    Chosen = _result.Text;
                    DialogResult = true;
                });
                use.IsDefault = true;
                buttons.Children.Add(use.Margin(8, 0, 0, 0));
            }
            p.Children.Add(buttons.Margin(0, 18, 0, 0));
            Content = p;
            Make();
        }

        private void Make()
        {
            if (!_o.Words && !_o.Lower && !_o.Upper && !_o.Digits && !_o.Symbols) _o.Lower = true;
            _charOptions.Visibility = _o.Words ? Visibility.Collapsed : Visibility.Visible;
            _wordOptions.Visibility = _o.Words ? Visibility.Visible : Visibility.Collapsed;
            _result.Text = Generator.Make(_o);
            var bits = Generator.Bits(_o);
            _strength.Text = Lang.T("Strength: {0}", Lang.T(Strength.Words(Strength.LevelOf(bits))));
            Settings.Generator = _o;
        }

        private UIElement Tick(string text, bool value, Action<bool> set)
        {
            var c = new CheckBox { Content = text, IsChecked = value, Margin = new Thickness(0, 6, 0, 0) };
            c.Click += (s, e) =>
            {
                set(c.IsChecked == true);
                Make();
            };
            return c;
        }

        private UIElement SliderRow(string label, int min, int max, int value, Action<int> set)
        {
            var g = Ui.Columns(Ui.Px(70), Ui.Star(), Ui.Px(40));
            g.Children.Add(Ui.Text(label, 12.5).At(0, 0));
            var number = Ui.Text(value.ToString(CultureInfo.CurrentCulture), 13, bold: true);
            var slider = new Slider { Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, value)), IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(slider, label);
            slider.ValueChanged += (s, e) =>
            {
                var v = (int)slider.Value;
                number.Text = v.ToString(CultureInfo.CurrentCulture);
                set(v);
                Make();
            };
            g.Children.Add(slider.Margin(8, 0, 8, 0).At(0, 1));
            g.Children.Add(number.At(0, 2));
            return g.Margin(0, 6, 0, 4);
        }
    }
}
