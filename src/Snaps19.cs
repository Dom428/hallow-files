// Hallow Files 1.9 - "--snap <folder> --only v19": the "On Gloam" badges on a made-up Downloads folder (details, icons, dual pane, next
// to a Hallow Torrents badge), a badge's tooltip, and Settings > Gloam (not set up / connected / unreachable), dark and light, normal and
// narrow. Jellyfin's answers are made up here (JellyfinClient.FakeGet): no connection is opened, no key is used.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowFiles
{
    public static partial class Snaps
    {
        public static void V19(Application app, string dir)
        {
            Places.FakeSource = FakePlaces;
            DateGroups.Now = () => T0;
            JellyfinClient.FakeGet = FakeJellyfin19;
            TorrentLink.FakeReply = () => "ok {\"count\":1,\"torrents\":[{\"hash\":\"ab12\",\"name\":\"Tulsa.King.S04E09.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv\",\"savePath\":" + Family.Json(Dl) +
                ",\"state\":\"Downloading\",\"status\":\"downloading\",\"progress\":0.45,\"downBps\":3355443,\"upBps\":0,\"eta\":600,\"paused\":false,\"complete\":false}]}";
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var od = Path.Combine(dir, light ? "light" : "dark");
                foreach (var wide in new[] { true, false })
                {
                    var tag = wide ? "normal" : "narrow"; double W = wide ? 1280 : 640, H = wide ? 800 : 560;
                    var c = Seeded(); c.S.GloamOn = true; c.S.GloamServer = "http://192.168.1.20:8096"; c.S.GloamKey = "dpapi:made-up";
                    c.S.FoldersOnTop = FolderOrder.Always;
                    Func<string, bool, MainWindow> shot = (view, dual) =>
                    {
                        var w = Window(c, Dl, dual, false, view); w.Panes[0].SetView(view);
                        Fill(w.Panes[0], Downloads19()); w.Panes[0].SetSort("name", false);
                        if (dual) { Fill(w.Panes[1], Photos()); }
                        c.Torrents.Use(TorrentLink.Parse(TorrentLink.Query()));
                        c.Gloam.Refresh();
                        return w;
                    };
                    var w1 = shot("details", false); Select(w1.Panes[0], "Tulsa.King.S04E08.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv");
                    Snap.Save(w1, Path.Combine(od, "gloam-badges-" + tag + ".png"), W, H);
                    // a badge's tooltip, drawn under its row's name
                    var e = w1.Panes[0].Active.Model.Find("Ghostland.2018.1080p.BluRay.x265-RARBG");
                    var tip = TipLook(e.GloamTip);
                    var host = new Grid(); var page = w1.Content as UIElement; w1.Content = null; host.Children.Add(page);
                    tip.HorizontalAlignment = HorizontalAlignment.Left; tip.VerticalAlignment = VerticalAlignment.Top; tip.Margin = new Thickness(wide ? 470 : 300, 222, 0, 0);
                    host.Children.Add(tip);
                    var tw = new Window { Content = host, Background = w1.Background, Foreground = w1.Foreground, FontFamily = w1.FontFamily, FontSize = w1.FontSize };
                    Snap.Save(tw, Path.Combine(od, "gloam-tooltip-" + tag + ".png"), W, H);
                    host.Children.Clear(); tw.Content = null; w1.Content = page;
                    w1.ClosingForQuit = true; w1.Close();
                    var w2 = shot("icons", false);
                    Snap.Save(w2, Path.Combine(od, "gloam-icons-" + tag + ".png"), W, H); w2.ClosingForQuit = true; w2.Close();
                    var w3 = shot("details", true);
                    Snap.Save(w3, Path.Combine(od, "gloam-dual-" + tag + ".png"), W, H); w3.ClosingForQuit = true; w3.Close();
                    // Settings > Gloam: connected (after a pass), unreachable, and not set up yet
                    var w4 = shot("details", false);
                    var sw = c.OpenSettings(null, "gloam");
                    Snap.Save(sw, Path.Combine(od, "settings-gloam-" + tag + ".png"), wide ? 860 : 640, 0);
                    c.Gloam.Say("Can't reach the Jellyfin server (can't connect) - no badges for now. Last tried " + new DateTime(2026, 12, 5, 14, 2, 0).ToString("t", CultureInfo.CurrentCulture) + ".");
                    sw.Go("gloam");
                    Snap.Save(sw, Path.Combine(od, "settings-gloam-unreachable-" + tag + ".png"), wide ? 860 : 640, 0);
                    c.S.GloamOn = false; c.S.GloamServer = null; c.S.GloamKey = null; c.Gloam.Say(null); sw.Go("gloam");
                    Snap.Save(sw, Path.Combine(od, "settings-gloam-not-set-up-" + tag + ".png"), wide ? 860 : 640, 0);
                    sw.Close(); w4.ClosingForQuit = true; w4.Close();
                }
            }
            DateGroups.Now = () => DateTime.Now; JellyfinClient.FakeGet = null; TorrentLink.FakeReply = null;
            Console.WriteLine("1.9 snapshots in " + dir);
        }
        // a tooltip as the theme draws it (a ToolTip itself can't sit in a window's tree)
        static FrameworkElement TipLook(string text)
        {
            var st = (Style)Application.Current.FindResource(typeof(ToolTip));
            ControlTemplate tpl = null; Brush fg = null;
            foreach (var sb in st.Setters.OfType<Setter>()) { if (sb.Property == Control.TemplateProperty) tpl = (ControlTemplate)sb.Value; if (sb.Property == Control.ForegroundProperty) fg = sb.Value as Brush; }
            var root = (FrameworkElement)tpl.LoadContent();
            var cp = FindCp(root); if (cp != null) cp.Content = text;
            if (fg != null) System.Windows.Documents.TextElement.SetForeground(root, fg);
            return root;
        }
        static ContentPresenter FindCp(DependencyObject d)
        {
            var cp = d as ContentPresenter; if (cp != null) return cp;
            foreach (var ch in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) { var r = FindCp(ch); if (r != null) return r; }
            return null;
        }
        static List<FileEntry> Downloads19()
        {
            var f = Dl;
            return new List<FileEntry> {
                D(f, "Tulsa.King.S04.1080p.WEB.h264-ETHEL", 0.4, -1),
                F(f, "Tulsa.King.S04E08.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", 1310000000, 0.1),
                F(f, "Tulsa.King.S04E09.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", 610000000, 0.05),
                D(f, "The Tunnel (2011) [1080p] [BluRay] [5.1] [YTS.MX]", 2, -1),
                D(f, "Ghostland.2018.1080p.BluRay.x265-RARBG", 3, -1),
                F(f, "12.12.12.S01E04.720p.WEB.x264-GRP.mkv", 820000000, 4),
                D(f, "Georgie.and.Mandys.First.Marriage", 5, -1),
                F(f, "Made.Up.Film.2024.2160p.WEB-DL.DDP5.1.mkv", 9100000000, 6),
                F(f, "Night.Sky.S01E05.1080p.mkv", 1610000000, 7),
                D(f, "Lisbon photos", 8, -1), F(f, "invoice-1182.pdf", 48211, 9), F(f, "clip.mp4", 48211000, 10), F(f, "notes.txt", 920, 11) };
        }
        // a made-up Jellyfin library, answered the way Jellyfin's REST API answers (only the fields the badges read)
        static string FakeJellyfin19(string q)
        {
            if (q.StartsWith("/System/Info")) return "{\"ServerName\":\"Gloam\",\"Version\":\"10.11.0\"}";
            if (q.StartsWith("/Users")) return "[{\"Id\":\"u1\",\"Policy\":{\"IsAdministrator\":true,\"IsDisabled\":false}}]";
            Func<string, string> arg = k => { var m = Regex.Match(q, "[?&]" + k + "=([^&]*)"); return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : null; };
            Func<string, string, string, int, int, int, int, int, string> item = (id, name, type, year, s, e, w, h) =>
                "{\"Id\":\"" + id + "\",\"Name\":" + Family.Json(name) + ",\"Type\":\"" + type + "\"" + (year > 0 ? ",\"ProductionYear\":" + year : "") + (s >= 0 ? ",\"ParentIndexNumber\":" + s + ",\"IndexNumber\":" + e : "") +
                (w > 0 ? ",\"MediaSources\":[{\"MediaStreams\":[{\"Type\":\"Audio\"},{\"Type\":\"Video\",\"Width\":" + w + ",\"Height\":" + h + "}]}]" : "") + "}";
            var movies = new[] { item("m1", "The Tunnel", "Movie", 2011, -1, -1, 1920, 1080), item("m2", "Ghostland", "Movie", 2018, -1, -1, 1280, 720), item("m3", "Made Up Film", "Movie", 2024, -1, -1, 1920, 800) };
            var series = new[] { item("s1", "Tulsa King", "Series", 2022, -1, -1, 0, 0), item("s2", "12.12.12", "Series", 2023, -1, -1, 0, 0), item("s3", "Georgie & Mandy's First Marriage", "Series", 2024, -1, -1, 0, 0) };
            var list = new List<string>();
            var parent = arg("ParentId");
            if (parent == "s1") for (int i = 1; i <= 8; i++) list.Add(item("e1" + i, "Episode " + i, "Episode", 0, 4, i, 1920, 1080));
            else if (parent == "s2") for (int i = 1; i <= 6; i++) list.Add(item("e2" + i, "Episode " + i, "Episode", 0, 1, i, 1280, 720));
            else if (parent == null)
            {
                var term = (arg("SearchTerm") ?? "").ToLowerInvariant(); var types = arg("IncludeItemTypes") ?? "";
                var pool = types == "Movie" ? movies : types == "Series" ? series : new string[0];
                foreach (var p in pool) { var n = Regex.Match(p, "\"Name\":\"([^\"]*)\"").Groups[1].Value.ToLowerInvariant(); if (n.Contains(term)) list.Add(p); }
            }
            return "{\"Items\":[" + string.Join(",", list) + "],\"TotalRecordCount\":" + list.Count + "}";
        }
    }
}
