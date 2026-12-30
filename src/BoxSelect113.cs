// Hallow Files 1.13 - drag a box with the mouse to select files, like Explorer: start on empty space, or in the rows beside a name (the
// icon and the name itself still drag the file). Ctrl flips what's inside, Shift adds it, Esc puts the selection back. Near the top or
// bottom edge the list scrolls along. Only rows on screen exist, so in the details view the box is kept as "from this item to that
// item" and in the icons view as an area of the whole folder: what scrolled out of sight is counted the same as what's visible.
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public class BoxSelect
    {
        class Shape : Adorner
        {
            public Rect Box; public double Top; readonly BoxSelect o;
            public Shape(BoxSelect o) : base(o.list) { this.o = o; Focusable = false; }
            protected override void OnRender(DrawingContext d)
            {
                var c = Accent.Brush as SolidColorBrush; var col = c == null ? Colors.Gray : c.Color; var fill = new SolidColorBrush(Color.FromArgb(0x2E, col.R, col.G, col.B));
                d.PushClip(new RectangleGeometry(new Rect(0, Top, AdornedElement.RenderSize.Width, Math.Max(0, AdornedElement.RenderSize.Height - Top))));
                d.DrawRoundedRectangle(fill, new Pen(new SolidColorBrush(Color.FromArgb(0xC0, col.R, col.G, col.B)), 1), Box, 3, 3); d.Pop();
            }
        }
        readonly Pane p; readonly ListView list; readonly DispatcherTimer scroll; Shape shape; AdornerLayer layer; Window win;
        List<FileEntry> before = new List<FileEntry>(); HashSet<FileEntry> beforeSet; ModifierKeys mod; bool changed;
        Point last, startAt; bool icons; Point iconFrom;                     // icons: the start, measured in the whole folder
        FileEntry from; int fromIndex; double fromDy; double fromSlot;       // details: the start = an item, how far below its top, and its place (n = on item n, n + 0.5 = after it)
        public bool Active { get; private set; }
        public bool Quiet { get; private set; }     // the selection is being changed in one go: the pane looks once it's done

        public BoxSelect(Pane pane, ListView l) { p = pane; list = l; scroll = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(50) }; scroll.Tick += (s, e) => Tick(); }

        // ---- where a box may start: not on headers, scroll bars, buttons, a file's icon or name, or anything that's selected (that drags it)
        public bool CanStart(DependencyObject src, Point at)
        {
            if (src is TextBox) return false; var it = p.ItemAt(src);
            for (var d = src; d != null && d != list; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d is ScrollBar || d is GridViewColumnHeader || d is GridViewHeaderRowPresenter || d is TextBox || (it == null && d is ButtonBase)) return false;
            if (it == null) return true;
            return !list.SelectedItems.Contains(it) && !OnFile(src, it, at);
        }
        bool OnFile(DependencyObject src, FileEntry it, Point at)
        {
            if (src is Image) return true; var t = src as TextBlock; if (t == null || t.Text != it.DisplayName) return false;
            if (t.TextWrapping != TextWrapping.NoWrap) return true;
            // the name's text block is as wide as its column: only the letters count
            var ft = new FormattedText(t.Text, CultureInfo.CurrentUICulture, t.FlowDirection, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize, Brushes.Black);
            try { return list.TranslatePoint(at, t).X <= Math.Min(ft.WidthIncludingTrailingWhitespace, t.ActualWidth) + 4; } catch (InvalidOperationException) { return true; }
        }

        // was: what was selected before the mouse went down (Windows' list already selected the row under it)
        public void Start(Point at, List<FileEntry> was, ModifierKeys keys)
        {
            if (Active) End(false); before = was ?? new List<FileEntry>(); mod = keys & (ModifierKeys.Control | ModifierKeys.Shift); beforeSet = mod == ModifierKeys.None ? new HashSet<FileEntry>() : new HashSet<FileEntry>(before);
            var wrap = Pane.FindChild<VirtualizingWrapPanel>(list); icons = wrap != null; startAt = last = at; changed = false;
            if (icons) iconFrom = list.TranslatePoint(at, wrap);
            else { fromSlot = Slot(at.Y); fromIndex = (int)Math.Floor(fromSlot); if (fromIndex < 0) fromIndex = 0; from = fromIndex < list.Items.Count ? list.Items[fromIndex] as FileEntry : null; var r = p.RowFor(from); fromDy = r == null ? 0 : at.Y - Y(r); }
            Active = true; ((INotifyCollectionChanged)list.Items).CollectionChanged += Changed;
            layer = AdornerLayer.GetAdornerLayer(list); if (layer != null) { shape = new Shape(this); layer.Add(shape); shape.MouseMove += (s, e) => { if (e.LeftButton != MouseButtonState.Pressed) End(false); else Move(e.GetPosition(list)); }; shape.MouseLeftButtonUp += (s, e) => { e.Handled = true; End(false); }; shape.LostMouseCapture += (s, e) => End(false); }
            win = Window.GetWindow(list); if (win != null) win.PreviewKeyDown += Key;
            list.Focus(); Update();
        }
        public bool Grab() { return shape != null && Mouse.Capture(shape); }
        void Key(object s, KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape) End(true); e.Handled = true; }   // nothing else (Delete!) while the box is being drawn
        void Changed(object s, NotifyCollectionChangedEventArgs e) { changed = true; }
        public void Move(Point at)
        {
            if (!Active) return; last = at; Update();
            bool want = Speed() != 0; if (want != scroll.IsEnabled) { if (want) scroll.Start(); else scroll.Stop(); }
        }
        public void End(bool undo)
        {
            if (!Active) return; Active = false; scroll.Stop(); ((INotifyCollectionChanged)list.Items).CollectionChanged -= Changed; if (win != null) win.PreviewKeyDown -= Key;
            var s = shape; shape = null; if (s != null) { if (s.IsMouseCaptured) s.ReleaseMouseCapture(); if (layer != null) layer.Remove(s); }
            if (undo) { var all = new HashSet<FileEntry>(list.Items.OfType<FileEntry>()); Apply(new HashSet<FileEntry>(before.Where(all.Contains))); }
            from = null; before = new List<FileEntry>(); beforeSet = null;
        }

        // ---------------------------------------------------------------- scrolling along
        double Head { get { if (icons) return 0; var h = Pane.FindChild<GridViewHeaderRowPresenter>(list); return h == null || !h.IsVisible ? 0 : h.TranslatePoint(new Point(0, h.ActualHeight), list).Y; } }
        int Speed()
        {
            double up = Head + 12 - last.Y, down = last.Y - (list.ActualHeight - 12); if (up <= 0 && down <= 0) return 0;
            int n = 1 + (int)Math.Min(4, Math.Max(up, down) / 30); return up > 0 ? -n : n;
        }
        public void Tick()
        {
            int n = Active ? Speed() : 0; if (n == 0) { scroll.Stop(); return; } var sv = Pane.FindChild<ScrollViewer>(list); if (sv == null) return;
            for (int i = 0; i < Math.Abs(n); i++) if (n < 0) sv.LineUp(); else sv.LineDown();
            list.UpdateLayout(); Update();
        }

        // ---------------------------------------------------------------- what's inside
        double Y(FrameworkElement r) { return r.TranslatePoint(new Point(0, 0), list).Y; }
        IEnumerable<ListViewItem> Rows() { return Rows(list); }
        static IEnumerable<ListViewItem> Rows(DependencyObject d)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var ch = VisualTreeHelper.GetChild(d, i); var li = ch as ListViewItem; if (li != null) { if (li.IsVisible && li.DataContext is FileEntry) yield return li; continue; }
                foreach (var x in Rows(ch)) yield return x;
            }
        }
        // which item is at this height: n = item n, n + 0.5 = between n and the next one (or below the last)
        double Slot(double y)
        {
            y = Math.Max(Head + 1, Math.Min(y, list.ActualHeight - 1)); ListViewItem above = null, below = null; double aY = 0, bY = 0;
            foreach (var r in Rows())
            {
                double t = Y(r); if (y >= t && y < t + r.ActualHeight) return list.Items.IndexOf(r.DataContext);
                if (t <= y) { if (above == null || t > aY) { above = r; aY = t; } } else if (below == null || t < bY) { below = r; bY = t; }
            }
            if (above != null) return list.Items.IndexOf(above.DataContext) + 0.5; return below != null ? list.Items.IndexOf(below.DataContext) - 0.5 : -0.5;
        }
        void Update()
        {
            if (!Active) return; var inside = new HashSet<FileEntry>(); Rect box; double head = Head;
            if (icons)
            {
                var wrap = Pane.FindChild<VirtualizingWrapPanel>(list); if (wrap == null) { End(false); return; }
                var edge = new Point(Math.Max(0, Math.Min(last.X, list.ActualWidth)), Math.Max(0, Math.Min(last.Y, list.ActualHeight))); var a = new Rect(iconFrom, list.TranslatePoint(edge, wrap)); int per = wrap.PerRow; const double gap = 10;   // the tile's own margin doesn't count
                for (int row = Math.Max(0, (int)(a.Top / wrap.ItemHeight)); row <= (int)(a.Bottom / wrap.ItemHeight); row++)
                    for (int col = Math.Max(0, (int)(a.Left / wrap.ItemWidth)); col <= Math.Min(per - 1, (int)(a.Right / wrap.ItemWidth)); col++)
                    { int i = row * per + col; if (i < list.Items.Count && a.IntersectsWith(new Rect(col * wrap.ItemWidth + gap, row * wrap.ItemHeight + gap, wrap.ItemWidth - 2 * gap, wrap.ItemHeight - 2 * gap))) inside.Add((FileEntry)list.Items[i]); }
                box = new Rect(wrap.TranslatePoint(iconFrom, list), edge);
            }
            else
            {
                if (changed) { changed = false; double half = fromSlot - Math.Floor(fromSlot); int i = from == null ? -1 : list.Items.IndexOf(from); if (i < 0) { End(false); return; } fromSlot = fromSlot < 0 ? fromSlot : i + half; fromIndex = i; }   // the folder changed meanwhile
                double to = Slot(last.Y), lo = Math.Min(fromSlot, to), hi = Math.Max(fromSlot, to); var folded = Folded();
                for (int i = Math.Max(0, (int)Math.Ceiling(lo)); i <= Math.Min(list.Items.Count - 1, (int)Math.Floor(hi)); i++) { var e = (FileEntry)list.Items[i]; if (folded == null || !folded.Contains(e)) inside.Add(e); }
                var r = p.RowFor(from); double y0 = from == null ? startAt.Y : r != null && r.IsVisible ? Y(r) + fromDy : to >= fromSlot ? head - 20 : list.ActualHeight + 20;
                box = new Rect(new Point(startAt.X, y0), new Point(Math.Max(0, Math.Min(last.X, list.ActualWidth)), Math.Max(head, Math.Min(last.Y, list.ActualHeight))));
            }
            if (mod == ModifierKeys.None) Apply(inside);
            else { var want = new HashSet<FileEntry>(beforeSet); if ((mod & ModifierKeys.Control) != 0) want.SymmetricExceptWith(inside); else want.UnionWith(inside); Apply(want); }
            if (shape != null) { shape.Box = box; shape.Top = head; shape.InvalidateVisual(); }
        }
        // files in a folded date group can't be seen, so they're never picked up on the way
        HashSet<FileEntry> Folded()
        {
            if (!list.IsGrouping || list.Items.Groups == null) return null; HashSet<FileEntry> h = null;
            foreach (var g in list.Items.Groups.OfType<CollectionViewGroup>()) { var n = g.Name as GroupKey; if (n == null || n.Expanded) continue; if (h == null) h = new HashSet<FileEntry>(); foreach (var e in g.Items.OfType<FileEntry>()) h.Add(e); }
            return h;
        }
        void Apply(HashSet<FileEntry> want)
        {
            var now = list.SelectedItems.OfType<FileEntry>().ToList(); var had = new HashSet<FileEntry>(now); var off = now.Where(e => !want.Contains(e)).ToList(); var on = want.Where(e => !had.Contains(e)).ToList();
            if (off.Count == 0 && on.Count == 0) return; Quiet = true;
            try
            {
                if (want.Count == 0) list.SelectedItems.Clear(); else { foreach (var e in off) list.SelectedItems.Remove(e); foreach (var e in on) list.SelectedItems.Add(e); }
            }
            finally { Quiet = false; }
            p.SelectionDone();
        }
    }
}
