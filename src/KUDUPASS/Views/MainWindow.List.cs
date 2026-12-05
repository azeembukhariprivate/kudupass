// The unlocked page: kinds and folders on the left, the list (with search) in the middle, and the item chosen on the
// right, with copy buttons, its sign-in code, typing it in, and editing.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Kudupass.Controls;
using Kudupass.Core;

namespace Kudupass.Views
{
    /// <summary>A row in the list (drawn from a template, so its texts are the user's own, never translated).</summary>
    public sealed class EntryRow
    {
        public Entry Entry { get; set; }
        public string Title { get; set; }
        public string Sub { get; set; }
        public Geometry Icon { get; set; }
        public Visibility Star { get; set; }
    }

    public sealed partial class MainWindow
    {
        /// <summary>The start of a folder's view name.</summary>
        internal const string FolderView = nameof(FolderView);
        /// <summary>The list in the middle.</summary>
        private readonly ListBox _list = new ListBox { BorderThickness = new Thickness(0) };
        /// <summary>The search box.</summary>
        private readonly TextBox _search = new TextBox { MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center };
        /// <summary>The left side (kinds and folders).</summary>
        private readonly StackPanel _nav = new StackPanel { Margin = new Thickness(10, 12, 10, 12) };
        /// <summary>The right side.</summary>
        private readonly ContentControl _detailsHost = new ContentControl { Focusable = false };
        /// <summary>The middle and right, or the password check across both.</summary>
        private readonly ContentControl _work = new ContentControl { Focusable = false };
        /// <summary>The line at the bottom.</summary>
        private readonly TextBlock _status = Ui.Subtle(string.Empty, 12, false);
        private readonly DispatcherTimer _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        /// <summary>Updates the sign-in code shown.</summary>
        private readonly DispatcherTimer _codeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        /// <summary>The list page, made once.</summary>
        private Grid _listPage;
        /// <summary>The middle and right side.</summary>
        private Grid _listAndDetails;
        /// <summary>What's shown: all, favourites, login, card, note, deleted, check, or FolderView and its name.</summary>
        private string _view = "all";
        /// <summary>The item shown on the right.</summary>
        private Entry _details;
        /// <summary>True while the password is shown on the right.</summary>
        private bool _reveal;

        /// <summary>The item chosen (for the self-test and the keys).</summary>
        public Entry Selected => (_list.SelectedItem as EntryRow)?.Entry;
        /// <summary>The rows shown (for the self-test).</summary>
        public IEnumerable<Entry> Shown => (_list.ItemsSource as IEnumerable<EntryRow>)?.Select(r => r.Entry) ?? Enumerable.Empty<Entry>();
        /// <summary>The search box (for the self-test).</summary>
        public TextBox SearchBox => _search;

        /// <summary>Makes the list page once.</summary>
        private void MakeListPage()
        {
            _list.Styled("TableList");
            _list.ItemTemplate = RowTemplate();
            VirtualizingPanel.SetIsVirtualizing(_list, true);
            _list.SelectionChanged += (s, e) =>
            {
                _reveal = false;
                ShowDetails(Selected);
            };
            _list.MouseDoubleClick += (s, e) => { if (Selected != null && _view != "deleted") Edit(Selected); };
            _list.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && Selected != null) { CopySecret(Selected.Password, true); e.Handled = true; }
                else if (e.Key == Key.Delete && Selected != null) { MoveToDeleted(Selected); e.Handled = true; }
            };
            _search.TextChanged += (s, e) => RefreshList();
            _search.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Down && _list.Items.Count > 0)
                {
                    _list.SelectedIndex = Math.Max(0, _list.SelectedIndex);
                    (_list.ItemContainerGenerator.ContainerFromIndex(_list.SelectedIndex) as ListBoxItem)?.Focus();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape) _search.Clear();
            };
            System.Windows.Automation.AutomationProperties.SetName(_search, "Search");
            _statusTimer.Tick += (s, e) =>
            {
                _statusTimer.Stop();
                _status.Text = string.Empty;
            };
            _codeTimer.Tick += (s, e) => _onCodeTick?.Invoke();

            _listPage = Ui.Columns(Ui.Px(220), Ui.Star());
            var navScroll = new ScrollViewer { Content = _nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            _listPage.Children.Add(new Border { Child = navScroll, BorderThickness = new Thickness(0, 0, 1, 0) }
                .Res(Border.BackgroundProperty, "SurfaceAltBg").Res(Border.BorderBrushProperty, "BorderBrush").At(0, 0));

            _listAndDetails = Ui.Columns(Ui.Px(340), Ui.Star());
            var middle = new Grid();
            middle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            middle.RowDefinitions.Add(new RowDefinition());
            middle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var top = Ui.Columns(Ui.Star(), Ui.Auto);
            var searchGrid = new Grid();
            searchGrid.Children.Add(_search);
            var hint = Ui.Subtle("Search (Ctrl+F)", 12.5, false).Margin(10, 0, 0, 0);
            hint.IsHitTestVisible = false;
            _search.TextChanged += (s, e) => hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            searchGrid.Children.Add(hint);
            top.Children.Add(searchGrid.At(0, 0));
            var add = Ui.Button("New", "IconPlus", "PrimaryButton");
            add.Click += (s, e) => AddMenu(add).IsOpen = true;
            top.Children.Add(add.Margin(8, 0, 0, 0).At(0, 1));
            middle.Children.Add(top.Margin(12, 12, 12, 10).At(0));
            middle.Children.Add(_list.At(1));
            middle.Children.Add(new Border { Child = _status, Padding = new Thickness(12, 8, 12, 8), BorderThickness = new Thickness(0, 1, 0, 0) }
                .Res(Border.BorderBrushProperty, "BorderBrush").At(2));
            _listAndDetails.Children.Add(new Border { Child = middle, BorderThickness = new Thickness(0, 0, 1, 0) }
                .Res(Border.BackgroundProperty, "SurfaceBg").Res(Border.BorderBrushProperty, "BorderBrush").At(0, 0));
            _listAndDetails.Children.Add(_detailsHost.At(0, 1));
            _listPage.Children.Add(_work.At(0, 1));
        }

        /// <summary>The menu of new things to add.</summary>
        private ContextMenu AddMenu(UIElement at)
        {
            var menu = new ContextMenu { PlacementTarget = at, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            void Item(string text, string icon, Action click)
            {
                var item = new MenuItem { Header = text, Icon = Ui.Icon(icon, 14) };
                item.Click += (s, e) => click();
                menu.Items.Add(item);
            }
            Item("Login", "IconKey", () => NewEntry(EntryKind.Login));
            Item("Card", "IconCard", () => NewEntry(EntryKind.Card));
            Item("Note", "IconNote", () => NewEntry(EntryKind.Note));
            menu.Items.Add(new Separator());
            Item("Bring in passwords from another app…", "IconImport", () => SettingsWindow.ImportFrom(this));
            return menu;
        }

        /// <summary>Shows the list page.</summary>
        public void ShowList(string view = null)
        {
            if (_listPage == null) MakeListPage();
            if (view != null) _view = view;
            FillNav();
            if (_view == "check") _work.Content = new PasswordCheckView(this, _store);
            else
            {
                _work.Content = _listAndDetails;
                RefreshList();
            }
            var name = "list";
            if (_view == "check") name = "check";
            SetPage(_listPage, name);
        }

        /// <summary>The kinds and folders on the left.</summary>
        private void FillNav()
        {
            _nav.Children.Clear();
            var data = _store.Data;
            void Nav(string view, string icon, string text, int count)
            {
                var label = Ui.Columns(Ui.Auto, Ui.Star(), Ui.Auto);
                label.Children.Add(Ui.Icon(icon, 15).Margin(0, 0, 10, 0).At(0, 0));
                label.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }.At(0, 1));
                if (count >= 0) label.Children.Add(Ui.Subtle(count.ToString(CultureInfo.CurrentCulture), 12, false).Margin(8, 0, 0, 0).At(0, 2));
                var radio = new RadioButton { Content = label, GroupName = "nav", IsChecked = _view == view }.Styled("PresetRadio");
                System.Windows.Automation.AutomationProperties.SetName(radio, text);
                radio.Checked += (s, e) =>
                {
                    if (_view == view) return;
                    _view = view;
                    _details = null;
                    ShowList();
                };
                _nav.Children.Add(radio);
            }
            var live = data.Live.ToList();
            Nav("all", "IconList", Lang.T("All items"), live.Count);
            Nav("favourites", "IconStar", Lang.T("Favourites"), live.Count(e => e.Favourite));
            Nav("login", "IconKey", Lang.T("Logins"), live.Count(e => e.Kind == EntryKind.Login));
            Nav("card", "IconCard", Lang.T("Cards"), live.Count(e => e.Kind == EntryKind.Card));
            Nav("note", "IconNote", Lang.T("Notes"), live.Count(e => e.Kind == EntryKind.Note));
            _nav.Children.Add(Ui.Divider().Margin(6, 8, 6, 8));
            Nav("check", "IconShield", Lang.T("Password check"), PasswordCheck.Run(data, DateTime.UtcNow).Count);
            Nav("deleted", "IconTrash", Lang.T("Deleted"), data.Entries.Count(e => e.Deleted != null));
            var folders = live.Select(e => e.Folder).Where(f => f.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (folders.Count > 0)
            {
                _nav.Children.Add(Ui.Text("Folders", 11.5, "SubtleText", bold: true).Margin(10, 14, 0, 6));
                foreach (var f in folders)
                    Nav(FolderView + f, "IconFolder", f, live.Count(e => string.Equals(e.Folder, f, StringComparison.CurrentCultureIgnoreCase)));
            }
        }

        /// <summary>Fills the list again (after a change, a search, or another PC's changes).</summary>
        public void RefreshList()
        {
            if (_store == null || _listPage == null) return;
            if (PageName == "check")
            {
                FillNav();
                _work.Content = new PasswordCheckView(this, _store);
                return;
            }
            var keep = _details?.Id;
            var items = Filtered().ToList();
            _list.ItemsSource = items.Select(Row).ToList();
            var again = items.FindIndex(e => e.Id == keep);
            if (again >= 0) _list.SelectedIndex = again;
            else if (items.Count > 0) _list.SelectedIndex = 0;
            else ShowDetails(null);
            if (again >= 0) ShowDetails(items[again]);
        }

        /// <summary>What the view and the search show, in order.</summary>
        private IEnumerable<Entry> Filtered()
        {
            var data = _store.Data;
            IEnumerable<Entry> items = _view == "deleted" ? data.Entries.Where(e => e.Deleted != null) : data.Live;
            switch (_view)
            {
                case "favourites": items = items.Where(e => e.Favourite); break;
                case "login": items = items.Where(e => e.Kind == EntryKind.Login); break;
                case "card": items = items.Where(e => e.Kind == EntryKind.Card); break;
                case "note": items = items.Where(e => e.Kind == EntryKind.Note); break;
                default:
                    if (_view.StartsWith(FolderView, StringComparison.Ordinal))
                    {
                        var f = _view.Substring(FolderView.Length);
                        items = items.Where(e => string.Equals(e.Folder, f, StringComparison.CurrentCultureIgnoreCase));
                    }
                    break;
            }
            var words = _search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 0) items = items.Where(e => words.All(w => Matches(e, w)));
            return items.OrderByDescending(e => e.Favourite && _view != "deleted").ThenBy(e => e.Shown, StringComparer.CurrentCultureIgnoreCase);
        }

        /// <summary>True when the word is in the item's title, user name, website, folder or notes (never its password).</summary>
        public static bool Matches(Entry e, string word)
        {
            bool In(string s) => s.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0;
            return In(e.Title) || In(e.UserName) || In(e.Url) || In(e.Folder) || In(e.Notes) || In(e.Get(Entry.CardNameField));
        }

        private EntryRow Row(Entry e)
        {
            string sub;
            switch (e.Kind)
            {
                case EntryKind.Card:
                    var n = e.Get(Entry.CardNumberField).Replace(" ", string.Empty);
                    sub = n.Length >= 4 ? "•••• " + n.Substring(n.Length - 4) : e.Get(Entry.CardNameField);
                    break;
                case EntryKind.Note:
                    sub = (e.Notes.Split('\n').FirstOrDefault() ?? string.Empty).Trim();
                    break;
                default:
                    sub = e.UserName.Length > 0 ? e.UserName : Sites.Host(e.Url);
                    break;
            }
            return new EntryRow
            {
                Entry = e,
                Title = e.Shown.Length > 0 ? e.Shown : Lang.T("(no name)"),
                Sub = sub,
                Icon = (Geometry)FindResource(IconOf(e.Kind)),
                Star = e.Favourite ? Visibility.Visible : Visibility.Collapsed
            };
        }

        internal static string IconOf(EntryKind kind) => kind == EntryKind.Card ? "IconCard" : kind == EntryKind.Note ? "IconNote" : "IconKey";

        private static DataTemplate RowTemplate()
        {
            const string ns = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"";
            return (DataTemplate)XamlReader.Parse(
                "<DataTemplate " + ns + "><Grid Margin=\"12,8,12,8\"><Grid.ColumnDefinitions><ColumnDefinition Width=\"Auto\"/><ColumnDefinition/><ColumnDefinition Width=\"Auto\"/></Grid.ColumnDefinitions>" +
                "<Border Width=\"32\" Height=\"32\" CornerRadius=\"8\" Background=\"{DynamicResource ChipBg}\" Margin=\"0,0,12,0\"><Viewbox Width=\"16\" Height=\"16\"><Canvas Width=\"24\" Height=\"24\">" +
                "<Path Data=\"{Binding Icon}\" Stroke=\"{DynamicResource ChipText}\" StrokeThickness=\"1.8\" StrokeLineJoin=\"Round\" StrokeStartLineCap=\"Round\" StrokeEndLineCap=\"Round\"/></Canvas></Viewbox></Border>" +
                "<StackPanel Grid.Column=\"1\" VerticalAlignment=\"Center\"><TextBlock Text=\"{Binding Title}\" FontWeight=\"SemiBold\" TextTrimming=\"CharacterEllipsis\"/>" +
                "<TextBlock Text=\"{Binding Sub}\" FontSize=\"12\" Foreground=\"{DynamicResource SubtleText}\" TextTrimming=\"CharacterEllipsis\"/></StackPanel>" +
                "<Viewbox Grid.Column=\"2\" Width=\"13\" Height=\"13\" Visibility=\"{Binding Star}\" Margin=\"8,0,0,0\"><Canvas Width=\"24\" Height=\"24\">" +
                "<Path Data=\"{DynamicResource IconStar}\" Fill=\"{DynamicResource WarnText}\"/></Canvas></Viewbox></Grid></DataTemplate>");
        }

        // ================================================================== the item chosen

        private Action _onCodeTick;

        private void ShowDetails(Entry e)
        {
            _details = e;
            _codeTimer.Stop();
            _onCodeTick = null;
            if (_store == null)
            {
                _detailsHost.Content = null;
                return;
            }
            if (e == null)
            {
                var empty = _store.Data.Live.Any() || _view == "deleted"
                    ? Ui.Subtle(_view == "deleted" ? "Items moved to Deleted stay here for 30 days." : "Nothing matches.", 13)
                    : (UIElement)Ui.Column(
                        Ui.Heading("No passwords yet", 18),
                        Ui.Subtle("Add your first login with New, or bring in the passwords you have in your browser or another password app.", 13).Margin(0, 6, 0, 14),
                        Ui.Row(Ui.Button("New login", "IconPlus", "PrimaryButton", (s, a) => NewEntry(EntryKind.Login)),
                            Ui.Button("Bring in passwords…", "IconImport", "SecondaryButton", (s, a) => SettingsWindow.ImportFrom(this)).Margin(10, 0, 0, 0)));
                _detailsHost.Content = new Border { Child = empty, Margin = new Thickness(32, 32, 32, 32), MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left };
                return;
            }

            var p = new StackPanel { Margin = new Thickness(28, 22, 28, 28), MaxWidth = 680, HorizontalAlignment = HorizontalAlignment.Left };
            var head = Ui.Columns(Ui.Auto, Ui.Star(), Ui.Auto);
            var tile = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(10), Child = Ui.Icon(IconOf(e.Kind), 22) }
                .Res(Border.BackgroundProperty, "ChipBg");
            ((FrameworkElement)tile.Child).Res(TextBlock.ForegroundProperty, "ChipText");
            head.Children.Add(tile.Margin(0, 0, 14, 0).At(0, 0));
            var title = new TextBlock { Text = e.Shown.Length > 0 ? e.Shown : Lang.T("(no name)"), FontSize = 20, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            head.Children.Add(title.At(0, 1));
            if (e.Deleted == null)
            {
                var star = Ui.Button(null, "IconStar", "GhostButton", (s, a) =>
                {
                    e.Favourite = !e.Favourite;
                    e.Modified = DateTime.UtcNow;
                    Changed();
                }).Tip(e.Favourite ? "Take off Favourites" : "Add to Favourites");
                if (e.Favourite) star.Res(Control.ForegroundProperty, "WarnText");
                head.Children.Add(star.At(0, 2));
            }
            p.Children.Add(head.Margin(0, 0, 0, 18));

            var fields = new StackPanel();
            if (e.Kind == EntryKind.Login)
            {
                Field(fields, "User name", e.UserName, () => CopySecret(e.UserName, false));
                SecretField(fields, "Password", e.Password, () => CopySecret(e.Password, true), true);
                var key = SignInCodes.Parse(e.CodeKey);
                if (key != null)
                {
                    var code = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold }.Res(TextBlock.FontFamilyProperty, "MonoFont");
                    var left = Ui.Subtle(string.Empty, 12, false).Margin(10, 0, 0, 0);
                    left.VerticalAlignment = VerticalAlignment.Center;
                    _onCodeTick = () =>
                    {
                        var now = DateTimeOffset.UtcNow;
                        code.Text = SignInCodes.Show(SignInCodes.Code(key, now));
                        left.Text = Lang.T("{0} s", SignInCodes.SecondsLeft(key, now));
                    };
                    _onCodeTick();
                    _codeTimer.Start();
                    AddRow(fields, "Sign-in code", Ui.Row(code, left), Ui.Small(Ui.Button("Copy", "IconCopy", "SecondaryButton", (s, a) => CopySecret(SignInCodes.Code(key, DateTimeOffset.UtcNow), true))));
                }
                else if (e.CodeKey.Length > 0) Field(fields, "Sign-in code", Lang.T("The sign-in code key isn't one KUDUPASS can read."), null);
                if (e.Url.Length > 0)
                {
                    var open = Sites.OpenAddress(e.Url);
                    var link = open != null ? Ui.Link(e.Url, (s, a) => AppInfo.OpenUrl(open)) : (UIElement)Ui.Text(e.Url, 13, wrap: true);
                    AddRow(fields, "Website", link, Ui.Small(Ui.Button("Copy", "IconCopy", "SecondaryButton", (s, a) => CopySecret(e.Url, false))));
                }
            }
            else if (e.Kind == EntryKind.Card)
            {
                Field(fields, "Name on card", e.Get(Entry.CardNameField), () => CopySecret(e.Get(Entry.CardNameField), false));
                SecretField(fields, "Card number", e.Get(Entry.CardNumberField), () => CopySecret(e.Get(Entry.CardNumberField).Replace(" ", string.Empty), true), false);
                Field(fields, "Expires", e.Get(Entry.CardExpiryField), () => CopySecret(e.Get(Entry.CardExpiryField), false));
                SecretField(fields, "Security code", e.Get(Entry.CardCodeField), () => CopySecret(e.Get(Entry.CardCodeField), true), false);
                SecretField(fields, "PIN", e.Get(Entry.CardPinField), () => CopySecret(e.Get(Entry.CardPinField), true), false);
            }
            if (e.Folder.Length > 0) Field(fields, "Folder", e.Folder, null);
            if (e.Notes.Length > 0)
            {
                var notes = new TextBox { Text = e.Notes, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0) }
                    .Res(Control.ForegroundProperty, "Text");
                AddRow(fields, e.Kind == EntryKind.Note ? "Note" : "Notes", notes, Ui.Small(Ui.Button("Copy", "IconCopy", "SecondaryButton", (s, a) => CopySecret(e.Notes, e.Kind == EntryKind.Note))));
            }
            p.Children.Add(Ui.Card(fields, 16));

            if (e.History.Count > 0)
            {
                var old = new StackPanel();
                foreach (var h in e.History)
                {
                    var g = Ui.Columns(Ui.Star(), Ui.Auto);
                    g.Children.Add(Ui.Subtle(Lang.T("Used until {0}", h.Until.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)), 12, false).At(0, 0));
                    var pw = h.Password;
                    g.Children.Add(Ui.Small(Ui.Button("Copy", "IconCopy", "GhostButton", (s, a) => CopySecret(pw, true))).At(0, 1));
                    old.Children.Add(g.Margin(0, 2, 0, 2));
                }
                p.Children.Add(new Expander { Header = Lang.T("Old passwords ({0})", e.History.Count), Content = old, Margin = new Thickness(0, 12, 0, 0) });
            }
            p.Children.Add(Ui.Subtle(Lang.T("Made {0} · changed {1}", e.Created.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), e.Modified.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)), 11.5, false).Margin(0, 12, 0, 0));

            var actions = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
            void Action(Button b) => actions.Children.Add(b.Margin(0, 0, 8, 8));
            if (e.Deleted == null)
            {
                Action(Ui.Button("Edit", "IconEdit", "PrimaryButton", (s, a) => Edit(e)));
                if (e.Kind == EntryKind.Login && e.Password.Length > 0)
                    Action(Ui.Button("Type it in", "IconKeyboard", "SecondaryButton", async (s, a) => await TypeIn(e)).Tip("Goes back to the window you were in, and types the user name, Tab, the password and Enter"));
                Action(Ui.Button("Move to Deleted", "IconTrash", "SecondaryButton", (s, a) => MoveToDeleted(e)));
            }
            else
            {
                Action(Ui.Button("Put back", "IconBack", "PrimaryButton", (s, a) =>
                {
                    e.Deleted = null;
                    e.Modified = DateTime.UtcNow;
                    Changed();
                    Status(Lang.T("Put back."));
                }));
                Action(Ui.Button("Delete for good", "IconTrash", "SecondaryButton", (s, a) =>
                {
                    if (!Dialogs.Confirm(this, Lang.T("Delete “{0}” for good? This can't be undone.", e.Shown))) return;
                    _store.Data.Forget(e, DateTime.UtcNow);
                    Changed();
                }));
                p.Children.Add(Ui.Subtle(Lang.T("In Deleted since {0}. It goes for good after 30 days.", e.Deleted.Value.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)), 12).Margin(0, 12, 0, 0));
            }
            p.Children.Add(actions);
            _detailsHost.Content = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        }

        /// <summary>A row of the details: label, value, and a button.</summary>
        private static void AddRow(Panel fields, string label, UIElement value, UIElement button)
        {
            var g = Ui.Columns(Ui.Px(130), Ui.Star(), Ui.Auto);
            g.Children.Add(Ui.Subtle(label, 12.5, false).At(0, 0));
            ((FrameworkElement)g.Children[0]).VerticalAlignment = VerticalAlignment.Center;
            if (value is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(value.At(0, 1));
            if (button is FrameworkElement b) g.Children.Add(b.Margin(8, 0, 0, 0).At(0, 2));
            if (fields.Children.Count > 0) fields.Children.Add(Ui.Divider().Margin(0, 8, 0, 8));
            fields.Children.Add(g);
        }

        private void Field(Panel fields, string label, string value, Action copy)
        {
            if (string.IsNullOrEmpty(value)) return;
            var text = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
            AddRow(fields, label, text, copy == null ? null : Ui.Small(Ui.Button("Copy", "IconCopy", "SecondaryButton", (s, a) => copy())));
        }

        /// <summary>A secret (dots until shown), with its strength for passwords.</summary>
        private void SecretField(Panel fields, string label, string value, Action copy, bool strength)
        {
            if (string.IsNullOrEmpty(value)) return;
            var text = new TextBlock { Text = _reveal ? value : new string('•', Math.Min(12, Math.Max(8, value.Length))), TextWrapping = TextWrapping.Wrap, FontSize = 14 }
                .Res(TextBlock.FontFamilyProperty, "MonoFont");
            UIElement shown = text;
            if (strength)
            {
                var level = Strength.Level(value);
                var chip = Ui.Chip(Lang.T(Strength.Words(level)), level <= StrengthLevel.Weak ? Tone.Bad : level == StrengthLevel.Fair ? Tone.Warn : Tone.Ok);
                shown = Ui.Column(text, chip.Margin(0, 6, 0, 0));
            }
            var eye = Ui.Small(Ui.Button(null, "IconEye", "GhostButton", (s, a) =>
            {
                _reveal = !_reveal;
                ShowDetails(_details);
            })).Tip(_reveal ? "Hide" : "Show");
            AddRow(fields, label, shown, Ui.Row(eye, Ui.Small(Ui.Button("Copy", "IconCopy", "SecondaryButton", (s, a) => copy())).Margin(6, 0, 0, 0)));
        }

        // ================================================================== changes

        /// <summary>Saves after a change and shows it.</summary>
        internal void Changed()
        {
            Save();
            FillNav();
            RefreshList();
        }

        /// <summary>Shows the editor and says whether it was saved (the self-test fills it in instead).</summary>
        internal Func<EntryEditor, bool> ShowEditor = editor => editor.ShowDialog() == true;

        /// <summary>Adds a new item through the editor.</summary>
        public void NewEntry(EntryKind kind)
        {
            if (_store == null) return;
            var e = new Entry { Kind = kind };
            if (_view.StartsWith(FolderView, StringComparison.Ordinal)) e.Folder = _view.Substring(FolderView.Length);
            if (!ShowEditor(new EntryEditor(this, e, _store.Data, true))) return;
            _store.Data.Entries.Add(e);
            if (_view == "deleted" || _view == "check" || (_view == "card" && kind != EntryKind.Card) || (_view == "note" && kind != EntryKind.Note) || (_view == "login" && kind != EntryKind.Login) || _view == "favourites")
                _view = "all";
            _search.Clear();
            _details = e;
            Changed();
            Status(Lang.T("Saved."));
        }

        /// <summary>Changes an item through the editor.</summary>
        public void Edit(Entry e)
        {
            var copy = e.Clone();
            if (!ShowEditor(new EntryEditor(this, copy, _store.Data, false))) return;
            var now = DateTime.UtcNow;
            if (copy.Password != e.Password && e.Password.Length > 0) e.ChangePassword(copy.Password, now);
            foreach (var f in copy.Fields) e.Set(f.Key, f.Value);
            foreach (var gone in e.Fields.Keys.Where(k => !copy.Fields.ContainsKey(k)).ToList()) e.Fields.Remove(gone);
            e.Favourite = copy.Favourite;
            e.Kind = copy.Kind;
            e.Modified = now;
            Changed();
            Status(Lang.T("Saved."));
        }

        /// <summary>Moves an item to Deleted (kept 30 days).</summary>
        public void MoveToDeleted(Entry e)
        {
            if (e.Deleted != null) return;
            e.Deleted = DateTime.UtcNow;
            e.Modified = e.Deleted.Value;
            _details = null;
            Changed();
            Status(Lang.T("Moved to Deleted. It can be put back for 30 days."));
        }

        /// <summary>Types the user name, Tab, the password and Enter into the window behind.</summary>
        private async System.Threading.Tasks.Task TypeIn(Entry e)
        {
            var text = (e.UserName.Length > 0 ? e.UserName + AutoType.Tab : string.Empty) + e.Password + AutoType.Enter;
            var into = await AutoType.Into(this, text);
            Status(into == null ? Lang.T("There was no other window to type into. Click in the login box of the other window first, then come back and try again.") : Lang.T("Typed into “{0}”.", into));
        }

        /// <summary>A message at the bottom for a few seconds.</summary>
        internal void Status(string text)
        {
            _status.Text = text;
            _statusTimer.Stop();
            _statusTimer.Start();
        }
    }
}
