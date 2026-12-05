// Adding or changing a login, card or note.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Kudupass.Controls;
using Kudupass.Core;

namespace Kudupass.Views
{
    /// <summary>The editor: the item's boxes, with the password maker for passwords.</summary>
    public sealed class EntryEditor : Window
    {
        private readonly Entry _e;
        private readonly TextBlock _problem = Ui.Text(string.Empty, 12.5, "BadText", wrap: true);

        /// <summary>The boxes by field (for the self-test).</summary>
        public System.Collections.Generic.Dictionary<string, TextBox> Boxes { get; } = new System.Collections.Generic.Dictionary<string, TextBox>();
        /// <summary>The password box (for the self-test).</summary>
        public SecretBox PasswordBox { get; private set; }
        /// <summary>Saves (for the self-test; the Save button does the same).</summary>
        public Action SaveNow { get; private set; }
        /// <summary>True once saved.</summary>
        public bool Saved { get; private set; }

        public EntryEditor(Window owner, Entry e, VaultData data, bool isNew)
        {
            _e = e;
            Width = 560;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            var kind = e.Kind == EntryKind.Card ? Lang.T("card") : e.Kind == EntryKind.Note ? Lang.T("note") : Lang.T("login");
            Dialogs.Prepare(this, isNew ? Lang.T("New {0}", kind) : Lang.T("Change {0}", kind), owner);
            MaxHeight = SystemParameters.WorkArea.Height - 24;

            var p = new StackPanel { Margin = new Thickness(26, 22, 26, 8) };
            p.Children.Add(Ui.Heading(Title, 20).Margin(0, 0, 0, 14));
            Box(p, Entry.TitleField, e.Kind == EntryKind.Login ? "Name (such as the website's name)" : "Name");
            if (e.Kind == EntryKind.Login)
            {
                Box(p, Entry.UserField, "User name or email");
                p.Children.Add(Label("Password"));
                PasswordBox = new SecretBox("Password") { Value = e.Password };
                PasswordBox.Show = isNew;
                var strength = Ui.Subtle(string.Empty, 12, false);
                void ShowStrength()
                {
                    var v = PasswordBox.Value;
                    strength.Text = v.Length == 0 ? string.Empty : Lang.T("Strength: {0}", Lang.T(Strength.Words(Strength.Level(v))));
                }
                PasswordBox.Changed += (s, a) => ShowStrength();
                ShowStrength();
                var make = Ui.Button(null, "IconDice", "SecondaryButton", (s, a) =>
                {
                    var g = new GeneratorWindow(this, PasswordBox.Value);
                    if (g.ShowDialog() == true)
                    {
                        PasswordBox.Value = g.Chosen;
                        PasswordBox.Show = true;
                    }
                }).Tip("Make a strong password");
                var row = Ui.Columns(Ui.Star(), Ui.Auto);
                row.Children.Add(PasswordBox.At(0, 0));
                row.Children.Add(make.Margin(8, 0, 0, 0).At(0, 1));
                p.Children.Add(row.Margin(0, 6, 0, 0));
                p.Children.Add(strength.Margin(0, 4, 0, 4));
                if (isNew && e.Password.Length == 0) PasswordBox.Value = Generator.Make(Settings.Generator);
                Box(p, Entry.UrlField, "Website");
                Box(p, Entry.CodeField, "Sign-in code key (optional)");
                p.Children.Add(Ui.Subtle("For two-step sign-in: the setup key the website shows (or its otpauth:// link) when you choose an authenticator app. KUDUPASS then shows the 6-digit codes.", 11.5).Margin(0, 4, 0, 0));
            }
            else if (e.Kind == EntryKind.Card)
            {
                Box(p, Entry.CardNameField, "Name on card");
                Box(p, Entry.CardNumberField, "Card number");
                var g = Ui.Columns(Ui.Star(), Ui.Px(12), Ui.Star(), Ui.Px(12), Ui.Star());
                g.Children.Add(Ui.Column(Label("Expires (MM/YY)"), BoxOnly(Entry.CardExpiryField)).At(0, 0));
                g.Children.Add(Ui.Column(Label("Security code"), BoxOnly(Entry.CardCodeField)).At(0, 2));
                g.Children.Add(Ui.Column(Label("PIN"), BoxOnly(Entry.CardPinField)).At(0, 4));
                p.Children.Add(g);
            }

            p.Children.Add(Label(e.Kind == EntryKind.Note ? "Note" : "Notes"));
            var notes = new TextBox { Text = e.Notes, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = e.Kind == EntryKind.Note ? 180 : 70, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top };
            Boxes[Entry.NotesField] = notes;
            p.Children.Add(notes.Margin(0, 6, 0, 0));

            p.Children.Add(Label("Folder (optional)"));
            var folder = new ComboBox { IsEditable = true, Text = e.Folder, MinHeight = 36 };
            foreach (var f in data.Live.Select(x => x.Folder).Where(f => f.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase))
                folder.Items.Add(f);
            folder.Text = e.Folder;
            p.Children.Add(folder.Margin(0, 6, 0, 0));
            var favourite = new CheckBox { Content = "Favourite (shown first)", IsChecked = e.Favourite };
            p.Children.Add(favourite.Margin(0, 12, 0, 0));
            p.Children.Add(_problem.Margin(0, 8, 0, 0));

            var save = Ui.Button("Save", null, "PrimaryButton");
            var cancel = Ui.Button("Cancel");
            save.IsDefault = e.Kind != EntryKind.Note;
            cancel.IsCancel = true;
            void Save()
            {
                foreach (var b in Boxes) e.Set(b.Key, b.Key == Entry.NotesField ? b.Value.Text.TrimEnd() : b.Value.Text.Trim());
                if (PasswordBox != null) e.Password = PasswordBox.Value;
                e.Folder = (folder.Text ?? string.Empty).Trim();
                e.Favourite = favourite.IsChecked == true;
                if (e.Kind == EntryKind.Login && e.CodeKey.Length > 0 && SignInCodes.Parse(e.CodeKey) == null)
                {
                    _problem.Text = Lang.T("That sign-in code key isn't one KUDUPASS can read. Copy the setup key the website shows, or leave it empty.");
                    return;
                }
                if (e.Shown.Length == 0 && e.Notes.Length == 0 && e.Password.Length == 0)
                {
                    _problem.Text = Lang.T("Give it a name first.");
                    return;
                }
                Saved = true;
                try { DialogResult = true; }
                catch (InvalidOperationException) { Close(); } // shown by the self-test, not as a dialog
            }
            SaveNow = Save;
            save.Click += (s, a) => Save();

            var foot = Ui.Row(cancel, save.Margin(8, 0, 0, 0));
            foot.HorizontalAlignment = HorizontalAlignment.Right;
            foot.Margin = new Thickness(26, 12, 26, 20);
            var page = new Grid();
            page.RowDefinitions.Add(new RowDefinition());
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.Children.Add(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }.At(0));
            page.Children.Add(foot.At(1));
            Content = page;
            Loaded += (s, a) => Boxes[Entry.TitleField].Focus();
            Closed += (s, a) => PasswordBox?.Clear();
        }

        private static TextBlock Label(string text) => (TextBlock)Ui.Text(text, 12.5, bold: true).Margin(0, 12, 0, 0);

        private TextBox BoxOnly(string field)
        {
            var box = new TextBox { Text = _e.Get(field), MinHeight = 36, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
            Boxes[field] = box;
            return box;
        }

        private void Box(Panel p, string field, string label)
        {
            p.Children.Add(Label(label));
            var box = BoxOnly(field);
            System.Windows.Automation.AutomationProperties.SetName(box, label);
            p.Children.Add(box);
        }
    }
}
