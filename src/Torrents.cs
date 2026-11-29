// Hallow Files 1.8 - Hallow Torrents' state on the files it downloads. Torrents (1.15+) answers "files-status" on its family pipe with
// each torrent's top-level file / folder (save folder + name), state and progress; Files matches those names in the folder it shows
// (case doesn't matter) and puts a small badge on them - an arrow with the percentage while downloading, a pause sign, a tick when
// complete / seeding, a warning for errors - plus an optional "Torrent" column and a tooltip with speed and time left.
// Read only and local: the pipe only answers this Windows user on this PC; Files never touches Torrents' engine, Web API or files.
// The answer stays in memory: no name or path goes into status.json, a log or anything else. It asks every 3 s only while a shown
// folder has torrent items, once when a folder opens, and not at all when "Show Hallow Torrents status" is off; when Torrents isn't
// running there are simply no badges (no error, no spinner). Tests / --snap: a test pipe name (never the real Torrents) or made-up data.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public sealed class TorrentItem
    {
        public string Hash, Name, SavePath, State, Status;
        public double Progress; public long DownBps, UpBps; public long? Eta; public bool Paused, Complete;
        public string Key { get { return KeyOf(SavePath, Name); } }
        public static string KeyOf(string folder, string name) { return ((folder ?? "").TrimEnd('\\') + "\\" + (name ?? "")).ToLowerInvariant(); }
        public bool Downloading { get { return Status == "downloading"; } }
        public string Pct { get { return Downloading ? PctText : ""; } }
        string PctText { get { return Math.Floor(Math.Max(0, Math.Min(1, Progress)) * 100).ToString("0", CultureInfo.CurrentCulture) + "%"; } }
        // "Downloading 45%", "Paused", "Completed", "Seeding" ... (Hallow Torrents' own words for the rest)
        public string Text
        {
            get
            {
                switch (Status)
                {
                    case "downloading": return "Downloading " + PctText;
                    case "paused": return Complete ? "Completed (paused)" : "Paused " + PctText;
                    case "seeding": return "Seeding";
                    case "done": return "Completed";
                    case "queued": return "Queued";
                    case "checking": return "Checking";
                    case "metadata": return "Getting info";
                    case "waiting-vpn": return "Waiting for VPN";
                    case "game": return "Paused for a game";
                    case "error": return "Error";
                    default: return string.IsNullOrEmpty(State) ? "Starting" : State;
                }
            }
        }
        public string Icon
        {
            get
            {
                switch (Status)
                {
                    case "downloading": return "download";
                    case "paused": case "game": return Complete ? "circle-check" : "pause";
                    case "seeding": case "done": return "circle-check";
                    case "error": return "triangle-exclamation";
                    case "checking": return "arrows-rotate";
                    default: return "clock";
                }
            }
        }
        public Brush Brush
        {
            get
            {
                switch (Status)
                {
                    case "downloading": return Accent.Brush;
                    case "seeding": case "done": return Pal.B("#5BC88A");
                    case "error": return Pal.B("#E05A64");
                    case "paused": case "game": return Complete ? Pal.B("#5BC88A") : Pal.B("#9AA7C0");
                    default: return Pal.B("#9AA7C0");
                }
            }
        }
        // the tooltip: the state, speeds and time left when Torrents has them
        public string Tip
        {
            get
            {
                var l = new List<string> { "Hallow Torrents: " + Text };
                if (DownBps > 0 || UpBps > 0) l.Add((DownBps > 0 ? "Down " + Speed(DownBps) : "") + (DownBps > 0 && UpBps > 0 ? "  -  " : "") + (UpBps > 0 ? "Up " + Speed(UpBps) : ""));
                if (Eta.HasValue && Eta.Value > 0 && !Complete) l.Add(EtaText(Eta.Value) + " left");
                return string.Join("\n", l);
            }
        }
        public static string Speed(long bps) { return Fmt.Size(bps) + "/s"; }
        public static string EtaText(long s)
        {
            if (s < 60) return s + " s";
            if (s < 3600) return (s / 60) + " min";
            if (s < 86400) return (s / 3600) + " h " + (s % 3600 / 60) + " min";
            return (s / 86400) + " d " + (s % 86400 / 3600) + " h";
        }
        // the Torrent column's order: downloading, then waiting / paused, then errors, then finished
        public int SortKey
        {
            get
            {
                int g = Status == "downloading" ? 0 : Status == "checking" || Status == "metadata" || Status == "starting" || Status == "queued" || Status == "waiting-vpn" ? 1 : Status == "paused" || Status == "game" ? (Complete ? 4 : 2) : Status == "error" ? 3 : 4;
                return g * 1000 + (1000 - (int)Math.Round(Math.Max(0, Math.Min(1, Progress)) * 999));
            }
        }
        public static bool Same(TorrentItem a, TorrentItem b)
        {
            if (a == null || b == null) return a == b;
            return a.Status == b.Status && a.State == b.State && Math.Abs(a.Progress - b.Progress) < 0.00005 && a.DownBps == b.DownBps && a.UpBps == b.UpBps && a.Eta == b.Eta && a.Complete == b.Complete && a.Paused == b.Paused;
        }
        public bool CanPause { get { return !Paused && Status != "paused" && Status != "error"; } }
    }

    public static class TorrentLink
    {
        public static Func<string> FakeReply;   // --snap: made-up torrents (the pipe is never opened)
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool WaitNamedPipe(string name, uint timeout);
        // Hallow Torrents' answer to "files-status" (null = not running / too old / no answer)
        public static string Query()
        {
            if (Snap.On) { var f = FakeReply; return f == null ? null : f(); }
            return Send("files-status", 2500);
        }
        static string Send(string line, int ms)
        {
            var name = Family.PipeName("Torrents");
            // not running: don't wait for a pipe that isn't there (Connect would spin for its whole timeout)
            if (!WaitNamedPipe(@"\\.\pipe\" + name, 1) && Marshal.GetLastWin32Error() == 2) return null;
            return Family.Send("Torrents", line, ms);
        }
        public static List<TorrentItem> Parse(string reply)
        {
            if (reply == null || !reply.StartsWith("ok {")) return null;
            try
            {
                var d = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(reply.Substring(3));
                object tl; if (!d.TryGetValue("torrents", out tl) || !(tl is System.Collections.ArrayList)) return null;
                var r = new List<TorrentItem>();
                foreach (var o in (System.Collections.ArrayList)tl)
                {
                    var t = o as Dictionary<string, object>; if (t == null) continue;
                    var it = new TorrentItem { Hash = S(t, "hash"), Name = S(t, "name"), SavePath = S(t, "savePath"), State = S(t, "state"), Status = S(t, "status") ?? "starting",
                        Progress = D(t, "progress"), DownBps = (long)D(t, "downBps"), UpBps = (long)D(t, "upBps"), Paused = B(t, "paused"), Complete = B(t, "complete") };
                    object eta; if (t.TryGetValue("eta", out eta) && eta != null) it.Eta = (long)D(t, "eta");
                    if (string.IsNullOrEmpty(it.Name) || string.IsNullOrEmpty(it.SavePath)) continue;
                    r.Add(it);
                }
                return r;
            }
            catch { return null; }
        }
        static string S(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null; }
        static double D(Dictionary<string, object> d, string k) { object v; try { return d.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : 0; } catch { return 0; } }
        static bool B(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is bool && (bool)v; }
        // the right-click actions Torrents' pipe already has: pause <hash> / resume <hash> / open transfers (never in --snap)
        public static string Pause(string hash, bool pause) { if (Snap.On || string.IsNullOrEmpty(hash)) return null; return Send((pause ? "pause " : "resume ") + hash, 4000); }
        public static string ShowInTorrents() { if (Snap.On) return null; return Send("open transfers", 4000); }
    }

    // asks Torrents and puts the answer on the entries of the folders the windows show
    public class TorrentWatch
    {
        readonly Controller c; readonly Dispatcher ui; readonly DispatcherTimer timer;
        int busy; public int Queries; public bool Running { get { return timer.IsEnabled; } }   // tests
        public Dictionary<string, TorrentItem> Last = new Dictionary<string, TorrentItem>();   // key (folder\name, lower case) -> item
        readonly Dictionary<FolderModel, List<FileEntry>> badged = new Dictionary<FolderModel, List<FileEntry>>();
        public static int EverySeconds = 3;
        public TorrentWatch(Controller c, Dispatcher ui)
        {
            this.c = c; this.ui = ui;
            timer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(EverySeconds) };
            timer.Tick += (s, e) => Kick();
        }
        // the models on screen (each pane's open tab)
        IEnumerable<FolderModel> Shown()
        {
            foreach (var w in c.AllWindows()) foreach (var p in w.Panes) if (p.Active != null && p.Active.Model != null && (p.IsVisible || (Snap.On && p.Visibility == System.Windows.Visibility.Visible))) { var m = p.Active.Model; if (m.Kind == "fs") yield return m; }
        }
        // now (a folder opened, a setting changed): ask once; the timer keeps going only while a shown folder has torrent items
        public void Kick()
        {
            if (!c.S.ShowTorrents) { Clear(); timer.Stop(); return; }
            if (!Shown().Any()) { timer.Stop(); return; }
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            Queries++;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<TorrentItem> got = null;
                try { got = TorrentLink.Parse(TorrentLink.Query()); } catch { }
                ui.BeginInvoke(new Action(() => { Interlocked.Exchange(ref busy, 0); Use(got); }));
            });
        }
        public void Use(List<TorrentItem> got)
        {
            if (got == null || !c.S.ShowTorrents) { Last = new Dictionary<string, TorrentItem>(); Clear(); timer.Stop(); return; }   // not running: no badges, no polling
            var map = new Dictionary<string, TorrentItem>(); foreach (var t in got) map[t.Key] = t;
            Last = map;
            bool any = ApplyAll();
            if (any) { if (!timer.IsEnabled) timer.Start(); } else timer.Stop();
        }
        // puts the badges on every shown folder's entries; true = at least one shown folder has torrent items
        public bool ApplyAll()
        {
            bool any = false; var shown = new HashSet<FolderModel>(Shown());
            foreach (var m in badged.Keys.ToList()) if (!shown.Contains(m)) { foreach (var e in badged[m]) e.SetTorrent(null); badged.Remove(m); }
            foreach (var m in shown) if (Apply(m)) any = true;
            return any;
        }
        bool Apply(FolderModel m)
        {
            var now = new List<FileEntry>();
            if (Last.Count > 0)
            {
                if (m.IsSearch)
                {
                    var folders = new HashSet<string>(Last.Values.Select(t => (t.SavePath ?? "").TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
                    foreach (var e in m.All) if (e.Folder != null && folders.Contains(e.Folder.TrimEnd('\\'))) { TorrentItem t; if (Last.TryGetValue(TorrentItem.KeyOf(e.Folder, e.Name), out t)) { e.SetTorrent(t); now.Add(e); } }
                }
                else
                {
                    var here = (m.Path ?? "").TrimEnd('\\');
                    foreach (var t in Last.Values) if (string.Equals((t.SavePath ?? "").TrimEnd('\\'), here, StringComparison.OrdinalIgnoreCase)) { var e = m.Find(t.Name); if (e != null) { e.SetTorrent(t); now.Add(e); } }
                }
            }
            List<FileEntry> before; if (badged.TryGetValue(m, out before)) { var keep = new HashSet<FileEntry>(now); foreach (var e in before) if (!keep.Contains(e)) e.SetTorrent(null); }
            if (now.Count > 0) badged[m] = now; else badged.Remove(m);
            return now.Count > 0;
        }
        public void Clear()
        {
            foreach (var kv in badged) foreach (var e in kv.Value) e.SetTorrent(null);
            badged.Clear();
        }
        public void Stop() { timer.Stop(); }
    }
}
