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
        public List<string> Columns;                 // besides Name (Cols.All keys); null = not decided yet for this folder
        public SizeColumnJob SizeJob; public bool SpaceMode;
        public BinFilter BinFilter = new BinFilter();   // 1.4: the Recycle Bin view's filters (per tab)
        public string FoldersOnTop, GroupDates;        // 1.8: this tab's own choices (null = the global ones; GroupDates "on" / "off")
        public Border Header; public TextBlock HeaderText; public Image HeaderIcon;
        public string Title { get { return Loc.Query != null ? "Search: " + Loc.Query : RecycleBin.Is(Loc.Path) ? "Recycle Bin" : Places.Pretty(Loc.Path); } }
        public string Kind { get { return Loc.IsHome ? "home" : RecycleBin.Is(Loc.Path) ? "recycle" : Model != null ? Model.Kind : MtpPath.Is(Loc.Path) ? "mtp" : ZipPath.IsZip(Loc.Path) ? "zip" : "fs"; } }
        public TabState State() { return new TabState { Path = Loc.Path, View = View, Sort = Sort, Desc = Desc, FoldersOnTop = FoldersOnTop, GroupByDate = GroupDates }; }
    }

    public static class Templates
    {
        const string Ns = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
        static DataTemplate T(string body) { return (DataTemplate)XamlReader.Parse("<DataTemplate " + Ns + "><DataTemplate.Resources><BooleanToVisibilityConverter x:Key=\"Vis\"/></DataTemplate.Resources>" + body + "</DataTemplate>"); }
        const string Edit = "<TextBox Tag=\"rename\" Visibility=\"{Binding IsEditing, Converter={StaticResource Vis}}\" Text=\"{Binding EditText, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}\" " +
            "Background=\"{DynamicResource Panel}\" Foreground=\"{DynamicResource Text}\" BorderBrush=\"{DynamicResource SelLine}\" BorderThickness=\"1\" Padding=\"2,1\" CaretBrush=\"{DynamicResource Text}\"/>";
        // 1.2: the colour tags as dots
        const string Dots = "<ItemsControl ItemsSource=\"{Binding TagBrushes}\" Focusable=\"False\" IsHitTestVisible=\"False\" {0}><ItemsControl.ItemsPanel><ItemsPanelTemplate><StackPanel Orientation=\"Horizontal\"/></ItemsPanelTemplate></ItemsControl.ItemsPanel>" +
            "<ItemsControl.ItemTemplate><DataTemplate><Ellipse Width=\"9\" Height=\"9\" Margin=\"0,0,3,0\" Fill=\"{Binding}\" Stroke=\"{DynamicResource Panel}\" StrokeThickness=\"1\"/></DataTemplate></ItemsControl.ItemTemplate></ItemsControl>";
        public static DataTemplate NameCell()
        {
            return T("<DockPanel Opacity=\"{Binding Opacity}\" Margin=\"4,0,0,0\"><Image Source=\"{Binding Icon}\" Width=\"16\" Height=\"16\" Margin=\"0,0,8,0\" DockPanel.Dock=\"Left\" RenderOptions.BitmapScalingMode=\"HighQuality\"/>" +
                Dots.Replace("{0}", "DockPanel.Dock=\"Right\" VerticalAlignment=\"Center\" Margin=\"6,0,2,0\"") + TorrentBadge + GloamBadge +
                "<Grid><TextBlock Text=\"{Binding DisplayName}\" TextTrimming=\"CharacterEllipsis\" VerticalAlignment=\"Center\" Visibility=\"{Binding NotEditing, Converter={StaticResource Vis}}\"/>" + Edit + "</Grid></DockPanel>");
        }
        public static DataTemplate TextCell(string prop, bool muted, bool right)
        {
            return T("<TextBlock Text=\"{Binding " + prop + "}\" TextTrimming=\"CharacterEllipsis\" Margin=\"4,0\"" + (muted ? " Foreground=\"{DynamicResource Muted}\"" : "") + (right ? " TextAlignment=\"Right\"" : "") + "/>");
        }
        public static DataTemplate StatusCell()
        {
            return T("<Grid Background=\"Transparent\" ToolTip=\"{Binding StatusText}\" Margin=\"4,0\"><Path Data=\"{Binding StatusGeo}\" Fill=\"{Binding StatusBrush}\" Stretch=\"Uniform\" Width=\"13\" Height=\"13\" HorizontalAlignment=\"Left\" VerticalAlignment=\"Center\"/></Grid>");
        }
        // 1.7: the Tags column - the dots and the tags' names
        public static DataTemplate TagCell()
        {
            return T("<DockPanel Margin=\"4,0\" ToolTip=\"{Binding TagText}\">" + Dots.Replace("{0}", "DockPanel.Dock=\"Left\" VerticalAlignment=\"Center\" Margin=\"0,0,4,0\"") +
                "<TextBlock Text=\"{Binding TagText}\" TextTrimming=\"CharacterEllipsis\" Foreground=\"{DynamicResource Muted}\" VerticalAlignment=\"Center\"/></DockPanel>");
        }
        // 1.8: Hallow Torrents' badge next to the name (an arrow with the percentage while downloading, pause, a tick, a warning)
        const string TorrentBadge = "<StackPanel Orientation=\"Horizontal\" DockPanel.Dock=\"Right\" VerticalAlignment=\"Center\" Margin=\"6,0,2,0\" Background=\"Transparent\" Visibility=\"{Binding TorrentVis}\" ToolTip=\"{Binding TorrentTip}\">" +
            "<Path Data=\"{Binding TorrentGeo}\" Fill=\"{Binding TorrentBrush}\" Stretch=\"Uniform\" Width=\"11\" Height=\"11\" VerticalAlignment=\"Center\"/>" +
            "<TextBlock Text=\"{Binding TorrentPct}\" Foreground=\"{DynamicResource Muted}\" FontSize=\"11\" Margin=\"4,0,0,0\" VerticalAlignment=\"Center\"/></StackPanel>";
        // 1.9: the "On Gloam" badge (the Gloam crescent: filled = on Gloam, amber + Gloam's resolution = lower quality, an outline = not yet);
        // the automation name says which ("On Gloam" / "Not on Gloam yet" / "On Gloam in lower quality"), the tooltip what it matched
        const string GloamBadge = "<Border Tag=\"gloam-badge\" DockPanel.Dock=\"Right\" VerticalAlignment=\"Center\" Margin=\"6,0,2,0\" Background=\"Transparent\" Visibility=\"{Binding GloamVis}\" ToolTip=\"{Binding GloamTip}\" AutomationProperties.Name=\"{Binding GloamText}\" AutomationProperties.HelpText=\"{Binding GloamTip}\">" +
            "<StackPanel Orientation=\"Horizontal\"><Path Data=\"{Binding GloamGeo}\" Fill=\"{Binding GloamFill}\" Stroke=\"{Binding GloamStroke}\" StrokeThickness=\"1.2\" Stretch=\"Uniform\" Width=\"11\" Height=\"11\" VerticalAlignment=\"Center\"/>" +
            "<TextBlock Text=\"{Binding GloamShort}\" Foreground=\"{Binding GloamTextBrush}\" FontSize=\"11\" Margin=\"{Binding GloamShortGap}\" VerticalAlignment=\"Center\"/></StackPanel></Border>";
        // 1.8: the Torrent column - the badge and "Downloading 45%" / "Paused" / "Completed" / "Seeding"
        public static DataTemplate TorrentCell()
        {
            return T("<DockPanel Margin=\"4,0\" Background=\"Transparent\" ToolTip=\"{Binding TorrentTip}\"><Path Data=\"{Binding TorrentGeo}\" Fill=\"{Binding TorrentBrush}\" Stretch=\"Uniform\" Width=\"11\" Height=\"11\" Margin=\"0,0,6,0\" VerticalAlignment=\"Center\" DockPanel.Dock=\"Left\" Visibility=\"{Binding TorrentVis}\"/>" +
                "<TextBlock Text=\"{Binding TorrentText}\" TextTrimming=\"CharacterEllipsis\" Foreground=\"{DynamicResource Muted}\" VerticalAlignment=\"Center\"/></DockPanel>");
        }
        // 1.8: the date group headers (like Explorer's: click to fold; muted small capitals like Hallow's section labels, with the count).
        // The inner panel is a VirtualizingStackPanel, so a grouped 100,000-item folder still only builds the rows on screen.
        public static GroupStyle DateGroupStyle()
        {
            return (GroupStyle)XamlReader.Parse("<GroupStyle " + Ns + "><GroupStyle.Panel><ItemsPanelTemplate><VirtualizingStackPanel/></ItemsPanelTemplate></GroupStyle.Panel>" +
                "<GroupStyle.ContainerStyle><Style TargetType=\"GroupItem\"><Setter Property=\"Focusable\" Value=\"False\"/><Setter Property=\"Template\"><Setter.Value><ControlTemplate TargetType=\"GroupItem\">" +
                "<StackPanel><ToggleButton x:Name=\"h\" Tag=\"group-header\" Focusable=\"False\" Cursor=\"Hand\" IsChecked=\"{Binding Name.Expanded, Mode=TwoWay}\" HorizontalAlignment=\"Stretch\" HorizontalContentAlignment=\"Left\">" +
                "<ToggleButton.Template><ControlTemplate TargetType=\"ToggleButton\"><Border x:Name=\"b\" Background=\"Transparent\" CornerRadius=\"6\" Margin=\"4,8,4,2\" Padding=\"10,4,10,4\">" +
                "<StackPanel Orientation=\"Horizontal\"><Path x:Name=\"chev\" Data=\"M1,2.5 L5,6.5 L9,2.5\" Stroke=\"{DynamicResource Muted}\" StrokeThickness=\"1.6\" StrokeStartLineCap=\"Round\" StrokeEndLineCap=\"Round\" Width=\"10\" Height=\"9\" VerticalAlignment=\"Center\" Margin=\"0,0,9,0\" RenderTransformOrigin=\"0.5,0.5\"/>" +
                "<TextBlock Text=\"{Binding Name.Upper}\" FontSize=\"11\" FontWeight=\"SemiBold\" Foreground=\"{DynamicResource Muted}\" VerticalAlignment=\"Center\"/>" +
                "<TextBlock Text=\"{Binding ItemCount}\" FontSize=\"11\" Foreground=\"{DynamicResource Muted}\" Opacity=\"0.65\" Margin=\"8,0,0,0\" VerticalAlignment=\"Center\"/></StackPanel></Border>" +
                "<ControlTemplate.Triggers><Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"b\" Property=\"Background\" Value=\"{DynamicResource HoverBg}\"/></Trigger>" +
                "<Trigger Property=\"IsChecked\" Value=\"False\"><Setter TargetName=\"chev\" Property=\"RenderTransform\"><Setter.Value><RotateTransform Angle=\"-90\"/></Setter.Value></Setter></Trigger></ControlTemplate.Triggers>" +
                "</ControlTemplate></ToggleButton.Template></ToggleButton><ItemsPresenter x:Name=\"items\"/></StackPanel>" +
                "<ControlTemplate.Triggers><Trigger SourceName=\"h\" Property=\"IsChecked\" Value=\"False\"><Setter TargetName=\"items\" Property=\"Visibility\" Value=\"Collapsed\"/></Trigger></ControlTemplate.Triggers>" +
                "</ControlTemplate></Setter.Value></Setter></Style></GroupStyle.ContainerStyle></GroupStyle>");
        }
        // 1.3: the Git badge
        public static DataTemplate GitCell()
        {
            return T("<TextBlock Text=\"{Binding GitText}\" Foreground=\"{Binding GitBrush}\" ToolTip=\"{Binding GitTip}\" FontWeight=\"SemiBold\" FontFamily=\"Consolas\" Margin=\"4,0\" HorizontalAlignment=\"Center\"/>");
        }
        public static DataTemplate ShareCell()
        {
            return T("<DockPanel Margin=\"4,0\"><TextBlock Text=\"{Binding ShareText}\" Width=\"44\" TextAlignment=\"Right\" DockPanel.Dock=\"Right\" Foreground=\"{DynamicResource Muted}\"/>" +
                "<ProgressBar Style=\"{DynamicResource Prog}\" Maximum=\"100\" Value=\"{Binding SharePct, Mode=OneWay}\" VerticalAlignment=\"Center\" Margin=\"0,0,6,0\"/></DockPanel>");
        }
        public static DataTemplate Tile()
        {
            return T("<StackPanel Width=\"116\" Opacity=\"{Binding Opacity}\" Margin=\"0,10,0,4\" ToolTip=\"{Binding Tip}\" ToolTipService.InitialShowDelay=\"900\">" +
                "<Grid Width=\"76\" Height=\"76\" HorizontalAlignment=\"Center\"><Image Source=\"{Binding Thumb}\" Width=\"76\" Height=\"76\" Stretch=\"Uniform\" RenderOptions.BitmapScalingMode=\"HighQuality\"/>" +
                "<Path Data=\"{Binding StatusGeo}\" Fill=\"{Binding StatusBrush}\" Stretch=\"Uniform\" Width=\"14\" Height=\"14\" HorizontalAlignment=\"Right\" VerticalAlignment=\"Bottom\" Margin=\"0,0,-4,-2\" ToolTip=\"{Binding StatusText}\"/>" +
                Dots.Replace("{0}", "HorizontalAlignment=\"Left\" VerticalAlignment=\"Bottom\" Margin=\"-2,0,0,-2\"") +
                "<Border HorizontalAlignment=\"Right\" VerticalAlignment=\"Top\" Margin=\"0,-2,-8,0\" CornerRadius=\"8\" Background=\"{DynamicResource Panel}\" Padding=\"5,2,5,2\" Visibility=\"{Binding TorrentVis}\" ToolTip=\"{Binding TorrentTip}\">" +
                "<StackPanel Orientation=\"Horizontal\"><Path Data=\"{Binding TorrentGeo}\" Fill=\"{Binding TorrentBrush}\" Stretch=\"Uniform\" Width=\"10\" Height=\"10\" VerticalAlignment=\"Center\"/>" +
                "<TextBlock Text=\"{Binding TorrentPct}\" FontSize=\"10.5\" Margin=\"3,0,0,0\" VerticalAlignment=\"Center\"/></StackPanel></Border>" +
                // 1.9: the Gloam badge, top left on the tile
                "<Border Tag=\"gloam-badge\" HorizontalAlignment=\"Left\" VerticalAlignment=\"Top\" Margin=\"-8,-2,0,0\" CornerRadius=\"8\" Background=\"{DynamicResource Panel}\" Padding=\"5,2,5,2\" Visibility=\"{Binding GloamVis}\" ToolTip=\"{Binding GloamTip}\" AutomationProperties.Name=\"{Binding GloamText}\" AutomationProperties.HelpText=\"{Binding GloamTip}\">" +
                "<StackPanel Orientation=\"Horizontal\"><Path Data=\"{Binding GloamGeo}\" Fill=\"{Binding GloamFill}\" Stroke=\"{Binding GloamStroke}\" StrokeThickness=\"1.2\" Stretch=\"Uniform\" Width=\"10\" Height=\"10\" VerticalAlignment=\"Center\"/>" +
                "<TextBlock Text=\"{Binding GloamShort}\" Foreground=\"{Binding GloamTextBrush}\" FontSize=\"10.5\" Margin=\"{Binding GloamShortGap}\" VerticalAlignment=\"Center\"/></StackPanel></Border></Grid>" +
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
        GridViewColumn nameCol, folderCol, shareCol;
        readonly Dictionary<string, GridViewColumn> cols = new Dictionary<string, GridViewColumn>();
        readonly ContentControl home = new ContentControl();
        readonly Border banner = new Border { Visibility = Visibility.Collapsed, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(6, 0, 6, 6), CornerRadius = new CornerRadius(12) };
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
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // 1.1: the zip / Recycle Bin bar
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
            FilterBox = new TextBox { Style = Ui.St("Search"), ToolTip = "Typing filters this folder. Enter searches everything under it (Hallow Find's index when it has one). Shift+Enter (or content:words) searches inside the files. Esc clears." };
            var filterWrap = new Grid { Margin = new Thickness(6, 0, 0, 0) };   // 1.14.1: the gap is outside, so the hint and the magnifier line up with the box
            filterWrap.Children.Add(FilterBox);
            var mag = Icons.Make("magnifying-glass", 13, Ui.Res("Muted")); mag.HorizontalAlignment = HorizontalAlignment.Left; mag.Margin = new Thickness(12, 0, 0, 0); mag.IsHitTestVisible = false; filterWrap.Children.Add(mag);
            var hint = new TextBlock { Text = "Filter / search", Foreground = Ui.Res("Muted"), Margin = new Thickness(37, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
            filterWrap.Children.Add(hint);
            FilterBox.TextChanged += (s, e) => { hint.Visibility = FilterBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (Active != null && Active.Model != null && Active.Loc.Query == null) Active.Model.Filter = ContentQuery.Is(FilterBox.Text) ? "" : FilterBox.Text; if (binBar != null) binBar.Sync(); };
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
            banner.Background = Ui.Res("Panel");   // 1.5: a soft card, no line
            Grid.SetRow(banner, 2); root.Children.Add(banner);
            Grid.SetRow(body, 3); root.Children.Add(body);

            // ---- status
            var st = new DockPanel { Margin = new Thickness(12, 0, 12, 0) }; status.Foreground = Ui.Res("Muted");
            st.Children.Add(status); Grid.SetRow(st, 4); root.Children.Add(st);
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
        // 1.5: in dual pane the active pane is the one whose open tab has the accent underline (the other pane's is grey); no frame line. With one pane there's no underline (1.14)
        public bool IsActive { get { return isActive; } set { isActive = value; focusLine.Background = Brushes.Transparent; if (Active != null && Active.Header != null) UpdateHeader(Active); } }

        // ================================================================ the list
        public BoxSelect Box;
        public void SelectionDone() { UpdateStatus(); w.SelectionChanged(this); }
        void BuildList()
        {
            List.Style = Ui.St("List"); List.ItemContainerStyle = Ui.St("Row");
            List.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            List.Resources[SystemColors.ControlBrushKey] = Ui.Res("Bg");   // the scroll bars' corner square
            grid.ColumnHeaderContainerStyle = Ui.St("ColHead");
            nameCol = Col("Name", "name", 320, Templates.NameCell());
            cols["git"] = Col("Git", "git", 46, Templates.GitCell());
            cols["tags"] = Col("Tags", "tags", 150, Templates.TagCell());   // 1.7
            cols["torrent"] = Col("Torrent", "torrent", 140, Templates.TorrentCell());   // 1.8: Hallow Torrents
            cols["status"] = Col("Status", "status", 58, Templates.StatusCell());
            cols["date"] = Col("Date modified", "date", 150, Templates.TextCell("DateText", true, false));
            cols["created"] = Col("Date created", "created", 150, Templates.TextCell("CreatedText", true, false));
            cols["type"] = Col("Type", "type", 140, Templates.TextCell("TypeText", true, false));
            cols["size"] = Col("Size", "size", 96, Templates.TextCell("SizeText", false, true));
            cols["dims"] = Col("Dimensions", "dims", 104, Templates.TextCell("DimsText", true, false));
            cols["duration"] = Col("Duration", "duration", 80, Templates.TextCell("DurationText", true, true));
            folderCol = Col("Folder", "folder", 220, Templates.TextCell("FolderText", true, false));
            shareCol = Col("Share", "size", 150, Templates.ShareCell());
            grid.Columns.Add(nameCol); foreach (var k in Cols.Default) grid.Columns.Add(cols[k]);
            List.View = grid;
            VirtualizingPanel.SetIsVirtualizingWhenGrouping(List, true);   // 1.8: date groups keep the list virtualized
            List.AllowDrop = true;
            List.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler(HeaderClick));
            List.MouseDoubleClick += (s, e) => { var it = ItemAt(e.OriginalSource as DependencyObject); if (it != null && e.ChangedButton == MouseButton.Left) { w.Open(this, new List<FileEntry> { it }, false); e.Handled = true; } };
            Box = new BoxSelect(this, List);   // 1.13
            List.SelectionChanged += (s, e) => { if (!Box.Quiet) SelectionDone(); };
            List.ContextMenuOpening += (s, e) => { e.Handled = true; if (InHeader(e.OriginalSource as DependencyObject)) ColumnMenu(); else ShowMenu(e.OriginalSource as DependencyObject); };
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
                else if (e.ChangedButton == MouseButton.Middle) { var it = ItemAt(e.OriginalSource as DependencyObject); if (it != null && it.IsDir && Kind != "recycle") { NewTab(it.FullPath, false); e.Handled = true; } }
            };
            List.MouseLeftButtonDown += (s, e) => { if (ItemAt(e.OriginalSource as DependencyObject) == null) { if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0) List.SelectedItems.Clear(); List.Focus(); } };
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
        // the columns the tab wants, in order (the Recycle Bin and searches have their own); Name first
        public List<string> WantedColumns(Tab t)
        {
            if (t == null) return Cols.Default.ToList();
            if (t.Kind == "recycle") return new List<string> { "date", "type", "size" };
            if (t.Columns == null)
            {
                var l = c.S.DefaultColumns;
                if (t.Kind == "fs" && t.Loc.Query == null && CloudStatus.InCloudFolder(t.Loc.Path) && !l.Contains("status")) l.Insert(0, "status");
                if (InRepo(t) && !l.Contains("git")) l.Insert(0, "git");   // 1.3: a Git working tree shows its badges by itself
                t.Columns = l;
            }
            var r = Cols.Clean(t.Columns);
            if (!InRepo(t)) r.Remove("git");   // never without git.exe or outside a repository
            return r;
        }
        static bool InRepo(Tab t) { return t != null && t.Loc.Query == null && t.Model != null && t.Model.GitRoot != null; }
        // rebuilds the header row for the active tab, then fits it
        void ApplyColumns()
        {
            var t = Active; var want = WantedColumns(t);
            bool search = t != null && t.Loc.Query != null, recycle = t != null && t.Kind == "recycle", space = t != null && t.SpaceMode;
            var list = new List<GridViewColumn> { nameCol };
            if (search || recycle) list.Add(folderCol);
            foreach (var k in want) list.Add(cols[k]);
            if (space) list.Add(shareCol);
            if (!grid.Columns.SequenceEqual(list)) { grid.Columns.Clear(); foreach (var x in list) grid.Columns.Add(x); }
            shown = want; UpdateHeaders(); FitName();
        }
        List<string> shown = Cols.Default.ToList();
        // Name takes what's left; in a narrow pane (dual pane, preview open) the less important columns step aside instead of a
        // sideways scroll: Date created, Dimensions, Duration, Type, Status, then Date modified (Size always stays)
        public void FitName()
        {
            if (List.View != grid || List.ActualWidth <= 0) return;
            double room = List.ActualWidth - 30;
            cols["size"].Width = room < 520 ? 84 : 96; cols["date"].Width = room < 640 ? 146 : 156; cols["created"].Width = cols["date"].Width;
            bool search = grid.Columns.Contains(folderCol), share = grid.Columns.Contains(shareCol);
            double fixedW = (search ? folderCol.Width : 0) + (share ? shareCol.Width : 0);
            var keep = shown.ToList();
            foreach (var drop in new[] { "created", "dims", "duration", "type", "tags", "torrent", "status", "git", "date" })
            {
                if (room - fixedW - keep.Sum(k => cols[k].Width) >= 170) break;
                keep.Remove(drop);
            }
            var list = new List<GridViewColumn> { nameCol };
            if (search) list.Add(folderCol);
            foreach (var k in shown) if (keep.Contains(k)) list.Add(cols[k]);
            if (share) list.Add(shareCol);
            if (!grid.Columns.SequenceEqual(list)) { grid.Columns.Clear(); foreach (var x in list) grid.Columns.Add(x); }
            double others = grid.Columns.Where(x => x != nameCol).Sum(x => x.Width);
            nameCol.Width = Math.Max(150, room - others);
        }
        public List<string> VisibleColumnKeys { get { return grid.Columns.Select(x => (string)((GridViewColumnHeader)x.Header).Tag).ToList(); } }   // tests
        static bool InHeader(DependencyObject d) { while (d != null) { if (d is GridViewColumnHeader || d is GridViewHeaderRowPresenter) return true; if (d is ListViewItem) return false; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); } return false; }
        // right-click on the header row: the column chooser
        void ColumnMenu()
        {
            var t = Active; if (t == null || t.Model == null || t.Kind == "recycle") return;
            var m = new ContextMenu { Placement = PlacementMode.MousePoint };
            foreach (var k in Cols.All)
            {
                if (k == "git" && !InRepo(t)) continue;
                var key = k; bool on = WantedColumns(t).Contains(k);
                var mi = new MenuItem { Header = Cols.Label(k), IsCheckable = true, IsChecked = on, StaysOpenOnClick = true };
                mi.Click += (s, e) => ToggleColumn(key);
                m.Items.Add(mi);
            }
            m.Items.Add(new Separator());
            var def = new MenuItem { Header = "Use these columns for new folders" }; def.Click += (s, e) => { c.S.Columns = WantedColumns(t); c.S.Save(); c.Flash("table-list", "New folders start with these columns.", 2); };
            var reset = new MenuItem { Header = "Reset this folder's columns" }; reset.Click += (s, e) => { t.Columns = null; ApplyColumns(); Remember(); };
            m.Items.Add(def); m.Items.Add(reset);
            m.IsOpen = true;
        }
        public void ToggleColumn(string key)
        {
            var t = Active; if (t == null) return;
            var l = WantedColumns(t); if (l.Contains(key)) l.Remove(key); else l.Add(key);
            t.Columns = Cols.Clean(l);
            if (!t.Columns.Contains(t.Sort) && t.Sort != "name" && t.Sort != "folder" && key == t.Sort) SetSort("name", false);
            ApplyColumns(); Remember();
        }
        public void SetColumns(List<string> keys) { if (Active == null) return; Active.Columns = Cols.Clean(keys); ApplyColumns(); Remember(); }
        // per-folder view memory: what this folder looks like now (view, sort, columns)
        void Remember()
        {
            var t = Active; if (t == null || t.Loc.Path == null || t.Loc.Query != null || t.SpaceMode || t.Kind == "recycle") return;
            c.S.RememberView(t.Loc.Path, t.View, t.Sort, t.Desc, t.Columns, t.FoldersOnTop, t.GroupDates); c.SaveSettingsSoon();
        }
        // a folder opened in a tab: its remembered look, else the tab keeps its view / sort and gets the default columns
        static void Recall(Controller c, Tab t)
        {
            if (t.Loc.Path == null || t.Loc.Query != null) return;
            var fv = c.S.ViewFor(t.Loc.Path);
            if (fv != null) { t.View = fv.View == "icons" ? "icons" : "details"; t.Sort = fv.Sort ?? "name"; t.Desc = fv.Desc; t.Columns = fv.Columns == null ? null : Cols.Clean(fv.Columns); t.FoldersOnTop = fv.FoldersOnTop; t.GroupDates = fv.GroupByDate; }
            else { t.Columns = null; t.FoldersOnTop = null; t.GroupDates = null; }   // 1.8: a folder without its own choices follows the global ones
            if (t.Kind == "recycle") { t.Sort = t.Sort == "name" || t.Sort == "size" || t.Sort == "type" || t.Sort == "folder" ? t.Sort : "date"; if (fv == null) { t.Sort = "date"; t.Desc = true; } t.View = "details"; }
        }
        void HeaderClick(object s, RoutedEventArgs e)
        {
            var h = e.OriginalSource as GridViewColumnHeader; if (h == null || h.Tag == null || Active == null || Active.Model == null) return;
            var key = (string)h.Tag;
            bool desc = key == Active.Sort ? !Active.Desc : key == "date" || key == "size" || key == "created" || key == "dims" || key == "duration" || key == "git";
            SetSort(key, desc);
        }
        public void SetSort(string key, bool desc)
        {
            if (Active == null) return;
            Active.Sort = key; Active.Desc = desc;
            if (Active.Model != null)
            {
                var keep = SelectedNames(); var m = Active.Model;
                if (!(m.GroupDates && !m.SpaceMode && FolderOrder.IsDateKey(key))) ClearGrouping();   // ungroup first: no regrouping of a list about to lose its groups
                m.SetSort(key, desc); UpdateGrouping(); Reselect(keep);
            }
            UpdateHeaders(); w.SaveSessionSoon(); Remember();
            if (binBar != null) binBar.Sync();
        }

        // ---- 1.8: "Keep folders on top" and "Group by date" (the tab's own choice, else the global one)
        public string FoldersMode(Tab t) { return FolderOrder.Normalize(t != null && t.FoldersOnTop != null ? t.FoldersOnTop : c.S.FoldersOnTop); }
        public bool GroupOn(Tab t) { return t != null && t.GroupDates != null ? t.GroupDates == "on" : c.S.GroupByDate; }
        // the View menu: this folder (remembered with its view) and, from now on, the default for folders without their own choice
        public void SetFoldersOnTop(string mode)
        {
            mode = FolderOrder.Normalize(mode); c.S.FoldersOnTop = mode;
            if (Active != null) Active.FoldersOnTop = mode;
            Remember(); c.ListPrefsChanged(); c.SaveSettingsSoon(); w.SaveSessionSoon();
        }
        public void SetGroupByDate(bool on)
        {
            c.S.GroupByDate = on;
            if (Active != null) Active.GroupDates = on ? "on" : "off";
            Remember(); c.ListPrefsChanged(); c.SaveSettingsSoon(); w.SaveSessionSoon();
        }
        // after a choice changed: every tab's list follows (the open one keeps its selection)
        public void ApplyListPrefs()
        {
            foreach (var t in Tabs)
            {
                var m = t.Model; if (m == null) continue;
                var mode = FoldersMode(t); bool g = GroupOn(t);
                if (m.FoldersOnTop == mode && m.GroupDates == g) continue;
                if (t == Active)
                {
                    var keep = SelectedNames();
                    if (!g) ClearGrouping();
                    m.FoldersOnTop = mode; m.GroupDates = g; m.Rebuild(); UpdateGrouping(); Reselect(keep);
                }
                else { m.FoldersOnTop = mode; m.GroupDates = g; m.Rebuild(); }
            }
        }
        public bool IsGrouped { get { return List.Items.GroupDescriptions.Count > 0; } }   // tests
        void ClearGrouping() { if (List.Items.GroupDescriptions.Count > 0) List.Items.GroupDescriptions.Clear(); }
        // details view of a list sorted by a date with "Group by date" on: WPF groups it (icons view just interleaves - no headers there)
        void UpdateGrouping()
        {
            var t = Active; var m = t == null ? null : t.Model;
            bool want = m != null && t.View != "icons" && m.Grouped && List.ItemsSource == m.View;
            var gd = List.Items.GroupDescriptions;
            if (!want) { ClearGrouping(); return; }
            if (List.GroupStyle.Count == 0) List.GroupStyle.Add(Templates.DateGroupStyle());
            var cur = gd.Count == 1 ? gd[0] as DateGroupDescription : null;
            if (cur != null && cur.Model == m) return;
            gd.Clear(); gd.Add(new DateGroupDescription(m));
            if (dayTimer == null)
            {
                // just after midnight "Today" becomes "Yesterday": the groups are worked out again (once a minute is plenty)
                dayTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMinutes(1) };
                dayTimer.Tick += (s, e) => { var a = Active; if (a != null && a.Model != null && a.Model.Grouped && a.Model.Groups != null && a.Model.Groups.Stale) { var keep = SelectedNames(); a.Model.Rebuild(); Reselect(keep); } };
                dayTimer.Start();
            }
        }
        DispatcherTimer dayTimer;
        // the row of an entry (only rows on screen exist); with date groups the rows live inside the group containers
        public ListViewItem RowFor(FileEntry e)
        {
            if (e == null) return null;
            var li = List.ItemContainerGenerator.ContainerFromItem(e) as ListViewItem; if (li != null) return li;
            return List.IsGrouping ? FindRow(List, e) : null;
        }
        static ListViewItem FindRow(DependencyObject d, object item)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var ch = VisualTreeHelper.GetChild(d, i); var li = ch as ListViewItem;
                if (li != null) { if (li.DataContext == item) return li; continue; }
                var r = FindRow(ch, item); if (r != null) return r;
            }
            return null;
        }
        void UpdateHeaders()
        {
            bool recycle = Active != null && Active.Kind == "recycle";
            foreach (var col in grid.Columns)
            {
                var h = (GridViewColumnHeader)col.Header; var key = (string)h.Tag;
                var label = col == shareCol ? "Share" : col == nameCol ? "Name" : col == folderCol ? (recycle ? "Original location" : "Folder") : recycle && key == "date" ? "Date deleted" : Cols.Label(key);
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
            Dispatcher.BeginInvoke(new Action(() => { var li = RowFor(e); if (li != null && List.IsKeyboardFocusWithin) li.Focus(); }), DispatcherPriority.Loaded);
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
            ApplyView(); w.SaveSessionSoon(); Remember();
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
            ApplyColumns(); UpdateGrouping();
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
            var t = new Tab { Loc = new Loc(string.IsNullOrEmpty(st.Path) ? null : st.Path, null), View = st.View ?? "details", Sort = st.Sort ?? "name", Desc = st.Desc, FoldersOnTop = st.FoldersOnTop, GroupDates = st.GroupByDate };
            Recall(c, t);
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
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; sp.Children.Add(icon); sp.Children.Add(text); sp.Children.Add(close);
            // 1.14 (Graphite): the open tab is a filled round button with bright text, the others muted; the underline is only for dual pane
            var g = new Grid(); g.Children.Add(sp);
            g.Children.Add(new Border { Height = 3, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 10, -4), Background = Brushes.Transparent });
            var b = new Border { Child = g, Padding = new Thickness(10, 4, 6, 4), CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 2, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent, Tag = t, AllowDrop = true };
            b.MouseEnter += (s, e) => { if (t != Active) b.Background = Ui.Res("HoverBg"); };
            b.MouseLeave += (s, e) => b.Background = t == Active ? Ui.Res("PanelHi") : Brushes.Transparent;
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
            var kind = t.Kind;
            var ic = Icons.Make(t.Loc.Query != null ? "magnifying-glass" : t.Loc.IsHome ? "house" : kind == "recycle" ? "trash-can" : kind == "zip" ? "file-zipper" : kind == "mtp" ? DeviceIcon(MtpBrowse.KindOf(t.Loc.Path)) : (t.Loc.Path ?? "").Length <= 3 ? "hard-drive" : "folder", 13, t == Active ? Ui.Res("Text") : Ui.Res("Muted"));
            var g = (Grid)t.Header.Child; var sp = (StackPanel)g.Children[0]; sp.Children.RemoveAt(0); ic.Margin = new Thickness(0, 0, 7, 0); ic.VerticalAlignment = VerticalAlignment.Center; sp.Children.Insert(0, ic);
            ((Border)g.Children[1]).Background = t != Active || !w.Dual ? Brushes.Transparent : isActive ? Accent.Brush : Ui.Res("Muted");
            t.Header.Background = t == Active ? Ui.Res("PanelHi") : Brushes.Transparent;
            t.HeaderText.Foreground = t == Active ? Ui.Res("Text") : Ui.Res("Muted");
            t.HeaderText.FontWeight = t == Active ? FontWeights.SemiBold : FontWeights.Normal;
            t.Header.ToolTip = kind == "recycle" ? "Recycle Bin" : t.Loc.Path ?? "Home";
        }
        public static string DeviceIcon(string kind) { return kind == "camera" ? "camera" : kind == "player" ? "music" : "mobile-screen"; }
        // 1.3: a workspace - this pane's tabs replaced by the saved ones (the old ones can be reopened with Ctrl+Shift+T)
        public void ReplaceTabs(PaneState st)
        {
            foreach (var t in Tabs.ToList())
            {
                if (t.Model != null) t.Model.Dispose(); if (t.SizeJob != null) t.SizeJob.Cancel();
                tabStrip.Children.Remove(t.Header); c.ClosedTabs.Push(t.State());
            }
            Tabs.Clear(); Active = null;
            var tabs = st == null ? new List<TabState>() : st.Tabs.Where(x => x != null).ToList();
            foreach (var ts in tabs) NewTab(new TabState { Path = ts.Path, View = ts.View, Sort = ts.Sort, Desc = ts.Desc, FoldersOnTop = ts.FoldersOnTop, GroupByDate = ts.GroupByDate }, false, true);
            if (Tabs.Count == 0) NewTab((string)null, true);
            else Select(Tabs[Math.Max(0, Math.Min(st.Active, Tabs.Count - 1))]);
            w.SaveSessionSoon();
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
            Tabs.Remove(t); tabStrip.Children.Remove(t.Header); c.ForgetPasswords();   // 1.12
            c.ClosedTabs.Push(t.State());
            if (Active == t) Select(Tabs[Math.Min(i, Tabs.Count - 1)]);
            w.SaveSessionSoon(); c.WriteStatus(false);
        }
        public void CycleTab(int d) { if (Tabs.Count < 2 || Active == null) return; Select(Tabs[(Tabs.IndexOf(Active) + d + Tabs.Count) % Tabs.Count]); }

        // show the tab's place: Home, a folder (listed once, then kept current by its watcher) or a search
        void LoadTab(Tab t, bool show)
        {
            c.ForgetPasswords();   // 1.12: of archives no tab shows any more
            if (t.Loc.IsHome)
            {
                if (t.Model != null) { t.Model.Dispose(); t.Model = null; }
                if (show) ShowHome();
            }
            else if (t.Model == null || !string.Equals(t.Model.Path, t.Loc.Path, StringComparison.OrdinalIgnoreCase) || (t.Model.IsSearch != (t.Loc.Query != null)) || (t.Loc.Query != null && t.Model.Query != t.Loc.Query))
            {
                if (t.Model != null) t.Model.Dispose();
                if (t.SizeJob != null) { t.SizeJob.Cancel(); t.SizeJob = null; }
                var m = new FolderModel(t.Loc.Path, Dispatcher) { Sort = t.Sort, Desc = t.Desc, ShowHidden = c.S.ShowHidden, IsSearch = t.Loc.Query != null, SpaceMode = t.SpaceMode, RecycleSource = c.Bin, FoldersOnTop = FoldersMode(t), GroupDates = GroupOn(t) };
                t.Model = m;
                var tt = t;
                if (m.Kind == "recycle") m.Extra = e => tt.BinFilter.Passes(e);
                m.Changed += () => { if (Active == tt) { UpdateStatus(); CheckPending(); if (binBar != null && m.Kind == "recycle") binBar.Update(); if (m.Kind == "fs" && !m.Loading) RefreshTidyBar(); } };
                m.ViewReset += () => { if (Active == tt) CheckPending(); };
                bool askedPw = false;   // 1.12: an archive with encrypted names asks for its password once it says so
                m.Changed += () => { if (!m.Loading && m.NeedsPassword && !askedPw && tt.Model == m) { askedPw = true; if (Active == tt) ShowBanner(tt); if (Active == tt && (w.IsActive || Ask.Answer != null)) Dispatcher.BeginInvoke(new Action(() => { if (Active == tt && tt.Model == m) UnlockHere(); })); } };
                bool askedTorrents = false;   // 1.8: Hallow Torrents is asked once the folder is listed (then every few seconds only if it has torrent items)
                m.Changed += () => { if (!m.Loading && !askedTorrents && m.Kind == "fs") { askedTorrents = true; if (c.Torrents != null) c.Torrents.Kick(); if (c.Gloam != null) c.Gloam.Kick(); } };   // 1.9: Gloam too, once listed (never while listing)
                m.ViewReset += () => { if (!m.Loading && m.Kind == "fs" && c.Gloam != null) c.Gloam.KickSoon(); };   // 1.10: a re-listed folder (refresh, Files restarting a tab) is badged again
                m.Added += () => { if (c.Torrents != null && !c.Torrents.Running) c.Torrents.Kick(); if (c.Gloam != null) c.Gloam.KickSoon(); };
                if (show) ShowModel(t);
                if (Snap.On) { } else if (t.Loc.Query != null) Searcher.Start(m, t.Loc.Path, t.Loc.Query, Dispatcher, true);
                else { m.Load(); m.Changed += () => { if (!m.Loading && c.S.SizeColumn && tt.SizeJob == null && !m.IsSearch && !m.IsVirtual) StartSizes(tt); }; }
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
            List.ItemsSource = null; List.Visibility = Visibility.Collapsed; overlay.Text = ""; ShowBanner(null);
            home.Content = new HomeView(c, w, this); home.Visibility = Visibility.Visible;
        }
        void ShowModel(Tab t)
        {
            home.Content = null; home.Visibility = Visibility.Collapsed; List.Visibility = Visibility.Visible;
            ClearGrouping();
            ApplyView();
            List.ItemsSource = t.Model.View;
            ShowSearchColumns(t); UpdateGrouping();
            if (c.Torrents != null && !t.Model.Loading) c.Torrents.Kick(); if (c.Gloam != null && !t.Model.Loading) c.Gloam.Kick();
            ShowBanner(t);
        }
        void ShowSearchColumns(Tab t) { ApplyColumns(); }
        // 1.4: the Recycle Bin's filters changed (the bar, the palette): the list, the bar and the status line follow
        public BinBar BinBar { get { return binBar; } }
        BinBar binBar;
        public void ApplyBinFilter()
        {
            var t = Active; if (t == null || t.Kind != "recycle") return;
            if (t.Model != null) { var keep = SelectedNames(); t.Model.Rebuild(); Reselect(keep); }
            if (binBar != null) binBar.Sync();
            UpdateStatus();
        }
        // 1.6: the quiet "Tidy up?" suggestion above a folder that would benefit (closed = never again for that folder)
        string tidyMsg;
        public TidyBar TidyBar { get { return banner.Child as TidyBar; } }
        bool ShowTidyBar(Tab t)
        {
            if (t == null || t.Model == null || t.Model.Loading || t.Loc.Query != null || t.SpaceMode || t.Loc.Path == null) return false;
            string msg; try { msg = Tidy.Suggest(t.Loc.Path, t.Model.All, TidyEnv.Current, c.S.TidyDismissed); } catch { msg = null; }
            if (msg == null) return false;
            var folder = t.Loc.Path; tidyMsg = msg;
            banner.Child = new TidyBar(folder, msg, () => w.OpenTidy(folder, null), () => { c.DismissTidy(folder); RefreshTidyBar(); });
            banner.Background = Ui.Res("Panel"); banner.Padding = new Thickness(12, 3, 4, 3); banner.Visibility = Visibility.Visible;
            return true;
        }
        // after the folder (re)loads: show, update or hide it - only when what it says changes
        public void RefreshTidyBar()
        {
            var t = Active; if (t == null || t.Kind != "fs") return;
            string msg = null;
            if (t.Model != null && !t.Model.Loading && t.Loc.Query == null && !t.SpaceMode) { try { msg = Tidy.Suggest(t.Loc.Path, t.Model.All, TidyEnv.Current, c.S.TidyDismissed); } catch { } }
            if (msg == tidyMsg && (msg == null) == !(banner.Child is TidyBar)) return;
            if (msg == null) { tidyMsg = null; if (banner.Child is TidyBar) { banner.Child = null; banner.Visibility = Visibility.Collapsed; } return; }
            ShowTidyBar(t);
        }
        // 1.12: asks for the password of the archive this tab is in, then lists it again (which asks again if it was wrong)
        public void UnlockHere()
        {
            var t = Active; if (t == null || t.Model == null || !t.Model.NeedsPassword) return;
            var arc = ZipPath.ArchiveOf(t.Loc.Path); if (arc == null) return;
            if (ArchivePassword.AskFor(w, arc, t.Model.PasswordWrong)) { if (Active == t) Refresh(); }
        }
        // the bar above the list in a zip (read only, Extract all) and in the Recycle Bin (Restore, Empty)
        internal void ShowBanner(Tab t)
        {
            var kind = t == null ? "home" : t.Kind;
            binBar = null;
            tidyMsg = null;
            if (kind != "zip" && kind != "recycle" && kind != "mtp") { if (kind == "fs" && ShowTidyBar(t)) return; banner.Visibility = Visibility.Collapsed; banner.Child = null; return; }
            if (kind == "recycle") { binBar = new BinBar(w, c, this, t); banner.Child = binBar; banner.Background = Brushes.Transparent; banner.Padding = new Thickness(10, 2, 10, 6); banner.Visibility = Visibility.Visible; return; }   // 1.5: a page header, not a box
            banner.Background = Ui.Res("Panel"); banner.Padding = new Thickness(12, 6, 12, 6);
            var d = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(btns, Dock.Right);
            Func<string, string, string, Action, Button> btn = (icon, text, tip, a) => { var b = new Button { Style = Ui.St("Flat"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(4, 0, 0, 0), ToolTip = tip, Content = Icons.WithText(icon, text, 12, Ui.Res("Ghosted")), Tag = new[] { icon, text } }; System.Windows.Automation.AutomationProperties.SetName(b, text); b.Click += (s, e) => a(); return b; };
            string msg; string icn;
            if (kind == "zip")
            {
                string arc, inner; ZipPath.Split(t.Loc.Path, out arc, out inner);
                var ext = arc == null ? ".zip" : System.IO.Path.GetExtension(arc).ToLowerInvariant();
                icn = "file-zipper"; bool own = ext == ".zip" && w.ZipWritable(arc) == null;
                msg = ext == ".zip" ? (own ? "Inside a zip - paste, drop, rename or delete here (the old zip goes to the Recycle Bin; Ctrl+Z undoes)." : "Inside a zip - read only here (" + w.ZipWritable(arc) + "). Open, preview or copy files out.") : "Inside a " + ext.TrimStart('.') + " archive - read only. Open, preview or copy files out.";
                if (t.Model != null && t.Model.NeedsPassword)   // 1.12
                {
                    icn = "lock"; msg = "This archive is locked - its password shows what's inside.";
                    btns.Children.Add(btn("lock-open", "Enter password...", "Type the password to see and unpack what's inside", () => UnlockHere()));
                }
                else if (own) btns.Children.Add(btn("file-circle-plus", "Add files...", "Pick files to put into this folder of the zip", () => w.AddToZipPick(this)));   // 1.11
                btns.Children.Add(btn("folder-open", "Extract to...", "Unpack the selection (or everything) into a folder you choose", () => w.ExtractTo(this, null)));   // 1.7
                btns.Children.Add(btn("box-open", "Extract all", "Unpack everything into a new folder next to the archive", () => w.ExtractAll(this, false)));
            }
            else if (kind == "mtp")
            {
                icn = DeviceIcon(MtpBrowse.KindOf(t.Loc.Path)); msg = "On your phone / camera - read only here. Copy files to the PC (F5 copies to the other pane).";
                btns.Children.Add(btn("download", "Copy to PC...", "Copy the selection (or everything here) to a folder on this PC", () => w.CopyFromDeviceTo(this, null)));
                if (w.OtherPane != null && w.OtherPane.InRealFolder) btns.Children.Add(btn("table-columns", "To the other pane", "Copy the selection to the folder in the other pane", () => w.ToOtherPane(false)));
            }
            else
            {
                icn = "trash-can"; msg = "Recycle Bin - restore puts items back where they were deleted from.";
                btns.Children.Add(btn("trash-can-arrow-up", "Restore", "Put the selected items back where they came from", () => w.RestoreSelected(this)));
                btns.Children.Add(btn("trash", "Empty Recycle Bin", "Delete everything in the Recycle Bin for good (asks first)", () => w.EmptyRecycleBin(this)));
            }
            d.Children.Add(btns);
            var ic = Icons.Make(icn, 13, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            d.Children.Add(new TextBlock { Text = msg, Foreground = Ui.Res("Muted"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = msg });
            // 1.11: a narrow pane shows the bar's buttons as icons (their names stay in the tooltips), so the message keeps some room
            bool iconsOnly = false;
            d.SizeChanged += (s, e) =>
            {
                bool want = e.NewSize.Width < 640; if (want == iconsOnly) return; iconsOnly = want;
                foreach (var b in btns.Children.OfType<Button>()) { var it = b.Tag as string[]; if (it == null) continue; b.Content = want ? (FrameworkElement)Icons.Make(it[0], 13, Ui.Res("Ghosted")) : Icons.WithText(it[0], it[1], 12, Ui.Res("Ghosted")); b.Padding = want ? new Thickness(8, 5, 8, 5) : new Thickness(10, 4, 10, 4); }
            };
            banner.Child = d; banner.Visibility = Visibility.Visible;
        }

        // ================================================================ navigation
        public string CurrentFolder { get { return Active == null ? null : Active.Loc.Path; } }
        public bool InFolder { get { return Active != null && Active.Loc.Path != null; } }
        public string Kind { get { return Active == null ? "home" : Active.Kind; } }
        public bool InRealFolder { get { return InFolder && Kind == "fs"; } }   // a folder on disk (not a zip, not the Recycle Bin, not a phone)
        public void Navigate(string path) { NavigateTo(new Loc(path, null), true); }
        public void NavigateTo(Loc loc, bool history)
        {
            if (Active == null) { NewTab(loc.Path, true); return; }
            var t = Active;
            if (history && (t.Loc.Path != loc.Path || t.Loc.Query != loc.Query)) { t.Back.Add(t.Loc); if (t.Back.Count > 100) t.Back.RemoveAt(0); t.Fwd.Clear(); }
            var from = t.Loc.Query == null ? t.Loc.Path : null;
            bool samePlace = string.Equals(t.Loc.Path, loc.Path, StringComparison.OrdinalIgnoreCase);
            t.Loc = loc; t.SpaceMode = false;
            if (!samePlace) Recall(c, t);
            if (loc.Path != null && loc.Query == null && !RecycleBin.Is(loc.Path) && !MtpPath.Is(loc.Path)) c.Visited(loc.Path);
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
            var tarFrom = SevenZip.OriginOf(p); if (tarFrom != null) p = tarFrom;   // 1.12: up from a .tar.gz opened in one step = the folder it's in
            var parent = ParentOf(p);
            NavigateTo(new Loc(parent, null), true);
        }
        public static string ParentOf(string p)
        {
            if (p == null) return null;
            if (MtpPath.Is(p)) return MtpPath.Parent(p);
            var t = p.TrimEnd('\\');
            if (t.Length <= 2) return null;   // a drive root goes Home
            if (t.StartsWith(@"\\")) { var parts = t.Substring(2).Split('\\'); if (parts.Length <= 2) return null; }
            var d = Path.GetDirectoryName(t); return string.IsNullOrEmpty(d) ? null : d;
        }
        public void Refresh() { if (Active == null) return; if (Active.Loc.IsHome) { ShowHome(); return; } var keep = SelectedNames(); if (Active.Model != null) { Active.Model.Dispose(); Active.Model = null; } LoadTab(Active, true); SelectWhenThere(keep, null); }
        public void SearchAt(string root, string q) { if (root == null || Active == null) return; NavigateTo(new Loc(root, q), true); }
        public void Search(string q)
        {
            if (Active == null || Active.Loc.Path == null || string.IsNullOrWhiteSpace(q)) return;
            if (Kind != "fs") { c.Flash("magnifying-glass", Kind == "zip" ? "Search doesn't look inside archives - the filter box narrows this folder." : Kind == "mtp" ? "Search doesn't look through phones - the filter box narrows this folder." : "The filter box narrows the Recycle Bin.", 3); return; }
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
            if (m.IsSearch) s = (m.Loading ? "Searching... " : "") + Fmt.Count(m.View.Count, "result") + (m.SearchCapped ? " (stopped at " + Searcher.MaxResults.ToString("N0") + ")" : "") + (m.SearchNote != null ? "  -  " + m.SearchNote : ContentQuery.Is(m.Query) ? (m.Loading ? "  -  looking inside the files" : "") : m.SearchVia == "index" ? "  -  from Hallow Find's index" : !m.Loading ? "  -  searched the folders" : "");
            else if (m.Kind == "recycle") s = (m.Loading ? "Reading the Recycle Bin... " : "") + Fmt.Count(m.View.Count, "item") + " in the Recycle Bin" + (m.Loading ? "" : " (" + Fmt.Size(m.View.Items.Sum(e => e.Size)) + ")") + (m.Filter.Length > 0 || Active.BinFilter.Active ? " match the filters" : "");
            else s = (m.Loading ? (m.Kind == "mtp" ? "Reading the device... " : "Listing... ") : "") + Fmt.Count(m.View.Count, "item") + (m.Filter.Length > 0 ? " match the filter" : "") + (m.Kind == "zip" ? (ZipPath.IsZipKind(ZipPath.ArchiveOf(m.Path)) ? "  -  inside a zip" : "  -  inside an archive (read only)") : m.Kind == "mtp" ? "  -  on the device (read only)" : "");
            if (sel > 0)
            {
                long bytes = 0; bool dirs = false; foreach (FileEntry e in List.SelectedItems) { if (e.IsDir) { dirs = true; if (e.FolderSize > 0) bytes += e.FolderSize; } else bytes += e.Size; }
                s += "   " + sel.ToString("N0") + " selected" + (bytes > 0 ? " (" + Fmt.Size(bytes) + (dirs ? "+" : "") + ")" : "");
            }
            if (Active.SizeJob != null && Active.SizeJob.Running) s += "   working out folder sizes " + Active.SizeJob.Done + " / " + Active.SizeJob.Total;
            status.Text = s;
            if (m.NeedsPassword) overlay.Text = m.PasswordWrong ? "That password didn't open this archive." : "This archive is protected with a password.";   // 1.12
            else if (m.Error != null) overlay.Text = "Hallow Files can't open this folder:\n" + m.Error;
            else if (!m.Loading && m.View.Count == 0) overlay.Text = m.IsSearch ? "Nothing found for \"" + m.Query + "\"." : m.Kind == "recycle" && (m.Filter.Length > 0 || Active.BinFilter.Active) ? "Nothing in the Recycle Bin matches these filters." : m.Filter.Length > 0 ? "Nothing here matches \"" + m.Filter + "\"." : m.Kind == "recycle" ? "The Recycle Bin is empty." : "This folder is empty.";
            else overlay.Text = "";
        }

        // ================================================================ size column / space view
        public void StartSizes(Tab t)
        {
            if (t.Model == null || t.Model.IsSearch || t.Loc.Path == null || t.Model.IsVirtual) return;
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
            if (Active == null || Active.Model == null || Active.Model.IsSearch || Active.Model.IsVirtual) return;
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
                if (Active != null && Active.Loc.Path != null && FilterBox.Text.Trim().Length > 0) Search(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && !ContentQuery.Is(FilterBox.Text) ? ContentQuery.Key + FilterBox.Text.Trim() : FilterBox.Text);   // 1.11: Shift+Enter searches inside the files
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
                var li = RowFor(e); if (li == null) return;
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
            if (it != null && !List.SelectedItems.Contains(it)) { List.SelectedItems.Clear(); List.SelectedItem = it; }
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
            Background = Ui.Res("Panel"); BorderBrush = Pal.B("#1E2227"); BorderThickness = new Thickness(1); CornerRadius = new CornerRadius(12); Height = 34; MinWidth = 120; Cursor = Cursors.IBeam;   // 1.5: a quiet field, no line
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
            box.Text = RecycleBin.Is(path) ? "Recycle Bin" : path ?? ""; box.Visibility = Visibility.Visible; scroll.Visibility = Visibility.Hidden;
            BorderBrush = Accent.Brush; box.Focus(); box.SelectAll();
        }
        void EndEdit() { if (box.Visibility != Visibility.Visible) return; box.Visibility = Visibility.Collapsed; scroll.Visibility = Visibility.Visible; BorderBrush = Pal.B("#1E2227"); }
        void GoTo(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            var t = Environment.ExpandEnvironmentVariables(text.Trim('"'));
            if (t.Equals("home", StringComparison.OrdinalIgnoreCase)) { pane.Navigate(null); return; }
            if (t.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) && !t.Equals("shell:RecycleBinFolder", StringComparison.OrdinalIgnoreCase))
            {
                var item = Shell.Item(t); var p = Shell.PathOf(item); Shell.Release(item);
                if (p == null) { pane.Dispatcher.BeginInvoke(new Action(() => { try { System.Diagnostics.Process.Start("explorer.exe", t); } catch { } })); return; }
                t = p;
            }
            try
            {
                if (t.Length == 2 && t[1] == ':') t += "\\";
                if (t.Equals("Recycle Bin", StringComparison.OrdinalIgnoreCase) || t.Equals("shell:RecycleBinFolder", StringComparison.OrdinalIgnoreCase)) { pane.Navigate(RecycleBin.Key); return; }
                if (MtpPath.Is(t)) { pane.Navigate(t.TrimEnd('\\')); return; }
                if (Directory.Exists(t)) { pane.Navigate(Path.GetFullPath(t)); return; }
                if (Controller.Current.S.OpenZipsInside && ZipPath.IsZip(Path.GetFullPath(t))) { pane.Navigate(Path.GetFullPath(t).TrimEnd('\\')); return; }
                if (File.Exists(t)) { var full = Path.GetFullPath(t); pane.Navigate(Path.GetDirectoryName(full)); pane.SelectWhenThere(new[] { Path.GetFileName(full) }, null); return; }
            }
            catch { }
            Controller.Current.Flash("triangle-exclamation", "Windows can't find \"" + text + "\".", 3);
        }
        public void SetPath(string p, string q)
        {
            path = p; query = q; crumbs.Children.Clear();
            if (p == null) { pairs = null; crumbs.Children.Add(Crumb("Home", null, true)); return; }
            if (RecycleBin.Is(p)) { pairs = null; crumbs.Children.Add(Crumb("Home", null, false)); crumbs.Children.Add(Icons.Make("chevron-right", 8, Ui.Res("Muted"))); crumbs.Children.Add(Crumb("Recycle Bin", p, true)); return; }
            var parts = new List<KeyValuePair<string, string>>();   // label, path
            var t = p.TrimEnd('\\');
            string mdev; List<string> mparts;
            if (MtpPath.Split(t, out mdev, out mparts))
            {
                var macc = MtpPath.Prefix + mdev; parts.Add(new KeyValuePair<string, string>(mdev, macc));
                foreach (var seg in mparts) { macc += "\\" + seg; parts.Add(new KeyValuePair<string, string>(seg, macc)); }
            }
            else if (t.StartsWith(@"\\"))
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
                for (int i = 0; i < hidden; i++) { var target = shown[i].Value; var mi = new MenuItem { Header = shown[i].Key, Icon = Icons.Make("folder", 13, Pal.B("#E8B84A")) }; mi.Click += (s2, e2) => Go(target); menu.Items.Add(mi); }
                menu.IsOpen = true;
            };
            crumbs.Children.Add(more); moreBtn = more;
            pairs = new List<UIElement[]>(); shown = parts;
            for (int i = 0; i < parts.Count; i++)
            {
                var cb = Crumb(parts[i].Key, parts[i].Value, i == parts.Count - 1 && q == null); var ab = Arrow(parts[i].Value, i + 1 < parts.Count ? parts[i + 1].Value : null);
                crumbs.Children.Add(cb); crumbs.Children.Add(ab); pairs.Add(new UIElement[] { cb, ab });
            }
            if (q != null) crumbs.Children.Add(new TextBlock { Text = "Search: " + q, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0), Foreground = Ui.Res("Text"), FontWeight = FontWeights.SemiBold });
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
            if (label == "Recycle Bin") b.Content = Icons.WithText("trash-can", "Recycle Bin", 12, Ui.Res("Muted"));
            b.Click += (s, e) => Go(target);
            b.AddHandler(UIElement.MouseUpEvent, new MouseButtonEventHandler((s, e) => { if (e.ChangedButton == MouseButton.Middle) { pane.NewTab(target, true); e.Handled = true; } }), true);
            b.ToolTip = (RecycleBin.Is(target) ? "Recycle Bin" : target ?? "Home") + "\nCtrl+click or middle-click: open in a new tab";
            return b;
        }
        // a click on a crumb or a folder in its menu: Ctrl = in a new tab (like a browser)
        void Go(string target) { if (Native.CtrlDown) pane.NewTab(target, true); else pane.Navigate(target); }
        // the arrow after a part: the folders inside it (the current one in bold)
        Button Arrow(string folder, string next)
        {
            var b = new Button { Style = Ui.St("Flat"), Padding = new Thickness(3, 4, 3, 4), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Content = Icons.Make("chevron-right", 8, Ui.Res("Muted")), ToolTip = "Folders here" };
            b.Click += (s, e) =>
            {
                var menu = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom, MaxHeight = 520 };
                var list = new List<KeyValuePair<string, string>>();
                if (folder == null) { foreach (var pl in Places.All().Where(x => x.Group == "drives" || x.Group == "devices" || x.Group == "network")) list.Add(new KeyValuePair<string, string>(pl.Name, pl.Path)); }
                else
                {
                    try
                    {
                        var dirs = new List<string>();
                        if (MtpPath.Is(folder)) dirs.AddRange(MtpBrowse.ListAll(folder).Where(en => en.IsDir).Select(en => en.Name));
                        else if (ZipPath.IsZip(folder)) dirs.AddRange(ZipBrowse.List(folder).Where(en => en.IsDir).Select(en => en.Name));
                        else DirLister.List(folder, System.Threading.CancellationToken.None, l => { foreach (var en in l) if (en.IsDir && !en.IsSystemHidden && (!en.IsHidden || Controller.Current.S.ShowHidden)) dirs.Add(en.Name); }, 4096, 1000);
                        dirs.Sort(Natural.Compare);
                        foreach (var d in dirs.Take(400)) list.Add(new KeyValuePair<string, string>(d, MtpPath.Is(folder) ? folder.TrimEnd((char)92) + "\\" + d : Path.Combine(folder, d)));
                    }
                    catch { }
                }
                if (list.Count == 0) menu.Items.Add(new MenuItem { Header = "(no folders)", IsEnabled = false });
                foreach (var kv in list)
                {
                    var target = kv.Value;
                    var mi = new MenuItem { Header = kv.Key, Icon = Icons.Make("folder", 13, Pal.B("#E8B84A")) };
                    if (next != null && string.Equals(target.TrimEnd('\\'), next.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) mi.FontWeight = FontWeights.SemiBold;
                    mi.Click += (s2, e2) => Go(target);
                    menu.Items.Add(mi);
                }
                menu.IsOpen = true;
            };
            return b;
        }
    }
}
