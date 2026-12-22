// Hallow Files 1.11 - the window's side of writable zips (paste / drop / Add files... into a zip, Delete, F2 rename, New folder
// inside one - every change through ZipEdit + ZipSwap in ZipEdit111.cs, with Undo), the compact right-click menu (Hallow's own
// short menu first, "Show more options" / Shift+right-click / Shift+F10 for the full shell menu, like Windows 11), and "Search
// inside files" entries.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public partial class Controller
    {
        public int ZipEditsDone; public string LastZipError;   // tests: how many zip changes finished, and the last one's message
        // one change to a zip: rewritten in staging, checked, swapped in (old zip -> Recycle Bin), Undo recorded. done(error or null, result)
        public void EditZip(string zip, ZipChange ch, Window owner, Action<string, ZipEditResult> done)
        {
            if (SnapMode) return;
            var name = Path.GetFileName(zip);
            var job = BackgroundJob("Updating " + name); var stop = job.Cts.Token;
            var trash = TrashOf(); var bin = Bin; var engine = Ops.Engine;
            var hwnd = owner == null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;
            var t = new Thread(() =>
            {
                string err = null, stage = null; ZipEditResult res = null; ZipSwapRecord rec = null;
                try
                {
                    var fi = new FileInfo(zip); long len = fi.Length; var mt = fi.LastWriteTimeUtc;
                    var entries = ZipBrowse.Entries(zip);
                    err = ZipEdit.Check(zip, entries, ch);
                    if (err == null)
                    {
                        stage = TempArea.New("stage"); var outZip = Path.Combine(stage, name);
                        res = ZipEdit.Rewrite(zip, ch, outZip, stop, b => job.Bytes = b);
                        var bad = ZipEdit.Verify(outZip, res);
                        err = bad != null ? "The new zip didn't check out (" + bad + ") - nothing was changed." : ZipSwap.Run(zip, outZip, engine, trash, bin, hwnd, len, mt, out rec);
                    }
                }
                catch (OperationCanceledException) { err = "stopped"; }
                catch (Exception x) { err = "Couldn't change the zip: " + x.Message + " - nothing was changed."; }
                TempArea.Remove(stage);
                ui.BeginInvoke(new Action(() =>
                {
                    EndJob(job);
                    if (rec != null)
                    {
                        var r = rec;
                        Ops.Undo.Push(new UndoStep { Label = "Undo change to " + name + " (the old zip comes back from the Recycle Bin)", Run = d => UndoZip(r, d) });
                    }
                    RefreshZipViews(zip);
                    ZipEditsDone++; LastZipError = err;
                    if (done != null) try { done(err, res); } catch { }
                }));
            }) { IsBackground = true, Name = "zip edit" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
        void UndoZip(ZipSwapRecord rec, Action<OpResult> done)
        {
            string err; try { err = ZipSwap.Undo(rec, TrashOf(), Bin, LastActive); } catch (Exception e) { err = e.Message; }
            RefreshZipViews(rec.Zip);
            if (done != null) done(new OpResult { Error = err, Hr = err == null ? 0 : -1 });
        }
        // every pane showing that zip (or a folder inside it) lists it again
        public void RefreshZipViews(string zip)
        {
            foreach (var w in AllWindows()) foreach (var p in w.Panes)
                if (p.Kind == "zip" && string.Equals(ZipPath.ArchiveOf(p.CurrentFolder), zip, StringComparison.OrdinalIgnoreCase)) p.Refresh();
        }
    }

    public partial class MainWindow
    {
        // null = this zip can be changed here; else a short reason it can't
        public string ZipWritable(string zip)
        {
            if (zip == null) return "not an archive";
            if (!ZipPath.IsZipKind(zip)) return Path.GetExtension(zip).TrimStart('.') + " archives can't be changed";
            if (TempArea.Inside(zip)) return "a temporary copy from inside another archive";
            if (Snap.On) return null;
            try { if ((File.GetAttributes(zip) & FileAttributes.ReadOnly) != 0) return "the zip file is marked read-only"; }
            catch { return "the zip can't be read"; }
            return null;
        }
        bool ZipHere(Pane p, out string zip, out string inner)
        {
            zip = null; inner = null;
            if (p == null || p.Kind != "zip" || p.Active == null || p.Active.Loc.Query != null || !ZipPath.Split(p.CurrentFolder, out zip, out inner)) return false;
            var why = ZipWritable(zip);
            if (why != null) { c.Flash("file-zipper", "This archive is read only in Hallow Files (" + why + ").", 3); return false; }
            return true;
        }
        void RunZipChange(Pane p, string zip, ZipChange ch, string doneText, bool renameMade)
        {
            c.EditZip(zip, ch, this, (err, res) =>
            {
                UpdateToolbar();
                if (err == "stopped") return;
                if (err != null) { c.Flash("triangle-exclamation", err, 5); return; }
                c.Flash("file-zipper", doneText + " - the old zip is in the Recycle Bin (Ctrl+Z undoes).", 3.5);
                if (res != null && res.Made.Count > 0 && p.Kind == "zip") p.SelectWhenThere(res.Made, renameMade ? res.Made[0] : null);
            });
        }
        // paste / drop / Add files...: copies into the folder of the zip you're in (the originals are only read)
        public void AddToZip(Pane p, List<string> files)
        {
            string zip, inner; if (!ZipHere(p, out zip, out inner) || files == null || files.Count == 0) return;
            files = files.Where(f => !TempArea.Inside(f)).ToList();
            if (files.Count == 0) { c.Flash("file-zipper", "Those are temporary copies out of a zip - they're already in it.", 3); return; }
            var ch = new ZipChange { Inner = inner, Add = files };
            List<string> clash;
            try { clash = ZipEdit.Clashes(ZipBrowse.Entries(zip), ch); } catch (Exception e) { c.Flash("triangle-exclamation", "Couldn't read the zip: " + e.Message, 4); return; }
            if (clash.Count > 0)
            {
                var list = string.Join(", ", clash.Take(4).Select(n => "\"" + n + "\"")) + (clash.Count > 4 ? " and " + (clash.Count - 4) + " more" : "");
                if (!Ask.Confirm(this, "Replace " + Fmt.Count(clash.Count, "item") + " in " + Path.GetFileName(zip) + "?", list + (clash.Count == 1 ? " is" : " are") + " already in this folder of the zip. The old zip goes to the Recycle Bin either way.", "Replace", "Cancel", false)) return;
                ch.Replace = true;
            }
            RunZipChange(p, zip, ch, "Added " + Fmt.Count(files.Count, "item") + " to " + Path.GetFileName(zip), false);
        }
        void PasteIntoZip(Pane p)
        {
            bool cut; var files = FileClipboard.Get(out cut);
            if (files == null || files.Count == 0) { c.Flash("clipboard", "Copy files first (Ctrl+C), then paste them into the zip.", 3); return; }
            if (cut) c.Flash("file-zipper", "A zip takes copies - the cut files stay where they are.", 2.5);
            AddToZip(p, files);
        }
        public void AddToZipPick(Pane p)
        {
            string zip, inner; if (!ZipHere(p, out zip, out inner)) return;
            if (Paths.TestMode) return;
            var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Add to " + Path.GetFileName(zip), InitialDirectory = Path.GetDirectoryName(zip) };
            if (d.ShowDialog(this) == true) AddToZip(p, d.FileNames.ToList());
        }
        void DeleteInZip(Pane p, List<FileEntry> sel)
        {
            string zip, inner; if (!ZipHere(p, out zip, out inner)) return;
            var entries = sel.Select(e => e.ZipEntry).Where(x => x != null).ToList(); if (entries.Count == 0) return;
            var what = sel.Count == 1 ? "\"" + sel[0].Name + "\"" : Fmt.Count(sel.Count, "item");
            if (!Ask.Confirm(this, "Delete " + what + " from " + Path.GetFileName(zip) + "?", "Hallow Files writes the zip again without " + (sel.Count == 1 ? "it" : "them") + ". The old zip goes to the Recycle Bin, so Ctrl+Z (or Restore) brings it back.", "Delete", "Cancel", false)) return;
            RunZipChange(p, zip, new ZipChange { Inner = inner, Delete = entries }, "Deleted " + what + " from " + Path.GetFileName(zip), false);
        }
        void RenameInZip(Pane p, FileEntry e, string newName)
        {
            string zip, inner; if (!ZipHere(p, out zip, out inner) || e.ZipEntry == null) return;
            RunZipChange(p, zip, new ZipChange { Inner = inner, RenameFrom = e.ZipEntry, RenameTo = newName }, "Renamed to \"" + newName + "\" in " + Path.GetFileName(zip), false);
        }
        void NewFolderInZip(Pane p)
        {
            string zip, inner; if (!ZipHere(p, out zip, out inner)) return;
            string name; try { name = ZipEdit.FreeFolderName(ZipBrowse.Entries(zip), inner, "New folder"); } catch (Exception e) { c.Flash("triangle-exclamation", "Couldn't read the zip: " + e.Message, 4); return; }
            RunZipChange(p, zip, new ZipChange { Inner = inner, NewFolder = name }, "New folder in " + Path.GetFileName(zip), true);
        }

        // ================================================================ right-click inside an archive (Hallow's own menu - an entry of
        // a zip browsed this way has no shell menu)
        public List<MenuAction> ZipItems(Pane p, List<FileEntry> sel)
        {
            var l = new List<MenuAction>();
            string zip, inner; if (!ZipPath.Split(p.CurrentFolder, out zip, out inner)) return l;
            var zipFolder = Path.GetDirectoryName(zip);
            bool own = ZipWritable(zip) == null;
            Func<string, string, string, string, Action, MenuAction> A = (id, label, icon, keys, run) => new MenuAction(label, run) { Id = id, Icon = icon, Keys = keys };
            if (sel.Count > 0)
            {
                var copy = A("copy", "Copy", "copy", "Ctrl+C", () => CutCopy(false)); copy.Top = own; l.Add(copy);
                if (own && sel.Count == 1) l.Add(new MenuAction("Rename", RenameSelected) { Id = "rename", Icon = "pen", Keys = "F2", Top = true });
                if (own) l.Add(new MenuAction("Delete from the zip", () => Delete(false)) { Id = "delete", Icon = "trash-can", Keys = "Del", Top = true });
                l.Add(A("open", sel.Count == 1 && sel[0].IsDir ? "Open" : "Open (from a temp copy)", "folder-open", "Enter", () => Open(p, sel, false)));
                if (sel.All(e => e.IsDir)) l.Add(A("newtab", "Open in new tab", "plus", null, () => Open(p, sel, true)));
                l.Add(A("quicklook", "Quick look", "eye", "Space", () => QuickLookToggle()));
                l.Add(MenuAction.Sep());
                l.Add(A("extract-next", "Extract to " + Places.Pretty(zipFolder) + " (next to the zip)", "box-open", null, () => ExtractSelected(p, zipFolder, null)));
                var other = OtherPane; if (other != null && other.InRealFolder && other.Active.Loc.Query == null) l.Add(A("extract-other", "Extract to the other pane", "table-columns", "F5", () => ExtractSelected(p, other.CurrentFolder, other)));
                l.Add(A("extract-to", "Extract to...", "folder-open", null, () => ExtractTo(p, null)));   // 1.7
            }
            else
            {
                if (own)
                {
                    l.Add(A("paste", "Paste", "clipboard", "Ctrl+V", Paste));
                    l.Add(A("add", "Add files...", "file-circle-plus", null, () => AddToZipPick(p)));
                    l.Add(A("newfolder", "New folder", "folder-plus", "Ctrl+Shift+N", NewFolder));
                    l.Add(MenuAction.Sep());
                }
                l.Add(A("extract-to", "Extract everything to...", "folder-open", null, () => ExtractTo(p, null)));   // 1.7
                l.Add(A("extract-all", "Extract all (to a new folder)", "box-open", null, () => ExtractAll(p, false)));
                l.Add(A("extract-here", "Extract here (next to the zip)", "box-archive", null, () => ExtractAll(p, true)));
                l.Add(A("refresh", "Refresh", "arrows-rotate", "F5", () => p.Refresh()));
            }
            if (!own) { l.Add(MenuAction.Sep()); l.Add(new MenuAction("Read only: " + ZipWritable(zip), null) { Id = "readonly", Icon = "circle-info" }); }
            return l;
        }
        void ZipMenu(Pane p, List<FileEntry> sel)
        {
            var l = ZipItems(p, sel);
            if (c.S.CompactMenu) { OpenCompact(MakeCompactMenu(l, null)); return; }
            ShellMenu.Show(this, null, null, l.Select(a => a.Separator || a.Keys == null ? a : new MenuAction(a.Label + "\t" + a.Keys, a.Run) { Checked = a.Checked, Children = a.Children }).ToList(), null);
        }

        // ================================================================ the compact menu
        // the short menu for a folder on disk (or search results); full = the shell's whole menu with Hallow's items ("Show more options")
        void ShowMenuOrCompact(Pane p, List<FileEntry> sel, string folder, List<string> items, List<MenuAction> extra, Func<string, bool> onVerb, Func<string, bool> promote)
        {
            Action full = () => ShellMenu.Show(this, folder, items, extra, onVerb, promote);
            if (!c.S.CompactMenu || Native.ShiftDown) { full(); return; }   // Shift+right-click / Shift+F10: the full menu straight away, like Windows 11
            OpenCompact(MakeCompactMenu(CompactItems(p, sel), full));
        }
        void OpenCompact(ContextMenu m)
        {
            Native.POINT at; Native.GetCursorPos(out at); compactAt = at;
            m.Placement = PlacementMode.MousePoint; m.PlacementTarget = this; m.IsOpen = true;
        }
        Native.POINT compactAt;

        // what the short menu holds (tests read it; MakeCompactMenu draws it). Top = the icon row (Cut, Copy, Rename, Delete / Paste).
        public List<MenuAction> CompactItems(Pane p, List<FileEntry> sel)
        {
            var l = new List<MenuAction>();
            Func<string, string, string, string, Action, MenuAction> A = (id, label, icon, keys, run) => new MenuAction(label, run) { Id = id, Icon = icon, Keys = keys };
            var folder = p.CurrentFolder; bool search = p.Active != null && p.Active.Loc.Query != null;
            if (p.Kind == "zip") return ZipItems(p, sel);
            if (sel.Count == 0)
            {
                if (!search)
                {
                    l.Add(A("paste", "Paste", "clipboard", "Ctrl+V", Paste));
                    l.Add(A("newfolder", "New folder", "folder-plus", "Ctrl+Shift+N", NewFolder));
                    l.Add(A("search-inside", "Search inside files...", "magnifying-glass", "Shift+Enter", () => SearchInsideFiles(p)));
                    l.Add(MenuAction.Sep());
                }
                l.Add(A("terminal", "Open in Terminal", "terminal", null, () => c.OpenTerminal(folder)));
                l.Add(A("copypath", "Copy path", "link", null, () => { try { Clipboard.SetText(folder); } catch { } }));
                l.Add(A("size", "Calculate folder size", "calculator", null, () => c.CalculateSize(null, folder)));
                l.Add(A("pin", c.IsPinned(folder) ? "Unpin from Home" : "Pin to Home", "thumbtack", null, () => { if (c.IsPinned(folder)) c.Unpin(folder); else c.Pin(folder); }));
                l.Add(A("refresh", "Refresh", "arrows-rotate", "F5", () => p.Refresh()));
                l.Add(A("properties", "Properties", "circle-info", "Alt+Enter", Properties));
                return l;
            }
            var paths = sel.Select(e => e.FullPath).ToList();
            var itemFolder = Path.GetDirectoryName(paths[0].TrimEnd('\\')) ?? folder;
            var dir = sel.Count == 1 && sel[0].IsDir ? sel[0].FullPath : itemFolder;
            l.Add(new MenuAction("Cut", () => CutCopy(true)) { Id = "cut", Icon = "scissors", Keys = "Ctrl+X", Top = true });
            l.Add(new MenuAction("Copy", () => CutCopy(false)) { Id = "copy", Icon = "copy", Keys = "Ctrl+C", Top = true });
            l.Add(new MenuAction(sel.Count == 1 ? "Rename" : "Bulk rename", RenameSelected) { Id = "rename", Icon = "pen", Keys = "F2", Top = true });
            l.Add(new MenuAction("Delete", () => Delete(false)) { Id = "delete", Icon = "trash-can", Keys = "Del", Top = true });
            l.Add(A("open", "Open", "folder-open", "Enter", () => Open(p, sel, false)));
            if (sel.All(e => e.IsDir)) l.Add(A("newtab", sel.Count == 1 ? "Open in new tab" : "Open in new tabs", "plus", null, () => Open(p, sel, true)));
            if (sel.Count == 1 && !sel[0].IsDir) l.Add(A("openwith", "Open with...", "arrow-up-right-from-square", null, () => ShellMenu.InvokeVerb(this, itemFolder, paths, "openas")));
            if (search && sel.Count == 1) l.Add(A("openfolder", "Open the folder it's in", "folder-open", null, () => { p.Navigate(itemFolder); p.SelectWhenThere(new[] { sel[0].Name }, null); }));
            if (sel.Count == 1 && !sel[0].IsDir && ZipPath.IsArchiveName(sel[0].Name))
            {
                var z = sel[0].FullPath;
                l.Add(A("extract-all", "Extract all (to a new folder)", "box-open", null, () => c.ExtractZip(z, null, itemFolder, UniqueName(itemFolder, Path.GetFileNameWithoutExtension(z)), Hwnd, r => SelectAfter(p, itemFolder, r))));
                l.Add(A("extract-to", "Extract to...", "folder-open", null, () => ExtractTo(p, null)));
            }
            if (!search) l.Add(A("compress", "Compress to .zip", "file-zipper", null, CompressSelected));
            // the colour tags as a row of dots (Hallow's menus have no fly-outs)
            var tagPaths = sel.Where(e => !e.Virtual).Select(e => e.FullPath).ToList();
            if (tagPaths.Count > 0)
            {
                var tags = new MenuAction("Tags", null) { Id = "tags", Icon = "tag", Children = new List<MenuAction>() };
                foreach (var t in TagColors.All)
                {
                    var tag = t; bool all = sel.All(e => { var n = e.TagNames; return n != null && n.Contains(tag); });
                    tags.Children.Add(new MenuAction(TagColors.Name(tag), () => c.SetTag(tagPaths, tag, !all)) { Checked = all, Id = "tag-" + tag });
                }
                l.Add(tags);
            }
            l.Add(MenuAction.Sep());
            l.Add(A("copypath", "Copy as path", "link", "Ctrl+Shift+C", CopyPath));
            if (sel.Count == 1 && sel[0].IsDir) { var f = sel[0].FullPath; l.Add(A("pin", c.IsPinned(f) ? "Unpin from Home" : "Pin to Home", "thumbtack", null, () => { if (c.IsPinned(f)) c.Unpin(f); else c.Pin(f); })); }
            l.Add(A("terminal", "Open in Terminal", "terminal", null, () => c.OpenTerminal(dir)));
            if (sel.Any(e => e.IsDir)) l.Add(A("size", "Calculate folder size", "calculator", null, () => { foreach (var e in sel.Where(x => x.IsDir)) c.CalculateSize(e, null); }));
            // Hallow Torrents / Resize / Hallow Notes, when they apply (the same entries as the full menu)
            if (sel.Count == 1 && sel[0].Torrent != null && c.S.ShowTorrents && !string.IsNullOrEmpty(sel[0].Torrent.Hash))
            {
                var tor = sel[0].Torrent;
                if (tor.CanPause) l.Add(A("torrent-pause", "Pause in Hallow Torrents", "pause", null, () => ThreadPool.QueueUserWorkItem(_ => { TorrentLink.Pause(tor.Hash, true); Dispatcher.BeginInvoke(new Action(() => c.Torrents.Kick())); })));
                else if (tor.Status == "paused") l.Add(A("torrent-resume", "Resume in Hallow Torrents", "play", null, () => ThreadPool.QueueUserWorkItem(_ => { TorrentLink.Pause(tor.Hash, false); Dispatcher.BeginInvoke(new Action(() => c.Torrents.Kick())); })));
            }
            foreach (var a in V12Items(p, sel)) if (a.Children == null) { a.Icon = a.Label.StartsWith("Resize") ? "image" : "note-sticky"; a.Id = a.Label.StartsWith("Resize") ? "resize" : "notes"; l.Add(a); }
            l.Add(A("properties", "Properties", "circle-info", "Alt+Enter", Properties));
            return l;
        }

        // the menu as Hallow's theme draws it; full != null adds "Show more options" at the bottom
        public ContextMenu MakeCompactMenu(List<MenuAction> items, Action full)
        {
            var m = new ContextMenu { MinWidth = 260, MaxWidth = 380 };
            m.Tag = "compact";
            Action<Action> later = a => { m.IsOpen = false; if (a != null) Dispatcher.BeginInvoke(a, DispatcherPriority.Input); };
            var top = items.Where(a => a.Top && !a.Separator).ToList();
            if (top.Count > 0)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 2, 4, 4) };
                foreach (var a in top)
                {
                    var act = a.Run;
                    var b = new Button { Style = Ui.St("Flat"), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 2, 0), Content = Icons.Make(a.Icon, 15, Ui.Res("Text")), IsEnabled = act != null, ToolTip = a.Label + (a.Keys != null ? " (" + a.Keys + ")" : ""), Tag = a.Id };
                    AutomationProperties.SetName(b, a.Label);
                    b.Click += (s, e) => later(act);
                    row.Children.Add(b);
                }
                m.Items.Add(Bare(row, "top-row"));
                m.Items.Add(new Separator());
            }
            bool lastSep = true;
            foreach (var a in items)
            {
                if (a.Top) continue;
                if (a.Separator) { if (!lastSep) m.Items.Add(new Separator()); lastSep = true; continue; }
                lastSep = false;
                if (a.Id == "tags" && a.Children != null)
                {
                    var row = new DockPanel { Margin = new Thickness(10, 4, 10, 4) };
                    var lab = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var ti = Icons.Make("tag", 12, Ui.Res("Muted")); ti.Margin = new Thickness(0, 0, 10, 0); ti.Width = 16; lab.Children.Add(ti);
                    lab.Children.Add(new TextBlock { Text = "Tags", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
                    DockPanel.SetDock(lab, Dock.Left); row.Children.Add(lab);
                    var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                    foreach (var ch in a.Children)
                    {
                        var act = ch.Run; var color = ch.Id.Substring(4);
                        var dot = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = TagColors.Brush(color), BorderThickness = new Thickness(ch.Checked ? 2 : 0), BorderBrush = Ui.Res("Text") };
                        var b = new Button { Style = Ui.St("Flat"), Padding = new Thickness(4), Margin = new Thickness(1, 0, 1, 0), Content = dot, ToolTip = (ch.Checked ? "Remove the tag " : "Tag ") + ch.Label, Tag = ch.Id };
                        AutomationProperties.SetName(b, (ch.Checked ? "Remove tag " : "Tag ") + ch.Label);
                        b.Click += (s, e) => later(act);
                        dots.Children.Add(b);
                    }
                    row.Children.Add(dots);
                    m.Items.Add(Bare(row, "tags"));
                    continue;
                }
                var mi = Item(a.Label, a.Icon, a.Checked, a.Keys, a.Run != null, a.Run ?? (() => { }));
                mi.Tag = a.Id;
                m.Items.Add(mi);
            }
            if (full != null)
            {
                if (!lastSep) m.Items.Add(new Separator());
                var more = Item("Show more options", "ellipsis", false, "Shift+F10", true, () => { ShellMenu.NextAt = compactAt; Dispatcher.BeginInvoke(full, DispatcherPriority.Input); });
                more.Tag = "more"; more.ToolTip = "Windows' full right-click menu (Open with, Send to, 7-Zip, Git, antivirus ...) with Hallow's own items";
                m.Items.Add(more);
            }
            else if (m.Items.Count > 0 && m.Items[m.Items.Count - 1] is Separator) m.Items.RemoveAt(m.Items.Count - 1);
            return m;
        }
        // a row that isn't a menu item itself (no highlight; its buttons take the clicks)
        static MenuItem Bare(FrameworkElement content, string tag)
        {
            var tpl = new ControlTemplate(typeof(MenuItem));
            var f = new FrameworkElementFactory(typeof(ContentPresenter)); f.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            tpl.VisualTree = f;
            return new MenuItem { Header = content, Template = tpl, Focusable = false, Tag = tag };
        }

        // ================================================================ search inside files
        // the filter box gets "content:" with the caret after it (Enter searches inside the files under this folder)
        public void SearchInsideFiles(Pane p)
        {
            if (p == null || !p.InRealFolder) { c.Flash("magnifying-glass", "Open a folder on a drive to search inside its files.", 3); return; }
            var t = p.FilterBox.Text ?? "";
            if (!ContentQuery.Is(t)) p.FilterBox.Text = ContentQuery.Key + t.Trim();
            p.FilterBox.Focus(); p.FilterBox.CaretIndex = p.FilterBox.Text.Length;
        }
    }
}
