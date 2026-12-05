// The emergency sheet: the key that opens the password file when the master password is forgotten, shown once and
// printed (or written down) and kept somewhere safe.
using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kudupass.Controls;
using Kudupass.Core;

namespace Kudupass.Views
{
    /// <summary>Shows and prints the emergency sheet.</summary>
    public static class EmergencySheet
    {
        private const string MonoFont = nameof(MonoFont), UiFont = nameof(UiFont);
        /// <summary>The page: the key, what it's for, Print, and "I've kept it" before going on.</summary>
        public static UIElement Page(Window owner, string path, byte[] key, string heading, Action done)
        {
            var text = EmergencyKey.Format(key);
            var panel = new StackPanel { MaxWidth = 640, Margin = new Thickness(28, 26, 28, 26), HorizontalAlignment = HorizontalAlignment.Center };
            panel.Children.Add(Ui.Heading(heading, 22));
            panel.Children.Add(Ui.Subtle("If you ever forget the master password, this key opens the file instead. Nobody else has it, not even KUDUPASS: print it or write it down now and keep it somewhere safe, like with your passport.", 13).Margin(0, 8, 0, 16));
            var keyText = new TextBlock { Text = Lines(text), FontSize = 20, TextWrapping = TextWrapping.Wrap, LineHeight = 32, TextAlignment = TextAlignment.Center }
                .Res(TextBlock.FontFamilyProperty, "MonoFont");
            panel.Children.Add(Ui.Card(Ui.Column(
                Ui.Subtle(Lang.T("For the password file: {0}", Path.GetFileName(path)), 12, false),
                keyText.Margin(0, 12, 0, 6)), 22));
            panel.Children.Add(Ui.Banner("IconWarn", Ui.Subtle("Anyone with this key and your password file can open it, so keep it out of sight. Don't save it in a file on this PC or take a photo of it.", 12.5),
                "WarnBg", "WarnText").Margin(0, 14, 0, 0));
            var print = Ui.Button("Print the sheet", "IconPrint", "SecondaryButton", (s, e) => Print(owner, path, text));
            var kept = new CheckBox { Content = "I've printed it or written it down, and kept it somewhere safe" };
            var go = Ui.Button("Continue", null, "PrimaryButton", (s, e) => done());
            go.IsEnabled = false;
            kept.Click += (s, e) => go.IsEnabled = kept.IsChecked == true;
            panel.Children.Add(Ui.Row(print).Margin(0, 16, 0, 0));
            panel.Children.Add(kept.Margin(0, 16, 0, 0));
            panel.Children.Add(go.Margin(0, 14, 0, 0));
            go.HorizontalAlignment = HorizontalAlignment.Left;
            return new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        }

        /// <summary>The key in lines of four groups.</summary>
        private static string Lines(string text)
        {
            var groups = text.Split('-');
            var lines = new System.Collections.Generic.List<string>();
            for (var i = 0; i < groups.Length; i += 4)
                lines.Add(string.Join("  ", groups, i, Math.Min(4, groups.Length - i)));
            return string.Join("\n", lines);
        }

        /// <summary>Prints the sheet (on paper, or to PDF with "Microsoft Print to PDF").</summary>
        public static void Print(Window owner, string path, string text)
        {
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true) return;
            var sheet = Sheet(path, text, dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
            dialog.PrintVisual(sheet, "KUDUPASS emergency sheet");
        }

        /// <summary>The printed page (black on white, whatever the theme).</summary>
        public static FrameworkElement Sheet(string path, string text, double width, double height)
        {
            var page = new StackPanel { Margin = new Thickness(60, 60, 60, 40) };
            TextBlock T(string s, double size, bool bold = false, bool mono = false) =>
                new TextBlock
                {
                    Text = s, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black,
                    FontFamily = (FontFamily)Application.Current.FindResource(mono ? MonoFont : UiFont), Margin = new Thickness(0, 0, 0, 10)
                };
            page.Children.Add(T(Lang.T("KUDUPASS emergency sheet"), 26, true));
            page.Children.Add(T(Lang.T("For the password file: {0}", Path.GetFileName(path)), 14));
            page.Children.Add(T(Lang.T("Made on {0}", DateTime.Now.ToString("D", CultureInfo.CurrentCulture)), 14));
            page.Children.Add(new Border
            {
                BorderBrush = Brushes.Black, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8), Padding = new Thickness(24),
                Margin = new Thickness(0, 16, 0, 24), Child = T(Lines(text), 22, true, true)
            });
            page.Children.Add(T(Lang.T("If you forget your master password"), 16, true));
            page.Children.Add(T(Lang.T("Open KUDUPASS, choose “Forgot it? Use the emergency sheet”, and type the key above. Then choose a new master password."), 13));
            page.Children.Add(T(Lang.T("Keep this sheet safe"), 16, true));
            page.Children.Add(T(Lang.T("Anyone with this sheet and your password file can open it. Keep it somewhere safe and private, like with your passport. Making a new sheet in KUDUPASS's Settings stops this one working."), 13));
            var border = new Border { Background = Brushes.White, Width = width, Height = height, Child = page };
            border.Measure(new Size(width, height));
            border.Arrange(new Rect(0, 0, width, height));
            border.UpdateLayout();
            return border;
        }
    }
}
