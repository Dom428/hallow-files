// Hallow Files - a window: toolbar, sidebar, one or two panes (F4), the preview pane (Alt+P), the progress panel.
// Keyboard follows Explorer (F2, Ctrl+Shift+N, Alt+Enter, Ctrl+C/X/V, Delete / Shift+Delete, Enter, Backspace = up, Alt+arrows,
// Ctrl+L, Ctrl+E / Ctrl+F, Ctrl+T / Ctrl+W / Ctrl+Tab, Ctrl+N) plus classic commander keys in dual-pane mode (Tab switches
// pane, F5 copies and F6 moves to the other pane; Ctrl+R refreshes there).
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public partial class MainWindow : Window
    {
        readonly Controller c;
        public readonly List<Pane> Panes = new List<Pane>();
        public bool Dual { get; private set; }
        public bool PreviewOn { get; private set; }
        public Pane ActivePane;
        readonly Grid body = new Grid(), paneGrid = new Grid();
        readonly ColumnDefinition sideCol, previewCol, previewSplitCol;
        public readonly Sidebar Side; public readonly PreviewPane Preview; public readonly ProgressPanel Progress; public readonly QuickLook Quick; public readonly Palette Commands;
        ToggleButton previewBtn; Grid root; readonly GridSplitter split;
        public bool ClosingForQuit;

        public MainWindow(Controller c, WindowState ws)
        {
            this.c = c;
            Title = "Hallow Files"; Width = ws != null ? ws.Width : 1280; Height = ws != null ? ws.Height : 800; MinWidth = 640; MinHeight = 420;
            if (ws != null && !double.IsNaN(ws.Left) && !double.IsNaN(ws.Top) && OnScreen(ws)) { Left = ws.Left; Top = ws.Top; WindowStartupLocation = WindowStartupLocation.Manual; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (ws != null && ws.Maximized) WindowState = System.Windows.WindowState.Maximized;
            Ui.Prepare(this);

            root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // 1.5: the progress bar
            root.Children.Add(Toolbar());

            sideCol = new ColumnDefinition { Width = new GridLength(c.S.SidebarWidth), MinWidth = 140 };
            body.ColumnDefinitions.Add(sideCol);
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 });
            previewSplitCol = new ColumnDefinition { Width = new GridLength(0) };
            previewCol = new ColumnDefinition { Width = new GridLength(0) };
            body.ColumnDefinitions.Add(previewSplitCol); body.ColumnDefinitions.Add(previewCol);
            Side = new Sidebar(this, c); Side.Background = Ui.Res("Bg");   // 1.14 (Graphite): one surface, a thin line beside the places
            body.Children.Add(Side);
            split = new GridSplitter { Width = 1, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext, Background = Ui.Res("BarLine") };
            split.DragCompleted += (s, e) => { c.S.SidebarWidth = sideCol.ActualWidth; c.S.Save(); };
            Grid.SetColumn(split, 1); body.Children.Add(split);
            paneGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 260 });
            paneGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
            paneGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
            Grid.SetColumn(paneGrid, 2); body.Children.Add(paneGrid);
            var psplit = new GridSplitter { Width = 1, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
            psplit.DragCompleted += (s, e) => { if (previewCol.ActualWidth > 100) { c.S.PreviewWidth = previewCol.ActualWidth; c.S.Save(); } };
            Grid.SetColumn(psplit, 3); body.Children.Add(psplit);
            Preview = new PreviewPane(c); Grid.SetColumn(Preview, 4); body.Children.Add(Preview); Preview.Visibility = Visibility.Collapsed;
            Progress = new ProgressPanel(c); Grid.SetRow(Progress, 2); root.Children.Add(Progress);   // 1.5: a slim bar along the bottom
            Grid.SetRow(body, 1); root.Children.Add(body);
            root.SizeChanged += (s, e) => FitSide(OuterWidth()); SizeChanged += (s, e) => FitSide(OuterWidth());
            Quick = new QuickLook(this, c); Grid.SetRow(Quick, 1); root.Children.Add(Quick);
            Commands = new Palette(this); Grid.SetRowSpan(Commands, 3); root.Children.Add(Commands);   // 1.3: Ctrl+K
            Content = root;

            var left = AddPane(0);
            var states = ws != null && ws.Panes.Count > 0 ? ws.Panes : null;
            if (states != null && states[0].Tabs.Count > 0) { foreach (var t in states[0].Tabs) left.NewTab(t, false, true); left.Select(left.Tabs[Math.Max(0, Math.Min(states[0].Active, left.Tabs.Count - 1))]); }
            else left.NewTab((string)null, true);
            ActivePane = left; left.IsActive = true;
            if (ws != null && ws.Dual) ToggleDual(states != null && states.Count > 1 ? states[1] : null);
            if (ws != null && ws.ActivePane == 1 && Panes.Count > 1) Activate(Panes[1]);
            if (ws != null && ws.Preview) TogglePreview();

            Side.Highlight();
            Loaded += (s, e) => { if (ActivePane != null && ActivePane.InFolder) ActivePane.FocusList(); };
            PreviewKeyDown += Keys;
            Closing += (s, e) => c.WindowClosing(this);
            Closed += (s, e) => c.WindowClosed(this);
            Activated += (s, e) => c.LastActive = this;
            // 1.3: Windows says devices changed (a phone plugged in / out): look at the device list again
            SourceInitialized += (s, e) => { var src = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle); if (src != null) src.AddHook((IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) => { if (msg == 0x0219) c.RefreshDevicesSoon(); return IntPtr.Zero; }); };
            c.Ops.Changed += UpdateToolbar;
            UpdateToolbar();
        }
        static bool OnScreen(WindowState ws) { var v = SystemParameters.VirtualScreenLeft; return ws.Left > v - 50 && ws.Left < v + SystemParameters.VirtualScreenWidth - 100 && ws.Top > SystemParameters.VirtualScreenTop - 20 && ws.Top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 80; }

        Pane AddPane(int col)
        {
            var p = new Pane(this, c); p.Activated = Activate;
            Grid.SetColumn(p, col); paneGrid.Children.Add(p); Panes.Add(p);
            return p;
        }
        public void Activate(Pane p)
        {
            if (p == null || ActivePane == p) return;
            ActivePane = p;
            foreach (var x in Panes) x.IsActive = x == p;
            PaneLocationChanged(p); SelectionChanged(p);
        }
        public Pane OtherPane { get { return Dual && Panes.Count > 1 ? (ActivePane == Panes[0] ? Panes[1] : Panes[0]) : null; } }

        // ================================================================ toolbar
        UIElement Toolbar()
        {
            // 1.5 (the Hallow Hub look): quiet ghost buttons - the everyday file actions on the left, Sort and View as menus,
            // and only Preview, More (everything else) and Settings on the right. Every action is still here, in the menus and Ctrl+K.
            var bar = new DockPanel { Background = Ui.Res("Bg"), LastChildFill = false };   // 1.14: no line under it
            Func<string, string, Action, Button> b = (icon, tip, a) =>
            {
                var x = new Button { Style = Ui.St("Flat"), ToolTip = tip, Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(1, 0, 1, 0), Content = Icons.Make(icon, 14, Ui.Res("Ghosted")), VerticalAlignment = VerticalAlignment.Center };
                if (a != null) x.Click += (s, e) => a(); return x;
            };
            Func<string, string, string, Button> menuBtn = (icon, text, tip) =>
            {
                var x = new Button { Style = Ui.St("Flat"), ToolTip = tip, Padding = new Thickness(9, 7, 10, 7), Margin = new Thickness(1, 0, 1, 0), VerticalAlignment = VerticalAlignment.Center };
                var sp = (StackPanel)Icons.WithText(icon, text, 13, Ui.Res("Ghosted"));
                var chev = Icons.Make("chevron-down", 8, Ui.Res("Muted")); chev.Margin = new Thickness(7, 1, 0, 0); chev.VerticalAlignment = VerticalAlignment.Center; sp.Children.Add(chev);
                x.Content = sp; return x;
            };
            Func<UIElement> gap = () => new Border { Width = 12 };
            var leftSp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
            var nf = new Button { Style = Ui.St("Flat"), ToolTip = "New folder (Ctrl+Shift+N)", Padding = new Thickness(10, 7, 12, 7), Content = Icons.WithText("folder-plus", "New folder", 14, Ui.Res("Ghosted")), VerticalAlignment = VerticalAlignment.Center };
            nf.Click += (s, e) => NewFolder();
            leftSp.Children.Add(nf); leftSp.Children.Add(gap());
            leftSp.Children.Add(b("scissors", "Cut (Ctrl+X)", () => CutCopy(true)));
            leftSp.Children.Add(b("copy", "Copy (Ctrl+C)", () => CutCopy(false)));
            leftSp.Children.Add(b("clipboard", "Paste (Ctrl+V)", Paste));
            leftSp.Children.Add(b("pen", "Rename (F2)", RenameSelected));
            leftSp.Children.Add(b("trash-can", "Delete - to the Recycle Bin (Del). Shift+Delete deletes permanently (Windows asks first).", () => Delete(Native.ShiftDown)));
            leftSp.Children.Add(gap());
            var sort = menuBtn("arrow-down-wide-short", "Sort", "Sort by name, date, type or size"); sort.Click += (s, e) => SortMenu(sort);
            leftSp.Children.Add(sort);
            var view = menuBtn("table-list", "View", "Details or icons, the preview pane, dual pane, folder sizes"); view.Click += (s, e) => ViewMenu(view);
            leftSp.Children.Add(view);
            DockPanel.SetDock(leftSp, Dock.Left); bar.Children.Add(leftSp);

            var rightSp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0) };
            previewBtn = new SwitchToggle { Style = Ui.St("FlatToggle"), ToolTip = "Preview pane (Alt+P)", Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(1, 0, 1, 0), Content = Icons.Make("eye", 14, Ui.Res("Ghosted")), VerticalAlignment = VerticalAlignment.Center };
            previewBtn.Click += (s, e) => TogglePreview();
            var more = b("ellipsis", "More - undo, bulk rename, compress, compare, duplicates, tidy up, the command palette (Ctrl+K)", null); more.Click += (s, e) => MoreMenu(more);
            foreach (var x in new UIElement[] { previewBtn, more, b("gear", "Settings", () => c.OpenSettings(this, null)) }) rightSp.Children.Add(x);
            DockPanel.SetDock(rightSp, Dock.Right); bar.Children.Add(rightSp);
            return bar;
        }
        public void UpdateToolbar()
        {
            if (previewBtn == null) return;
            previewBtn.IsChecked = PreviewOn;
            FitSide(OuterWidth());
        }
        // 1.5: a narrow window folds the sidebar (and keeps the preview pane from pushing the list out), so nothing overlaps or clips.
        // Only for now - the saved sidebar / preview widths stay as they are, and both come back when there's room.
        bool sideFolded;
        // the room the window really has: the body's own width can't be used (while it clips it reports what it wants, not what it gets)
        double OuterWidth()
        {
            if (root == null) return 0;
            var p = root.Parent as FrameworkElement; if (p == null) return 0;
            var win = p as Window; return win != null ? win.ActualWidth - 16 : p.ActualWidth;
        }
        void FitSide(double width)
        {
            if (width <= 0 || sideCol == null || Side == null) return;
            double pv = PreviewOn ? Math.Max(200, c.S.PreviewWidth) : 0, panes = Dual ? 521 : 300;
            bool fold = width < c.S.SidebarWidth + 1 + panes + pv;
            if (fold != sideFolded)
            {
                sideFolded = fold; sideCol.MinWidth = fold ? 0 : 140; sideCol.Width = new GridLength(fold ? 0 : c.S.SidebarWidth);
                Side.Visibility = split.Visibility = fold ? Visibility.Collapsed : Visibility.Visible;
            }
            if (PreviewOn) previewCol.Width = new GridLength(Math.Max(200, Math.Min(c.S.PreviewWidth, width - (fold ? 0 : c.S.SidebarWidth + 1) - panes - 1)));
        }
        // 1.5: a menu row - a check (or an icon) on the left, the shortcut on the right
        static MenuItem Item(string header, string icon, bool check, string keys, bool enabled, Action a)
        {
            var mi = new MenuItem { Header = header, InputGestureText = keys ?? "", IsEnabled = enabled };
            if (check) mi.Icon = Icons.Make("check", 11, Accent.Brush); else if (icon != null) mi.Icon = Icons.Make(icon, 12, Ui.Res("Muted"));
            mi.Click += (s, e) => a(); return mi;
        }
        void ViewMenu(UIElement anchor) { MakeViewMenu(anchor).IsOpen = true; }
        public ContextMenu MakeViewMenu(UIElement anchor)   // 1.8: built apart from opening it (--snap draws it)
        {
            var p = ActivePane; var t = p == null ? null : p.Active;
            bool icons = t != null && t.View == "icons", space = t != null && t.SpaceMode;
            var m = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
            m.Items.Add(Item("Details", null, !icons, "Ctrl+Shift+6", t != null, () => p.SetView("details")));
            m.Items.Add(Item("Icons with thumbnails", null, icons, "Ctrl+Shift+2", t != null, () => p.SetView("icons")));
            m.Items.Add(new Separator());
            // 1.8: sorting by date like Explorer
            bool grp = p != null && p.GroupOn(t); var mode = p != null ? p.FoldersMode(t) : FolderOrder.Normalize(c.S.FoldersOnTop);
            var gi = Item("Group by date", grp ? null : "calendar-days", grp, null, t != null, () => p.SetGroupByDate(!grp));
            gi.ToolTip = "Today, Yesterday, Earlier this week ... when sorted by Date modified or Date created (details view)";
            m.Items.Add(gi);
            // "Keep folders on top": its three choices right here (Hallow's menus have no fly-outs)
            m.Items.Add(new MenuItem { Header = new TextBlock { Text = "KEEP FOLDERS ON TOP", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Muted") }, Focusable = false, IsHitTestVisible = false, Padding = new Thickness(0), Tag = "folders-label" });
            foreach (var kv in new[] { new[] { FolderOrder.Auto, "Automatic (not when sorted by date)" }, new[] { FolderOrder.Always, "Always" }, new[] { FolderOrder.Never, "Never" } })
            {
                var md = kv[0]; var it = Item(kv[1], null, mode == md, null, t != null, () => p.SetFoldersOnTop(md)); it.Tag = "folders-" + md;
                if (md == FolderOrder.Auto) it.ToolTip = "Folders first, except when sorted by a date - then folders and files mix by date, like Explorer";
                m.Items.Add(it);
            }
            m.Items.Add(new Separator());
            m.Items.Add(Item("Preview pane", PreviewOn ? null : "eye", PreviewOn, "Alt+P", true, TogglePreview));
            m.Items.Add(Item("Dual pane", Dual ? null : "table-columns", Dual, "F4", true, () => ToggleDual()));
            m.Items.Add(new Separator());
            m.Items.Add(Item("Folder sizes in the Size column", c.S.SizeColumn ? null : "calculator", c.S.SizeColumn, null, true, ToggleSizeColumn));
            m.Items.Add(Item("What's using space here", space ? null : "chart-pie", space, null, t != null, () => { p.ToggleSpace(); UpdateToolbar(); }));
            return m;
        }
        void MoreMenu(UIElement anchor)
        {
            var m = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom, HorizontalOffset = -180 };
            m.Items.Add(Item(c.Ops.UndoLabel ?? "Nothing to undo", "rotate-left", false, "Ctrl+Z", c.Ops.Undo.Count > 0, Undo));
            m.Items.Add(new Separator());
            m.Items.Add(Item("Bulk rename...", "wand-magic-sparkles", false, "F2", true, BulkRenameSelected));
            m.Items.Add(Item("Compress to .zip", "file-zipper", false, null, true, CompressSelected));
            m.Items.Add(new Separator());
            m.Items.Add(Item("Compare the two folders", "arrow-right-arrow-left", false, null, Dual, () => CompareFolders()));
            m.Items.Add(Item("Two-way sync...", "arrows-rotate", false, null, true, () => OpenSync(null)));   // 1.12
            m.Items.Add(Item("Find duplicate files...", "clone", false, null, true, () => FindDuplicates()));
            m.Items.Add(Item("Tidy up...", "broom", false, null, true, () => OpenTidy(null, null)));   // 1.6
            m.Items.Add(new Separator());
            m.Items.Add(Item("Command palette", "bolt", false, "Ctrl+K", true, () => OpenPalette(null)));
            m.Items.Add(Item("Settings", "gear", false, null, true, () => c.OpenSettings(this, null)));
            m.IsOpen = true;
        }
        void SortMenu(UIElement anchor)
        {
            var p = ActivePane; if (p.Active == null) return;
            var m = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
            foreach (var kv in new[] { new[] { "name", "Name" }, new[] { "date", "Date modified" }, new[] { "type", "Type" }, new[] { "size", "Size" } })
            {
                var key = kv[0]; var mi = new MenuItem { Header = kv[1] + (p.Active.Sort == key ? (p.Active.Desc ? "  (descending)" : "  (ascending)") : "") };
                if (p.Active.Sort == key) mi.Icon = Icons.Make("check", 11, Accent.Brush);
                mi.Click += (s, e) => p.SetSort(key, p.Active.Sort == key ? !p.Active.Desc : key == "date" || key == "size");
                m.Items.Add(mi);
            }
            m.IsOpen = true;
        }
        void ToggleSizeColumn()
        {
            c.S.SizeColumn = !c.S.SizeColumn; c.S.Save();
            foreach (var p in Panes) if (p.Active != null && p.Active.Model != null) { if (c.S.SizeColumn) p.StartSizes(p.Active); else p.StopSizes(); }
            UpdateToolbar();
        }

        // ================================================================ dual pane / preview
        public void ToggleDual() { ToggleDual(null); }
        public void ToggleDual(PaneState st)
        {
            if (!Dual)
            {
                if (Panes.Count < 2)
                {
                    var r = AddPane(2);
                    var split = new GridSplitter { Width = 1, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext, Background = Ui.Res("BarLine") }; Grid.SetColumn(split, 1); paneGrid.Children.Add(split);
                    if (st != null && st.Tabs.Count > 0) { foreach (var t in st.Tabs) r.NewTab(t, false, true); r.Select(r.Tabs[Math.Max(0, Math.Min(st.Active, r.Tabs.Count - 1))]); }
                    else r.NewTab(Panes[0].CurrentFolder, true);
                }
                paneGrid.ColumnDefinitions[1].Width = new GridLength(1); paneGrid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star); paneGrid.ColumnDefinitions[2].MinWidth = 260;
                Panes[1].Visibility = Visibility.Visible; Dual = true;
            }
            else
            {
                paneGrid.ColumnDefinitions[1].Width = new GridLength(0); paneGrid.ColumnDefinitions[2].Width = new GridLength(0); paneGrid.ColumnDefinitions[2].MinWidth = 0;
                Panes[1].Visibility = Visibility.Collapsed; Dual = false;
                if (ActivePane == Panes[1]) Activate(Panes[0]);
            }
            foreach (var p in Panes) { p.IsActive = p == ActivePane; p.FitName(); }
            UpdateToolbar(); SaveSessionSoon(); c.WriteStatus(false);
        }
        public void TogglePreview()
        {
            PreviewOn = !PreviewOn;
            previewCol.Width = PreviewOn ? new GridLength(c.S.PreviewWidth) : new GridLength(0); previewCol.MinWidth = PreviewOn ? 200 : 0;
            previewSplitCol.Width = new GridLength(PreviewOn ? 1 : 0);
            Preview.Visibility = PreviewOn ? Visibility.Visible : Visibility.Collapsed;
            if (PreviewOn) SelectionChanged(ActivePane); else Preview.Clear();
            UpdateToolbar(); SaveSessionSoon();
        }

        // ================================================================ notifications from panes
        public void SelectionChanged(Pane p)
        {
            if (p != ActivePane || !PreviewOn) return;
            var sel = p.Selected; Preview.Show(sel.Count == 1 ? sel[0] : null);
        }
        public void PaneLocationChanged(Pane p)
        {
            if (p != ActivePane) return;
            Title = (p.Active == null ? "Home" : p.Active.Title) + " - Hallow Files";
            Side.Highlight(); UpdateToolbar();
            if (PreviewOn) SelectionChanged(p);
        }
        public void SaveSessionSoon() { c.SaveSessionSoon(); }
        public WindowState State()
        {
            var ws = new WindowState { Maximized = WindowState == System.Windows.WindowState.Maximized, Dual = Dual, Preview = PreviewOn, ActivePane = Panes.IndexOf(ActivePane) };
            var r = WindowState == System.Windows.WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (!r.IsEmpty) { ws.Left = r.Left; ws.Top = r.Top; ws.Width = r.Width; ws.Height = r.Height; }
            foreach (var p in Panes) ws.Panes.Add(new PaneState { Tabs = p.Tabs.Where(t => t.Loc.Query == null).Select(t => t.State()).ToList(), Active = Math.Max(0, p.Tabs.Where(t => t.Loc.Query == null).ToList().IndexOf(p.Active)) });
            foreach (var ps in ws.Panes) if (ps.Tabs.Count == 0) ps.Tabs.Add(new TabState());
            return ws;
        }
        IntPtr Hwnd { get { return new WindowInteropHelper(this).Handle; } }

        // ================================================================ opening
        public void Open(Pane p, List<FileEntry> items, bool newTab)
        {
            var kind = p.Kind;
            if (kind == "recycle") { c.Flash("trash-can-arrow-up", "Items in the Recycle Bin open after they're restored (Restore).", 3); return; }
            foreach (var e in items.Take(16))
            {
                if (e.IsDir) { if (newTab || items.Count > 1) p.NewTab(e.FullPath, items.Count == 1); else p.Navigate(e.FullPath); continue; }
                if (kind == "mtp") { c.OpenFromDevice(e, this); continue; }
                if (kind == "zip" && ZipPath.IsArchiveName(e.Name) && c.S.OpenZipsInside) { OpenNestedArchive(p, e); continue; }
                if (kind == "zip") { c.OpenFromZip(e, this); continue; }
                if (SevenZip.IsTarball(e.Name) && ZipPath.IsArchiveName(e.Name) && c.S.OpenZipsInside && !e.Virtual) { OpenTarball(p, e.FullPath, newTab || items.Count > 1, items.Count == 1); continue; }   // 1.12
                if (ZipPath.IsArchiveName(e.Name) && c.S.OpenZipsInside && !e.Virtual) { if (newTab || items.Count > 1) p.NewTab(e.FullPath, items.Count == 1); else p.Navigate(e.FullPath); continue; }
                if (SevenZip.IsArchiveName(e.Name) && !SevenZip.Available && !e.Virtual) c.Flash("file-zipper", "Hallow Files can browse ." + e.Ext.TrimStart('.') + " files like folders when 7-Zip is installed - opening it with its own app.", 4);
                if (e.Ext == ".lnk") { var t = Places.LinkTarget(e.FullPath); if (t != null && Directory.Exists(t)) { if (newTab) p.NewTab(t, true); else p.Navigate(t); continue; } }
                c.ShellOpen(e.FullPath, this);
            }
        }

        // ================================================================ commands (act on the active pane)
        List<string> SelectedPaths { get { return ActivePane.Selected.Select(e => e.FullPath).ToList(); } }
        bool InFolder { get { return ActivePane.InRealFolder && ActivePane.Active.Loc.Query == null; } }
        // zips and the Recycle Bin are read only here: say so instead of doing nothing
        bool ReadOnlyHere()
        {
            var k = ActivePane.Kind;
            if (k == "zip") { var why = ZipWritable(ZipPath.ArchiveOf(ActivePane.CurrentFolder)); c.Flash("file-zipper", why == null ? "That can't be done inside a zip - copy items out (Ctrl+C), or add, rename and delete them here." : "This archive is read only in Hallow Files (" + why + ") - extract it first, then change the files.", 3.5); return true; }   // 1.11
            if (k == "recycle") { c.Flash("trash-can", "The Recycle Bin is read only here: Restore puts items back, Empty deletes them for good.", 3); return true; }
            if (k == "mtp") { c.Flash("mobile-screen", "Phones and cameras are read only in Hallow Files - copy files to the PC (Copy to PC, or F5 in dual pane).", 3.5); return true; }
            return false;
        }

        public void NewFolder()
        {
            if (ActivePane.Kind == "zip" && ZipWritable(ZipPath.ArchiveOf(ActivePane.CurrentFolder)) == null) { NewFolderInZip(ActivePane); return; }   // 1.11
            if (ReadOnlyHere() || !InFolder) return;
            var dir = ActivePane.CurrentFolder; var name = UniqueName(dir, "New folder"); var p = ActivePane;
            c.Ops.Start(new OpRequest { Kind = OpKind.NewFolder, DestFolder = dir, NewNames = new List<string> { name }, Owner = Hwnd, Title = "New folder" }, r =>
            {
                var made = r.Done.Select(x => x.Value).FirstOrDefault(x => x != null);
                if (made != null) p.SelectWhenThere(new[] { Path.GetFileName(made) }, Path.GetFileName(made));
            });
        }
        public static string UniqueName(string dir, string name)
        {
            if (!File.Exists(Path.Combine(dir, name)) && !Directory.Exists(Path.Combine(dir, name))) return name;
            for (int i = 2; i < 10000; i++) { var n = name + " (" + i + ")"; if (!File.Exists(Path.Combine(dir, n)) && !Directory.Exists(Path.Combine(dir, n))) return n; }
            return name + " " + Guid.NewGuid().ToString("N").Substring(0, 6);
        }
        public void CutCopy(bool cut)
        {
            if (ActivePane.Kind == "recycle") { ReadOnlyHere(); return; }
            if (ActivePane.Kind == "mtp")
            {
                // copying off a phone: temp copies go on the clipboard (small selections; "Copy to PC" is the way for big ones)
                if (cut) { ReadOnlyHere(); return; }
                var sel = ActivePane.Selected.Where(e => !e.IsDir).ToList(); if (sel.Count == 0) { c.Flash("mobile-screen", "Select files (folders: use Copy to PC).", 2.5); return; }
                if (sel.Sum(e => e.Size) > 512L * 1024 * 1024) { c.Flash("mobile-screen", "That's a lot to put on the clipboard - use Copy to PC instead.", 3); return; }
                try
                {
                    var made = sel.Select(e => MtpBrowse.ToTemp(e)).Where(x => x != null).ToList();
                    if (made.Count > 0) { FileClipboard.Set(made, false); c.Flash("copy", "Copied " + Fmt.Count(made.Count, "file") + " off the device - paste anywhere.", 2); }
                }
                catch (Exception e) { c.Flash("triangle-exclamation", "Couldn't copy from the device: " + e.Message, 4); }
                return;
            }
            if (ActivePane.Kind == "zip")
            {
                // copying out of a zip: the selected files are unpacked to Hallow's temp folder and those go on the clipboard
                if (cut) { ReadOnlyHere(); return; }
                var sel = ActivePane.Selected; if (sel.Count == 0) return;
                string zip, inner; if (!ZipPath.Split(ActivePane.CurrentFolder, out zip, out inner)) return;
                try
                {
                    var names = sel.Select(e => e.ZipEntry).ToList(); string dir = null;
                    var made = c.WithArchiveNow(this, () => { TempArea.Remove(dir); dir = TempArea.New("open"); return ZipBrowse.Extract(zip, names, dir, System.Threading.CancellationToken.None, null); });   // 1.12: may ask for the password
                    if (made == null) { TempArea.Remove(dir); return; }
                    if (made.Count > 0) { FileClipboard.Set(made, false); c.Flash("copy", "Copied " + Fmt.Count(made.Count, "item") + " out of the zip - paste anywhere.", 2); }
                }
                catch (Exception e) { c.Flash("triangle-exclamation", "Couldn't copy out of the zip: " + e.Message, 4); }
                return;
            }
            var paths = SelectedPaths; if (paths.Count == 0) return;
            FileClipboard.Set(paths, cut);
            c.Flash(cut ? "scissors" : "copy", (cut ? "Cut " : "Copied ") + Fmt.Count(paths.Count, "item") + " - paste here, in another pane, or in Explorer.", 2);
        }
        public void Paste()
        {
            if (ActivePane.Kind == "zip" && ActivePane.Active.Loc.Query == null) { PasteIntoZip(ActivePane); return; }   // 1.11
            if (ReadOnlyHere() || !InFolder) return;
            var dest = ActivePane.CurrentFolder;
            bool cut; var files = FileClipboard.Get(out cut);
            if (files == null || files.Count == 0)
            {
                // something else on the clipboard (from a zip, a phone, Outlook...): let the shell paste it the way Explorer would
                if (!ShellMenu.InvokeVerb(this, dest, null, "paste")) c.Flash("clipboard", "There's nothing on the clipboard Hallow Files can paste here.", 3);
                return;
            }
            Transfer(cut ? OpKind.Move : OpKind.Copy, files, dest, ActivePane);
            if (cut) FileClipboard.Clear();
        }
        public void Transfer(OpKind kind, List<string> files, string dest, Pane select)
        {
            if (files.Count == 0 || dest == null) return;
            if (kind == OpKind.Move && files.All(f => string.Equals(Path.GetDirectoryName(f.TrimEnd('\\')), dest.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) return;
            c.Ops.Start(new OpRequest { Kind = kind, Sources = files, DestFolder = dest, Owner = Hwnd }, r =>
            {
                if (select != null && string.Equals(select.CurrentFolder, dest, StringComparison.OrdinalIgnoreCase)) select.SelectWhenThere(r.Done.Where(x => x.Value != null).Select(x => Path.GetFileName(x.Value)), null);
                if (!r.Ok && !r.Cancelled && r.Error != null) c.Flash("triangle-exclamation", r.Error, 4);
            });
        }
        public void Delete(bool permanently)
        {
            if (ActivePane.Kind == "zip" && ActivePane.Selected.Count > 0) { DeleteInZip(ActivePane, ActivePane.Selected); return; }   // 1.11: out of the zip (the old zip goes to the Recycle Bin)
            if (ActivePane.Kind != "fs" && ActivePane.Selected.Count > 0) { ReadOnlyHere(); return; }
            var paths = SelectedPaths; if (paths.Count == 0 || !InFolder) return;
            var p = ActivePane; int idx = p.List.SelectedIndex;
            // 1.4: a lot at once goes to the bin only after a clear confirmation (never asked for small deletes)
            if (!permanently && !ConfirmBigDelete(paths)) return;
            c.Ops.Start(new OpRequest { Kind = permanently ? OpKind.DeletePermanently : OpKind.Recycle, Sources = paths, Owner = Hwnd }, r =>
            {
                // keep the cursor where it was (like Explorer)
                if (p.List.Items.Count > 0 && idx >= 0) { p.List.SelectedIndex = Math.Min(idx, p.List.Items.Count - 1); p.FocusList(); }
            });
        }
        public void RenameSelected()
        {
            var sel = ActivePane.Selected; if (sel.Count == 0 || !ActivePane.InFolder) return;
            if (ActivePane.Kind == "zip" && ZipWritable(ZipPath.ArchiveOf(ActivePane.CurrentFolder)) == null) { if (sel.Count > 1) c.Flash("pen", "Inside a zip, rename one item at a time.", 2.5); else ActivePane.StartRename(sel[0]); return; }   // 1.11
            if (ReadOnlyHere()) return;
            if (sel.Count > 1) { BulkRenameSelected(); return; }
            ActivePane.StartRename(sel[0]);
        }
        public void Rename(Pane p, FileEntry e, string newName)
        {
            if (p.Kind == "zip") { RenameInZip(p, e, newName); return; }   // 1.11
            c.Ops.Start(new OpRequest { Kind = OpKind.Rename, Sources = new List<string> { e.FullPath }, NewNames = new List<string> { newName }, Owner = Hwnd, Title = "Renaming \"" + e.Name + "\"" }, r =>
            {
                if (r.Ok) p.SelectWhenThere(new[] { newName }, null);
            });
        }
        public void BulkRenameSelected()
        {
            var sel = ActivePane.Selected; if (sel.Count == 0 || ReadOnlyHere()) return;
            if (ActivePane.Active.Loc.Query == null && sel.Count == 1 && ActivePane.Active.Model.View.Count > 1) sel = ActivePane.Active.Model.View.Items.ToList();   // one selected: offer the whole folder
            var dlg = new BulkRenameWindow(c, sel, this); dlg.Show();
        }
        public void Properties()
        {
            if (ActivePane.Kind == "recycle") { var names = ActivePane.Selected.Select(e => e.Tag as string).Where(x => x != null).ToList(); if (names.Count > 0 && !Paths.TestMode) ShellMenu.InvokeVerb(this, null, names, "properties"); return; }
            if (ActivePane.Kind == "zip") { string zip, inner; if (ZipPath.Split(ActivePane.CurrentFolder, out zip, out inner)) Native.SHObjectProperties(Hwnd, Native.SHOP_FILEPATH, zip, null); return; }
            if (ActivePane.Kind == "mtp") { var s1 = ActivePane.Selected; c.Flash("mobile-screen", s1.Count == 1 ? s1[0].Name + "  -  " + (s1[0].IsDir ? "folder" : Fmt.Size(s1[0].Size)) + "  -  " + s1[0].DateText : "On the device: " + Fmt.Count(s1.Count, "item") + " selected.", 3); return; }
            var paths = SelectedPaths;
            if (paths.Count == 0) { if (InFolder) Native.SHObjectProperties(Hwnd, Native.SHOP_FILEPATH, ActivePane.CurrentFolder, null); return; }
            if (paths.Count == 1) Native.SHObjectProperties(Hwnd, Native.SHOP_FILEPATH, paths[0], null);
            else ShellMenu.InvokeVerb(this, ActivePane.CurrentFolder, paths, "properties");
        }
        public void CopyPath()
        {
            var paths = SelectedPaths; if (paths.Count == 0 && InFolder) paths.Add(ActivePane.CurrentFolder);
            if (paths.Count == 0) return;
            try { Clipboard.SetText(string.Join(Environment.NewLine, paths)); c.Flash("copy", paths.Count == 1 ? "Path copied." : paths.Count + " paths copied.", 1.5); } catch { }
        }
        public void Undo()
        {
            var label = c.Ops.UndoLabel; if (label == null) { c.Flash("rotate-left", "Nothing to undo.", 1.5); return; }
            c.Ops.UndoLast(r => c.Flash(r.Ok ? "rotate-left" : "triangle-exclamation", r.Ok ? label.Replace("Undo", "Undone:") : "Couldn't undo everything" + (r.Error != null ? ": " + r.Error : "."), 3));
            UpdateToolbar();
        }
        // dual pane: F5 / F6
        public void ToOtherPane(bool move)
        {
            var other = OtherPane; if (other == null || !other.InRealFolder || other.Active.Loc.Query != null) { c.Flash("table-columns", "Open a folder (not a zip or the Recycle Bin) in the other pane first.", 2.5); return; }
            if (ActivePane.Kind == "recycle") { ReadOnlyHere(); return; }
            if (ActivePane.Kind == "zip") { if (move) { ReadOnlyHere(); return; } ExtractSelected(ActivePane, other.CurrentFolder, other); return; }
            if (ActivePane.Kind == "mtp") { if (move) { ReadOnlyHere(); return; } CopyFromDeviceTo(ActivePane, other); return; }
            var paths = SelectedPaths; if (paths.Count == 0) return;
            var dest = other.CurrentFolder;
            if (c.S.ConfirmDualCopy && !Snap.On && !Paths.TestMode)
            {
                var msg = (move ? "Move " : "Copy ") + Fmt.Count(paths.Count, "item") + " to the other pane?";
                if (!Ask.Confirm(this, msg, "Into " + dest, move ? "Move" : "Copy", "Cancel", false)) return;
            }
            Transfer(move ? OpKind.Move : OpKind.Copy, paths, dest, other);
        }

        // ================================================================ right-click
        public void ShowContextMenu(Pane p, List<FileEntry> sel)
        {
            var folder = p.CurrentFolder; if (folder == null) return;
            var extra = new List<MenuAction>();
            if (p.Kind == "zip") { ZipMenu(p, sel); return; }
            if (p.Kind == "mtp") { DeviceMenu(p, sel); return; }
            if (p.Kind == "recycle") { RecycleMenu(p, sel); return; }
            if (sel.Count == 0)
            {
                if (p.Active.Loc.Query == null)
                {
                    extra.Add(new MenuAction("New folder\tCtrl+Shift+N", NewFolder));
                    extra.Add(new MenuAction("Paste\tCtrl+V", Paste));
                }
                extra.Add(new MenuAction("Open in Terminal", () => c.OpenTerminal(folder)));
                extra.Add(new MenuAction("Copy path", () => { try { Clipboard.SetText(folder); } catch { } }));
                extra.Add(new MenuAction("Calculate folder size", () => c.CalculateSize(null, folder)));
                extra.Add(new MenuAction(c.IsPinned(folder) ? "Unpin from Home" : "Pin to Home", () => { if (c.IsPinned(folder)) c.Unpin(folder); else c.Pin(folder); }));
                extra.Add(new MenuAction("Refresh\tF5", () => p.Refresh()));
                ShowMenuOrCompact(p, sel, folder, null, extra, verb => HandleVerb(p, verb, sel), null);   // 1.11: the short menu first
                return;
            }
            var paths = sel.Select(e => e.FullPath).ToList();
            var itemFolder = Path.GetDirectoryName(paths[0].TrimEnd('\\')) ?? folder;
            extra.Add(new MenuAction("Copy path\tCtrl+Shift+C", CopyPath));
            var dir = sel.Count == 1 && sel[0].IsDir ? sel[0].FullPath : itemFolder;
            extra.Add(new MenuAction("Open in Terminal", () => c.OpenTerminal(dir)));
            if (sel.All(e => e.IsDir)) extra.Add(new MenuAction(sel.Count == 1 ? "Open in new tab" : "Open in new tabs", () => Open(p, sel, true)));
            extra.Add(new MenuAction("Open in Hallow Find", () => c.OpenInFind(dir)));
            if (sel.Any(e => e.IsDir)) extra.Add(new MenuAction("Calculate folder size", () => { foreach (var e in sel.Where(x => x.IsDir)) c.CalculateSize(e, null); }));
            if (sel.Count == 1 && sel[0].IsDir) { var f = sel[0].FullPath; extra.Add(new MenuAction(c.IsPinned(f) ? "Unpin from Home" : "Pin to Home", () => { if (c.IsPinned(f)) c.Unpin(f); else c.Pin(f); })); }
            if (sel.Count > 1) extra.Add(new MenuAction("Bulk rename...", BulkRenameSelected));
            // 1.8: a Hallow Torrents item - the commands its pipe already has (pause / resume <hash>, open the transfers page)
            if (sel.Count == 1 && sel[0].Torrent != null && c.S.ShowTorrents && !string.IsNullOrEmpty(sel[0].Torrent.Hash))
            {
                var tor = sel[0].Torrent;
                if (tor.CanPause) extra.Add(new MenuAction("Pause in Hallow Torrents", () => System.Threading.ThreadPool.QueueUserWorkItem(_ => { TorrentLink.Pause(tor.Hash, true); Dispatcher.BeginInvoke(new Action(() => c.Torrents.Kick())); })));
                else if (tor.Status == "paused") extra.Add(new MenuAction("Resume in Hallow Torrents", () => System.Threading.ThreadPool.QueueUserWorkItem(_ => { TorrentLink.Pause(tor.Hash, false); Dispatcher.BeginInvoke(new Action(() => c.Torrents.Kick())); })));
                extra.Add(new MenuAction("Show in Hallow Torrents", () => System.Threading.ThreadPool.QueueUserWorkItem(_ => TorrentLink.ShowInTorrents())));
            }
            if (p.Active.Loc.Query != null && sel.Count == 1) extra.Add(new MenuAction("Open the folder it's in", () => { p.Navigate(itemFolder); p.SelectWhenThere(new[] { sel[0].Name }, null); }));
            if (sel.Count == 1 && !sel[0].IsDir && ZipPath.IsArchiveName(sel[0].Name))
            {
                var z = sel[0].FullPath;
                extra.Add(new MenuAction("Extract all (to a new folder)", () => c.ExtractZip(z, null, itemFolder, UniqueName(itemFolder, SevenZip.BareName(z)), Hwnd, r => SelectAfter(p, itemFolder, r))));
                extra.Add(new MenuAction("Extract here", () => c.ExtractZip(z, null, itemFolder, null, Hwnd, r => SelectAfter(p, itemFolder, r))));
                extra.Add(new MenuAction("Extract to...", () => ExtractTo(p, null)));   // 1.7
                extra.Add(new MenuAction(c.S.OpenZipsInside ? "Open with its own app" : "Browse inside (read only)", () => { if (c.S.OpenZipsInside) c.ShellOpen(z, this); else p.Navigate(z); }));
            }
            if (p.Active.Loc.Query == null) extra.Add(new MenuAction("Compress to .zip", CompressSelected));
            extra.AddRange(V12Items(p, sel));
            Func<string, bool> promote = sel.Any(e => e.Cloud != CloudState.None) ? (Func<string, bool>)CloudStatus.IsCloudVerb : null;
            ShowMenuOrCompact(p, sel, itemFolder, paths, extra, verb => HandleVerb(p, verb, sel), promote);   // 1.11: the short menu first
        }
        // 1.2: Tags (a submenu of colours), Resize or convert pictures, Open in Hallow Notes (only when it's installed)
        public List<MenuAction> V12Items(Pane p, List<FileEntry> sel)
        {
            var l = new List<MenuAction>();
            var paths = sel.Where(e => !e.Virtual).Select(e => e.FullPath).ToList(); if (paths.Count == 0) return l;
            var tags = new MenuAction("Tags", null) { Children = new List<MenuAction>() };
            foreach (var t in TagColors.All)
            {
                var tag = t; bool all = sel.All(e => { var n = e.TagNames; return n != null && n.Contains(tag); });
                tags.Children.Add(new MenuAction(TagColors.Name(tag), () => c.SetTag(paths, tag, !all)) { Checked = all });
            }
            tags.Children.Add(MenuAction.Sep());
            tags.Children.Add(new MenuAction("Remove all tags", sel.Any(e => e.TagNames != null) ? (Action)(() => c.Tags.Clear(paths)) : null));
            l.Add(tags);
            var pics = sel.Where(e => !e.IsDir && ImageBatch.IsImage(e.Name)).Select(e => e.FullPath).ToList();
            if (pics.Count > 0 && p.Active != null && p.Active.Loc.Query == null) l.Add(new MenuAction(pics.Count == 1 ? "Resize or convert picture..." : "Resize or convert " + pics.Count + " pictures...", () => ResizeSelected(pics)));
            if (sel.Count == 1 && !sel[0].IsDir && HallowNotes.CanOpen(sel[0].Name) && HallowNotes.Find() != null) { var f = sel[0].FullPath; l.Add(new MenuAction("Open in Hallow Notes", () => c.OpenInNotes(f))); }
            return l;
        }
        public void ResizeSelected(List<string> pics)
        {
            var p = ActivePane; var dest = p.CurrentFolder; if (dest == null || pics.Count == 0) return;
            var d = new ResizeDialog(c.S.Resize, pics.Count, this);
            if (d.ShowDialog() != true) return;
            c.S.Resize = d.Options; c.SaveSettingsSoon();
            var opts = d.Options;
            c.ResizeImages(pics, dest, opts, Hwnd, (r, failed) => { if (r.Ok && string.Equals(p.CurrentFolder, dest, StringComparison.OrdinalIgnoreCase)) p.SelectWhenThere(new[] { opts.Folder }, null); });
        }
        // 1.2: everything with a tag: a "tag:red" search where those items are (the deepest folder they share; with tags on several
        // drives, the drive that has most of them - the status line says so)
        public void ShowTag(string tag)
        {
            c.ResolveTagsSoon();
            var all = c.Tags.Tagged(tag, null); if (all.Count == 0) { c.Flash("tag", "Nothing is tagged " + TagColors.Name(tag) + ".", 2.5); return; }
            var root = TagStore.CommonRoot(all);
            if (root == null) { var drive = all.GroupBy(x => Path.GetPathRoot(x), StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).First(); root = drive.Key; c.Flash("tag", "Tagged items are on several drives - showing " + drive.Key + " (" + drive.Count() + " of " + all.Count + ").", 4); }
            ActivePane.SearchAt(root, "tag:" + tag);
        }
        // 1.7: "tag:red" in the filter box of a folder (only what's here; Enter would search the subfolders too)
        public void FilterByTag(Pane p, string tag)
        {
            if (p == null || p.Active == null || !p.InRealFolder || p.Kind != "fs") { c.Flash("tag", "Open a folder to filter it by tag (or click a tag in the sidebar to see everything with it).", 3); return; }
            p.FilterBox.Text = "tag:" + tag; p.FilterBox.CaretIndex = p.FilterBox.Text.Length;
        }
        public bool WantedTags() { var p = ActivePane; return p != null && p.Active != null && p.WantedColumns(p.Active).Contains("tags"); }
        // 1.7: your own name for a colour tag (the colour's name puts it back)
        public string RenameTagAsk(string tag)
        {
            var name = TextPrompt.Ask(this, "Rename tag - Hallow Files", "A NAME FOR THE " + TagColors.ColourName(tag).ToUpperInvariant() + " TAG (ITS COLOUR'S NAME PUTS IT BACK)", TagColors.Name(tag), "Rename");
            if (name == null) return null;
            var err = c.RenameTag(tag, name);
            c.Flash("tag", err ?? "The " + TagColors.ColourName(tag).ToLowerInvariant() + " tag is called \"" + TagColors.Name(tag) + "\" now.", 2.5);
            return err;
        }
        // 1.7: a network location for the sidebar (a dialog; tests and --snap get the dialog without showing it)
        public NetPlaceDialog AddNetworkLocation()
        {
            var d = new NetPlaceDialog(c, this);
            if (Snap.On || Paths.TestMode) return d;
            if (d.ShowDialog() == true && d.Added != null) c.CheckNetPlaceSoon(d.Added);
            return d;
        }
        // 1.2: compare the two panes' folders
        public CompareWindow CompareFolders()
        {
            if (!Dual || Panes.Count < 2) { c.Flash("arrow-right-arrow-left", "Open the dual pane (F4) with a folder on each side to compare them.", 3.5); return null; }
            var a = Panes[0]; var b = Panes[1];
            if (!a.InRealFolder || !b.InRealFolder || a.Active.Loc.Query != null || b.Active.Loc.Query != null) { c.Flash("arrow-right-arrow-left", "Both sides need to show a folder on a drive (not a search, a zip or the Recycle Bin).", 3.5); return null; }
            if (string.Equals(a.CurrentFolder, b.CurrentFolder, StringComparison.OrdinalIgnoreCase)) { c.Flash("arrow-right-arrow-left", "Both sides show the same folder.", 3); return null; }
            var w = new CompareWindow(c, a.CurrentFolder, b.CurrentFolder, this);
            w.Copied = right => { (right ? b : a).Refresh(); };
            if (!Snap.On) { w.Show(); w.Start(); }
            return w;
        }
        void SelectAfter(Pane p, string folder, OpResult r)
        {
            if (r != null && r.Ok && string.Equals(p.CurrentFolder, folder, StringComparison.OrdinalIgnoreCase)) p.SelectWhenThere(r.Done.Where(x => x.Value != null).Select(x => Path.GetFileName(x.Value)), null);
        }
        // the Recycle Bin: the items' own shell menu (Restore, Delete, Properties - Windows' verbs), plus Hallow's Restore / Empty
        void RecycleMenu(Pane p, List<FileEntry> sel)
        {
            var extra = new List<MenuAction>();
            if (sel.Count > 0)
            {
                extra.Add(new MenuAction("Restore", () => RestoreSelected(p)));
                extra.Add(new MenuAction("Restore to...", () => RestoreSelectedTo(p, null)));
                var other = OtherPane; if (other != null && other.InRealFolder && other.Active.Loc.Query == null) { var dest = other.CurrentFolder; extra.Add(new MenuAction("Restore to the other pane (" + Places.Pretty(dest) + ")", () => RestoreSelectedTo(p, dest))); }
                extra.Add(new MenuAction("Quick look\tSpace", () => QuickLookToggle()));
            }
            extra.Add(new MenuAction("Undo last delete\tCtrl+Shift+Z", UndoLastDelete));
            extra.Add(new MenuAction("Empty Recycle Bin...", () => EmptyRecycleBin(p)));
            extra.Add(new MenuAction("Refresh\tF5", () => p.Refresh()));
            var names = sel.Select(e => e.Tag as string).Where(x => x != null).ToList();
            if (names.Count == 0 || Paths.TestMode || !(c.Bin is ShellRecycleBin)) { ShellMenu.Show(this, null, null, extra, null); return; }
            ShellMenu.Show(this, null, names, extra, v => v.StartsWith("error:"));
            Dispatcher.BeginInvoke(new Action(() => p.Refresh()), DispatcherPriority.ApplicationIdle);   // whatever Windows did (restore / delete) shows
        }

        // ================================================================ 1.1: zips, compress, the Recycle Bin, quick look
        // the zip the pane is in (or the .zip selected in a folder)
        string ZipOf(Pane p)
        {
            string zip, inner; if (ZipPath.Split(p.CurrentFolder, out zip, out inner)) return zip;
            var sel = p.Selected; if (sel.Count == 1 && ZipPath.IsArchiveName(sel[0].Name) && !sel[0].Virtual) return sel[0].FullPath;
            return null;
        }
        // "Extract all": into a new folder named after the zip, next to it; here = the contents straight into the zip's folder
        public void ExtractAll(Pane p, bool here)
        {
            var zip = ZipOf(p); if (zip == null) return;
            zip = SevenZip.OriginOf(zip) ?? zip;   // 1.12: a .tar.gz opened in one step: next to the file itself, not its temp copy
            var dest = Path.GetDirectoryName(zip);
            var sub = here ? null : UniqueName(dest, SevenZip.BareName(zip));
            c.ExtractZip(zip, null, dest, sub, Hwnd, r => { if (r.Ok) c.Flash("box-open", "Extracted to " + (sub ?? Places.Pretty(dest)) + ".", 3); });
        }
        // 1.7: "Extract to...": inside an archive the selection (or everything when nothing is selected), else the selected archive -
        // into a folder you choose (straight into it, like Windows' own Extract), through staging + IFileOperation like every extraction
        public string ExtractTo(Pane p, string dest)
        {
            var zip = ZipOf(p); if (zip == null) { c.Flash("file-zipper", "Open an archive (or select one) to extract from it.", 2.5); return null; }
            string z2, inner; bool inside = ZipPath.Split(p.CurrentFolder, out z2, out inner);
            var entries = inside ? p.Selected.Select(e => e.ZipEntry).Where(x => x != null).ToList() : null;
            if (entries != null && entries.Count == 0) entries = inside && inner.Length > 0 ? new List<string> { inner.TrimEnd('/') + "/" } : null;   // nothing selected in a subfolder: that folder
            if (dest == null)
            {
                if (PickFolderHook != null) dest = PickFolderHook();
                else if (!Paths.TestMode && !Snap.On)
                    using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Extract " + (entries == null ? "everything in " + Path.GetFileName(zip) : Fmt.Count(entries.Count, "item") + " from " + Path.GetFileName(zip)) + " to:", ShowNewFolderButton = true, SelectedPath = Path.GetDirectoryName(SevenZip.OriginOf(zip) ?? zip) ?? "" })
                        if (fb.ShowDialog() == System.Windows.Forms.DialogResult.OK) dest = fb.SelectedPath;
                if (dest == null) return null;
            }
            if (MtpPath.Is(dest) || ZipPath.IsZip(dest) || RecycleBin.Is(dest) || !Directory.Exists(dest)) { c.Flash("folder-open", "Choose a folder on a drive.", 2.5); return null; }
            var d = dest;
            c.ExtractZip(zip, entries, d, null, Hwnd, r =>
            {
                if (r.Ok) c.Flash("box-open", "Extracted to " + Places.Pretty(d) + ".", 3);
                foreach (var pane in Panes) if (pane.InRealFolder && string.Equals(pane.CurrentFolder, d, StringComparison.OrdinalIgnoreCase)) SelectAfter(pane, d, r);
            });
            return d;
        }
        public void ExtractSelected(Pane p, string dest, Pane select)
        {
            string zip, inner; if (!ZipPath.Split(p.CurrentFolder, out zip, out inner)) return;
            var entries = p.Selected.Select(e => e.ZipEntry).Where(x => x != null).ToList(); if (entries.Count == 0) return;
            c.ExtractZip(zip, entries, dest, null, Hwnd, r => { if (select != null) SelectAfter(select, dest, r); });
        }
        public void CompressSelected()
        {
            var p = ActivePane;
            if (p.Kind != "fs" || p.Active == null || p.Active.Loc.Query != null) { if (!ReadOnlyHere()) c.Flash("file-zipper", "Open the folder the items are in to compress them.", 3); return; }
            var paths = SelectedPaths; if (paths.Count == 0) { c.Flash("file-zipper", "Select the files and folders to put in the zip.", 2.5); return; }
            var dest = p.CurrentFolder;
            c.Compress(paths, dest, Hwnd, r => SelectAfter(p, dest, r));
        }
        public void RestoreSelected(Pane p)
        {
            if (p.Kind != "recycle") return;
            var sel = p.Selected; if (sel.Count == 0) { c.Flash("trash-can-arrow-up", "Select what to restore.", 2); return; }
            var err = c.Bin.Restore(sel, this);
            c.Flash(err == null ? "trash-can-arrow-up" : "triangle-exclamation", err ?? "Restored " + Fmt.Count(sel.Count, "item") + " to where they were deleted from.", 3);
            p.Refresh();
        }
        // ================================================================ 1.4: restore to, undo last delete, big deletes, filters
        public Func<string, bool> ConfirmHook;     // tests: answers Hallow's own confirmations (gets the heading); null = ask (always yes in test mode)
        public Func<string> PickFolderHook;        // tests: the folder "Restore to..." would get from the folder picker
        public string LastConfirm;                 // tests: the last confirmation's heading
        bool Confirm(ConfirmList dlg, string heading)
        {
            LastConfirm = heading;
            if (ConfirmHook != null) { dlg.Close(); return ConfirmHook(heading); }
            if (Paths.TestMode || Snap.On) { dlg.Close(); return true; }
            return dlg.ShowDialog() == true;
        }
        public bool ConfirmBigDelete(List<string> paths)
        {
            if (!c.S.BigDeleteWarn) return true;
            var size = BigDelete.Measure(paths, 1500);
            if (!BigDelete.IsBig(size, c.S.BigDeleteItems, c.S.BigDeleteGB)) return true;
            var dlg = ConfirmList.ForBigDelete(size, paths.Count, this);
            return Confirm(dlg, "Move " + BigDelete.Text(size) + " to the Recycle Bin?");
        }
        // the selected bin items into a folder you choose (or dest) - through the bin's own shell items, so Windows treats it as a restore
        public void RestoreSelectedTo(Pane p, string dest)
        {
            if (p == null || p.Kind != "recycle") { c.Flash("trash-can-arrow-up", "Open the Recycle Bin and select what to restore.", 2.5); return; }
            var sel = p.Selected; if (sel.Count == 0) { c.Flash("trash-can-arrow-up", "Select what to restore.", 2); return; }
            if (dest == null)
            {
                if (PickFolderHook != null) dest = PickFolderHook();
                else if (!Paths.TestMode && !Snap.On)
                    using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Restore " + Fmt.Count(sel.Count, "item") + " from the Recycle Bin to:", ShowNewFolderButton = true, SelectedPath = Places.DownloadsPath ?? "" })
                        if (fb.ShowDialog() == System.Windows.Forms.DialogResult.OK) dest = fb.SelectedPath;
                if (dest == null) return;
            }
            if (MtpPath.Is(dest) || ZipPath.IsZip(dest) || RecycleBin.Is(dest) || !Directory.Exists(dest)) { c.Flash("folder-open", "Choose a folder on a drive.", 2.5); return; }
            var err = c.Bin.RestoreTo(sel, dest, this);
            c.Flash(err == null ? "trash-can-arrow-up" : "triangle-exclamation", err ?? "Restored " + Fmt.Count(sel.Count, "item") + " to " + Places.Pretty(dest) + ".", 3);
            RefreshBinViews();
            foreach (var pane in Panes) if (pane.InRealFolder && string.Equals(pane.CurrentFolder, dest, StringComparison.OrdinalIgnoreCase)) pane.SelectWhenThere(sel.Select(e => e.Name), null);
        }
        void RefreshBinViews() { foreach (var w in c.Windows.Concat(new[] { this }).Distinct()) foreach (var pane in w.Panes) if (pane.Kind == "recycle") pane.Refresh(); }
        public int UndoRuns;   // tests: finished undo-last-delete runs
        // the newest items deleted together (here or in Explorer) come back to where they were deleted from, after showing what
        public void UndoLastDelete()
        {
            var bin = c.Bin;
            var t = new System.Threading.Thread(() =>
            {
                List<FileEntry> all = null; string err = null;
                try { all = bin.List(); } catch (Exception e) { err = e.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        if (err != null) { c.Flash("triangle-exclamation", "Couldn't read the Recycle Bin: " + err, 4); return; }
                        var batch = UndoDelete.LastBatch(all, UndoDelete.GapSeconds);
                        if (batch.Count == 0) { c.Flash("rotate-left", "The Recycle Bin is empty - nothing to bring back.", 2.5); return; }
                        var dlg = ConfirmList.ForUndo(batch, DateTime.UtcNow, this);
                        if (!Confirm(dlg, "Bring back " + Fmt.Count(batch.Count, "item") + "?")) return;
                        var e2 = bin.Restore(batch, this);
                        c.Flash(e2 == null ? "trash-can-arrow-up" : "triangle-exclamation", e2 ?? "Brought back " + Fmt.Count(batch.Count, "item") + " to where they were deleted from.", 3);
                        RefreshBinViews();
                    }
                    finally { UndoRuns++; }
                }));
            }) { IsBackground = true, Name = "undo last delete" };
            t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start();
        }
        // the palette's Recycle Bin filters: opens the bin here if needed, then changes its filter
        public void ShowBin(Action<Tab> change)
        {
            var p = ActivePane;
            if (p.Kind != "recycle") p.Navigate(RecycleBin.Key);
            if (p.Active == null) return;
            change(p.Active);
            p.ApplyBinFilter();
        }
        public void EmptyRecycleBin(Pane p)
        {
            int n = p.Active != null && p.Active.Model != null && p.Kind == "recycle" ? p.Active.Model.View.Count : -1;
            if (!Paths.TestMode && !Snap.On)
            {
                var msg = "Permanently delete " + (n >= 0 ? Fmt.Count(n, "item") : "everything") + " in the Recycle Bin?";
                if (!Ask.Confirm(this, msg, "This can't be undone.", "Delete for good", "Cancel", true)) return;
            }
            var err = c.Bin.Empty(this);
            c.Flash(err == null ? "trash" : "triangle-exclamation", err ?? "The Recycle Bin is empty.", 3);
            if (p.Kind == "recycle") p.Refresh();
        }
        // ================================================================ 1.3: phones, archives inside archives, the palette, workspaces, duplicates
        // a .tar inside a .gz (or any archive inside an archive): its temp copy opens as a folder
        void OpenNestedArchive(Pane p, FileEntry e)
        {
            var pane = p;
            c.WithArchive(ZipPath.ArchiveOf(e.Folder) ?? e.Folder, this, () => ZipBrowse.ToTemp(e), (t, err) => { if (t != null) pane.Navigate(t); else if (err != null) c.Flash("triangle-exclamation", "Couldn't take it out of the archive: " + err, 4); });
        }
        // 1.12: a .tar.gz / .tgz straight to what's in the .tar (its temp copy opens as a folder). Only when that's small enough - else, or
        // when there's something else inside, it opens as before: showing the .tar first
        public const long TarballMax = 512L * 1024 * 1024;
        void OpenTarball(Pane p, string file, bool newTab, bool front)
        {
            var dir = TempArea.New("open");
            c.WithArchive(file, this, () => SevenZip.InnerTar(file, dir, TarballMax, System.Threading.CancellationToken.None) ?? "", (tar, err) =>
            {
                if (string.IsNullOrEmpty(tar)) TempArea.Remove(dir);
                var to = string.IsNullOrEmpty(tar) ? file : tar;
                if (newTab) p.NewTab(to, front); else p.Navigate(to);
            });
        }
        // copy the selection (nothing selected = everything here) off the device: to the other pane, or a folder you choose
        public void CopyFromDeviceTo(Pane p, Pane target)
        {
            if (p == null || p.Kind != "mtp" || p.Active == null || p.Active.Model == null) return;
            var sel = p.Selected; if (sel.Count == 0) sel = p.Active.Model.View.Items.ToList();
            if (sel.Count == 0) { c.Flash("mobile-screen", "Nothing here to copy.", 2); return; }
            string dest = target != null ? target.CurrentFolder : null;
            if (dest == null)
            {
                if (Paths.TestMode || Snap.On) return;
                using (var fb = new System.Windows.Forms.FolderBrowserDialog { Description = "Copy " + Fmt.Count(sel.Count, "item") + " from the device to:", ShowNewFolderButton = true, SelectedPath = Places.Known(Places.Pictures) ?? "" })
                {
                    if (fb.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                    dest = fb.SelectedPath;
                }
            }
            if (MtpPath.Is(dest) || ZipPath.IsZip(dest)) { c.Flash("mobile-screen", "Choose a folder on this PC.", 2.5); return; }
            var d = dest; var tp = target;
            c.CopyFromDevice(sel, d, this, r => { if (r.Ok) { c.Flash("download", "Copied " + Fmt.Count(r.Done.Count, "item") + " to " + Places.Pretty(d) + ".", 3); if (tp != null) SelectAfter(tp, d, r); } });
        }
        void DeviceMenu(Pane p, List<FileEntry> sel)
        {
            var extra = new List<MenuAction>();
            if (sel.Count > 0)
            {
                extra.Add(new MenuAction(sel.Count == 1 && sel[0].IsDir ? "Open" : "Open (from a temp copy)", () => Open(p, sel, false)));
                if (sel.All(e => e.IsDir)) extra.Add(new MenuAction("Open in new tab", () => Open(p, sel, true)));
                if (sel.Any(e => !e.IsDir)) extra.Add(new MenuAction("Quick look\tSpace", () => QuickLookToggle()));
                extra.Add(MenuAction.Sep());
                extra.Add(new MenuAction("Copy to PC...", () => CopyFromDeviceTo(p, null)));
                var other = OtherPane; if (other != null && other.InRealFolder && other.Active.Loc.Query == null) extra.Add(new MenuAction("Copy to the other pane\tF5", () => CopyFromDeviceTo(p, other)));
                if (sel.Any(e => !e.IsDir)) extra.Add(new MenuAction("Copy\tCtrl+C", () => CutCopy(false)));
            }
            else
            {
                extra.Add(new MenuAction("Copy everything here to PC...", () => CopyFromDeviceTo(p, null)));
                extra.Add(new MenuAction("Refresh\tF5", () => p.Refresh()));
            }
            extra.Add(MenuAction.Sep());
            extra.Add(new MenuAction("Read only: Hallow Files never changes a phone", null));
            ShellMenu.Show(this, null, null, extra, null);
        }

        public void OpenPalette(string text) { if (Quick.IsOpen) Quick.Close(); Commands.Open(PaletteCommands(), text); }
        // everything the palette can do, with the shortcut each has
        public List<PaletteCommand> PaletteCommands()
        {
            var l = new List<PaletteCommand>(); var p = ActivePane;
            Action<string, string, string, string, Action> act = (title, keys, icon, hint, a) => l.Add(new PaletteCommand { Title = title, Group = "Action", Shortcut = keys, Icon = icon, Hint = hint, Run = a, Order = l.Count });
            act("New folder", "Ctrl+Shift+N", "folder-plus", null, NewFolder);
            act("New tab", "Ctrl+T", "plus", null, () => ActivePane.NewTab(ActivePane.CurrentFolder, true));
            act("Close tab", "Ctrl+W", "xmark", null, () => { if (ActivePane.Active != null) ActivePane.CloseTab(ActivePane.Active); });
            act("Reopen closed tab", "Ctrl+Shift+T", "rotate-left", null, () => c.ReopenTab(ActivePane));
            act("New window", "Ctrl+N", "window-restore", null, () => c.NewWindow(ActivePane.CurrentFolder));
            act("Cut", "Ctrl+X", "scissors", null, () => CutCopy(true));
            act("Copy", "Ctrl+C", "copy", null, () => CutCopy(false));
            act("Paste", "Ctrl+V", "clipboard", null, Paste);
            act("Rename", "F2", "pen", null, RenameSelected);
            act("Bulk rename", "F2 (several)", "wand-magic-sparkles", "rename many files with a preview", BulkRenameSelected);
            act("Delete (to the Recycle Bin)", "Del", "trash-can", null, () => Delete(false));
            act("Delete permanently", "Shift+Del", "trash", "Windows asks first", () => Delete(true));
            act("Undo", "Ctrl+Z", "rotate-left", c.Ops.UndoLabel, Undo);
            act("Copy path", "Ctrl+Shift+C", "copy", null, CopyPath);
            act("Properties", "Alt+Enter", "circle-info", null, Properties);
            act("Compress to .zip", null, "file-zipper", null, CompressSelected);
            act("Extract all", null, "box-open", "zip / 7z / rar into a new folder", () => ExtractAll(ActivePane, false));
            act("Extract to...", null, "folder-open", "the selection in an archive (or all of it) into a folder you choose", () => ExtractTo(ActivePane, null));   // 1.7
            act("Refresh", "F5 / Ctrl+R", "arrows-rotate", null, () => ActivePane.Refresh());
            act("Back", "Alt+Left", "arrow-left", null, () => ActivePane.GoBack());
            act("Forward", "Alt+Right", "arrow-right", null, () => ActivePane.GoForward());
            act("Up one folder", "Alt+Up / Backspace", "arrow-up", null, () => ActivePane.GoUp());
            act("Type a path (address bar)", "Ctrl+L", "pen-to-square", null, () => ActivePane.Address.Edit());
            act("Filter / search this folder", "Ctrl+F", "magnifying-glass", null, () => { ActivePane.FilterBox.Focus(); ActivePane.FilterBox.SelectAll(); });
            act("Quick look", "Space", "eye", null, () => QuickLookToggle());
            act("Preview pane", "Alt+P", "eye", PreviewOn ? "on" : "off", TogglePreview);
            act("Dual pane", "F4", "table-columns", Dual ? "on" : "off", () => ToggleDual());
            act("Copy to the other pane", "F5 (dual pane)", "copy", null, () => ToOtherPane(false));
            act("Move to the other pane", "F6 (dual pane)", "arrow-right", null, () => ToOtherPane(true));
            act("Switch pane", "Tab (dual pane)", "table-columns", null, () => { var o = OtherPane; if (o != null) { Activate(o); o.FocusList(); } });
            act("Details view", "Ctrl+Shift+6", "list", null, () => { ActivePane.SetView("details"); UpdateToolbar(); });
            act("Icons view (thumbnails)", "Ctrl+Shift+2", "table-cells-large", null, () => { ActivePane.SetView("icons"); UpdateToolbar(); });
            foreach (var kv in new[] { new[] { "name", "Name" }, new[] { "date", "Date modified" }, new[] { "type", "Type" }, new[] { "size", "Size" } }) { var key = kv[0]; act("Sort by " + kv[1].ToLowerInvariant(), null, "arrow-down-wide-short", null, () => ActivePane.SetSort(key, key == "date" || key == "size")); }
            act("Folder sizes in the Size column", null, "calculator", c.S.SizeColumn ? "on" : "off", ToggleSizeColumn);
            // 1.8
            act("Group by date", null, "calendar-days", ActivePane.GroupOn(ActivePane.Active) ? "on - choose to turn off" : "off - choose to turn on", () => ActivePane.SetGroupByDate(!ActivePane.GroupOn(ActivePane.Active)));
            foreach (var md in new[] { FolderOrder.Auto, FolderOrder.Always, FolderOrder.Never }) { var m2 = md; act("Keep folders on top: " + FolderOrder.Label(m2).ToLowerInvariant(), null, "folder", m2 == FolderOrder.Auto ? "folders first, except when sorted by a date (like Explorer)" : null, () => ActivePane.SetFoldersOnTop(m2)); }
            act("What's using space here", null, "chart-pie", null, () => { ActivePane.ToggleSpace(); UpdateToolbar(); });
            act("Search inside files here", "Shift+Enter", "magnifying-glass", "content:", () => SearchInsideFiles(ActivePane));   // 1.11
            act("Add files to this zip", null, "file-circle-plus", "zip", () => AddToZipPick(ActivePane));   // 1.11
            act("Short right-click menu first", null, "list", "compact context menu", () => { c.S.CompactMenu = !c.S.CompactMenu; c.S.Save(); c.Flash("list", c.S.CompactMenu ? "Right-click shows Hallow's short menu first (Show more options = Windows' full menu)." : "Right-click shows Windows' full menu.", 3); });   // 1.11
            act("Calculate folder size", null, "calculator", null, () => { var sel = ActivePane.Selected.Where(e => e.IsDir && !e.Virtual).ToList(); if (sel.Count > 0) foreach (var e in sel) c.CalculateSize(e, null); else if (ActivePane.InRealFolder) c.CalculateSize(null, ActivePane.CurrentFolder); });
            act("Compare the two folders", null, "arrow-right-arrow-left", "dual pane", () => CompareFolders());
            act("Two-way sync", null, "arrows-rotate", "dual pane or a saved pair", () => OpenSync(null));   // 1.12
            foreach (var sp in SyncPairs.Load().Items) { var pr = sp; act("Sync: " + pr.Name, null, "arrows-rotate", Places.Pretty(pr.Left) + " and " + Places.Pretty(pr.Right), () => OpenSync(pr)); }
            act("Find duplicate files", null, "clone", "this folder or a drive", () => FindDuplicates());
            // 1.6: Tidy up
            act("Tidy up this folder", null, "broom", "sort loose files, clear junk - only suggestions until you Apply", () => OpenTidy(null, null));
            act("Tidy up Downloads", null, "broom", null, () => OpenTidy(TidyEnv.Current.Downloads, null));
            act("Tidy up Desktop", null, "broom", null, () => OpenTidy(TidyEnv.Current.Desktop, null));
            act("Clear junk (Tidy up)", null, "broom", "partial downloads, old installers, empty folders, duplicates", () => OpenTidy(null, "junk"));
            act("Undo last tidy", null, "rotate-left", c.TidyLogs.LastUndoable != null ? c.TidyLogs.LastUndoable.Title : "nothing to undo", () => c.UndoLastTidy(this));
            act("Tidy up history", null, "clock-rotate-left", null, () => { var tw = OpenTidy(null, null); tw.ShowHistory(); });
            act("Open in Terminal", null, "terminal", null, () => c.OpenTerminal(ActivePane.InRealFolder ? ActivePane.CurrentFolder : null));
            act("Open in Hallow Find", null, "magnifying-glass", null, () => { if (ActivePane.InRealFolder) c.OpenInFind(ActivePane.CurrentFolder); });
            act("Pin this folder to Home", null, "thumbtack", null, () => { if (ActivePane.InRealFolder) c.Pin(ActivePane.CurrentFolder); });
            act("Copy from the device to PC...", null, "download", "phones and cameras", () => CopyFromDeviceTo(ActivePane, null));
            act("Save tabs as a workspace...", null, "briefcase", "both panes, by name", () => SaveWorkspaceAsk());
            act("Restore Recycle Bin items", null, "trash-can-arrow-up", null, () => RestoreSelected(ActivePane));
            act("Empty Recycle Bin", null, "trash", "asks first", () => EmptyRecycleBin(ActivePane));
            // 1.4: the Recycle Bin
            act("Undo last delete", "Ctrl+Shift+Z", "rotate-left", "restore the newest deleted items - Explorer's too; shows them first", UndoLastDelete);
            act("Restore Recycle Bin items to...", null, "folder-open", "into a folder you choose", () => RestoreSelectedTo(ActivePane, null));
            act("Open the Recycle Bin", null, "trash-can", null, () => ActivePane.Navigate(RecycleBin.Key));
            foreach (var wk in BinFilter.WhenKeys.Skip(1)) { var k = wk; act("Recycle Bin: " + BinFilter.WhenLabel(k).ToLowerInvariant(), null, "filter", "filter the Recycle Bin", () => ShowBin(t => t.BinFilter.When = k)); }
            foreach (var kk in BinKinds.Keys.Skip(1)) { var k = kk; act("Recycle Bin: only " + BinKinds.Label(k).ToLowerInvariant(), null, "filter", "filter the Recycle Bin", () => ShowBin(t => t.BinFilter.Kind = k)); }
            act("Recycle Bin: over 100 MB", null, "filter", "filter the Recycle Bin", () => ShowBin(t => t.BinFilter.Size = "large"));
            act("Recycle Bin: clear filters", null, "filter", null, () => ShowBin(t => { t.BinFilter.Clear(); ActivePane.FilterBox.Text = ""; }));
            foreach (var sk in new[] { new[] { "date", "1", "newest deleted first" }, new[] { "size", "1", "biggest first" }, new[] { "folder", "0", "by original location" } }) { var s3 = sk; act("Recycle Bin: sort " + s3[2], null, "arrow-down-wide-short", null, () => { ShowBin(t => { }); ActivePane.SetSort(s3[0], s3[1] == "1"); }); }
            act("Settings", null, "gear", null, () => c.OpenSettings(this, null));
            act("Settings: Open folders with Hallow Files", null, "folder-open", null, () => c.OpenSettings(this, "default"));
            act("Settings: Gloam", null, "film", "Jellyfin server, API key, On Gloam badges", () => c.OpenSettings(this, "gloam"));   // 1.9
            if (c.Gloam.Enabled) act("Check Gloam again", null, "arrows-rotate", "forget what Jellyfin said and ask again", () => c.Gloam.Refresh());
            act("About Hallow Files / check for updates", null, "circle-info", null, () => c.OpenSettings(this, "about"));
            // settings that flip
            Action<string, bool, Action<bool>> set = (title, on, apply) => l.Add(new PaletteCommand { Title = title, Group = "Setting", Hint = on ? "on - choose to turn off" : "off - choose to turn on", Icon = "sliders", Run = () => { apply(!on); c.S.Save(); }, Order = l.Count });
            set("Show hidden files", c.S.ShowHidden, v => { c.S.ShowHidden = v; c.RefreshAll(); });
            set("Show file name extensions", c.S.ShowExtensions, v => { c.S.ShowExtensions = v; FileEntry.ShowExtensions = v; c.RefreshAll(); });
            set("Typing in the list filters it", c.S.TypingFilters, v => c.S.TypingFilters = v);
            set("Ask before F5 / F6 to the other pane", c.S.ConfirmDualCopy, v => c.S.ConfirmDualCopy = v);
            set("Reopen my tabs at start", c.S.RestoreSession, v => c.S.RestoreSession = v);
            set("Remember each folder's view", c.S.RememberFolderViews, v => c.S.RememberFolderViews = v);
            set("Open zip / 7z / rar files as folders", c.S.OpenZipsInside, v => c.S.OpenZipsInside = v);
            set("Use Windows' preview handlers", c.S.PreviewHandlers, v => c.S.PreviewHandlers = v);
            set("Ask before big deletes (over " + c.S.BigDeleteItems.ToString("N0") + " items or " + c.S.BigDeleteGB.ToString("0.#") + " GB)", c.S.BigDeleteWarn, v => c.S.BigDeleteWarn = v);
            set("Recycle Bin auto-clean (items older than " + Fmt.Count(c.S.AutoCleanDays, "day") + ")", c.S.AutoClean, v => { c.S.AutoClean = v; c.AutoCleanSoon(); });
            set("Keep sorting new downloads (Tidy up)", c.S.TidyRule, v => c.SetTidyRule(v));
            set("Show Hallow Torrents status", c.S.ShowTorrents, v => c.SetShowTorrents(v));   // 1.8
            if (c.Gloam.SetUp) set("Show On Gloam badges", c.S.GloamOn, v => c.SetGloamOn(v));   // 1.9 (only once Gloam is set up)
            l.Add(new PaletteCommand { Title = "Look: light", Group = "Setting", Icon = "circle-half-stroke", Run = () => { c.S.Look = Look.Light; c.S.Save(); c.ApplyLook(true); }, Order = l.Count });
            l.Add(new PaletteCommand { Title = "Look: dark", Group = "Setting", Icon = "circle-half-stroke", Run = () => { c.S.Look = Look.Dark; c.S.Save(); c.ApplyLook(true); }, Order = l.Count });
            l.Add(new PaletteCommand { Title = "Look: follow Hallow", Group = "Setting", Icon = "circle-half-stroke", Run = () => { c.S.Look = Look.Follow; c.S.Save(); c.ApplyLook(true); }, Order = l.Count });
            // tags
            foreach (var t in TagColors.All)
            {
                var tag = t;
                l.Add(new PaletteCommand { Title = "Show everything tagged " + TagColors.Name(tag), Group = "Tag", Icon = "tag", Run = () => ShowTag(tag), Order = l.Count });
                l.Add(new PaletteCommand { Title = "Tag the selection " + TagColors.Name(tag), Group = "Tag", Icon = "tag", Run = () => { var paths = ActivePane.Selected.Where(e => !e.Virtual).Select(e => e.FullPath).ToList(); if (paths.Count > 0) c.SetTag(paths, tag, true); }, Order = l.Count });
                // 1.7: filter this folder by a tag, your own tag names
                l.Add(new PaletteCommand { Title = "Filter this folder: tagged " + TagColors.Name(tag), Group = "Tag", Icon = "filter", Hint = "tag:" + tag, Run = () => FilterByTag(ActivePane, tag), Order = l.Count });
                l.Add(new PaletteCommand { Title = "Rename tag " + TagColors.Name(tag) + "...", Group = "Tag", Icon = "pen", Hint = TagColors.Name(tag) != TagColors.ColourName(tag) ? TagColors.ColourName(tag) : null, Run = () => RenameTagAsk(tag), Order = l.Count });
            }
            act("Tags column", null, "tags", WantedTags() ? "on" : "off", () => ActivePane.ToggleColumn("tags"));
            // 1.7: network locations
            act("Add a network location...", null, "network-wired", "a shared folder (\\\\server\\share) or a mapped drive", () => AddNetworkLocation());
            act("Map network drive (Windows)...", null, "network-wired", "Windows' own Map Network Drive", () => c.MapNetworkDrive(this));
            l.Add(new PaletteCommand { Title = "Remove all tags from the selection", Group = "Tag", Icon = "tag", Run = () => { var paths = ActivePane.Selected.Where(e => !e.Virtual).Select(e => e.FullPath).ToList(); if (paths.Count > 0) c.Tags.Clear(paths); }, Order = l.Count });
            // workspaces
            foreach (var ws in c.S.Workspaces.ToList())
            {
                var name = ws.Name;
                l.Add(new PaletteCommand { Title = "Open workspace " + name, Group = "Workspace", Icon = "briefcase", Hint = Fmt.Count(ws.TabCount, "tab") + (ws.Dual ? ", dual pane" : ""), Run = () => OpenWorkspace(name), Order = l.Count });
                l.Add(new PaletteCommand { Title = "Update workspace " + name + " with these tabs", Group = "Workspace", Icon = "floppy-disk", Run = () => { c.SaveWorkspace(name, this); c.Flash("briefcase", "Workspace \"" + name + "\" updated.", 2); }, Order = l.Count });
                l.Add(new PaletteCommand { Title = "Delete workspace " + name, Group = "Workspace", Icon = "trash-can", Run = () => c.DeleteWorkspace(name), Order = l.Count });
            }
            // places: known folders, drives, phones, pins, recent folders
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string, string, string, string> go = (title, path, icon, hint) => { if (path != null && !seen.Add(path.TrimEnd('\\'))) return; var pp = path; l.Add(new PaletteCommand { Title = title, Group = "Go to", Icon = icon, Hint = hint, Run = () => { if (Native.CtrlDown) ActivePane.NewTab(pp, true); else ActivePane.Navigate(pp); }, Order = l.Count }); };
            go("Home", null, "house", "pins, recent, drives");
            foreach (var pl in Places.All().Where(x => x.Path != null)) go(pl.Name, pl.Path, pl.Icon, pl.Group == "drives" || pl.Group == "network" ? pl.Path : pl.Group == "devices" ? "phone / camera" : RecycleBin.Is(pl.Path) ? null : pl.Path);
            foreach (var pin in c.Pins) go(Places.Pretty(pin), pin, "thumbtack", pin);
            foreach (var r in c.RecentFolders.Take(24)) go(Places.Pretty(r), r, "clock-rotate-left", r);
            return l;
        }
        public void SaveWorkspaceAsk()
        {
            var def = c.S.Workspaces.Count == 0 ? "Work" : "Workspace " + (c.S.Workspaces.Count + 1);
            var name = TextPrompt.Ask(this, "Save workspace - Hallow Files", "A NAME FOR THESE TABS (BOTH PANES)", def, "Save");
            if (name == null) return;
            var ws = c.SaveWorkspace(name, this);
            if (ws != null) c.Flash("briefcase", "Saved \"" + ws.Name + "\" (" + Fmt.Count(ws.TabCount, "tab") + "). Open it from the sidebar or Ctrl+K.", 3);
        }
        // the workspace's tabs replace this window's (Ctrl+Shift+T brings closed ones back)
        public bool OpenWorkspace(string name)
        {
            var ws = c.WorkspaceNamed(name); if (ws == null || ws.Panes.Count == 0) { c.Flash("briefcase", "There's no workspace called \"" + name + "\".", 2.5); return false; }
            if (Quick.IsOpen) Quick.Close();
            Panes[0].ReplaceTabs(ws.Panes[0]);
            if (ws.Dual && ws.Panes.Count > 1) { if (!Dual) ToggleDual(ws.Panes[1]); if (Panes.Count > 1) Panes[1].ReplaceTabs(ws.Panes[1]); }
            else if (Dual) ToggleDual();
            Activate(ws.Dual && ws.ActivePane == 1 && Panes.Count > 1 ? Panes[1] : Panes[0]);
            Side.Highlight(); UpdateToolbar(); SaveSessionSoon();
            return true;
        }
        public DupesWindow FindDuplicates()
        {
            var folder = ActivePane.InRealFolder && ActivePane.Active.Loc.Query == null ? ActivePane.CurrentFolder : null;
            var w = new DupesWindow(c, folder, this);
            if (!Snap.On && !Paths.TestMode) w.Show();
            return w;
        }

        // 1.6: Tidy up - for the folder given, else this folder (a real one), else Downloads
        public TidyWindow OpenTidy(string folder, string tab)
        {
            var f = folder ?? (ActivePane.InRealFolder && ActivePane.Active.Loc.Query == null ? ActivePane.CurrentFolder : null);
            return c.OpenTidy(f, tab, this);
        }

        public bool QuickLookToggle()
        {
            if (Quick.IsOpen) { Quick.Close(); return false; }
            return Quick.Open(ActivePane);
        }
        public void ShowItemMenu(string folder, List<string> paths) { ShellMenu.Show(this, folder, paths, new List<MenuAction>(), v => v == "rename" || v.StartsWith("error:")); }
        bool HandleVerb(Pane p, string verb, List<FileEntry> sel)
        {
            if (verb.StartsWith("error:")) { c.Flash("triangle-exclamation", "The menu didn't open: " + verb.Substring(6), 3); return true; }
            if (p.Kind != "fs") return false;
            switch (verb)
            {
                case "rename": RenameSelected(); return true;
                case "delete": Delete(Native.ShiftDown); return true;   // same rules (and progress panel) as the Delete key
                case "open": if (sel.Count > 0 && sel.All(e => e.IsDir)) { Open(p, sel, false); return true; } return false;
                case "copy": CutCopy(false); return true;
                case "cut": CutCopy(true); return true;
                case "paste": Paste(); return true;
            }
            return false;
        }

        // ================================================================ keyboard
        void Keys(object s, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers; bool ctrl = mods.HasFlag(ModifierKeys.Control), shift = mods.HasFlag(ModifierKeys.Shift), alt = mods.HasFlag(ModifierKeys.Alt);
            var p = ActivePane;
            bool inText = Keyboard.FocusedElement is TextBox;
            // 1.3: the command palette (Ctrl+K) - while it's open, its box has the keys
            if (ctrl && !shift && key == Key.K) { if (Commands.IsOpen) Commands.Close(); else OpenPalette(null); e.Handled = true; return; }
            if (Commands.IsOpen) return;
            // quick look owns the arrows, Enter, Esc and Space while it's open
            if (Quick.IsOpen && !ctrl && !alt && Quick.Key(key)) { e.Handled = true; return; }
            if (Quick.IsOpen && (ctrl || alt)) Quick.Close();
            // window-wide, even while typing
            if (ctrl && !shift && key == Key.T) { p.NewTab(p.CurrentFolder, true); e.Handled = true; return; }
            if (ctrl && shift && key == Key.T) { c.ReopenTab(p); e.Handled = true; return; }
            if (ctrl && key == Key.W) { if (p.Active != null) p.CloseTab(p.Active); e.Handled = true; return; }
            if (ctrl && key == Key.Tab) { p.CycleTab(shift ? -1 : 1); e.Handled = true; return; }
            if (ctrl && key == Key.N && !shift) { c.NewWindow(p.CurrentFolder); e.Handled = true; return; }
            if ((ctrl && key == Key.L) || (alt && key == Key.D)) { p.Address.Edit(); e.Handled = true; return; }
            if (ctrl && (key == Key.E || key == Key.F)) { p.FilterBox.Focus(); p.FilterBox.SelectAll(); e.Handled = true; return; }
            if (key == Key.F4 && !alt) { ToggleDual(); e.Handled = true; return; }
            if (alt && key == Key.P) { TogglePreview(); e.Handled = true; return; }
            if (alt && key == Key.Left) { p.GoBack(); e.Handled = true; return; }
            if (alt && key == Key.Right) { p.GoForward(); e.Handled = true; return; }
            if (alt && key == Key.Up) { p.GoUp(); e.Handled = true; return; }
            if (ctrl && shift && key == Key.N) { NewFolder(); e.Handled = true; return; }
            if (key == Key.F5 && !Dual) { p.Refresh(); e.Handled = true; return; }
            if (ctrl && key == Key.R) { p.Refresh(); e.Handled = true; return; }
            if (inText) return;
            // list only
            if (Dual && key == Key.Tab && !ctrl && !alt) { var o = OtherPane; Activate(o); o.FocusList(); e.Handled = true; return; }
            if (Dual && key == Key.F5) { ToOtherPane(false); e.Handled = true; return; }
            if (Dual && key == Key.F6) { ToOtherPane(true); e.Handled = true; return; }
            if (key == Key.Space && !ctrl && !alt && !shift && p.InFolder && p.Selected.Count > 0) { QuickLookToggle(); e.Handled = true; return; }
            if (key == Key.F2) { RenameSelected(); e.Handled = true; return; }
            if (alt && key == Key.Enter) { Properties(); e.Handled = true; return; }
            if (key == Key.Enter) { var sel = p.Selected; if (sel.Count > 0) Open(p, sel, ctrl); e.Handled = true; return; }
            if (key == Key.Back) { p.GoUp(); e.Handled = true; return; }
            if (key == Key.Delete) { Delete(shift); e.Handled = true; return; }
            if (ctrl && shift && key == Key.C) { CopyPath(); e.Handled = true; return; }
            if (ctrl && key == Key.C) { CutCopy(false); e.Handled = true; return; }
            if (ctrl && key == Key.X) { CutCopy(true); e.Handled = true; return; }
            if (ctrl && key == Key.V) { Paste(); e.Handled = true; return; }
            if (ctrl && shift && key == Key.Z) { UndoLastDelete(); e.Handled = true; return; }   // 1.4
            if (ctrl && key == Key.Z) { Undo(); e.Handled = true; return; }
            if (ctrl && shift && (key == Key.D2 || key == Key.D3 || key == Key.D1)) { p.SetView("icons"); UpdateToolbar(); e.Handled = true; return; }
            if (ctrl && shift && key == Key.D6) { p.SetView("details"); UpdateToolbar(); e.Handled = true; return; }
            if (!ctrl && !alt && (key == Key.Left || key == Key.Right || key == Key.Up || key == Key.Down) && p.IconKeys(key)) { e.Handled = true; return; }
            if (key == Key.Escape) { if (p.Active != null && p.Active.Loc.Query != null) p.GoBack(); else if (p.FilterBox.Text.Length > 0) p.FilterBox.Text = ""; else p.List.SelectedItems.Clear(); e.Handled = true; }
        }
    }

    // Explorer-compatible clipboard: CF_HDROP + "Preferred DropEffect" (2 = move/cut, 5 = copy)
    public static class FileClipboard
    {
        public static void Set(List<string> paths, bool cut)
        {
            var d = new DataObject(); var sc = new StringCollection(); sc.AddRange(paths.ToArray());
            d.SetFileDropList(sc);
            d.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
            for (int i = 0; i < 5; i++) { try { Clipboard.SetDataObject(d, true); return; } catch { System.Threading.Thread.Sleep(40); } }
        }
        public static List<string> Get(out bool cut)
        {
            cut = false;
            try
            {
                var d = Clipboard.GetDataObject(); if (d == null || !d.GetDataPresent(DataFormats.FileDrop)) return null;
                var files = d.GetData(DataFormats.FileDrop) as string[];
                var eff = d.GetData("Preferred DropEffect") as MemoryStream;
                if (eff != null && eff.Length >= 4) { var b = new byte[4]; eff.Position = 0; eff.Read(b, 0, 4); var v = BitConverter.ToInt32(b, 0); cut = (v & 2) != 0 && (v & 1) == 0; }
                return files == null ? null : files.ToList();
            }
            catch { return null; }
        }
        public static void Clear() { try { Clipboard.Clear(); } catch { } }
    }
}
