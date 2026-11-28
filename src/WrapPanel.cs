// Hallow Files - a virtualizing wrap panel for the icons view: only the tiles on screen (plus a row above and below) exist,
// so a 100,000-file folder scrolls as smoothly as a 10-file one. Fixed tile size, vertical scrolling.
using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowFiles
{
    public class VirtualizingWrapPanel : VirtualizingPanel, IScrollInfo
    {
        public double ItemWidth = 124, ItemHeight = 138;
        Size extent = new Size(0, 0), viewport = new Size(0, 0); Point offset; readonly TranslateTransform trans = new TranslateTransform();
        public VirtualizingWrapPanel() { RenderTransform = trans; }

        int ItemCount { get { var o = ItemsControl.GetItemsOwner(this); return o == null ? 0 : o.Items.Count; } }
        public int Columns(double width) { return Math.Max(1, (int)Math.Floor((double.IsInfinity(width) ? 1200 : width) / ItemWidth)); }
        public int PerRow { get { return Columns(viewport.Width); } }

        protected override Size MeasureOverride(Size available)
        {
            int count = ItemCount, per = Columns(available.Width);
            double h = double.IsInfinity(available.Height) ? 800 : available.Height;
            int rows = (count + per - 1) / per;
            var newExtent = new Size(per * ItemWidth, rows * ItemHeight); var newView = new Size(double.IsInfinity(available.Width) ? per * ItemWidth : available.Width, h);
            if (newExtent != extent || newView != viewport) { extent = newExtent; viewport = newView; ClampOffset(); if (ScrollOwner != null) ScrollOwner.InvalidateScrollInfo(); }
            int first = Math.Max(0, (int)Math.Floor(offset.Y / ItemHeight) - 1) * per;
            int last = Math.Min(count - 1, ((int)Math.Ceiling((offset.Y + h) / ItemHeight) + 1) * per - 1);
            var children = InternalChildren; var gen = ItemContainerGenerator;
            if (count > 0 && last >= first && gen != null)
            {
                var start = gen.GeneratorPositionFromIndex(first);
                int ci = start.Offset == 0 ? start.Index : start.Index + 1;
                using (gen.StartAt(start, GeneratorDirection.Forward, true))
                {
                    for (int i = first; i <= last; i++, ci++)
                    {
                        bool fresh; var child = gen.GenerateNext(out fresh) as UIElement; if (child == null) break;
                        if (fresh)
                        {
                            if (ci >= children.Count) AddInternalChild(child); else InsertInternalChild(ci, child);
                            gen.PrepareItemContainer(child);
                        }
                        child.Measure(new Size(ItemWidth, ItemHeight));
                    }
                }
            }
            Cleanup(first, last);
            return new Size(double.IsInfinity(available.Width) ? extent.Width : available.Width, h);
        }
        void Cleanup(int first, int last)
        {
            var children = InternalChildren; var gen = ItemContainerGenerator; if (gen == null) return;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                var pos = new GeneratorPosition(i, 0); int idx = gen.IndexFromGeneratorPosition(pos);
                if (idx < first || idx > last) { gen.Remove(pos, 1); RemoveInternalChildRange(i, 1); }
            }
        }
        protected override Size ArrangeOverride(Size final)
        {
            var gen = ItemContainerGenerator; int per = Columns(final.Width);
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                int idx = gen.IndexFromGeneratorPosition(new GeneratorPosition(i, 0)); if (idx < 0) continue;
                InternalChildren[i].Arrange(new Rect((idx % per) * ItemWidth, (idx / per) * ItemHeight, ItemWidth, ItemHeight));
            }
            trans.Y = -offset.Y;
            return final;
        }
        protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
        {
            switch (args.Action)
            {
                case NotifyCollectionChangedAction.Remove: case NotifyCollectionChangedAction.Replace: case NotifyCollectionChangedAction.Move:
                    if (args.ItemUICount > 0) RemoveInternalChildRange(args.Position.Index, args.ItemUICount); break;
                case NotifyCollectionChangedAction.Reset: offset.Y = Math.Min(offset.Y, Math.Max(0, extent.Height - viewport.Height)); break;
            }
            base.OnItemsChanged(sender, args);
        }
        protected override void BringIndexIntoView(int index)
        {
            int per = PerRow; double top = (index / per) * ItemHeight;
            if (top < offset.Y) SetVerticalOffset(top);
            else if (top + ItemHeight > offset.Y + viewport.Height) SetVerticalOffset(top + ItemHeight - viewport.Height);
        }
        public void ScrollToIndex(int index) { BringIndexIntoView(index); }
        void ClampOffset() { offset.Y = Math.Max(0, Math.Min(offset.Y, extent.Height - viewport.Height)); if (double.IsNaN(offset.Y)) offset.Y = 0; }

        // ---- IScrollInfo (vertical only)
        public bool CanHorizontallyScroll { get; set; }
        public bool CanVerticallyScroll { get; set; }
        public double ExtentWidth { get { return extent.Width; } }
        public double ExtentHeight { get { return extent.Height; } }
        public double ViewportWidth { get { return viewport.Width; } }
        public double ViewportHeight { get { return viewport.Height; } }
        public double HorizontalOffset { get { return 0; } }
        public double VerticalOffset { get { return offset.Y; } }
        public ScrollViewer ScrollOwner { get; set; }
        public void LineUp() { SetVerticalOffset(offset.Y - 40); }
        public void LineDown() { SetVerticalOffset(offset.Y + 40); }
        public void PageUp() { SetVerticalOffset(offset.Y - viewport.Height); }
        public void PageDown() { SetVerticalOffset(offset.Y + viewport.Height); }
        public void MouseWheelUp() { SetVerticalOffset(offset.Y - ItemHeight * 0.75); }
        public void MouseWheelDown() { SetVerticalOffset(offset.Y + ItemHeight * 0.75); }
        public void LineLeft() { } public void LineRight() { } public void PageLeft() { } public void PageRight() { } public void MouseWheelLeft() { } public void MouseWheelRight() { }
        public void SetHorizontalOffset(double o) { }
        public void SetVerticalOffset(double o)
        {
            o = Math.Max(0, Math.Min(o, extent.Height - viewport.Height)); if (double.IsNaN(o)) o = 0;
            if (o == offset.Y) return;
            offset.Y = o; trans.Y = -o; if (ScrollOwner != null) ScrollOwner.InvalidateScrollInfo(); InvalidateMeasure();
        }
        public Rect MakeVisible(Visual visual, Rect rect)
        {
            for (int i = 0; i < InternalChildren.Count; i++)
                if (InternalChildren[i] == visual || InternalChildren[i].IsAncestorOf(visual))
                {
                    int idx = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0)); if (idx >= 0) BringIndexIntoView(idx);
                    break;
                }
            return rect;
        }
    }
}
