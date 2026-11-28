// Hallow Files - drag and drop (both ways, with Explorer and other apps), the Home page, the sidebar and the progress panel.
// Dragging out hands Windows the shell's own data object for the items (CF_HDROP, Shell IDList Array...), so any app that takes
// files from Explorer takes them from here. Dropping in uses the files' CF_HDROP and runs the copy / move through IFileOperation:
// same drive = move, another drive = copy, Ctrl = copy, Shift = move (Explorer's rules).
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public static class Drag
    {
        public static bool Dragging;   // a drag that started in Hallow Files
        public static void Attach(Pane p, ListView list)
        {
            Point start = new Point(); FileEntry down = null; bool armed = false, collapse = false;
            list.PreviewMouseLeftButtonDown += (s, e) =>
            {
                armed = false; collapse = false;
                if (e.OriginalSource is TextBox || e.ClickCount > 1) return;
                down = p.ItemAt(e.OriginalSource as DependencyObject); if (down == null) return;
                start = e.GetPosition(list); armed = true;
                // pressing on a selected item keeps the whole selection (so it can be dragged); a click without a drag selects just it
                if (list.SelectedItems.Contains(down) && list.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None) { collapse = true; e.Handled = true; list.Focus(); }
            };
            list.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (collapse && down != null) { list.SelectedItems.Clear(); list.SelectedItem = down; }
                armed = false; collapse = false;
            };
            list.PreviewMouseMove += (s, e) =>
            {
                if (!armed || e.LeftButton != MouseButtonState.Pressed) return;
                var pos = e.GetPosition(list);
                if (Math.Abs(pos.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(pos.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                armed = false; collapse = false;
                var items = p.Selected; if (items.Count == 0) return;
                if (p.Kind == "recycle") return;
                if (p.Kind == "zip" || p.Kind == "mtp") { var tmp = items.Where(x => !x.IsDir && x.Size < 256L * 1024 * 1024).Select(x => { try { return ZipBrowse.ToTemp(x); } catch { return null; } }).Where(x => x != null).ToList(); if (tmp.Count > 0) Out(list, tmp); return; }
                Out(list, items.Select(x => x.FullPath).ToList());
            };
            list.DragEnter += (s, e) => Over(p, list, e);
            list.DragOver += (s, e) => Over(p, list, e);
            list.Drop += (s, e) => DropOn(p, Target(p, list, e), e);
        }
        public static void Out(UIElement from, List<string> paths)
        {
            var hwnd = new WindowInteropHelper(Window.GetWindow(from)).Handle;
            DataObject data = null;
            var com = Shell.DataObject(paths, hwnd);
            if (com != null) data = new DataObject(com);
            if (data == null) { data = new DataObject(); var sc = new StringCollection(); sc.AddRange(paths.ToArray()); data.SetFileDropList(sc); }
            Dragging = true;
            try { DragDrop.DoDragDrop(from, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); }
            catch { }
            finally { Dragging = false; }
        }
        static string Target(Pane p, ListView list, DragEventArgs e)
        {
            if (p.Kind != "fs") return null;   // zips are read only; the Recycle Bin takes deletes, not drops
            var it = p.ItemAt(e.OriginalSource as DependencyObject);
            if (it != null && it.IsDir && !list.SelectedItems.Contains(it)) return it.FullPath;
            if (it != null && it.IsDir && !Dragging) return it.FullPath;
            return p.InFolder && p.Active.Loc.Query == null ? p.CurrentFolder : null;
        }
        static void Over(Pane p, ListView list, DragEventArgs e)
        {
            e.Effects = Effect(e.Data, Target(p, list, e), e.KeyStates, e.AllowedEffects); e.Handled = true;
        }
        public static DragDropEffects Effect(IDataObject data, string dest, DragDropKeyStates keys, DragDropEffects allowed)
        {
            if (dest == null || data == null || !data.GetDataPresent(DataFormats.FileDrop)) return DragDropEffects.None;
            string[] files; try { files = data.GetData(DataFormats.FileDrop) as string[]; } catch { files = null; }
            if (files == null || files.Length == 0) return DragDropEffects.None;
            var e = Decide(files, dest, keys.HasFlag(DragDropKeyStates.ControlKey), keys.HasFlag(DragDropKeyStates.ShiftKey));
            if (e == DragDropEffects.Move && !allowed.HasFlag(DragDropEffects.Move)) e = DragDropEffects.Copy;
            if (e == DragDropEffects.Copy && !allowed.HasFlag(DragDropEffects.Copy)) e = DragDropEffects.None;
            return e;
        }
        // Explorer's rules; None when it makes no sense (into the folder it's already in, or a folder into itself)
        public static DragDropEffects Decide(string[] files, string dest, bool ctrl, bool shift)
        {
            var d = dest.TrimEnd('\\');
            foreach (var f in files)
            {
                var ft = f.TrimEnd('\\');
                if (string.Equals(ft, d, StringComparison.OrdinalIgnoreCase) || d.StartsWith(ft + "\\", StringComparison.OrdinalIgnoreCase)) return DragDropEffects.None;
            }
            bool same = files.All(f => string.Equals(Path.GetPathRoot(f), Path.GetPathRoot(dest), StringComparison.OrdinalIgnoreCase));
            var eff = ctrl ? DragDropEffects.Copy : shift ? DragDropEffects.Move : same ? DragDropEffects.Move : DragDropEffects.Copy;
            if (eff == DragDropEffects.Move && files.All(f => string.Equals(Path.GetDirectoryName(f.TrimEnd('\\')), d, StringComparison.OrdinalIgnoreCase))) return DragDropEffects.None;
            return eff;
        }
        public static void DropOn(Pane p, string dest, DragEventArgs e)
        {
            e.Handled = true;
            var eff = Effect(e.Data, dest, e.KeyStates, e.AllowedEffects);
            if (eff == DragDropEffects.None) { e.Effects = DragDropEffects.None; return; }
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            e.Effects = eff;
            var w = Window.GetWindow(p) as MainWindow; if (w == null) return;
            var list = files.ToList();
            w.Dispatcher.BeginInvoke(new Action(() => w.Transfer(eff == DragDropEffects.Move ? OpKind.Move : OpKind.Copy, list, dest, p)));
        }
    }

    // Home: pinned folders, recent folders, drives
    public class HomeView : ScrollViewer
    {
        public HomeView(Controller c, MainWindow w, Pane pane)
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto; HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            var sp = new StackPanel { Margin = new Thickness(22, 16, 22, 22) };
            sp.Children.Add(new TextBlock { Text = "Home", FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) });
            sp.Children.Add(Ui.Label("PINNED"));
            var pins = new WrapPanel { Margin = new Thickness(0, 0, 0, 18) };
            foreach (var p in c.Pins)
            {
                var path = p;
                var card = Card(Places.Pretty(p), p, "thumbtack", () => pane.Navigate(path));
                card.ContextMenu = new ContextMenu();
                var un = new MenuItem { Header = "Unpin from Home", Icon = Icons.Make("xmark", 12, Ui.Res("Muted")) }; un.Click += (s, e) => { c.Unpin(path); pane.Refresh(); };
                card.ContextMenu.Items.Add(un);
                card.MouseUp += (s, e) => { if (e.ChangedButton == MouseButton.Middle) pane.NewTab(path, true); };
                pins.Children.Add(card);
            }
            if (c.Pins.Count == 0) pins.Children.Add(Ui.Small("Right-click a folder and choose \"Pin to Home\"."));
            sp.Children.Add(pins);
            sp.Children.Add(Ui.Label("RECENT FOLDERS"));
            var rec = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
            foreach (var r in c.RecentFolders.Take(12))
            {
                var path = r;
                var row = new Border { Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                var d = new DockPanel();
                var ic = Icons.Make("folder", 15, Pal.B("#E8B84A")); ic.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
                var full = new TextBlock { Text = r, Foreground = Ui.Res("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                var nm = new TextBlock { Text = Places.Pretty(r), Width = 200, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(nm, Dock.Left); d.Children.Add(nm); d.Children.Add(full);
                row.Child = d;
                row.MouseEnter += (s, e) => row.Background = Ui.Res("HoverBg"); row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                row.MouseLeftButtonUp += (s, e) => { if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) pane.NewTab(path, true); else pane.Navigate(path); };
                row.MouseUp += (s, e) => { if (e.ChangedButton == MouseButton.Middle) pane.NewTab(path, true); };
                row.ContextMenu = new ContextMenu();
                var pin = new MenuItem { Header = "Pin to Home", Icon = Icons.Make("thumbtack", 12, Ui.Res("Muted")) }; pin.Click += (s, e) => { c.Pin(path); pane.Refresh(); };
                var rm = new MenuItem { Header = "Remove from recent", Icon = Icons.Make("xmark", 12, Ui.Res("Muted")) }; rm.Click += (s, e) => { c.ForgetRecent(path); pane.Refresh(); };
                row.ContextMenu.Items.Add(pin); row.ContextMenu.Items.Add(rm);
                rec.Children.Add(row);
            }
            if (c.RecentFolders.Count == 0) rec.Children.Add(Ui.Small("Folders you open show up here."));
            sp.Children.Add(rec);
            // 1.1: files opened from Hallow Files (kept only in settings.json on this PC)
            sp.Children.Add(Ui.Label("RECENT FILES"));
            var rf = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
            foreach (var r in c.S.RecentFiles.Take(10))
            {
                var path = r; var folder = Path.GetDirectoryName(r) ?? "";
                var row = new Border { Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = r };
                var d = new DockPanel();
                var fe = new FileEntry(folder, Path.GetFileName(r), Native.AttrArchive, 0, 0);
                var ic = new Image { Source = Snap.On ? null : fe.Icon, Width = 16, Height = 16, Margin = new Thickness(0, 0, 12, 0) }; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
                fe.PropertyChanged += (s, e) => { if (e.PropertyName == "Icon") ic.Source = fe.Icon; };
                if (Snap.On) { var fi = Icons.Make("file-lines", 15, Pal.B("#9AA7C0")); fi.Margin = new Thickness(0, 0, 12, 0); d.Children.Remove(ic); DockPanel.SetDock(fi, Dock.Left); d.Children.Add(fi); }
                var nm = new TextBlock { Text = Path.GetFileName(r), Width = 200, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(nm, Dock.Left); d.Children.Add(nm);
                d.Children.Add(new TextBlock { Text = folder, Foreground = Ui.Res("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                row.Child = d;
                row.MouseEnter += (s, e) => row.Background = Ui.Res("HoverBg"); row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                row.MouseLeftButtonUp += (s, e) => { if (File.Exists(path)) c.ShellOpen(path, w); else { c.Flash("triangle-exclamation", "That file isn't there any more.", 3); c.ForgetRecentFile(path); pane.Refresh(); } };
                row.ContextMenu = new ContextMenu();
                var loc = new MenuItem { Header = "Open file location", Icon = Icons.Make("folder-open", 12, Ui.Res("Muted")) }; loc.Click += (s, e) => { pane.Navigate(folder); pane.SelectWhenThere(new[] { Path.GetFileName(path) }, null); };
                var rm = new MenuItem { Header = "Remove from recent", Icon = Icons.Make("xmark", 12, Ui.Res("Muted")) }; rm.Click += (s, e) => { c.ForgetRecentFile(path); pane.Refresh(); };
                row.ContextMenu.Items.Add(loc); row.ContextMenu.Items.Add(rm);
                rf.Children.Add(row);
            }
            if (c.S.RecentFiles.Count == 0) rf.Children.Add(Ui.Small("Files you open from Hallow Files show up here."));
            sp.Children.Add(rf);
            sp.Children.Add(Ui.Label("DRIVES"));
            var drives = new WrapPanel();
            var places = Places.All().Where(x => x.Group == "drives" || x.Group == "network").ToList();
            Action fill = () =>
            {
                drives.Children.Clear();
                foreach (var pl in places)
                {
                    var path = pl.Path;
                    var card = Card(pl.Name, pl.SpaceText, pl.Icon, () => pane.Navigate(path));
                    if (pl.Total > 0) { var bar = new ProgressBar { Style = Ui.St("Prog"), Maximum = 1, Value = pl.UsedFraction, Margin = new Thickness(0, 8, 0, 0) }; if (pl.UsedFraction > 0.9) bar.Foreground = Pal.B("#E05A64"); ((StackPanel)((DockPanel)card.Child).Children[1]).Children.Add(bar); }
                    drives.Children.Add(card);
                }
            };
            fill();
            if (!Snap.On) Places.FillSpace(places, () => Dispatcher.BeginInvoke(new Action(fill)));
            sp.Children.Add(drives);
            Content = sp;
        }
        static Border Card(string title, string sub, string icon, Action click)
        {
            var b = new Border { Width = 230, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(14, 12, 14, 12), CornerRadius = new CornerRadius(10), Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            var d = new DockPanel();
            var ic = Icons.Make(icon, 18, Accent.Brush); ic.Margin = new Thickness(0, 2, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!string.IsNullOrEmpty(sub)) t.Children.Add(new TextBlock { Text = sub, Foreground = Ui.Res("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
            d.Children.Add(t); b.Child = d;
            b.MouseEnter += (s, e) => b.BorderBrush = Ui.Res("SelLine"); b.MouseLeave += (s, e) => b.BorderBrush = Ui.Res("Line");
            b.MouseLeftButtonUp += (s, e) => click();
            b.ToolTip = sub;
            return b;
        }
    }

    // the sidebar: Home, known folders, Hallow Captures, OneDrive, drives (free space bars), network locations Windows lists
    public class Sidebar : ScrollViewer
    {
        readonly MainWindow w; readonly Controller c; readonly StackPanel sp = new StackPanel { Margin = new Thickness(8, 10, 8, 10) };
        readonly List<KeyValuePair<Border, string>> rows = new List<KeyValuePair<Border, string>>();
        List<Place> places;
        public Sidebar(MainWindow w, Controller c)
        {
            this.w = w; this.c = c;
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto; HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Content = sp; Rebuild();
            Action re = () => Rebuild(); c.TagCountsChanged += re; c.WorkspacesChanged += re; Unloaded += (s, e) => { c.TagCountsChanged -= re; c.WorkspacesChanged -= re; };   // 1.2: the TAGS counts; 1.3: WORKSPACES
        }
        public void Rebuild()
        {
            sp.Children.Clear(); rows.Clear();
            places = Places.All();
            string group = null;
            foreach (var p in places)
            {
                if (p.Group != group && p.Group != "home" && p.Group != "folders")
                {
                    var h = Ui.Label(p.Group == "drives" ? "DRIVES" : p.Group == "devices" ? "PHONES AND CAMERAS" : "NETWORK"); h.Margin = new Thickness(10, 14, 0, 6); sp.Children.Add(h);
                }
                if (p.Group == "folders" && group == "home") sp.Children.Add(new Border { Height = 1, Background = Ui.Res("Line"), Margin = new Thickness(8, 6, 8, 6) });
                group = p.Group;
                sp.Children.Add(Row(p));
            }
            if (!Snap.On) Places.FillSpace(places, () => Dispatcher.BeginInvoke(new Action(UpdateBars)));
            UpdateBars();
            AddTags();
            AddWorkspaces();
        }
        // 1.3: saved sets of tabs - a click opens one in this window; right-click updates or deletes it
        void AddWorkspaces()
        {
            var head = new DockPanel { Margin = new Thickness(10, 14, 4, 6) };
            var add = new Button { Style = Ui.St("Flat"), Padding = new Thickness(5, 2, 5, 2), Content = Icons.Make("plus", 10, Ui.Res("Muted")), ToolTip = "Save these tabs (both panes) as a workspace" };
            add.Click += (s, e) => w.SaveWorkspaceAsk();
            DockPanel.SetDock(add, Dock.Right); head.Children.Add(add);
            var lbl = Ui.Label("WORKSPACES"); lbl.Margin = new Thickness(0); lbl.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(lbl);
            sp.Children.Add(head);
            if (c.S.Workspaces.Count == 0) { var hint = Ui.Small("Save your open tabs with + and get them back in one click (or Ctrl+K)."); hint.Margin = new Thickness(10, 0, 8, 4); sp.Children.Add(hint); return; }
            foreach (var ws in c.S.Workspaces.ToList())
            {
                var name = ws.Name;
                var b = new Border { Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = "Open \"" + name + "\" - " + Fmt.Count(ws.TabCount, "tab") + (ws.Dual ? " in two panes" : "") + "\nRight-click: update or delete" };
                var d = new DockPanel();
                var n = new TextBlock { Text = ws.TabCount.ToString(), Foreground = Ui.Res("Muted"), FontSize = 11.5 }; DockPanel.SetDock(n, Dock.Right); d.Children.Add(n);
                var ic = Icons.Make("briefcase", 13, Accent.Brush); ic.Margin = new Thickness(0, 1, 11, 0); DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
                d.Children.Add(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis });
                b.Child = d;
                b.MouseEnter += (s, e) => b.Background = Ui.Res("HoverBg"); b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
                b.MouseLeftButtonUp += (s, e) => w.OpenWorkspace(name);
                var menu = new ContextMenu();
                var up = new MenuItem { Header = "Update with the open tabs", Icon = Icons.Make("floppy-disk", 12, Ui.Res("Muted")) }; up.Click += (s, e) => { c.SaveWorkspace(name, w); c.Flash("briefcase", "Workspace \"" + name + "\" updated.", 2); };
                var del = new MenuItem { Header = "Delete workspace", Icon = Icons.Make("xmark", 12, Ui.Res("Muted")) }; del.Click += (s, e) => c.DeleteWorkspace(name);
                menu.Items.Add(up); menu.Items.Add(del); b.ContextMenu = menu;
                sp.Children.Add(b);
            }
        }
        // 1.2: the colour tags in use, with how many items have each; a click shows them (where they all are)
        void AddTags()
        {
            var counts = c.Tags.Counts().Where(kv => kv.Value > 0).ToList(); if (counts.Count == 0) return;
            var h = Ui.Label("TAGS"); h.Margin = new Thickness(10, 14, 0, 6); sp.Children.Add(h);
            foreach (var kv in counts)
            {
                var tag = kv.Key;
                var b = new Border { Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = "Show everything tagged " + TagColors.Name(tag) };
                var d = new DockPanel();
                var n = new TextBlock { Text = kv.Value.ToString(), Foreground = Ui.Res("Muted"), FontSize = 11.5 }; DockPanel.SetDock(n, Dock.Right); d.Children.Add(n);
                var dot = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = TagColors.Brush(tag), Margin = new Thickness(2, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(dot, Dock.Left); d.Children.Add(dot);
                d.Children.Add(new TextBlock { Text = TagColors.Name(tag) });
                b.Child = d;
                b.MouseEnter += (s, e) => b.Background = Ui.Res("HoverBg"); b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
                b.MouseLeftButtonUp += (s, e) => w.ShowTag(tag);
                sp.Children.Add(b);
            }
        }
        readonly Dictionary<Place, StackPanel> barHosts = new Dictionary<Place, StackPanel>();
        Border Row(Place p)
        {
            bool bin = RecycleBin.Is(p.Path), dev = MtpPath.Is(p.Path);
            var b = new Border { Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand, Background = Brushes.Transparent, AllowDrop = p.Path != null && !bin && !dev, ToolTip = bin ? "Recycle Bin: restore or empty" : dev ? p.Name + " - browse it and copy files to the PC (read only)" : p.Path ?? "Home: pinned and recent folders, drives" };
            var d = new DockPanel();
            var ic = Icons.Make(p.Icon, 14, p.Group == "folders" || p.Group == "home" || p.Group == "devices" ? Accent.Brush : Ui.Res("Muted")); ic.Margin = new Thickness(0, 1, 11, 0); ic.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = p.Name, TextTrimming = TextTrimming.CharacterEllipsis });
            if (p.Group == "drives" || (p.Group == "network" && p.Path != null && p.Path.Length <= 3)) barHosts[p] = t;
            d.Children.Add(t); b.Child = d;
            b.MouseEnter += (s, e) => { if (!IsCurrent(p.Path)) b.Background = Ui.Res("HoverBg"); };
            b.MouseLeave += (s, e) => b.Background = IsCurrent(p.Path) ? Ui.Res("SelBg") : Brushes.Transparent;
            b.MouseLeftButtonUp += (s, e) => { var pane = w.ActivePane; if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) pane.NewTab(p.Path, true); else pane.Navigate(p.Path); };
            b.MouseUp += (s, e) => { if (e.ChangedButton == MouseButton.Middle) w.ActivePane.NewTab(p.Path, true); };
            b.MouseRightButtonUp += (s, e) => { if (p.Path != null && Directory.Exists(p.Path)) w.ShowItemMenu(Path.GetDirectoryName(p.Path.TrimEnd('\\')) ?? p.Path, new List<string> { p.Path }); e.Handled = true; };
            b.DragOver += (s, e) => { e.Effects = p.Path == null || dev || bin ? DragDropEffects.None : Drag.Effect(e.Data, p.Path, e.KeyStates, e.AllowedEffects); e.Handled = true; };
            b.Drop += (s, e) => { if (p.Path != null && !dev && !bin) Drag.DropOn(w.ActivePane, p.Path, e); };
            rows.Add(new KeyValuePair<Border, string>(b, p.Path));
            return b;
        }
        void UpdateBars()
        {
            foreach (var kv in barHosts)
            {
                var p = kv.Key; var t = kv.Value;
                while (t.Children.Count > 1) t.Children.RemoveAt(1);
                if (p.Total <= 0) continue;
                var bar = new ProgressBar { Style = Ui.St("Prog"), Height = 4, Maximum = 1, Value = p.UsedFraction, Margin = new Thickness(0, 4, 0, 1) };
                if (p.UsedFraction > 0.9) bar.Foreground = Pal.B("#E05A64");
                t.Children.Add(bar);
                t.Children.Add(new TextBlock { Text = Fmt.Size(p.Free) + " free of " + Fmt.Size(p.Total), FontSize = 10.5, Foreground = Ui.Res("Muted") });
            }
        }
        bool IsCurrent(string path)
        {
            var cur = w.ActivePane == null ? null : w.ActivePane.CurrentFolder;
            if (cur == null || path == null) return cur == null && path == null && w.ActivePane != null && w.ActivePane.Active != null && w.ActivePane.Active.Loc.Query == null;
            return string.Equals(cur.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        public void Highlight() { foreach (var kv in rows) kv.Key.Background = IsCurrent(kv.Value) ? Ui.Res("SelBg") : Brushes.Transparent; }
    }

    // bottom-right: what's being copied / moved / deleted / renamed, and folder sizes being worked out
    public class ProgressPanel : Border
    {
        readonly Controller c; readonly StackPanel list = new StackPanel(); readonly DispatcherTimer tick;
        public ProgressPanel(Controller c)
        {
            this.c = c;
            Background = Ui.Res("Panel"); BorderBrush = Ui.Res("SelLine"); BorderThickness = new Thickness(1); CornerRadius = new CornerRadius(12); Padding = new Thickness(14, 10, 14, 12);
            Width = 360; HorizontalAlignment = HorizontalAlignment.Right; VerticalAlignment = VerticalAlignment.Bottom; Margin = new Thickness(0, 0, 16, 16);
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Opacity = 0.35 };
            Child = list; Visibility = Visibility.Collapsed;
            tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; tick.Tick += (s, e) => Refresh();
            c.Ops.Changed += Refresh; c.JobsChanged += Refresh;
        }
        DateTime hideAt = DateTime.MinValue;
        public void Refresh()
        {
            List<Operation> running; lock (c.Ops.Running) running = c.Ops.Running.ToList();
            var jobs = c.Jobs.ToList();
            var recent = c.Ops.Recent.Where(o => (DateTime.Now - o.Started).TotalSeconds < 600 && o.Result != null).Take(1).ToList();
            if (running.Count > 0 || jobs.Count > 0) hideAt = DateTime.Now.AddSeconds(4);
            bool show = running.Count > 0 || jobs.Count > 0 || DateTime.Now < hideAt || Snap.On;
            if (!show) { Visibility = Visibility.Collapsed; tick.Stop(); return; }
            Visibility = Visibility.Visible; if (!tick.IsEnabled) tick.Start();
            list.Children.Clear();
            foreach (var op in running) list.Children.Add(OpRow(op));
            foreach (var j in jobs) list.Children.Add(JobRow(j));
            if (running.Count == 0 && jobs.Count == 0 && recent.Count > 0) list.Children.Add(DoneRow(recent[0]));
        }
        UIElement OpRow(Operation op)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
            var top = new DockPanel();
            var stop = new Button { Style = Ui.St("Flat"), Padding = new Thickness(6, 3, 6, 3), Content = Icons.Make("xmark", 9, Ui.Res("Muted")), ToolTip = "Stop (what's done stays done)" };
            stop.Click += (s, e) => op.CancelRequested = true;
            DockPanel.SetDock(stop, Dock.Right); top.Children.Add(stop);
            top.Children.Add(new TextBlock { Text = op.Title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(top);
            sp.Children.Add(new ProgressBar { Style = Ui.St("Prog"), Maximum = 1, Value = op.Fraction, Margin = new Thickness(0, 6, 0, 4) });
            var pct = (int)Math.Round(op.Fraction * 100);
            sp.Children.Add(new TextBlock { Text = pct + "%  -  " + op.ItemsDone + " of " + op.ItemsTotal + (op.CurrentName != null ? "  -  " + op.CurrentName : "") + (op.CancelRequested ? "  -  stopping..." : ""), Foreground = Ui.Res("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis });
            return sp;
        }
        UIElement JobRow(SizeJob j)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
            var top = new DockPanel();
            var stop = new Button { Style = Ui.St("Flat"), Padding = new Thickness(6, 3, 6, 3), Content = Icons.Make("xmark", 9, Ui.Res("Muted")), ToolTip = "Stop" };
            stop.Click += (s, e) => j.Cancel();
            DockPanel.SetDock(stop, Dock.Right); top.Children.Add(stop);
            top.Children.Add(new TextBlock { Text = j.Title ?? "Size of " + j.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(top);
            if (j.Total > 0) sp.Children.Add(new ProgressBar { Style = Ui.St("Prog"), Maximum = 1, Value = Math.Min(1, (double)j.Bytes / j.Total), Margin = new Thickness(0, 6, 0, 0) });
            sp.Children.Add(new TextBlock { Text = j.Total > 0 ? Fmt.Size(j.Bytes) + " of " + Fmt.Size(j.Total) : Fmt.Size(j.Bytes) + (j.Title != null ? " so far" : " so far - adding up every folder inside"), Foreground = Ui.Res("Muted"), FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0) });
            return sp;
        }
        UIElement DoneRow(Operation op)
        {
            var r = op.Result; var ok = r.Ok;
            var d = new DockPanel();
            var ic = Icons.Make(ok ? "check" : r.Cancelled ? "xmark" : "triangle-exclamation", 13, ok ? Pal.B("#6ED28C") : Pal.B("#E0A030")); ic.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            var text = ok ? "Done: " + op.Title.Replace("Copying", "copied").Replace("Moving", "moved").Replace("Renaming", "renamed").Replace("Deleting", "deleted")
                : r.Cancelled ? "Stopped: " + op.Title : "Finished with problems: " + op.Title + (r.Error != null ? " (" + r.Error + ")" : r.Failed > 0 ? " (" + r.Failed + " not done)" : "");
            d.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
            return d;
        }
    }

    // one "Calculate folder size" for the progress panel
    public class SizeJob
    {
        public string Name, Title; public volatile bool Cancelled; public long Bytes, Total; public System.Threading.CancellationTokenSource Cts = new System.Threading.CancellationTokenSource();   // Total: 1.3 - when known
        public void Cancel() { Cancelled = true; Cts.Cancel(); }
    }
}
