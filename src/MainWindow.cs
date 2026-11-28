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
    public class MainWindow : Window
    {
        readonly Controller c;
        public readonly List<Pane> Panes = new List<Pane>();
        public bool Dual { get; private set; }
        public bool PreviewOn { get; private set; }
        public Pane ActivePane;
        readonly Grid body = new Grid(), paneGrid = new Grid();
        readonly ColumnDefinition sideCol, previewCol, previewSplitCol;
        public readonly Sidebar Side; public readonly PreviewPane Preview; public readonly ProgressPanel Progress; public readonly QuickLook Quick;
        ToggleButton dualBtn, previewBtn, sizeBtn, spaceBtn, iconsBtn;
        Button undoBtn, compareBtn;
        public bool ClosingForQuit;

        public MainWindow(Controller c, WindowState ws)
        {
            this.c = c;
            Title = "Hallow Files"; Width = ws != null ? ws.Width : 1280; Height = ws != null ? ws.Height : 800; MinWidth = 640; MinHeight = 420;
            if (ws != null && !double.IsNaN(ws.Left) && !double.IsNaN(ws.Top) && OnScreen(ws)) { Left = ws.Left; Top = ws.Top; WindowStartupLocation = WindowStartupLocation.Manual; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (ws != null && ws.Maximized) WindowState = System.Windows.WindowState.Maximized;
            Ui.Prepare(this);

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.Children.Add(Toolbar());

            sideCol = new ColumnDefinition { Width = new GridLength(c.S.SidebarWidth), MinWidth = 140 };
            body.ColumnDefinitions.Add(sideCol);
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 });
            previewSplitCol = new ColumnDefinition { Width = new GridLength(0) };
            previewCol = new ColumnDefinition { Width = new GridLength(0) };
            body.ColumnDefinitions.Add(previewSplitCol); body.ColumnDefinitions.Add(previewCol);
            Side = new Sidebar(this, c); Side.Background = Ui.Res("Bg");
            body.Children.Add(Side);
            var split = new GridSplitter { Width = 1, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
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
            Progress = new ProgressPanel(c); Grid.SetColumn(Progress, 2); Grid.SetColumnSpan(Progress, 3); body.Children.Add(Progress);
            Grid.SetRow(body, 1); root.Children.Add(body);
            Quick = new QuickLook(this, c); Grid.SetRow(Quick, 1); root.Children.Add(Quick);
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
            var bar = new DockPanel { Background = Ui.Res("Panel"), LastChildFill = false };
            var line = new Border { BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(0, 0, 0, 1), Child = bar };
            Func<string, string, Action, Button> b = (icon, tip, a) =>
            {
                var x = new Button { Style = Ui.St("Flat"), ToolTip = tip, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(1, 0, 1, 0), Content = Icons.Make(icon, 14, Ui.Res("Text")), VerticalAlignment = VerticalAlignment.Center };
                x.Click += (s, e) => a(); return x;
            };
            Func<string, string, Action, ToggleButton> tg = (icon, tip, a) =>
            {
                var x = new ToggleButton { Style = Ui.St("FlatToggle"), ToolTip = tip, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(1, 0, 1, 0), Content = Icons.Make(icon, 14, Ui.Res("Text")), VerticalAlignment = VerticalAlignment.Center };
                x.Click += (s, e) => a(); return x;
            };
            Func<UIElement> sep = () => new Border { Width = 1, Height = 22, Background = Ui.Res("Line"), Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            var leftSp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
            var nf = new Button { Style = Ui.St("Flat"), ToolTip = "New folder (Ctrl+Shift+N)", Padding = new Thickness(10, 7, 12, 7), Content = Icons.WithText("folder-plus", "New folder", 14, Accent.Brush), VerticalAlignment = VerticalAlignment.Center };
            nf.Click += (s, e) => NewFolder();
            leftSp.Children.Add(nf); leftSp.Children.Add(sep());
            leftSp.Children.Add(b("scissors", "Cut (Ctrl+X)", () => CutCopy(true)));
            leftSp.Children.Add(b("copy", "Copy (Ctrl+C)", () => CutCopy(false)));
            leftSp.Children.Add(b("clipboard", "Paste (Ctrl+V)", Paste));
            leftSp.Children.Add(b("pen", "Rename (F2)", RenameSelected));
            leftSp.Children.Add(b("wand-magic-sparkles", "Bulk rename... (F2 with several selected)", BulkRenameSelected));
            leftSp.Children.Add(b("file-zipper", "Compress the selection to a .zip (in this folder)", CompressSelected));
            leftSp.Children.Add(b("trash-can", "Delete - to the Recycle Bin (Del). Shift+Delete deletes permanently (Windows asks first).", () => Delete(Native.ShiftDown)));
            leftSp.Children.Add(sep());
            var sort = b("arrow-down-wide-short", "Sort", null); sort.Click += (s, e) => SortMenu(sort);
            leftSp.Children.Add(sort);
            iconsBtn = tg("table-cells-large", "Icons view with thumbnails (Ctrl+Shift+2). Off = details (Ctrl+Shift+6)", () => ActivePane.SetView(iconsBtn.IsChecked == true ? "icons" : "details"));
            leftSp.Children.Add(iconsBtn);
            DockPanel.SetDock(leftSp, Dock.Left); bar.Children.Add(leftSp);

            var rightSp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8, 0) };
            sizeBtn = tg("calculator", "Folder sizes in the Size column (worked out in the background)", ToggleSizeColumn);
            spaceBtn = tg("chart-pie", "What's using space here - biggest first, with each item's share", () => { ActivePane.ToggleSpace(); UpdateToolbar(); });
            previewBtn = tg("eye", "Preview pane (Alt+P)", TogglePreview);
            dualBtn = tg("table-columns", "Dual pane (F4) - F5 copies and F6 moves to the other side", () => ToggleDual());
            compareBtn = b("arrow-right-arrow-left", "Compare the two folders (dual pane) - by name, size and date; copy what's newer to the other side", () => CompareFolders());
            undoBtn = b("rotate-left", "Undo (Ctrl+Z)", Undo);
            foreach (var x in new UIElement[] { sizeBtn, spaceBtn, previewBtn, dualBtn, compareBtn, sep(), undoBtn, b("gear", "Settings", () => c.OpenSettings(this, null)) }) rightSp.Children.Add(x);
            DockPanel.SetDock(rightSp, Dock.Right); bar.Children.Add(rightSp);
            return line;
        }
        public void UpdateToolbar()
        {
            if (dualBtn == null) return;
            dualBtn.IsChecked = Dual; previewBtn.IsChecked = PreviewOn; sizeBtn.IsChecked = c.S.SizeColumn;
            if (compareBtn != null) compareBtn.IsEnabled = Dual;
            spaceBtn.IsChecked = ActivePane != null && ActivePane.Active != null && ActivePane.Active.SpaceMode;
            iconsBtn.IsChecked = ActivePane != null && ActivePane.Active != null && ActivePane.Active.View == "icons";
            undoBtn.IsEnabled = c.Ops.Undo.Count > 0; undoBtn.ToolTip = c.Ops.UndoLabel != null ? c.Ops.UndoLabel + " (Ctrl+Z)" : "Nothing to undo";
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
                    var split = new GridSplitter { Width = 1, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext }; Grid.SetColumn(split, 1); paneGrid.Children.Add(split);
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
                if (kind == "zip") { c.OpenFromZip(e, this); continue; }
                if (e.Ext == ".zip" && c.S.OpenZipsInside && !e.Virtual) { if (newTab || items.Count > 1) p.NewTab(e.FullPath, items.Count == 1); else p.Navigate(e.FullPath); continue; }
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
            if (k == "zip") { c.Flash("file-zipper", "Zips are read only in Hallow Files - extract it first (Extract all), then change the files.", 3); return true; }
            if (k == "recycle") { c.Flash("trash-can", "The Recycle Bin is read only here: Restore puts items back, Empty deletes them for good.", 3); return true; }
            return false;
        }

        public void NewFolder()
        {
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
            if (ActivePane.Kind == "zip")
            {
                // copying out of a zip: the selected files are unpacked to Hallow's temp folder and those go on the clipboard
                if (cut) { ReadOnlyHere(); return; }
                var sel = ActivePane.Selected; if (sel.Count == 0) return;
                string zip, inner; if (!ZipPath.Split(ActivePane.CurrentFolder, out zip, out inner)) return;
                try
                {
                    var dir = TempArea.New("open");
                    var made = ZipBrowse.Extract(zip, sel.Select(e => e.ZipEntry).ToList(), dir, System.Threading.CancellationToken.None, null);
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
            if (ActivePane.Kind != "fs" && ActivePane.Selected.Count > 0) { ReadOnlyHere(); return; }
            var paths = SelectedPaths; if (paths.Count == 0 || !InFolder) return;
            var p = ActivePane; int idx = p.List.SelectedIndex;
            c.Ops.Start(new OpRequest { Kind = permanently ? OpKind.DeletePermanently : OpKind.Recycle, Sources = paths, Owner = Hwnd }, r =>
            {
                // keep the cursor where it was (like Explorer)
                if (p.List.Items.Count > 0 && idx >= 0) { p.List.SelectedIndex = Math.Min(idx, p.List.Items.Count - 1); p.FocusList(); }
            });
        }
        public void RenameSelected()
        {
            var sel = ActivePane.Selected; if (sel.Count == 0 || !ActivePane.InFolder) return;
            if (ReadOnlyHere()) return;
            if (sel.Count > 1) { BulkRenameSelected(); return; }
            ActivePane.StartRename(sel[0]);
        }
        public void Rename(Pane p, FileEntry e, string newName)
        {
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
            var paths = SelectedPaths; if (paths.Count == 0) return;
            var dest = other.CurrentFolder;
            if (c.S.ConfirmDualCopy && !Snap.On && !Paths.TestMode)
            {
                var msg = (move ? "Move " : "Copy ") + Fmt.Count(paths.Count, "item") + " to\n" + dest + "?";
                if (MessageBox.Show(this, msg, "Hallow Files", MessageBoxButton.OKCancel, MessageBoxImage.None, MessageBoxResult.OK) != MessageBoxResult.OK) return;
            }
            Transfer(move ? OpKind.Move : OpKind.Copy, paths, dest, other);
        }

        // ================================================================ right-click
        public void ShowContextMenu(Pane p, List<FileEntry> sel)
        {
            var folder = p.CurrentFolder; if (folder == null) return;
            var extra = new List<MenuAction>();
            if (p.Kind == "zip") { ZipMenu(p, sel); return; }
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
                ShellMenu.Show(this, folder, null, extra, verb => HandleVerb(p, verb, sel));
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
            if (p.Active.Loc.Query != null && sel.Count == 1) extra.Add(new MenuAction("Open the folder it's in", () => { p.Navigate(itemFolder); p.SelectWhenThere(new[] { sel[0].Name }, null); }));
            if (sel.Count == 1 && !sel[0].IsDir && sel[0].Ext == ".zip")
            {
                var z = sel[0].FullPath;
                extra.Add(new MenuAction("Extract all (to a new folder)", () => c.ExtractZip(z, null, itemFolder, UniqueName(itemFolder, Path.GetFileNameWithoutExtension(z)), Hwnd, r => SelectAfter(p, itemFolder, r))));
                extra.Add(new MenuAction("Extract here", () => c.ExtractZip(z, null, itemFolder, null, Hwnd, r => SelectAfter(p, itemFolder, r))));
                extra.Add(new MenuAction(c.S.OpenZipsInside ? "Open with Windows' zip handler" : "Browse inside (read only)", () => { if (c.S.OpenZipsInside) c.ShellOpen(z, this); else p.Navigate(z); }));
            }
            if (p.Active.Loc.Query == null) extra.Add(new MenuAction("Compress to .zip", CompressSelected));
            extra.AddRange(V12Items(p, sel));
            Func<string, bool> promote = sel.Any(e => e.Cloud != CloudState.None) ? (Func<string, bool>)CloudStatus.IsCloudVerb : null;
            ShellMenu.Show(this, itemFolder, paths, extra, verb => HandleVerb(p, verb, sel), promote);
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
        // inside a zip: Hallow's own menu (there's no shell menu for an entry of a zip that's browsed this way)
        void ZipMenu(Pane p, List<FileEntry> sel)
        {
            var extra = new List<MenuAction>();
            string zip, inner; if (!ZipPath.Split(p.CurrentFolder, out zip, out inner)) return;
            var zipFolder = Path.GetDirectoryName(zip);
            if (sel.Count > 0)
            {
                extra.Add(new MenuAction(sel.Count == 1 && sel[0].IsDir ? "Open" : "Open (from a temp copy)", () => Open(p, sel, false)));
                if (sel.All(e => e.IsDir)) extra.Add(new MenuAction("Open in new tab", () => Open(p, sel, true)));
                extra.Add(new MenuAction("Quick look\tSpace", () => QuickLookToggle()));
                extra.Add(MenuAction.Sep());
                extra.Add(new MenuAction("Copy\tCtrl+C", () => CutCopy(false)));
                extra.Add(new MenuAction("Extract to " + Places.Pretty(zipFolder) + " (next to the zip)", () => ExtractSelected(p, zipFolder, null)));
                var other = OtherPane; if (other != null && other.InRealFolder && other.Active.Loc.Query == null) extra.Add(new MenuAction("Extract to the other pane\tF5", () => ExtractSelected(p, other.CurrentFolder, other)));
            }
            else
            {
                extra.Add(new MenuAction("Extract all (to a new folder)", () => ExtractAll(p, false)));
                extra.Add(new MenuAction("Extract here (next to the zip)", () => ExtractAll(p, true)));
                extra.Add(new MenuAction("Refresh\tF5", () => p.Refresh()));
            }
            extra.Add(MenuAction.Sep());
            extra.Add(new MenuAction("Read only: Hallow Files never changes a zip", null));
            ShellMenu.Show(this, null, null, extra, null);
        }
        // the Recycle Bin: the items' own shell menu (Restore, Delete, Properties - Windows' verbs), plus Hallow's Restore / Empty
        void RecycleMenu(Pane p, List<FileEntry> sel)
        {
            var extra = new List<MenuAction>();
            if (sel.Count > 0) extra.Add(new MenuAction("Restore", () => RestoreSelected(p)));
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
            var sel = p.Selected; if (sel.Count == 1 && sel[0].Ext == ".zip" && !sel[0].Virtual) return sel[0].FullPath;
            return null;
        }
        // "Extract all": into a new folder named after the zip, next to it; here = the contents straight into the zip's folder
        public void ExtractAll(Pane p, bool here)
        {
            var zip = ZipOf(p); if (zip == null) return;
            var dest = Path.GetDirectoryName(zip);
            var sub = here ? null : UniqueName(dest, Path.GetFileNameWithoutExtension(zip));
            c.ExtractZip(zip, null, dest, sub, Hwnd, r => { if (r.Ok) c.Flash("box-open", "Extracted to " + (sub ?? Places.Pretty(dest)) + ".", 3); });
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
        public void EmptyRecycleBin(Pane p)
        {
            int n = p.Active != null && p.Active.Model != null && p.Kind == "recycle" ? p.Active.Model.View.Count : -1;
            if (!Paths.TestMode && !Snap.On)
            {
                var msg = "Permanently delete " + (n >= 0 ? Fmt.Count(n, "item") : "everything") + " in the Recycle Bin?\n\nThis can't be undone.";
                if (MessageBox.Show(this, msg, "Empty Recycle Bin", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            }
            var err = c.Bin.Empty(this);
            c.Flash(err == null ? "trash" : "triangle-exclamation", err ?? "The Recycle Bin is empty.", 3);
            if (p.Kind == "recycle") p.Refresh();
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
