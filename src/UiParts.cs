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
            Point start = new Point(); FileEntry down = null; bool armed = false, collapse = false, box = false; List<FileEntry> was = null;
            list.PreviewMouseLeftButtonDown += (s, e) =>
            {
                armed = false; collapse = false; box = false;
                if (e.OriginalSource is TextBox || e.ClickCount > 1) return;
                start = e.GetPosition(list); if (p.Box.CanStart(e.OriginalSource as DependencyObject, start)) { box = true; was = p.Selected; return; }   // 1.13: a box, once the mouse moves
                down = p.ItemAt(e.OriginalSource as DependencyObject); if (down == null) return;
                start = e.GetPosition(list); armed = true;
                // pressing on a selected item keeps the whole selection (so it can be dragged); a click without a drag selects just it
                if (list.SelectedItems.Contains(down) && list.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None) { collapse = true; e.Handled = true; list.Focus(); }
            };
            list.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (collapse && down != null) { list.SelectedItems.Clear(); list.SelectedItem = down; }
                armed = false; collapse = false; box = false;
            };
            list.PreviewMouseMove += (s, e) =>
            {
                if (box)
                {
                    if (e.LeftButton != MouseButtonState.Pressed) { box = false; return; }
                    var at = e.GetPosition(list); if (Math.Abs(at.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(at.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                    box = false; p.Box.Start(start, was, Keyboard.Modifiers); if (p.Box.Grab()) p.Box.Move(at); else p.Box.End(true); e.Handled = true; return;
                }
                if (!armed || e.LeftButton != MouseButtonState.Pressed) return;
                var pos = e.GetPosition(list);
                if (Math.Abs(pos.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(pos.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                armed = false; collapse = false;
                var items = p.Selected; if (items.Count == 0) return;
                if (p.Kind == "recycle") return;
                // 1.12: a file with a password that hasn't been given: ask (the drag has to start again - the mouse button is up by then)
                if (p.Kind == "zip")
                {
                    try { ArchivePassword.CheckNeeded(items); }
                    catch (PasswordNeededException x) { if (ArchivePassword.AskFor(Window.GetWindow(p), x.Archive, x.Wrong)) Controller.Current.Flash("lock-open", "Now drag it again.", 3); return; }
                }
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
            if (p.Kind == "zip") { var w = Window.GetWindow(p) as MainWindow; return w != null && p.InFolder && w.ZipWritable(ZipPath.ArchiveOf(p.CurrentFolder)) == null ? p.CurrentFolder : null; }   // 1.11: into a zip (added, the files are only read)
            if (p.Kind != "fs") return null;   // 7z / rar are read only; the Recycle Bin takes deletes, not drops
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
            if (e != DragDropEffects.None && ZipPath.IsZip(dest)) e = files.Any(f => TempArea.Inside(f)) ? DragDropEffects.None : DragDropEffects.Copy;   // 1.11: into a zip = a copy (not its own temp copies back in)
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
            if (p.Kind == "zip") { e.Effects = DragDropEffects.Copy; w.Dispatcher.BeginInvoke(new Action(() => w.AddToZip(p, list))); return; }   // 1.11: always a copy into the zip
            w.Dispatcher.BeginInvoke(new Action(() => w.Transfer(eff == DragDropEffects.Move ? OpKind.Move : OpKind.Copy, list, dest, p)));
        }
    }

    // Home: pinned folders, recent folders, drives
    public class HomeView : ScrollViewer
    {
        public HomeView(Controller c, MainWindow w, Pane pane)
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto; HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 24) };
            sp.Children.Add(new TextBlock { Text = "Home", FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 18) });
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
            // 1.6: Tidy up (only suggestions until you Apply)
            sp.Children.Add(Ui.Label("TIDY UP"));
            var tidy = new WrapPanel { Margin = new Thickness(0, 0, 0, 18) };
            var last = c.TidyLogs.Items.FirstOrDefault();
            var tc = Card("Tidy up Downloads and Desktop", last == null ? "Sort loose files and clear leftovers - you choose what changes" : "Last time: " + (last.Undone ? "undone" : last.Text()), "broom", () => c.OpenTidy(TidyEnv.Current.Downloads, null, w));
            tc.Width = 340; tc.ToolTip = "Suggests sorting loose files into folders and clearing junk (partial downloads, old installers, empty folders, duplicates). Nothing changes until you press Apply; Undo puts everything back.";
            tidy.Children.Add(tc);
            sp.Children.Add(tidy);
            sp.Children.Add(Ui.Label("RECENT FOLDERS"));
            var rec = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
            foreach (var r in c.RecentFolders.Take(12))
            {
                var path = r;
                var row = new Border { Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(12), Cursor = Cursors.Hand, Background = Brushes.Transparent };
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
                var row = new Border { Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(12), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = r };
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
                    if (pl.Total > 0) { var bar = new ProgressBar { Style = Ui.St("Prog"), Maximum = 1, Value = pl.UsedFraction, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 8, 0, 0) }; if (pl.UsedFraction > 0.9) bar.Foreground = Pal.B("#E05A64"); ((StackPanel)((DockPanel)card.Child).Children[1]).Children.Add(bar); }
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
            var b = new Border { Width = 230, Margin = new Thickness(0, 0, 10, 10), Padding = new Thickness(14, 12, 14, 12), CornerRadius = new CornerRadius(16), Background = Ui.Res("Panel"), Cursor = Cursors.Hand };   // 1.5: a soft card, no line
            var d = new DockPanel();
            var ic = Icons.Make(icon, 18, Ui.Res("Muted")); ic.Margin = new Thickness(0, 2, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!string.IsNullOrEmpty(sub)) t.Children.Add(new TextBlock { Text = sub, Foreground = Ui.Res("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
            d.Children.Add(t); b.Child = d;
            b.MouseEnter += (s, e) => b.Background = Ui.Res("PanelHi"); b.MouseLeave += (s, e) => b.Background = Ui.Res("Panel");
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
            Action re = () => Rebuild(); c.TagCountsChanged += re; c.WorkspacesChanged += re; c.NetPlacesChanged += re; Unloaded += (s, e) => { c.TagCountsChanged -= re; c.WorkspacesChanged -= re; c.NetPlacesChanged -= re; };   // 1.2: the TAGS counts; 1.3: WORKSPACES; 1.7: NETWORK
        }
        public void Rebuild()
        {
            sp.Children.Clear(); rows.Clear(); barHosts.Clear();
            places = Places.Ordered(Places.All());   // 1.7: network places together, after drives and phones
            string group = null;
            foreach (var p in places)
            {
                if (p.Group != group && p.Group != "home" && p.Group != "folders")
                {
                    if (p.Group == "network") sp.Children.Add(NetHead());
                    else { var h = Ui.Label(p.Group == "drives" ? "DRIVES" : "PHONES AND CAMERAS"); h.Margin = new Thickness(12, 18, 0, 6); sp.Children.Add(h); }
                }
                if (p.Group == "folders" && group == "home") sp.Children.Add(new Border { Height = 10 });   // 1.5: space, not a line
                group = p.Group;
                sp.Children.Add(Row(p));
            }
            if (!places.Any(p => p.Group == "network")) { sp.Children.Add(NetHead()); var hint = Ui.Small("Add a shared folder (\\\\server\\share) with +."); hint.Margin = new Thickness(12, 0, 8, 4); sp.Children.Add(hint); }
            if (!Snap.On) Places.FillSpace(places, () => Dispatcher.BeginInvoke(new Action(UpdateBars)));
            UpdateBars();
            AddTags();
            AddWorkspaces();
        }
        // 1.7: NETWORK with a + (add a network location)
        FrameworkElement NetHead()
        {
            var head = new DockPanel { Margin = new Thickness(12, 18, 4, 6) };
            var add = new Button { Style = Ui.St("Flat"), Padding = new Thickness(5, 2, 5, 2), Content = Icons.Make("plus", 10, Ui.Res("Muted")), ToolTip = "Add a network location (a shared folder or a mapped drive)" };
            add.Click += (s, e) => w.AddNetworkLocation();
            DockPanel.SetDock(add, Dock.Right); head.Children.Add(add);
            var lbl = Ui.Label("NETWORK"); lbl.Margin = new Thickness(0); lbl.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(lbl);
            return head;
        }
        // 1.7: right-click on a location you added: open, connect (Windows asks for the password), rename, remove - nothing is
        // looked at on the network until you choose
        ContextMenu NetMenu(Place p)
        {
            var path = p.Path; var m = new ContextMenu();
            Func<string, string, Action, MenuItem> mi = (text, icon, a) => { var x = new MenuItem { Header = text, Icon = Icons.Make(icon, 12, Ui.Res("Muted")) }; x.Click += (s, e) => a(); return x; };
            m.Items.Add(mi("Open", "folder-open", () => w.ActivePane.Navigate(path)));
            m.Items.Add(mi("Open in new tab", "plus", () => w.ActivePane.NewTab(path, true)));
            m.Items.Add(mi("Connect (Windows asks for a password if it needs one)", "link", () => c.ConnectNetPlace(path, w)));
            m.Items.Add(mi("Copy path", "copy", () => { if (!Paths.TestMode && !Snap.On) try { Clipboard.SetText(path); } catch { } }));
            m.Items.Add(new Separator());
            m.Items.Add(mi("Rename...", "pen", () => { var n = TextPrompt.Ask(w, "Rename network location - Hallow Files", "A NAME FOR " + path.ToUpperInvariant(), p.Name, "Rename"); if (n != null) c.RenameNetPlace(path, n); }));
            m.Items.Add(mi("Remove from the sidebar", "xmark", () => c.RemoveNetPlace(path)));
            return m;
        }
        // 1.3: saved sets of tabs - a click opens one in this window; right-click updates or deletes it
        void AddWorkspaces()
        {
            var head = new DockPanel { Margin = new Thickness(12, 18, 4, 6) };
            var add = new Button { Style = Ui.St("Flat"), Padding = new Thickness(5, 2, 5, 2), Content = Icons.Make("plus", 10, Ui.Res("Muted")), ToolTip = "Save these tabs (both panes) as a workspace" };
            add.Click += (s, e) => w.SaveWorkspaceAsk();
            DockPanel.SetDock(add, Dock.Right); head.Children.Add(add);
            var lbl = Ui.Label("WORKSPACES"); lbl.Margin = new Thickness(0); lbl.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(lbl);
            sp.Children.Add(head);
            if (c.S.Workspaces.Count == 0) { var hint = Ui.Small("Save your open tabs with + and get them back in one click (or Ctrl+K)."); hint.Margin = new Thickness(12, 0, 8, 4); sp.Children.Add(hint); return; }
            foreach (var ws in c.S.Workspaces.ToList())
            {
                var name = ws.Name;
                var b = new Border { Padding = new Thickness(12, 7, 10, 7), CornerRadius = new CornerRadius(12), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = "Open \"" + name + "\" - " + Fmt.Count(ws.TabCount, "tab") + (ws.Dual ? " in two panes" : "") + "\nRight-click: update or delete" };
                var d = new DockPanel();
                var n = new TextBlock { Text = ws.TabCount.ToString(), Foreground = Ui.Res("Muted"), FontSize = 11.5 }; DockPanel.SetDock(n, Dock.Right); d.Children.Add(n);
                var ic = Icons.Make("briefcase", 13, Ui.Res("Muted")); ic.Margin = new Thickness(0, 1, 11, 0); DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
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
            var h = Ui.Label("TAGS"); h.Margin = new Thickness(12, 18, 0, 6); sp.Children.Add(h);
            foreach (var kv in counts)
            {
                var tag = kv.Key;
                var b = new Border { Padding = new Thickness(12, 7, 10, 7), CornerRadius = new CornerRadius(12), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = "Show everything tagged " + TagColors.Name(tag) };
                var d = new DockPanel();
                var n = new TextBlock { Text = kv.Value.ToString(), Foreground = Ui.Res("Muted"), FontSize = 11.5 }; DockPanel.SetDock(n, Dock.Right); d.Children.Add(n);
                var dot = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = TagColors.Brush(tag), Margin = new Thickness(2, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(dot, Dock.Left); d.Children.Add(dot);
                d.Children.Add(new TextBlock { Text = TagColors.Name(tag) });
                b.Child = d;
                b.MouseEnter += (s, e) => b.Background = Ui.Res("HoverBg"); b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
                b.MouseLeftButtonUp += (s, e) => w.ShowTag(tag);
                // 1.7: rename it, or filter the open folder by it
                var menu = new ContextMenu();
                var show = new MenuItem { Header = "Show everything tagged " + TagColors.Name(tag), Icon = Icons.Make("tags", 12, Ui.Res("Muted")) }; show.Click += (s, e) => w.ShowTag(tag);
                var filt = new MenuItem { Header = "Filter this folder by it", Icon = Icons.Make("filter", 12, Ui.Res("Muted")) }; filt.Click += (s, e) => w.FilterByTag(w.ActivePane, tag);
                var ren = new MenuItem { Header = "Rename...", Icon = Icons.Make("pen", 12, Ui.Res("Muted")) }; ren.Click += (s, e) => w.RenameTagAsk(tag);
                menu.Items.Add(show); menu.Items.Add(filt); menu.Items.Add(ren); b.ContextMenu = menu;
                b.ToolTip = "Show everything tagged " + TagColors.Name(tag) + "\nRight-click: filter this folder, rename";
                sp.Children.Add(b);
            }
        }
        readonly Dictionary<Place, StackPanel> barHosts = new Dictionary<Place, StackPanel>();
        Border Row(Place p)
        {
            bool bin = RecycleBin.Is(p.Path), dev = MtpPath.Is(p.Path);
            var b = new Border { Padding = new Thickness(12, 7, 10, 7), CornerRadius = new CornerRadius(12), Cursor = Cursors.Hand, Background = Brushes.Transparent, AllowDrop = p.Path != null && !bin && !dev, ToolTip = bin ? "Recycle Bin: restore or empty" : dev ? p.Name + " - browse it and copy files to the PC (read only)" : p.Path ?? "Home: pinned and recent folders, drives" };
            var d = new DockPanel();
            var ic = Icons.Make(p.Icon, 14, Ui.Res("Muted")); ic.Margin = new Thickness(0, 1, 11, 0); ic.VerticalAlignment = VerticalAlignment.Top;   // 1.5: quiet rows (grey icons)
            DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = p.Name, TextTrimming = TextTrimming.CharacterEllipsis });
            if (p.Group == "drives" || (p.Group == "network" && p.Path != null && p.Path.Length <= 3)) barHosts[p] = t;
            d.Children.Add(t); b.Child = d;
            b.MouseEnter += (s, e) => { if (!IsCurrent(p.Path)) b.Background = Ui.Res("HoverBg"); };
            b.MouseLeave += (s, e) => b.Background = IsCurrent(p.Path) ? Ui.Res("PanelHi") : Brushes.Transparent;
            b.MouseLeftButtonUp += (s, e) => { var pane = w.ActivePane; if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) pane.NewTab(p.Path, true); else pane.Navigate(p.Path); };
            b.MouseUp += (s, e) => { if (e.ChangedButton == MouseButton.Middle) w.ActivePane.NewTab(p.Path, true); };
            if (p.Saved) { b.ToolTip = p.Path + "\nAdded by you - right-click: connect, rename, remove"; b.ContextMenu = NetMenu(p); }   // 1.7
            else b.MouseRightButtonUp += (s, e) => { if (p.Path != null && Directory.Exists(p.Path)) w.ShowItemMenu(Path.GetDirectoryName(p.Path.TrimEnd('\\')) ?? p.Path, new List<string> { p.Path }); e.Handled = true; };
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
                var bar = new ProgressBar { Style = Ui.St("Prog"), Height = 4, Maximum = 1, Value = p.UsedFraction, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 4, 0, 1) };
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
        public void Highlight() { foreach (var kv in rows) kv.Key.Background = IsCurrent(kv.Value) ? Ui.Res("PanelHi") : Brushes.Transparent; }
    }

    // the slim bar along the bottom of the window (1.5, the Hallow Hub look - was a floating card): what's being copied / moved /
    // deleted / renamed, and folder sizes being worked out. One line each, a small bar, Stop on the right.
    public class ProgressPanel : Border
    {
        readonly Controller c; readonly StackPanel list = new StackPanel(); readonly DispatcherTimer tick;
        const string Dot = "  ·  ";
        public ProgressPanel(Controller c)
        {
            this.c = c;
            Background = Ui.Res("Bg"); Padding = new Thickness(16, 4, 10, 4);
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
        // one line: [small bar] Title  ·  detail ........ [x]
        UIElement Line(double fraction, bool hasBar, string title, string detail, string stopTip, Action stop)
        {
            var d = new DockPanel { Height = 28 };
            if (stop != null)
            {
                var b = new Button { Style = Ui.St("Flat"), Padding = new Thickness(7, 5, 7, 5), Content = Icons.Make("xmark", 9, Ui.Res("Muted")), ToolTip = stopTip, VerticalAlignment = VerticalAlignment.Center };
                b.Click += (s, e) => stop(); DockPanel.SetDock(b, Dock.Right); d.Children.Add(b);
            }
            if (hasBar) { var bar = new ProgressBar { Style = Ui.St("Prog"), Height = 4, Width = 110, Maximum = 1, Value = fraction, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(bar, Dock.Left); d.Children.Add(bar); }
            else { var ic = Icons.Make("calculator", 11, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic); }
            var t = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            t.Inlines.Add(new System.Windows.Documents.Run(title));
            if (!string.IsNullOrEmpty(detail)) t.Inlines.Add(new System.Windows.Documents.Run(Dot + detail) { Foreground = Ui.Res("Muted") });
            d.Children.Add(t);
            return d;
        }
        UIElement OpRow(Operation op)
        {
            var pct = (int)Math.Round(op.Fraction * 100);
            return Line(op.Fraction, true, op.Title, pct + "%" + Dot + op.ItemsDone + " of " + op.ItemsTotal + (op.CurrentName != null ? Dot + op.CurrentName : "") + (op.CancelRequested ? Dot + "stopping..." : ""),
                "Stop (what's done stays done)", () => op.CancelRequested = true);
        }
        UIElement JobRow(SizeJob j)
        {
            return Line(j.Total > 0 ? Math.Min(1, (double)j.Bytes / j.Total) : 0, j.Total > 0, j.Title ?? "Size of " + j.Name,
                j.Total > 0 ? Fmt.Size(j.Bytes) + " of " + Fmt.Size(j.Total) : Fmt.Size(j.Bytes) + (j.Title != null ? " so far" : " so far - adding up every folder inside"), "Stop", j.Cancel);
        }
        UIElement DoneRow(Operation op)
        {
            var r = op.Result; var ok = r.Ok;
            var d = new DockPanel { MinHeight = 28 };
            var ic = Icons.Make(ok ? "check" : r.Cancelled ? "xmark" : "triangle-exclamation", 12, ok ? Pal.B("#6ED28C") : Pal.B("#E0A030")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            var text = ok ? "Done: " + op.Title.Replace("Copying", "copied").Replace("Moving", "moved").Replace("Renaming", "renamed").Replace("Deleting", "deleted")
                : r.Cancelled ? "Stopped: " + op.Title : "Finished with problems: " + op.Title + (r.Error != null ? " (" + r.Error + ")" : r.Failed > 0 ? " (" + r.Failed + " not done)" : "");
            d.Children.Add(new TextBlock { Text = text, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = text });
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
