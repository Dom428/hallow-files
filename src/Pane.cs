// Hallow Files - one pane: its tabs (drag to reorder, middle-click closes), the address bar (breadcrumbs - click a part, or its
// arrow for the folders next to it - that turns into a text box on click / Ctrl+L), Back / Forward / Up, the filter box (typing
// filters this folder; Enter searches everything under it) and the file list (details or icons, both virtualized).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public class Loc
    {
        public string Path, Query;   // Path null = Home; Query = a search under Path
        public Loc(string path, string query) { Path = path; Query = query; }
        public bool IsHome { get { return Path == null; } }
    }

    public class Tab
    {
        public Loc Loc; public FolderModel Model;
        public readonly List<Loc> Back = new List<Loc>(), Fwd = new List<Loc>();
        public string View = "details", Sort = "name"; public bool Desc;
        public SizeColumnJob SizeJob; public bool SpaceMode;
        public Border Header; public TextBlock HeaderText; public Image HeaderIcon;
        public string Title { get { return Loc.Query != null ? "Search: " + Loc.Query : Places.Pretty(Loc.Path); } }
        public TabState State() { return new TabState { Path = Loc.Path, View = View, Sort = Sort, Desc = Desc }; }
    }

    public static class Templates
    {
        const string Ns = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
        static DataTemplate T(string body) { return (DataTemplate)XamlReader.Parse("<DataTemplate " + Ns + "><DataTemplate.Resources><BooleanToVisibilityConverter x:Key=\"Vis\"/></DataTemplate.Resources>" + body + "</DataTemplate>"); }
        const string Edit = "<TextBox Tag=\"rename\" Visibility=\"{Binding IsEditing, Converter={StaticResource Vis}}\" Text=\"{Binding EditText, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}\" " +
            "Background=\"{DynamicResource Panel}\" Foreground=\"{DynamicResource Text}\" BorderBrush=\"{DynamicResource SelLine}\" BorderThickness=\"1\" Padding=\"2,1\" CaretBrush=\"{DynamicResource Text}\"/>";
        public static DataTemplate NameCell()
        {
            return T("<DockPanel Opacity=\"{Binding Opacity}\" Margin=\"4,0,0,0\"><Image Source=\"{Binding Icon}\" Width=\"16\" Height=\"16\" Margin=\"0,0,8,0\" DockPanel.Dock=\"Left\" RenderOptions.BitmapScalingMode=\"HighQuality\"/>" +
                "<Grid><TextBlock Text=\"{Binding DisplayName}\" TextTrimming=\"CharacterEllipsis\" VerticalAlignment=\"Center\" Visibility=\"{Binding NotEditing, Converter={StaticResource Vis}}\"/>" + Edit + "</Grid></DockPanel>");
        }
        public static DataTemplate TextCell(string prop, bool muted, bool right)
        {
            return T("<TextBlock Text=\"{Binding " + prop + "}\" TextTrimming=\"CharacterEllipsis\" Margin=\"4,0\"" + (muted ? " Foreground=\"{DynamicResource Muted}\"" : "") + (right ? " TextAlignment=\"Right\"" : "") + "/>");
        }
        public static DataTemplate ShareCell()
        {
            return T("<DockPanel Margin=\"4,0\"><TextBlock Text=\"{Binding ShareText}\" Width=\"44\" TextAlignment=\"Right\" DockPanel.Dock=\"Right\" Foreground=\"{DynamicResource Muted}\"/>" +
                "<ProgressBar Style=\"{DynamicResource Prog}\" Maximum=\"100\" Value=\"{Binding SharePct, Mode=OneWay}\" VerticalAlignment=\"Center\" Margin=\"0,0,6,0\"/></DockPanel>");
        }
        public static DataTemplate Tile()
        {
            return T("<StackPanel Width=\"116\" Opacity=\"{Binding Opacity}\" Margin=\"0,10,0,4\" ToolTip=\"{Binding Tip}\" ToolTipService.InitialShowDelay=\"900\">" +
                "<Image Source=\"{Binding Thumb}\" Width=\"76\" Height=\"76\" Stretch=\"Uniform\" HorizontalAlignment=\"Center\" RenderOptions.BitmapScalingMode=\"HighQuality\"/>" +
                "<Grid Margin=\"4,6,4,0\"><TextBlock Text=\"{Binding DisplayName}\" TextWrapping=\"Wrap\" TextTrimming=\"CharacterEllipsis\" MaxHeight=\"34\" TextAlignment=\"Center\" FontSize=\"12\" Visibility=\"{Binding NotEditing, Converter={StaticResource Vis}}\"/>" + Edit + "</Grid></StackPanel>");
        }
    }

    public class Pane : Border
    {
        readonly MainWindow w; readonly Controller c;
        public readonly List<Tab> Tabs = new List<Tab>(); public Tab Active;
        readonly StackPanel tabStrip = new StackPanel { Orientation = Orientation.Horizontal };
        readonly ScrollViewer tabScroll;
        public readonly AddressBar Address;
        public readonly TextBox FilterBox;
        public readonly ListView List = new ListView();
        readonly GridView grid = new GridView();
        GridViewColumn nameCol, dateCol, typeCol, sizeCol, folderCol, shareCol;
        readonly ContentControl home = new ContentControl();
        readonly TextBlock overlay = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(20, 60, 20, 0), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, FontSize = 13 };
        readonly TextBlock status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly Button back, fwd, up;
        readonly Border focusLine = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(1) };
                HashSet<string> pendingSelect; string pendingRename;
        public Action<Pane> Activated;
        bool isActive;

        public Pane(MainWindow w, Controller c)
        {
            this.w = w; this.c = c;
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });

            // ---- tabs
            var tabs = new DockPanel { Margin = new Thickness(6, 4, 6, 0) };
            var plus = new Button { Content = "+", Style = Ui.St("Flat"), Tag = "icon", ToolTip = "New tab (Ctrl+T)", Padding = new Thickness(8, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center };
            SetIconOnly(plus, "plus");
            plus.Click += (s, e) => NewTab(Active == null ? null : Active.Loc.Path, true);
            tabScroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = tabStrip };
            tabStrip.Children.Add(plus);
            tabs.Children.Add(tabScroll);
            root.Children.Add(tabs);

            // ---- navigation row
            var nav = new Grid { Margin = new Thickness(6, 4, 6, 6) };
            nav.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            nav.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star), MinWidth = 110 });
            nav.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120, MaxWidth = 240 });
            back = NavBtn("arrow-left", "Back (Alt+Left)", () => GoBack());
            fwd = NavBtn("arrow-right", "Forward (Alt+Right)", () => GoForward());
            up = NavBtn("arrow-up", "Up (Backspace / Alt+Up)", () => GoUp());
            var refresh = NavBtn("arrows-rotate", "Refresh (F5 / Ctrl+R)", () => Refresh());
            var navBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 0) };
            foreach (var b in new[] { back, fwd, up, refresh }) navBtns.Children.Add(b);
            nav.Children.Add(navBtns);
            FilterBox = new TextBox { Style = Ui.St("Search"), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Typing filters this folder. Enter searches everything under it (Hallow Find's index when it has one). Esc clears." };
            var filterWrap = new Grid(); filterWrap.Children.Add(FilterBox);
            var mag = Icons.Make("magnifying-glass", 13, Ui.Res("Muted")); mag.HorizontalAlignment = HorizontalAlignment.Left; mag.Margin = new Thickness(12, 0, 0, 0); mag.IsHitTestVisible = false; filterWrap.Children.Add(mag);
            var hint = new TextBlock { Text = "Filter / search", Foreground = Ui.Res("Muted"), Margin = new Thickness(36, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
            filterWrap.Children.Add(hint);
            FilterBox.TextChanged += (s, e) => { hint.Visibility = FilterBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (Active != null && Active.Model != null && Active.Loc.Query == null) Active.Model.Filter = FilterBox.Text; };
            FilterBox.PreviewKeyDown += FilterKey;
            Grid.SetColumn(filterWrap, 2); nav.Children.Add(filterWrap);
            Address = new AddressBar(this);
            Grid.SetColumn(Address, 1); nav.Children.Add(Address);
            Grid.SetRow(nav, 1); root.Children.Add(nav);

            // ---- the list (+ Home + the empty / error note)
            BuildList();
            var body = new Grid();
            body.Children.Add(List); body.Children.Add(home); body.Children.Add(overlay);
            overlay.Foreground = Ui.Res("Muted"); overlay.IsHitTestVisible = false;
            Grid.SetRow(body, 2); root.Children.Add(body);

            // ---- status
            var st = new DockPanel { Margin = new Thickness(12, 0, 12, 0) }; status.Foreground = Ui.Res("Muted");
            st.Children.Add(status); Grid.SetRow(st, 3); root.Children.Add(st);
            root.Children.Add(focusLine);
            Child = root;
            Background = Ui.Res("Bg");
            PreviewMouseDown += (s, e) => { if (Activated != null) Activated(this); };
            PreviewGotKeyboardFocus += (s, e) => { if (Activated != null) Activated(this); };
            UpdateNav();
        }
        static void SetIconOnly(Button b, string icon) { b.Content = Icons.Make(icon, 12, Ui.Res("Text")); }
        Button NavBtn(string icon, string tip, Action a)
        {
            var b = new Button { Style = Ui.St("Flat"), ToolTip = tip, Padding = new Thickness(8, 6, 8, 6), Content = Icons.Make(icon, 13, Ui.Res("Text")) };
            b.Click += (s, e) => a(); return b;
        }
        public bool IsActive { get { return isActive; } set { isActive = value; focusLine.Background = value && w.Dual ? Accent.FillBrush : Brushes.Transparent; } }

        // ================================================================ the list
        void BuildList()
        {
            List.Style = Ui.St("List"); List.ItemContainerStyle = Ui.St("Row");
            List.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            List.Resources[SystemColors.ControlBrushKey] = Ui.Res("Bg");   // the scroll bars' corner square
            grid.ColumnHeaderContainerStyle = Ui.St("ColHead");
            nameCol = Col("Name", "name", 320, Templates.NameCell());
            dateCol = Col("Date modified", "date", 150, Templates.TextCell("DateText", true, false));
            typeCol = Col("Type", "type", 140, Templates.TextCell("TypeText", true, false));
            sizeCol = Col("Size", "size", 96, Templates.TextCell("SizeText", false, true));
            folderCol = Col("Folder", "folder", 220, Templates.TextCell("FolderText", true, false));
            shareCol = Col("Share", "size", 150, Templates.ShareCell());
            grid.Columns.Add(nameCol); grid.Columns.Add(dateCol); grid.Columns.Add(typeCol); grid.Columns.Add(sizeCol);
            List.View = grid;
            List.AllowDrop = true;
            List.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler(HeaderClick));
            List.MouseDoubleClick += (s, e) => { var it = ItemAt(e.OriginalSource as DependencyObject); if (it != null && e.ChangedButton == MouseButton.Left) { w.Open(this, new List<FileEntry> { it }, false); e.Handled = true; } };
            List.SelectionChanged += (s, e) => { UpdateStatus(); w.SelectionChanged(this); };
            List.ContextMenuOpening += (s, e) => { e.Handled = true; ShowMenu(e.OriginalSource as DependencyObject); };
            List.PreviewMouseRightButtonDown += (s, e) =>
            {
                var it = ItemAt(e.OriginalSource as DependencyObject);
                if (it == null) List.SelectedItems.Clear();
                else if (!List.SelectedItems.Contains(it)) { List.SelectedItems.Clear(); List.SelectedItem = it; }
            };
            List.PreviewMouseDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.XButton1) { GoBack(); e.Handled = true; }
                else if (e.ChangedButton == MouseButton.XButton2) { GoForward(); e.Handled = true; }
                else if (e.ChangedButton == MouseButton.Middle) { var it = ItemAt(e.OriginalSource as DependencyObject); if (it != null && it.IsDir) { NewTab(it.FullPath, false); e.Handled = true; } }
            };
            List.MouseLeftButtonDown += (s, e) => { if (ItemAt(e.OriginalSource as DependencyObject) == null) { List.SelectedItems.Clear(); List.Focus(); } };
            List.SizeChanged += (s, e) => FitName();
            List.TextInput += ListTextInput;
            List.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler(EditKey), true);
            List.AddHandler(UIElement.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(EditLostFocus), true);
            Drag.Attach(this, List);
        }
        GridViewColumn Col(string header, string key, double width, DataTemplate cell)
        {
            var hc = new GridViewColumnHeader { Content = header, Tag = key };
            return new GridViewColumn { Header = hc, Width = width, CellTemplate = cell };
        }
        // Name takes what's left; in a narrow pane (dual pane, preview open) Type and then Date step aside instead of a sideways scroll
        public void FitName()
        {
            if (List.View != grid || List.ActualWidth <= 0) return;
            double room = List.ActualWidth - 30;
            bool search = grid.Columns.Contains(folderCol), share = grid.Columns.Contains(shareCol);
            double extra = (search ? folderCol.Width : 0) + (share ? shareCol.Width : 0);
            sizeCol.Width = room < 520 ? 84 : 96; dateCol.Width = room < 640 ? 146 : 156;
            bool showType = room - extra >= 170 + dateCol.Width + 140 + sizeCol.Width;
            bool showDate = room - extra >= 150 + dateCol.Width + sizeCol.Width;
            if (!showType && grid.Columns.Contains(typeCol)) grid.Columns.Remove(typeCol);
            if (!showDate && grid.Columns.Contains(dateCol)) grid.Columns.Remove(dateCol);
            if (showDate && !grid.Columns.Contains(dateCol)) grid.Columns.Insert(grid.Columns.IndexOf(nameCol) + (search ? 2 : 1), dateCol);
            if (showType && !grid.Columns.Contains(typeCol)) grid.Columns.Insert(grid.Columns.IndexOf(dateCol) + 1, typeCol);
            double others = grid.Columns.Where(x => x != nameCol).Sum(x => x.Width);
            nameCol.Width = Math.Max(150, room - others);
        }
        void HeaderClick(object s, RoutedEventArgs e)
        {
            var h = e.OriginalSource as GridViewColumnHeader; if (h == null || h.Tag == null || Active == null || Active.Model == null) return;
            var key = (string)h.Tag;
            bool desc = key == Active.Sort ? !Active.Desc : key == "date" || key == "size";
            SetSort(key, desc);
        }
        public void SetSort(string key, bool desc)
        {
            if (Active == null) return;
            Active.Sort = key; Active.Desc = desc;
            if (Active.Model != null) { var keep = SelectedNames(); Active.Model.SetSort(key, desc); Reselect(keep); }
            UpdateHeaders(); w.SaveSessionSoon();
        }
        void UpdateHeaders()
        {
            foreach (var col in grid.Columns)
            {
                var h = (GridViewColumnHeader)col.Header; var key = (string)h.Tag;
                var label = h == shareCol.Header ? "Share" : col == nameCol ? "Name" : col == dateCol ? "Date modified" : col == typeCol ? "Type" : col == sizeCol ? "Size" : "Folder";
                h.Content = Active != null && Active.Sort == key && col != shareCol ? label + (Active.Desc ? "  ▾" : "  ▴") : label;
            }
        }
        public FileEntry ItemAt(DependencyObject d)
        {
            while (d != null && !(d is ListViewItem)) { if (d is GridViewColumnHeader || d is ScrollBar) return null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
            var li = d as ListViewItem; return li == null ? null : li.DataContext as FileEntry;
        }
        public List<FileEntry> Selected { get { return List.SelectedItems.Cast<FileEntry>().ToList(); } }
        public List<string> SelectedNames() { return Selected.Select(e => e.Name).ToList(); }
        public void Reselect(IEnumerable<string> names)
        {
            if (Active == null || Active.Model == null || names == null) return;
            var set = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase); if (set.Count == 0) return;
            List.SelectedItems.Clear();
            FileEntry first = null;
            foreach (var e in Active.Model.View.Items) if (set.Contains(e.Name)) { List.SelectedItems.Add(e); if (first == null) first = e; }
            if (first != null) { List.ScrollIntoView(first); FocusItem(first); }
        }
        void FocusItem(FileEntry e)
        {
            Dispatcher.BeginInvoke(new Action(() => { var li = List.ItemContainerGenerator.ContainerFromItem(e) as ListViewItem; if (li != null && List.IsKeyboardFocusWithin) li.Focus(); }), DispatcherPriority.Loaded);
        }
        // select these names as soon as they show up (after a copy / move / rename / new folder)
        public void SelectWhenThere(IEnumerable<string> names, string renameName)
        {
            pendingSelect = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase); pendingRename = renameName;
            CheckPending();
        }
        void CheckPending()
        {
            if (pendingSelect == null || Active == null || Active.Model == null) return;
            var found = Active.Model.View.Items.Where(e => pendingSelect.Contains(e.Name)).ToList();
            if (found.Count == 0) return;
            var ren = pendingRename; pendingSelect = null; pendingRename = null;
            List.SelectedItems.Clear(); foreach (var e in found) List.SelectedItems.Add(e);
            List.ScrollIntoView(found[0]);
            if (ren != null) { var e = found.FirstOrDefault(x => string.Equals(x.Name, ren, StringComparison.OrdinalIgnoreCase)); if (e != null) StartRename(e); }
            else FocusItem(found[0]);
        }

        public void SetView(string view)
        {
            if (Active == null) return;
            Active.View = view == "icons" ? "icons" : "details";
            ApplyView(); w.SaveSessionSoon();
        }
        void ApplyView()
        {
            var keep = List.SelectedItems.Cast<object>().ToList();
            if (Active.View == "icons")
            {
                if (List.View != null) { List.View = null; }
                List.ItemContainerStyle = Ui.St("Tile");
                List.ItemTemplate = Templates.Tile();
                List.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingWrapPanel)));
                VirtualizingPanel.SetVirtualizationMode(List, VirtualizationMode.Standard);
                ScrollViewer.SetHorizontalScrollBarVisibility(List, ScrollBarVisibility.Disabled);
            }
            else if (List.View != grid)
            {
                List.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
                List.ItemTemplate = null;
                List.ItemContainerStyle = Ui.St("Row");
                VirtualizingPanel.SetVirtualizationMode(List, VirtualizationMode.Recycling);
                ScrollViewer.SetHorizontalScrollBarVisibility(List, ScrollBarVisibility.Auto);
                List.View = grid;
            }
            foreach (var o in keep) List.SelectedItems.Add(o);
            FitName();
        }
        VirtualizingWrapPanel Wrap { get { return FindChild<VirtualizingWrapPanel>(List); } }
        public static T FindChild<T>(DependencyObject d) where T : DependencyObject
        {
            if (d == null) return null;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var ch = VisualTreeHelper.GetChild(d, i); var t = ch as T ?? FindChild<T>(ch); if (t != null) return t; }
            return null;
        }

        // ================================================================ tabs
        public Tab NewTab(string path, bool activate) { return NewTab(new TabState { Path = path, View = Active != null ? Active.View : c.S.DefaultView, Sort = Active != null ? Active.Sort : "name", Desc = Active != null && Active.Desc }, activate); }
        public Tab NewTab(TabState st, bool activate) { return NewTab(st, activate, false); }
        // append = at the end (restoring a session); otherwise next to the current tab, like a browser
        public Tab NewTab(TabState st, bool activate, bool append)
        {
            var t = new Tab { Loc = new Loc(string.IsNullOrEmpty(st.Path) ? null : st.Path, null), View = st.View ?? "details", Sort = st.Sort ?? "name", Desc = st.Desc };
            int at = Active == null || append ? Tabs.Count : Tabs.IndexOf(Active) + 1;
            Tabs.Insert(at, t); BuildHeader(t); tabStrip.Children.Insert(at, t.Header);
            if (activate || Active == null) Select(t); else LoadTab(t, false);
            w.SaveSessionSoon(); return t;
        }
        void BuildHeader(Tab t)
        {
            var icon = new Image { Width = 14, Height = 14, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
            var close = new Button { Style = Ui.St("Flat"), Padding = new Thickness(5), Margin = new Thickness(6, 0, -4, 0), Content = Icons.Make("xmark", 8, Ui.Res("Muted")), ToolTip = "Close tab (Ctrl+W)" };
            close.Click += (s, e) => CloseTab(t);
            var sp = new StackPanel { Orientation = Orientation.Horizontal }; sp.Children.Add(icon); sp.Children.Add(text); sp.Children.Add(close);
            var b = new Border { Child = sp, Padding = new Thickness(12, 4, 8, 4), CornerRadius = new CornerRadius(8, 8, 0, 0), Margin = new Thickness(0, 0, 2, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent, Tag = t, AllowDrop = true };
            b.MouseLeftButtonDown += (s, e) => { Select(t); tabDragStart = e.GetPosition(this); tabDragging = t; };
            b.MouseUp += (s, e) => { if (e.ChangedButton == MouseButton.Middle) CloseTab(t); };
            b.MouseMove += (s, e) =>
            {
                if (tabDragging != t || e.LeftButton != MouseButtonState.Pressed) return;
                var p = e.GetPosition(this);
                if (Math.Abs(p.X - tabDragStart.X) < SystemParameters.MinimumHorizontalDragDistance * 2) return;
                tabDragging = null;
                DragDrop.DoDragDrop(b, new DataObject("HallowFilesTab", t), DragDropEffects.Move);
            };
            b.DragOver += (s, e) => { if (e.Data.GetDataPresent("HallowFilesTab")) { e.Effects = DragDropEffects.Move; e.Handled = true; var dragged = e.Data.GetData("HallowFilesTab") as Tab; if (dragged != null && dragged != t && Tabs.Contains(dragged)) MoveTab(dragged, Tabs.IndexOf(t)); } };
            t.Header = b; t.HeaderText = text; t.HeaderIcon = icon;
            UpdateHeader(t);
        }
        Point tabDragStart; Tab tabDragging;
        public void MoveTab(Tab t, int to)
        {
            int from = Tabs.IndexOf(t); if (from < 0 || to < 0 || to >= Tabs.Count || from == to) return;
            Tabs.RemoveAt(from); Tabs.Insert(to, t);
            tabStrip.Children.Remove(t.Header); tabStrip.Children.Insert(to, t.Header);
            w.SaveSessionSoon();
        }
        void UpdateHeader(Tab t)
        {
            t.HeaderText.Text = t.Title;
            t.HeaderIcon.Source = null;
            var ic = Icons.Make(t.Loc.Query != null ? "magnifying-glass" : t.Loc.IsHome ? "house" : (t.Loc.Path ?? "").Length <= 3 ? "hard-drive" : "folder", 13, t == Active ? Accent.Brush : Ui.Res("Muted"));
            var sp = (StackPanel)t.Header.Child; sp.Children.RemoveAt(0); ic.Margin = new Thickness(0, 0, 7, 0); ic.VerticalAlignment = VerticalAlignment.Center; sp.Children.Insert(0, ic);
            t.Header.Background = t == Active ? Ui.Res("Panel") : Brushes.Transparent;
            t.HeaderText.Foreground = t == Active ? Ui.Res("Text") : Ui.Res("Muted");
            t.Header.ToolTip = t.Loc.Path ?? "Home";
        }
        public void Select(Tab t)
        {
            if (t == null) return;
            var old = Active; Active = t;
            if (old != null && old != t) UpdateHeader(old);
            UpdateHeader(t);
            LoadTab(t, true);
            t.Header.BringIntoView();
        }
        public void CloseTab(Tab t)
        {
            if (Tabs.Count <= 1) { if (w.Dual && w.Panes.Count > 1 && this == w.Panes[1]) { w.ToggleDual(); return; } NavigateTo(new Loc(null, null), true); return; }
            int i = Tabs.IndexOf(t);
            if (t.Model != null) t.Model.Dispose(); if (t.SizeJob != null) t.SizeJob.Cancel();
            Tabs.Remove(t); tabStrip.Children.Remove(t.Header);
            c.ClosedTabs.Push(t.State());
            if (Active == t) Select(Tabs[Math.Min(i, Tabs.Count - 1)]);
            w.SaveSessionSoon(); c.WriteStatus(false);
        }
        public void CycleTab(int d) { if (Tabs.Count < 2 || Active == null) return; Select(Tabs[(Tabs.IndexOf(Active) + d + Tabs.Count) % Tabs.Count]); }

        // show the tab's place: Home, a folder (listed once, then kept current by its watcher) or a search
        void LoadTab(Tab t, bool show)
        {
            if (t.Loc.IsHome)
            {
                if (t.Model != null) { t.Model.Dispose(); t.Model = null; }
                if (show) ShowHome();
            }
            else if (t.Model == null || !string.Equals(t.Model.Path, t.Loc.Path, StringComparison.OrdinalIgnoreCase) || (t.Model.IsSearch != (t.Loc.Query != null)) || (t.Loc.Query != null && t.Model.Query != t.Loc.Query))
            {
                if (t.Model != null) t.Model.Dispose();
                if (t.SizeJob != null) { t.SizeJob.Cancel(); t.SizeJob = null; }
                var m = new FolderModel(t.Loc.Path, Dispatcher) { Sort = t.Sort, Desc = t.Desc, ShowHidden = c.S.ShowHidden, IsSearch = t.Loc.Query != null, SpaceMode = t.SpaceMode };
                t.Model = m;
                var tt = t;
                m.Changed += () => { if (Active == tt) { UpdateStatus(); CheckPending(); } };
                m.ViewReset += () => { if (Active == tt) CheckPending(); };
                if (show) ShowModel(t);
                if (Snap.On) { } else if (t.Loc.Query != null) Searcher.Start(m, t.Loc.Path, t.Loc.Query, Dispatcher, true);
                else { m.Load(); m.Changed += () => { if (!m.Loading && c.S.SizeColumn && tt.SizeJob == null && !m.IsSearch) StartSizes(tt); }; }
            }
            else if (show) ShowModel(t);
            if (show)
            {
                Address.SetPath(t.Loc.Path, t.Loc.Query);
                FilterBox.Text = t.Loc.Query ?? (t.Model != null ? t.Model.Filter : "");
                UpdateNav(); UpdateStatus(); UpdateHeaders();
                w.PaneLocationChanged(this);
            }
        }
        void ShowHome()
        {
            List.ItemsSource = null; List.Visibility = Visibility.Collapsed; overlay.Text = "";
            home.Content = new HomeView(c, w, this); home.Visibility = Visibility.Visible;
        }
        void ShowModel(Tab t)
        {
            home.Content = null; home.Visibility = Visibility.Collapsed; List.Visibility = Visibility.Visible;
            ApplyView();
            List.ItemsSource = t.Model.View;
            ShowSearchColumns(t);
        }
        void ShowSearchColumns(Tab t)
        {
            bool search = t.Loc.Query != null, space = t.SpaceMode;
            if (search && !grid.Columns.Contains(folderCol)) grid.Columns.Insert(1, folderCol);
            if (!search && grid.Columns.Contains(folderCol)) grid.Columns.Remove(folderCol);
            if (space && !grid.Columns.Contains(shareCol)) grid.Columns.Add(shareCol);
            if (!space && grid.Columns.Contains(shareCol)) grid.Columns.Remove(shareCol);
            bool showSize = true; if (!showSize) { }
            FitName();
        }

        // ================================================================ navigation
        public string CurrentFolder { get { return Active == null ? null : Active.Loc.Path; } }
        public bool InFolder { get { return Active != null && Active.Loc.Path != null; } }
        public void Navigate(string path) { NavigateTo(new Loc(path, null), true); }
        public void NavigateTo(Loc loc, bool history)
        {
            if (Active == null) { NewTab(loc.Path, true); return; }
            var t = Active;
            if (history && (t.Loc.Path != loc.Path || t.Loc.Query != loc.Query)) { t.Back.Add(t.Loc); if (t.Back.Count > 100) t.Back.RemoveAt(0); t.Fwd.Clear(); }
            var from = t.Loc.Query == null ? t.Loc.Path : null;
            t.Loc = loc; t.SpaceMode = false;
            if (loc.Path != null && loc.Query == null) c.Visited(loc.Path);
            LoadTab(t, true); UpdateHeader(t);
            // going up: the folder we came from is selected (like Explorer)
            if (from != null && loc.Path != null && loc.Query == null && from.StartsWith(loc.Path, StringComparison.OrdinalIgnoreCase) && from.Length > loc.Path.Length)
            {
                var rest = from.Substring(loc.Path.TrimEnd('\\').Length).TrimStart('\\'); var child = rest.Split('\\')[0];
                if (child.Length > 0) SelectWhenThere(new[] { child }, null);
            }
            w.SaveSessionSoon(); c.WriteStatus(false);
        }
        public void GoBack() { if (Active == null || Active.Back.Count == 0) return; var t = Active; t.Fwd.Add(t.Loc); var l = t.Back[t.Back.Count - 1]; t.Back.RemoveAt(t.Back.Count - 1); NavigateTo(l, false); }
        public void GoForward() { if (Active == null || Active.Fwd.Count == 0) return; var t = Active; t.Back.Add(t.Loc); var l = t.Fwd[t.Fwd.Count - 1]; t.Fwd.RemoveAt(t.Fwd.Count - 1); NavigateTo(l, false); }
        public void GoUp()
        {
            if (Active == null) return;
            if (Active.Loc.Query != null) { NavigateTo(new Loc(Active.Loc.Path, null), true); return; }
            var p = Active.Loc.Path; if (p == null) return;
            var parent = ParentOf(p);
            NavigateTo(new Loc(parent, null), true);
        }
        public static string ParentOf(string p)
        {
            if (p == null) return null;
            var t = p.TrimEnd('\\');
            if (t.Length <= 2) return null;   // a drive root goes Home
            if (t.StartsWith(@"\\")) { var parts = t.Substring(2).Split('\\'); if (parts.Length <= 2) return null; }
            var d = Path.GetDirectoryName(t); return string.IsNullOrEmpty(d) ? null : d;
        }
        public void Refresh() { if (Active == null) return; if (Active.Loc.IsHome) { ShowHome(); return; } var keep = SelectedNames(); if (Active.Model != null) { Active.Model.Dispose(); Active.Model = null; } LoadTab(Active, true); SelectWhenThere(keep, null); }
        public void Search(string q)
        {
            if (Active == null || Active.Loc.Path == null || string.IsNullOrWhiteSpace(q)) return;
            NavigateTo(new Loc(Active.Loc.Path, q.Trim()), true);
        }
        void UpdateNav()
        {
            back.IsEnabled = Active != null && Active.Back.Count > 0; fwd.IsEnabled = Active != null && Active.Fwd.Count > 0;
            up.IsEnabled = Active != null && (Active.Loc.Path != null || Active.Loc.Query != null);
        }
        public void UpdateStatus()
        {
            if (Active == null) return;
            var m = Active.Model;
            if (Active.Loc.IsHome) { status.Text = "Home"; overlay.Text = ""; return; }
            if (m == null) return;
            var sel = List.SelectedItems.Count;
            string s;
            if (m.IsSearch) s = (m.Loading ? "Searching... " : "") + Fmt.Count(m.View.Count, "result") + (m.SearchCapped ? " (stopped at " + Searcher.MaxResults.ToString("N0") + ")" : "") + (m.SearchVia == "index" ? "  -  from Hallow Find's index" : !m.Loading ? "  -  searched the folders" : "");
            else s = (m.Loading ? "Listing... " : "") + Fmt.Count(m.View.Count, "item") + (m.Filter.Length > 0 ? " match the filter" : "");
            if (sel > 0)
            {
                long bytes = 0; bool dirs = false; foreach (FileEntry e in List.SelectedItems) { if (e.IsDir) { dirs = true; if (e.FolderSize > 0) bytes += e.FolderSize; } else bytes += e.Size; }
                s += "   " + sel.ToString("N0") + " selected" + (bytes > 0 ? " (" + Fmt.Size(bytes) + (dirs ? "+" : "") + ")" : "");
            }
            if (Active.SizeJob != null && Active.SizeJob.Running) s += "   working out folder sizes " + Active.SizeJob.Done + " / " + Active.SizeJob.Total;
            status.Text = s;
            if (m.Error != null) overlay.Text = "Hallow Files can't open this folder:\n" + m.Error;
            else if (!m.Loading && m.View.Count == 0) overlay.Text = m.IsSearch ? "Nothing found for \"" + m.Query + "\"." : m.Filter.Length > 0 ? "Nothing here matches \"" + m.Filter + "\"." : "This folder is empty.";
            else overlay.Text = "";
        }

        // ================================================================ size column / space view
        public void StartSizes(Tab t)
        {
            if (t.Model == null || t.Model.IsSearch || t.Loc.Path == null) return;
            if (t.SizeJob != null) t.SizeJob.Cancel();
            var job = new SizeColumnJob(); t.SizeJob = job;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; timer.Tick += (s, e) => { if (Active == t) UpdateStatus(); };
            timer.Start();
            job.Finished += () =>
            {
                timer.Stop();
                if (job.IsCancelled || t.Model == null) return;
                if (t.SpaceMode) ComputeShares(t);
                if (Active == t) { UpdateStatus(); if (t.Sort == "size") { var keep = SelectedNames(); t.Model.Rebuild(); Reselect(keep); } }
            };
            job.Start(t.Model, Dispatcher);
            UpdateStatus();
        }
        public void StopSizes() { if (Active != null && Active.SizeJob != null) { Active.SizeJob.Cancel(); UpdateStatus(); } }
        public static void ComputeShares(Tab t)
        {
            var items = t.Model.View.Items; long total = items.Sum(e => e.SortSize);
            foreach (var e in items) e.ShareKnown(total > 0 ? (double)e.SortSize / total : 0);
        }
        public void ToggleSpace()
        {
            if (Active == null || Active.Model == null || Active.Model.IsSearch) return;
            var t = Active; t.SpaceMode = !t.SpaceMode; t.Model.SpaceMode = t.SpaceMode;
            if (t.SpaceMode)
            {
                if (t.View != "details") { t.View = "details"; ApplyView(); }
                t.Sort = "size"; t.Desc = true; t.Model.SetSort("size", true);
                if (t.SizeJob == null || (!t.SizeJob.Running && t.Model.All.Any(e => e.IsDir && e.FolderSize < 0))) StartSizes(t); else ComputeShares(t);
            }
            else { t.Sort = "name"; t.Desc = false; t.Model.SetSort("name", false); }
            ShowSearchColumns(t); UpdateHeaders(); UpdateStatus();
        }

        // ================================================================ keyboard bits that belong to the list
        void ListTextInput(object s, TextCompositionEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]) || Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
            if (Active == null || Active.Model == null || EditingEntry() != null) return;
            if (c.S.TypingFilters)
            {
                FilterBox.Focus(); FilterBox.Text += e.Text; FilterBox.CaretIndex = FilterBox.Text.Length; e.Handled = true;
                return;
            }
            // type-ahead like Explorer: jump to the next name starting with what was typed in the last second
            var now = DateTime.UtcNow; if ((now - lastType).TotalMilliseconds > 1000) typed = ""; lastType = now; typed += e.Text;
            var items = Active.Model.View.Items; int start = List.SelectedIndex < 0 ? 0 : List.SelectedIndex + (typed.Length == 1 ? 1 : 0);
            for (int k = 0; k < items.Count; k++)
            {
                var it = items[(start + k) % items.Count];
                if (it.DisplayName.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase)) { List.SelectedItems.Clear(); List.SelectedItem = it; List.ScrollIntoView(it); FocusItem(it); break; }
            }
            e.Handled = true;
        }
        string typed = ""; DateTime lastType;
        void FilterKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                if (Active != null && Active.Loc.Path != null && FilterBox.Text.Trim().Length > 0) Search(FilterBox.Text);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                if (Active != null && Active.Loc.Query != null) GoBack();
                FilterBox.Text = ""; FocusList(); e.Handled = true;
            }
            else if (e.Key == Key.Down) { FocusList(); if (List.Items.Count > 0 && List.SelectedIndex < 0) List.SelectedIndex = 0; e.Handled = true; }
        }
        public void FocusList()
        {
            List.Focus();
            var sel = List.SelectedItem as FileEntry ?? (List.Items.Count > 0 ? List.Items[0] as FileEntry : null);
            if (sel != null) FocusItem(sel);
        }
        // icons view: arrow keys move by row / column (the wrap panel knows how many fit)
        public bool IconKeys(Key k)
        {
            if (Active == null || Active.View != "icons" || List.Items.Count == 0) return false;
            var wp = Wrap; if (wp == null) return false;
            int per = wp.PerRow, i = Math.Max(0, List.SelectedIndex), n = List.Items.Count, j;
            switch (k) { case Key.Left: j = i - 1; break; case Key.Right: j = i + 1; break; case Key.Up: j = i - per; break; case Key.Down: j = i + per; break; default: return false; }
            j = Math.Max(0, Math.Min(n - 1, j));
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) List.SelectedItems.Add(List.Items[j]); else List.SelectedIndex = j;
            wp.ScrollToIndex(j); FocusItem((FileEntry)List.Items[j]);
            return true;
        }

        // ================================================================ rename in place (F2)
        public FileEntry EditingEntry() { return Active == null || Active.Model == null ? null : Active.Model.View.Items.FirstOrDefault(e => e.IsEditing); }
        public void StartRename(FileEntry e)
        {
            if (e == null) return;
            var old = EditingEntry(); if (old != null) old.IsEditing = false;
            List.SelectedItems.Clear(); List.SelectedItem = e; List.ScrollIntoView(e);
            e.EditText = e.Name; e.Raise("EditText"); e.IsEditing = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var li = List.ItemContainerGenerator.ContainerFromItem(e) as ListViewItem; if (li == null) return;
                var tb = FindTag(li); if (tb == null) return;
                tb.Focus(); Keyboard.Focus(tb);
                int dot = e.IsDir ? -1 : e.Name.LastIndexOf('.');
                tb.Select(0, dot > 0 ? dot : e.Name.Length);
            }), DispatcherPriority.Loaded);
        }
        static TextBox FindTag(DependencyObject d)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var ch = VisualTreeHelper.GetChild(d, i); var tb = ch as TextBox; if (tb != null && (tb.Tag as string) == "rename") return tb; var r = FindTag(ch); if (r != null) return r; }
            return null;
        }
        void EditKey(object s, KeyEventArgs e)
        {
            var tb = e.OriginalSource as TextBox; if (tb == null || (tb.Tag as string) != "rename") return;
            var en = tb.DataContext as FileEntry; if (en == null) return;
            if (e.Key == Key.Enter) { CommitRename(en); e.Handled = true; }
            else if (e.Key == Key.Escape) { en.IsEditing = false; FocusList(); e.Handled = true; }
        }
        void EditLostFocus(object s, KeyboardFocusChangedEventArgs e)
        {
            var tb = e.OriginalSource as TextBox; if (tb == null || (tb.Tag as string) != "rename") return;
            var en = tb.DataContext as FileEntry; if (en != null && en.IsEditing) CommitRename(en);
        }
        void CommitRename(FileEntry e)
        {
            if (!e.IsEditing) return;
            e.IsEditing = false;
            var nn = (e.EditText ?? "").Trim();
            if (nn.Length == 0 || nn == e.Name) { FocusList(); return; }
            var bad = BulkRename.Invalid(nn); if (bad != null) { c.Flash("triangle-exclamation", bad, 3); FocusList(); return; }
            if (!c.S.ShowExtensions && !e.IsDir && Path.GetExtension(e.Name).Length > 0 && Path.GetExtension(nn).Length == 0) nn += Path.GetExtension(e.Name);
            w.Rename(this, e, nn);
            FocusList();
        }

        // ================================================================ right-click
        void ShowMenu(DependencyObject src)
        {
            if (Active == null || Active.Model == null || Active.Loc.Path == null) return;
            var it = ItemAt(src);
            var sel = it == null ? new List<FileEntry>() : Selected;
            w.ShowContextMenu(this, sel);
        }
    }

    // ---- the address bar: breadcrumbs, or a text box while you type a path
    public class AddressBar : Border
    {
        readonly Pane pane;
        readonly StackPanel crumbs = new StackPanel { Orientation = Orientation.Horizontal };
        readonly ScrollViewer scroll;
        readonly TextBox box = new TextBox { Visibility = Visibility.Collapsed, VerticalContentAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(0), Padding = new Thickness(8, 0, 8, 0), FontSize = 12.5 };
        string path, query;
        public AddressBar(Pane p)
        {
            pane = p;
            Background = Ui.Res("Bg"); BorderBrush = Ui.Res("Line"); BorderThickness = new Thickness(1); CornerRadius = new CornerRadius(10); Height = 34; MinWidth = 120; Cursor = Cursors.IBeam;
            box.Background = Brushes.Transparent; box.Foreground = Ui.Res("Text"); box.CaretBrush = Accent.Brush;
            scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = crumbs, Margin = new Thickness(4, 0, 4, 0) };
            var g = new Grid(); g.Children.Add(scroll); g.Children.Add(box);
            Child = g;
            MouseLeftButtonDown += (s, e) => { if (box.Visibility != Visibility.Visible && !(e.OriginalSource is Button) && FindButton(e.OriginalSource as DependencyObject) == null) { Edit(); e.Handled = true; } };
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { var t = box.Text.Trim(); EndEdit(); pane.Dispatcher.BeginInvoke(new Action(() => GoTo(t))); e.Handled = true; }
                else if (e.Key == Key.Escape) { EndEdit(); pane.FocusList(); e.Handled = true; }
            };
            box.LostKeyboardFocus += (s, e) => EndEdit();
            scroll.SizeChanged += (s, e) => { if (e.WidthChanged) { Fit(); scroll.ScrollToRightEnd(); } };
            crumbs.SizeChanged += (s, e) => scroll.ScrollToRightEnd();
        }
        static Button FindButton(DependencyObject d) { while (d != null) { var b = d as Button; if (b != null) return b; d = d is Visual ? VisualTreeHelper.GetParent(d) : null; } return null; }
        public bool Editing { get { return box.Visibility == Visibility.Visible; } }
        public void Edit()
        {
            box.Text = path ?? ""; box.Visibility = Visibility.Visible; scroll.Visibility = Visibility.Hidden;
            BorderBrush = Accent.Brush; box.Focus(); box.SelectAll();
        }
        void EndEdit() { if (box.Visibility != Visibility.Visible) return; box.Visibility = Visibility.Collapsed; scroll.Visibility = Visibility.Visible; BorderBrush = Ui.Res("Line"); }
        void GoTo(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            var t = Environment.ExpandEnvironmentVariables(text.Trim('"'));
            if (t.Equals("home", StringComparison.OrdinalIgnoreCase)) { pane.Navigate(null); return; }
            if (t.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                var item = Shell.Item(t); var p = Shell.PathOf(item); Shell.Release(item);
                if (p == null) { pane.Dispatcher.BeginInvoke(new Action(() => { try { System.Diagnostics.Process.Start("explorer.exe", t); } catch { } })); return; }
                t = p;
            }
            try
            {
                if (t.Length == 2 && t[1] == ':') t += "\\";
                if (Directory.Exists(t)) { pane.Navigate(Path.GetFullPath(t)); return; }
                if (File.Exists(t)) { var full = Path.GetFullPath(t); pane.Navigate(Path.GetDirectoryName(full)); pane.SelectWhenThere(new[] { Path.GetFileName(full) }, null); return; }
            }
            catch { }
            Controller.Current.Flash("triangle-exclamation", "Windows can't find \"" + text + "\".", 3);
        }
        public void SetPath(string p, string q)
        {
            path = p; query = q; crumbs.Children.Clear();
            if (p == null) { pairs = null; crumbs.Children.Add(Crumb("Home", null, true)); return; }
            var parts = new List<KeyValuePair<string, string>>();   // label, path
            var t = p.TrimEnd('\\');
            if (t.StartsWith(@"\\"))
            {
                var segs = t.Substring(2).Split('\\'); var root = @"\\" + segs[0] + (segs.Length > 1 ? "\\" + segs[1] : "");
                parts.Add(new KeyValuePair<string, string>(root, root)); var acc = root;
                for (int i = 2; i < segs.Length; i++) { acc += "\\" + segs[i]; parts.Add(new KeyValuePair<string, string>(segs[i], acc)); }
            }
            else
            {
                var segs = t.Split('\\'); var acc = segs[0] + "\\";
                parts.Add(new KeyValuePair<string, string>(segs[0], acc));
                for (int i = 1; i < segs.Length; i++) { acc = Path.Combine(acc, segs[i]); parts.Add(new KeyValuePair<string, string>(segs[i], acc)); }
            }
            crumbs.Children.Add(Crumb("Home", null, false));
            crumbs.Children.Add(Arrow(null, parts[0].Value));
            // "..." stands in for the leading parts that don't fit (its menu lists them)
            var more = new Button { Style = Ui.St("Flat"), Padding = new Thickness(6, 3, 6, 3), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Content = Icons.Make("ellipsis", 12, Ui.Res("Muted")), Visibility = Visibility.Collapsed, ToolTip = "More of the path" };
            more.Click += (s, e) =>
            {
                var menu = new ContextMenu { PlacementTarget = more, Placement = PlacementMode.Bottom };
                for (int i = 0; i < hidden; i++) { var target = shown[i].Value; var mi = new MenuItem { Header = shown[i].Key, Icon = Icons.Make("folder", 13, Pal.B("#E8B84A")) }; mi.Click += (s2, e2) => pane.Navigate(target); menu.Items.Add(mi); }
                menu.IsOpen = true;
            };
            crumbs.Children.Add(more); moreBtn = more;
            pairs = new List<UIElement[]>(); shown = parts;
            for (int i = 0; i < parts.Count; i++)
            {
                var cb = Crumb(parts[i].Key, parts[i].Value, i == parts.Count - 1 && q == null); var ab = Arrow(parts[i].Value, i + 1 < parts.Count ? parts[i + 1].Value : null);
                crumbs.Children.Add(cb); crumbs.Children.Add(ab); pairs.Add(new UIElement[] { cb, ab });
            }
            if (q != null) crumbs.Children.Add(new TextBlock { Text = "Search: " + q, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0), Foreground = Accent.Brush, FontWeight = FontWeights.SemiBold });
            Fit();
        }
        List<UIElement[]> pairs; List<KeyValuePair<string, string>> shown; Button moreBtn; int hidden;
        void Fit()
        {
            if (pairs == null || moreBtn == null) return;
            double avail = scroll.ActualWidth > 0 ? scroll.ActualWidth : ActualWidth - 10; if (avail <= 0) return;
            foreach (var p in pairs) { p[0].Visibility = Visibility.Visible; p[1].Visibility = Visibility.Visible; }
            moreBtn.Visibility = Visibility.Collapsed; hidden = 0;
            crumbs.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            while (crumbs.DesiredSize.Width > avail && hidden < pairs.Count - 1)
            {
                pairs[hidden][0].Visibility = Visibility.Collapsed; pairs[hidden][1].Visibility = Visibility.Collapsed; hidden++;
                moreBtn.Visibility = Visibility.Visible;
                crumbs.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            }
        }
        Button Crumb(string label, string target, bool current)
        {
            var b = new Button { Content = new TextBlock { Text = label, FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal }, Style = Ui.St("Flat"), Padding = new Thickness(6, 3, 6, 3), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
            if (label == "Home") b.Content = Icons.WithText("house", "Home", 12, Ui.Res("Muted"));
            b.Click += (s, e) => pane.Navigate(target);
            b.ToolTip = target ?? "Home";
            return b;
        }
        // the arrow after a part: the folders inside it (the current one in bold)
        Button Arrow(string folder, string next)
        {
            var b = new Button { Style = Ui.St("Flat"), Padding = new Thickness(3, 4, 3, 4), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Content = Icons.Make("chevron-right", 8, Ui.Res("Muted")), ToolTip = "Folders here" };
            b.Click += (s, e) =>
            {
                var menu = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom, MaxHeight = 520 };
                var list = new List<KeyValuePair<string, string>>();
                if (folder == null) { foreach (var pl in Places.All().Where(x => x.Group == "drives" || x.Group == "network")) list.Add(new KeyValuePair<string, string>(pl.Name, pl.Path)); }
                else
                {
                    try
                    {
                        var dirs = new List<string>();
                        DirLister.List(folder, System.Threading.CancellationToken.None, l => { foreach (var en in l) if (en.IsDir && !en.IsSystemHidden && (!en.IsHidden || Controller.Current.S.ShowHidden)) dirs.Add(en.Name); }, 4096, 1000);
                        dirs.Sort(Natural.Compare);
                        foreach (var d in dirs.Take(400)) list.Add(new KeyValuePair<string, string>(d, Path.Combine(folder, d)));
                    }
                    catch { }
                }
                if (list.Count == 0) menu.Items.Add(new MenuItem { Header = "(no folders)", IsEnabled = false });
                foreach (var kv in list)
                {
                    var target = kv.Value;
                    var mi = new MenuItem { Header = kv.Key, Icon = Icons.Make("folder", 13, Pal.B("#E8B84A")) };
                    if (next != null && string.Equals(target.TrimEnd('\\'), next.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) mi.FontWeight = FontWeights.SemiBold;
                    mi.Click += (s2, e2) => pane.Navigate(target);
                    menu.Items.Add(mi);
                }
                menu.IsOpen = true;
            };
            return b;
        }
    }
}
