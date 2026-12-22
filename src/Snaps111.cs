// Hallow Files 1.11 - "--snap <folder> --only v111": the compact right-click menu (a file, a folder's background, inside a zip),
// a zip you can change (its bar with Add files...), search-inside-files results with a hit's tooltip, and Settings with the two new
// switches - dark and light, normal and narrow. Made-up folders only: nothing is read from disk, nothing is changed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowFiles
{
    public static partial class Snaps
    {
        public static void V111(Application app, string dir)
        {
            Places.FakeSource = FakePlaces;
            ZipPath.FakeFile = p => string.Equals(p, Zip, StringComparison.OrdinalIgnoreCase);
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var od = Path.Combine(dir, light ? "light" : "dark");
                foreach (var wide in new[] { true, false })
                {
                    var tag = wide ? "normal" : "narrow"; double W = wide ? 1280 : 640, H = wide ? 800 : 560;
                    var c = Seeded();
                    // a file's short menu, over the window, where the right-click was
                    var w = Window(c, Docs, false, false, "details"); Fill(w.Panes[0], Projects());
                    var readme = Select(w.Panes[0], "README.md");
                    var m = w.MakeCompactMenu(w.CompactItems(w.Panes[0], new List<FileEntry> { readme }), () => { });
                    WithMenu(w, m, wide ? 380 : 250, wide ? 210 : 150, Path.Combine(od, "menu-file-" + tag + ".png"), W, H);
                    w.ClosingForQuit = true; w.Close();
                    // the folder background's
                    w = Window(c, Docs, false, false, "details"); Fill(w.Panes[0], Projects());
                    m = w.MakeCompactMenu(w.CompactItems(w.Panes[0], new List<FileEntry>()), () => { });
                    WithMenu(w, m, wide ? 520 : 300, wide ? 300 : 200, Path.Combine(od, "menu-background-" + tag + ".png"), W, H);
                    w.ClosingForQuit = true; w.Close();
                    // inside a zip: its bar (Add files...) and an entry's menu (Copy, Rename, Delete from the zip; no Show more options)
                    w = Window(c, Zip, false, false, "details"); Fill(w.Panes[0], ZipEntries());
                    Snap.Save(w, Path.Combine(od, "zip-writable-" + tag + ".png"), W, H);
                    var cl = Select(w.Panes[0], "CHANGELOG.md");
                    m = w.MakeCompactMenu(w.CompactItems(w.Panes[0], new List<FileEntry> { cl }), null);
                    WithMenu(w, m, wide ? 400 : 260, 250, Path.Combine(od, "menu-zip-" + tag + ".png"), W, H);
                    w.ClosingForQuit = true; w.Close();
                    // search inside files: results with the folder they're in, the status line, a hit's tooltip
                    w = Window(c, Docs, false, false, "details");
                    w.Panes[0].SearchAt(Docs, "content:invoice 2026");
                    Fill(w.Panes[0], ContentHits());
                    var mm = w.Panes[0].Active.Model; mm.SearchVia = "grep"; mm.SearchNote = new ContentStats { Read = 1204, Binary = 37, TooBig = 2, Cloud = 5 }.Note(); w.Panes[0].UpdateStatus();
                    Snap.Save(w, Path.Combine(od, "search-contents-" + tag + ".png"), W, H);
                    var hit = mm.View.Items.First(e => e.Name == "invoices.md");
                    var tip = TipLook(hit.Tip);
                    var host = new Grid(); var page = w.Content as UIElement; w.Content = null; host.Children.Add(page);
                    tip.HorizontalAlignment = HorizontalAlignment.Left; tip.VerticalAlignment = VerticalAlignment.Top; tip.Margin = new Thickness(wide ? 420 : 250, 190, 0, 0); tip.MaxWidth = wide ? 520 : 360;
                    host.Children.Add(tip);
                    var tw = new Window { Content = host, Background = w.Background, Foreground = w.Foreground, FontFamily = w.FontFamily, FontSize = w.FontSize };
                    Snap.Save(tw, Path.Combine(od, "search-contents-tooltip-" + tag + ".png"), W, H);
                    host.Children.Clear(); tw.Content = null; w.Content = page;
                    w.ClosingForQuit = true; w.Close();
                    // Settings > General (the short menu and Windows Search switches)
                    var sw = c.OpenSettings(null, "general");
                    Snap.Save(sw, Path.Combine(od, "settings-general-" + tag + ".png"), wide ? 860 : 640, 0);
                    sw.Close();
                }
            }
            ZipPath.FakeFile = null;
            Console.WriteLine("1.11 snapshots in " + dir);
        }
        // the menu as the theme draws it (a ContextMenu itself can't sit in a window's tree), over the window at x, y
        static void WithMenu(MainWindow w, ContextMenu m, double x, double y, string path, double W, double H)
        {
            var items = m.Items.Cast<object>().ToList(); m.Items.Clear();
            var ic = new ItemsControl(); foreach (var it in items) ic.Items.Add(it);
            var frame = (Border)m.Template.LoadContent(); frame.Child = ic;
            frame.MinWidth = m.MinWidth; frame.MaxWidth = m.MaxWidth;
            frame.HorizontalAlignment = HorizontalAlignment.Left; frame.VerticalAlignment = VerticalAlignment.Top; frame.Margin = new Thickness(x, y, 0, 0);
            frame.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35 };
            TextElementSet(frame, w);
            var host = new Grid(); var page = w.Content as UIElement; w.Content = null; host.Children.Add(page); host.Children.Add(frame);
            var tw = new Window { Content = host, Background = w.Background, Foreground = w.Foreground, FontFamily = w.FontFamily, FontSize = w.FontSize };
            Snap.Save(tw, path, W, H);
            host.Children.Clear(); tw.Content = null; w.Content = page; tw.Close();
        }
        static void TextElementSet(FrameworkElement f, Window w) { System.Windows.Documents.TextElement.SetForeground(f, Ui.Res("Text")); }
        static List<FileEntry> ContentHits()
        {
            var f = Docs; var l = new List<FileEntry>();
            Action<string, string, long, double, string> x = (folder, n, size, days, line) => { var e = F(folder == "" ? f : f + "\\" + folder, n, size, days); e.RelFolder = folder; e.Snippet = line; l.Add(e); };
            x("", "invoices.md", 4120, 0.3, "Invoice 1182 for the 2026 hosting, paid 3 March");
            x("docs", "billing.txt", 920, 2, "Invoice numbers restart every year (2026 starts at 1100).");
            x(@"docs\2026", "march.csv", 18211, 9, "1182,2026-03-03,Invoice,hosting,48.00");
            x(@"tools", "make-invoice.ps1", 2210, 21, "$year = 2026  # invoice year");
            x(@"src", "Billing.cs", 14822, 40, "// the invoice for 2026 is built from these rows");
            return l;
        }
    }
}
