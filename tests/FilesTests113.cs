// Hallow Files 1.13 tests: dragging a box to select, in a window off screen. The mouse itself is never moved: the box gets its points directly.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static void Box113()
        {
            var d = Sub("v113 box"); for (int i = 0; i < 400; i++) File.WriteAllText(Path.Combine(d, "f" + i.ToString("000") + ".txt"), "x");
            var small = Sub("v113 box small"); foreach (var n in new[] { "a", "b", "c" }) File.WriteAllText(Path.Combine(small, n + ".txt"), "x");
            var c = new Controller(false, null); var w = TestWindow(c, d, true); var p = w.Panes[0]; p.SetSort("name", false); DoEvents(); var l = p.List; var b = p.Box;
            try
            {
                Func<string> sel = () => string.Join(",", l.Items.OfType<FileEntry>().Where(e => l.SelectedItems.Contains(e)).Select(e => e.Name.Substring(0, 4)));
                Func<int, double> mid = i => { var r = p.RowFor((FileEntry)l.Items[i]); return r.TranslatePoint(new Point(0, r.ActualHeight / 2), l).Y; };
                WaitFor(() => l.Items.Count == 400 && p.RowFor((FileEntry)l.Items[0]) != null, 8000);
                // where a box may start
                var row = p.RowFor((FileEntry)l.Items[2]); Func<Point, DependencyObject> hit = pt => { var h = VisualTreeHelper.HitTest(l, pt); return h == null ? null : h.VisualHit; }; var name = FindText113(row, "f002.txt"); var np = name.TranslatePoint(new Point(3, 6), l); var after = row.TranslatePoint(new Point(230, row.ActualHeight / 2), l);
                Ok(hit(np) == name && !b.CanStart(name, np), "1.13 box: dragging the name still drags the file"); Ok(b.CanStart(hit(after), after) && p.ItemAt(hit(after)) == l.Items[2], "1.13 box: right of the name, still in its column, it's a box (name " + (int)name.ActualWidth + " wide, over " + hit(after).GetType().Name + ")");
                Ok(!b.CanStart(FindImage113(row), np), "1.13 box: the icon drags the file"); var date = new Point(l.ActualWidth - 60, mid(2)); Ok(b.CanStart(hit(date), date), "1.13 box: so do the other columns' cells start a box");
                l.SelectedItem = l.Items[2]; Ok(!b.CanStart(hit(date), date), "1.13 box: a selected row is dragged, anywhere on it"); var hd = new Point(60, 8); Ok(!b.CanStart(hit(hd), hd), "1.13 box: not on the column headers");
                // plain, back again, Ctrl, Shift, Esc
                b.Start(new Point(500, mid(3)), p.Selected, ModifierKeys.None); b.Move(new Point(300, mid(6))); Ok(sel() == "f003,f004,f005,f006", "1.13 box: the rows it touches: " + sel()); b.Move(new Point(300, mid(4))); Ok(sel() == "f003,f004", "1.13 box: smaller again: " + sel()); b.Move(new Point(300, mid(1))); Ok(sel() == "f001,f002,f003", "1.13 box: and upwards: " + sel());
                var layer = AdornerLayer.GetAdornerLayer(l); Ok(layer != null && (layer.GetAdorners(l) ?? new Adorner[0]).Length == 1, "1.13 box: it's drawn"); var pic = Environment.GetEnvironmentVariable("HALLOW_TEST_PIC"); if (!string.IsNullOrEmpty(pic)) { b.Move(new Point(200, mid(8))); w.UpdateLayout(); DoEvents(); var root = (FrameworkElement)VisualTreeHelper.GetChild(w, 0); var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32); bmp.Render(root); var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp)); using (var fs = File.Create(pic)) enc.Save(fs); b.Move(new Point(300, mid(1))); } b.End(false); Ok(!b.Active && layer.GetAdorners(l) == null && p.Selected.Count == 3, "1.13 box: letting go keeps the selection, the drawing goes");
                b.Start(new Point(500, mid(3)), p.Selected, ModifierKeys.Control); b.Move(new Point(300, mid(5))); b.Move(new Point(300, mid(2))); Ok(sel() == "f001", "1.13 box + Ctrl: what was selected inside it is taken out: " + sel()); b.Move(new Point(300, mid(4))); Ok(sel() == "f001,f002,f004", "1.13 box + Ctrl: " + sel()); b.End(true); Ok(sel() == "f001,f002,f003", "1.13 box: Esc puts the old selection back: " + sel());
                b.Start(new Point(500, mid(7)), p.Selected, ModifierKeys.Shift); b.Move(new Point(300, mid(8))); b.End(false); Ok(sel() == "f001,f002,f003,f007,f008", "1.13 box + Shift: added: " + sel());
                // scrolling along: everything between counts, also what's out of sight, and back
                b.Start(new Point(500, mid(5)), null, ModifierKeys.None); b.Move(new Point(300, l.ActualHeight + 200)); var sw = Stopwatch.StartNew(); for (int i = 0; i < 40; i++) b.Tick(); long ms = sw.ElapsedMilliseconds; int far = p.Selected.Count; var idx = p.Selected.Select(e => l.Items.IndexOf(e)).OrderBy(x => x).ToList();
                Ok(far > 150 && idx[0] == 5 && idx.Last() == 5 + far - 1, "1.13 box: at the edge it scrolls and takes every row on the way (" + far + " in " + ms + " ms)");
                File.WriteAllText(Path.Combine(d, "a-new.txt"), "x"); WaitFor(() => l.Items.Count == 401, 8000); b.Move(new Point(300, l.ActualHeight / 2)); Ok(p.Selected.All(e => string.CompareOrdinal(e.Name, "f005") >= 0) && p.Selected.Any(e => e.Name == "f005.txt"), "1.13 box: a file that appears meanwhile doesn't move the start");
                b.Move(new Point(300, -200)); for (int i = 0; i < 60; i++) b.Tick(); Ok(sel().EndsWith("f004,f005") && p.Selected.Count == 7, "1.13 box: back to the top: " + sel()); b.End(false); File.Delete(Path.Combine(d, "a-new.txt")); WaitFor(() => l.Items.Count == 400, 8000);
                // icons
                p.SetView("icons"); WaitFor(() => l.ItemContainerGenerator.ContainerFromIndex(0) != null, 5000); DoEvents(); var wrap = Pane.FindChild<VirtualizingWrapPanel>(l); int per = wrap.PerRow;
                Func<int, Point> tile = i => wrap.TranslatePoint(new Point((i % per + 0.5) * wrap.ItemWidth, (i / per + 0.5) * wrap.ItemHeight), l);
                b.Start(tile(1), null, ModifierKeys.None); b.Move(tile(per + 2)); Ok(p.Selected.Select(e => l.Items.IndexOf(e)).OrderBy(x => x).SequenceEqual(new[] { 1, 2, per + 1, per + 2 }), "1.13 box, icons: a square of tiles: " + sel());
                b.Move(new Point(tile(2).X, l.ActualHeight + 100)); for (int i = 0; i < 30; i++) b.Tick(); var cols = p.Selected.Select(e => l.Items.IndexOf(e)).ToList(); Ok(cols.Count > 16 && cols.All(i => i % per == 1 || i % per == 2) && cols.Contains(1), "1.13 box, icons: scrolled along, only those two columns (" + cols.Count + ")"); b.End(false);
                var img = new Point(tile(0).X, 30); p.SetView("details"); DoEvents();
                // date groups: a folded group's files are never picked up
                for (int i = 0; i < 400; i++) File.SetLastWriteTime(Path.Combine(d, "f" + i.ToString("000") + ".txt"), i < 3 ? DateTime.Now : i < 6 ? DateTime.Now.AddDays(-400) : DateTime.Now.AddDays(-4000)); p.Refresh(); WaitFor(() => !p.Active.Model.Loading, 8000); p.SetSort("date", true); DoEvents();
                if (p.IsGrouped)
                {
                    var g = l.Items.Groups.OfType<System.Windows.Data.CollectionViewGroup>().ToList(); int first = g[0].ItemCount; ((GroupKey)g[1].Name).Expanded = false; DoEvents(); l.UpdateLayout(); var hidden = g[1].Items.OfType<FileEntry>().ToList();
                    b.Start(new Point(500, mid(0)), null, ModifierKeys.None); b.Move(new Point(300, l.ActualHeight - 40)); Ok(p.Selected.Count > first && !p.Selected.Any(hidden.Contains), "1.13 box, date groups: files in a folded group stay out (" + p.Selected.Count + " picked, " + hidden.Count + " folded)"); b.End(false); ((GroupKey)g[1].Name).Expanded = true;
                }
                else Ok(false, "1.13 box: the date groups test needs groups");
                // empty space below a short list
                p.Navigate(small); WaitFor(() => p.Active.Model != null && !p.Active.Model.Loading && l.Items.Count == 3, 8000); DoEvents(); p.SetSort("name", false); DoEvents(); l.UpdateLayout(); var low = new Point(400, l.ActualHeight - 60); Ok(b.CanStart(hit(low), low), "1.13 box: empty space starts one");
                b.Start(low, null, ModifierKeys.None); b.Move(new Point(200, l.ActualHeight - 100)); Ok(p.Selected.Count == 0, "1.13 box: over nothing selects nothing"); b.Move(new Point(200, mid(1))); Ok(p.Selected.Count == 2 && p.Selected.All(e => e.Name != "a.txt"), "1.13 box: up from below the list"); b.End(false);
            }
            finally { Close(w); }
        }
        static T FindV113<T>(DependencyObject d, Func<T, bool> ok) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var ch = VisualTreeHelper.GetChild(d, i); var t = ch as T; if (t != null && ok(t)) return t; var r = FindV113(ch, ok); if (r != null) return r; } return null; }
        static TextBlock FindText113(DependencyObject d, string s) { return FindV113<TextBlock>(d, t => t.Text == s); }
        static Image FindImage113(DependencyObject d) { return FindV113<Image>(d, t => true); }
    }
}
