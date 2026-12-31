// Hallow Files 1.14 tests: the new look (Graphite) - neutral colours, readable text, and a toolbar that fits the smallest window.
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static void New114()
        {
            var keep = Look.IsLight;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current); var tag = "1.14 look, " + (light ? "light" : "dark") + ": ";
                Func<string, Color> col = k => ((SolidColorBrush)Ui.Res(k)).Color;
                var tinted = new[] { "Bg", "Panel", "PanelHi", "Line", "BarLine", "Text", "Muted", "Ghosted" }.Where(k => { var x = col(k); return x.R > x.G + 2; }).ToList();
                Ok(tinted.Count == 0, tag + "no purple in the greys " + string.Join(", ", tinted));
                Func<Color, string> hex = x => "#" + x.R.ToString("X2") + x.G.ToString("X2") + x.B.ToString("X2");
                var low = new[] { "Bg", "Panel", "PanelHi" }.SelectMany(b => new[] { "Text", "Muted", "Ghosted" }.Select(t => new { b, t, r = Look.Contrast(hex(col(t)), hex(col(b))) })).Where(x => x.r < 4.5).Select(x => x.t + " on " + x.b + " " + x.r.ToString("0.0")).ToList();
                Ok(low.Count == 0, tag + "text is at least 4.5:1 " + string.Join(", ", low));
                var c = new Controller(false, new FakeFileOps()); var w = new MainWindow(c, null); double left = 0, right = 0, caret = -1, hintAt = -9; int tabs = 0; Brush open = null;
                Snap.Save(w, Path.Combine(Dir, "look114-" + (light ? "light" : "dark") + ".png"), w.MinWidth, w.MinHeight, v =>
                {
                    var groups = Find114<StackPanel>(v).Where(x => x.Orientation == Orientation.Horizontal && x.Children.OfType<Button>().Count() >= 2 && x.Children.OfType<Button>().Any(b => (b.ToolTip as string ?? "").StartsWith("Settings") || (b.ToolTip as string ?? "").StartsWith("New folder"))).ToList();
                    if (groups.Count == 2) { left = groups[0].TranslatePoint(new Point(groups[0].ActualWidth, 0), (UIElement)v).X; right = groups[1].TranslatePoint(new Point(0, 0), (UIElement)v).X; }
                    // 1.14.1: the cursor sits in front of the hint, not on it
                    var fb = w.Panes[0].FilterBox; var fh = Find114<TextBlock>((DependencyObject)fb.Parent).First(x => x.Text == "Filter / search");
                    caret = fb.TranslatePoint(new Point(fb.GetRectFromCharacterIndex(0).X, 0), (UIElement)v).X; hintAt = fh.TranslatePoint(new Point(0, 0), (UIElement)v).X;
                    tabs = w.Panes[0].Tabs.Count; open = w.Panes[0].Active.Header.Background;
                });
                Ok(left > 200 && right > left, tag + "the toolbar's two sides don't touch at the smallest window (" + Math.Round(left) + " / " + Math.Round(right) + ")");
                Ok(Math.Abs(caret - hintAt) <= 1, tag + "1.14.1: the filter box's cursor is in front of its hint (" + caret + " / " + hintAt + ")");
                Ok(tabs == 1 && open == Ui.Res("PanelHi"), tag + "the open folder tab is filled");
                w.Close();
            }
            Look.IsLight = keep; Program.LoadTheme(Application.Current);
        }
        static System.Collections.Generic.IEnumerable<T> Find114<T>(DependencyObject d) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var ch = VisualTreeHelper.GetChild(d, i); var t = ch as T; if (t != null) yield return t; foreach (var x in Find114<T>(ch)) yield return x; }
        }
    }
}
