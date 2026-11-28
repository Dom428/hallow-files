// Hallow Files - "--snap <folder>": every main view drawn to PNGs in dark and light, at 1280 and 900 px wide, from made-up
// folders and files only (no disk is listed, nothing is saved, no registry / pipe / shell call). Thumbnails are generated pictures.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowFiles
{
    public static class Snaps
    {
        static readonly DateTime T0 = new DateTime(2026, 11, 27, 14, 30, 0);
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            Places.FakeSource = FakePlaces;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                foreach (var wide in new[] { 1280, 900 })
                {
                    double h = wide == 1280 ? 800 : 640; var tag = look + "-" + wide;
                    var c = Seeded();
                    // single pane, details
                    var w = Window(c, Docs, false, false, "details");
                    Fill(w.Panes[0], Projects()); Select(w.Panes[0], "README.md");
                    Snap.Save(w, Path.Combine(dir, "details-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // icons view with thumbnails
                    w = Window(c, Pics, false, false, "icons");
                    Fill(w.Panes[0], Photos()); Select(w.Panes[0], "Sunset over the bay.jpg");
                    Snap.Save(w, Path.Combine(dir, "icons-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // dual pane
                    w = Window(c, Docs, true, false, "details");
                    Fill(w.Panes[0], Projects()); Fill(w.Panes[1], Photos().Take(14).ToList()); Select(w.Panes[0], "build.ps1", "src");
                    Snap.Save(w, Path.Combine(dir, "dual-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // preview: text, then image
                    w = Window(c, Docs, false, true, "details");
                    Fill(w.Panes[0], Projects()); var readme = Select(w.Panes[0], "README.md");
                    w.Preview.ShowFake(readme, null, "# Hallow Files\n\nA faster file manager for Windows 11.\n\n- Tabs and dual pane (F4)\n- The real shell right-click menu\n- Bulk rename with preview and undo\n\n```powershell\n.\\build.ps1 -Tests\ntests\\FilesTests.exe\n```\n");
                    Snap.Save(w, Path.Combine(dir, "preview-text-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    w = Window(c, Pics, false, true, "details");
                    var ph = Photos(); Fill(w.Panes[0], ph); var pic = Select(w.Panes[0], "Sunset over the bay.jpg");
                    w.Preview.ShowFake(pic, Picture(0, 640, 420), null);
                    Snap.Save(w, Path.Combine(dir, "preview-image-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // progress panel (a copy and a folder size running)
                    w = Window(c, Docs, false, false, "details");
                    Fill(w.Panes[0], Projects());
                    var op = new Operation { Title = "Copying 248 items to Backup", ItemsTotal = 248, ItemsDone = 97, Total = 1000, Done = 412, CurrentName = "IMG_2041.jpg" };
                    lock (c.Ops.Running) c.Ops.Running.Add(op);
                    c.Jobs.Add(new SizeJob { Name = "Games", Bytes = 412L * 1024 * 1024 * 1024 });
                    w.Progress.Refresh();
                    Snap.Save(w, Path.Combine(dir, "progress-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    lock (c.Ops.Running) c.Ops.Running.Clear(); c.Jobs.Clear();
                    // home
                    w = Window(c, null, false, false, "details");
                    Snap.Save(w, Path.Combine(dir, "home-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                }
                {
                    var c = Seeded();
                    var items = Photos().Where(e => !e.IsDir).Take(9).ToList();
                    var dlg = new BulkRenameWindow(c, items, null);
                    dlg.Preset("IMG_", "Lisbon ", true, "{name} - {n}");
                    Snap.Save(dlg, Path.Combine(dir, "bulk-rename-" + look + ".png"), 860, 640); dlg.Close();
                    var sw = c.OpenSettings(null, "default");
                    Snap.Save(sw, Path.Combine(dir, "settings-default-fm-" + look + ".png"), 860, 760); sw.Go("general");
                    Snap.Save(sw, Path.Combine(dir, "settings-general-" + look + ".png"), 860, 760); sw.Close();
                }
            }
            Console.WriteLine("Snapshots in " + dir);
        }

        const string Docs = @"C:\Users\you\Documents\Projects\hallow-files", Pics = @"C:\Users\you\Pictures\Lisbon 2026";
        static Controller Seeded()
        {
            var c = new Controller(true, null);
            c.S.Pins = new List<string> { @"C:\Users\you\Desktop", @"C:\Users\you\Downloads", @"C:\Users\you\Documents\Projects", @"C:\Users\you\Pictures\Lisbon 2026", @"D:\Games" };
            c.S.Recent = new List<string> { Docs, Pics, @"C:\Users\you\Downloads", @"D:\Games\Steam\steamapps", @"C:\Users\you\Hallow Captures\2026-11", @"\\nas\media\Films" };
            return c;
        }
        static MainWindow Window(Controller c, string path, bool dual, bool preview, string view)
        {
            var ws = new WindowState { Dual = dual, Preview = preview };
            ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = path, View = view }, new TabState { Path = @"C:\Users\you\Downloads" }, new TabState { Path = null } } });
            if (dual) ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = Pics, View = "details" } } });
            var w = new MainWindow(c, ws);
            return w;
        }
        static void Fill(Pane p, List<FileEntry> entries) { if (p.Active.Model != null) { p.Active.Model.LoadFake(entries); p.UpdateStatus(); } }
        static FileEntry Select(Pane p, params string[] names)
        {
            FileEntry first = null;
            foreach (var e in p.Active.Model.View.Items) if (names.Contains(e.Name)) { p.List.SelectedItems.Add(e); if (first == null) first = e; }
            return first;
        }

        static List<Place> FakePlaces()
        {
            return new List<Place> {
                new Place { Name = "Home", Icon = "house", Group = "home" },
                new Place { Name = "Desktop", Path = @"C:\Users\you\Desktop", Icon = "desktop", Group = "folders" },
                new Place { Name = "Downloads", Path = @"C:\Users\you\Downloads", Icon = "download", Group = "folders" },
                new Place { Name = "Documents", Path = @"C:\Users\you\Documents", Icon = "file-lines", Group = "folders" },
                new Place { Name = "Pictures", Path = @"C:\Users\you\Pictures", Icon = "image", Group = "folders" },
                new Place { Name = "Music", Path = @"C:\Users\you\Music", Icon = "music", Group = "folders" },
                new Place { Name = "Videos", Path = @"C:\Users\you\Videos", Icon = "film", Group = "folders" },
                new Place { Name = "Hallow Captures", Path = @"C:\Users\you\Hallow Captures", Icon = "image", Group = "folders" },
                new Place { Name = "OneDrive", Path = @"C:\Users\you\OneDrive", Icon = "cloud", Group = "folders" },
                new Place { Name = "C:", Path = @"C:\", Icon = "hard-drive", Group = "drives", Free = 412L << 30, Total = 931L << 30 },
                new Place { Name = "D:", Path = @"D:\", Icon = "hard-drive", Group = "drives", Free = 96L << 30, Total = 1863L << 30 },
                new Place { Name = "media", Path = @"\\nas\media", Icon = "network-wired", Group = "network" } };
        }

        // ---- made-up folders
        static long Ft(double daysAgo) { return T0.AddDays(-daysAgo).ToUniversalTime().ToFileTimeUtc(); }
        static FileEntry F(string folder, string name, long size, double days) { var e = new FileEntry(folder, name, Native.AttrArchive, size, Ft(days)); e.Icon = TypeIcon(e, 16); return e; }
        static FileEntry D(string folder, string name, double days, long folderSize) { var e = new FileEntry(folder, name, Native.AttrDirectory, 0, Ft(days)); e.Icon = TypeIcon(e, 16); e.Thumb = TypeIcon(e, 76); if (folderSize >= 0) e.FolderSize = folderSize; return e; }
        static List<FileEntry> Projects()
        {
            var f = Docs;
            var l = new List<FileEntry> { D(f, "src", 0.2, -1), D(f, "tests", 0.3, -1), D(f, "package", 1.5, -1), D(f, "tools", 6, -1), D(f, "docs", 12, -1), D(f, ".git", 0.1, -1) };
            l[5].Attr |= Native.AttrHidden;
            l.Add(F(f, "README.md", 14822, 0.1)); l.Add(F(f, "ROADMAP.md", 3120, 0.4)); l.Add(F(f, "build.ps1", 2210, 0.5)); l.Add(F(f, "HallowFiles.exe", 512 * 1024 + 4231, 0.05));
            l.Add(F(f, "FontAwesome-LICENSE.txt", 7427, 40)); l.Add(F(f, ".gitignore", 96, 3)); l.Add(F(f, "notes 2.txt", 920, 9)); l.Add(F(f, "notes 10.txt", 1820, 8)); l.Add(F(f, "notes 1.txt", 410, 10));
            l.Add(F(f, "design.pdf", 2100000 / 1, 21)); l.Add(F(f, "screenshot.png", 812331, 2)); l.Add(F(f, "release-1.0.zip", 1240000, 0.04)); l.Add(F(f, "settings.json", 1290, 1));
            l.Add(F(f, "demo.mp4", 48211000, 5));
            return l;
        }
        static List<FileEntry> Photos()
        {
            var f = Pics; var l = new List<FileEntry> { D(f, "Edited", 2, -1), D(f, "Videos", 3, -1) };
            string[] names = { "Sunset over the bay.jpg", "IMG_2041.jpg", "IMG_2042.jpg", "IMG_2043.jpg", "IMG_2050.jpg", "IMG_2051.jpg", "IMG_2060.jpg", "IMG_2061.jpg", "IMG_2075.jpg", "IMG_2102.jpg", "Tram 28.jpg", "Alfama at night.jpg", "Pasteis.jpg", "Panorama.png", "IMG_2110.jpg", "IMG_2111.jpg", "map.pdf", "clip.mp4" };
            for (int i = 0; i < names.Length; i++)
            {
                var e = F(f, names[i], 2400000 + i * 131071, 4 - i * 0.1);
                if (e.Ext == ".jpg" || e.Ext == ".png") e.Thumb = Picture(i, 160, 120); else e.Thumb = TypeIcon(e, 76);
                l.Add(e);
            }
            return l;
        }
        // a generated "photo": sky gradient, a sun, hills (different per seed)
        public static BitmapSource Picture(int seed, int w, int h)
        {
            var rnd = new Random(seed * 7919 + 3);
            Func<byte> b = () => (byte)rnd.Next(40, 230);
            var top = Color.FromRgb(b(), b(), (byte)rnd.Next(150, 255)); var bottom = Color.FromRgb((byte)rnd.Next(200, 255), b(), b());
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(top, bottom, 90), null, new Rect(0, 0, w, h));
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(230, 255, 236, 170)), null, new Point(w * (0.25 + rnd.NextDouble() * 0.5), h * (0.25 + rnd.NextDouble() * 0.2)), h * 0.1, h * 0.1);
                for (int k = 0; k < 3; k++)
                {
                    var g = new StreamGeometry();
                    using (var gc = g.Open())
                    {
                        double y0 = h * (0.55 + k * 0.12); gc.BeginFigure(new Point(0, h), true, true); gc.LineTo(new Point(0, y0), true, false);
                        for (int x = 1; x <= 8; x++) gc.LineTo(new Point(w * x / 8.0, y0 + (rnd.NextDouble() - 0.5) * h * 0.18), true, false);
                        gc.LineTo(new Point(w, h), true, false);
                    }
                    var shade = (byte)(60 - k * 18);
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(220, (byte)(shade + 20), (byte)(shade + 40 + k * 10), (byte)(shade + 30))), null, g);
                }
            }
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); bmp.Render(dv); bmp.Freeze(); return bmp;
        }
        // the type icons drawn for --snap (the real app shows Windows' own icons)
        static ImageSource TypeIcon(FileEntry e, int size)
        {
            string icon = "file", col = "#9A93AB";
            if (e.IsDir) { icon = "folder"; col = "#E8B84A"; }
            else switch (e.Ext)
                {
                    case ".jpg": case ".png": icon = "image"; col = "#5BB8F0"; break;
                    case ".mp4": icon = "film"; col = "#B07CF0"; break;
                    case ".zip": icon = "file-zipper"; col = "#E8B84A"; break;
                    case ".md": case ".txt": case ".json": case ".pdf": icon = "file-lines"; col = e.Ext == ".pdf" ? "#E0565F" : "#9AA7C0"; break;
                    case ".ps1": case ".cs": icon = "code"; col = "#5BC8A0"; break;
                    case ".exe": icon = "window-maximize"; col = "#F590B8"; break;
                }
            var br = new SolidColorBrush((Color)ColorConverter.ConvertFromString(col)); br.Freeze();
            var di = new DrawingImage(new GeometryDrawing(br, null, Icons.Get(icon))); di.Freeze(); return di;
        }
    }
}
