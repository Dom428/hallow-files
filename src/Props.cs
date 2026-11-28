// Hallow Files 1.1 - the extra columns' data. Cloud status comes from the file attributes the listing already has (no extra call):
// RECALL_ON_DATA_ACCESS / RECALL_ON_OPEN / OFFLINE = online only, PINNED = "Always keep on this device", UNPINNED = "Free up space"
// was asked for; in a OneDrive folder everything else is "available on this device". Dimensions (pictures, videos) and duration
// (audio, video) come from the shell's property system (IShellItem2 -> the item's property store, read only) on an STA worker
// thread, only for rows that are drawn (virtualization), newest request first - never on the UI thread.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public enum CloudState { None = 0, Local = 1, Pinned = 2, FreeingUp = 3, OnlineOnly = 4 }

    public static class CloudStatus
    {
        public static CloudState Of(uint attr, bool inCloudFolder)
        {
            if ((attr & (Native.AttrRecallOnDataAccess | Native.AttrRecallOnOpen | Native.AttrOffline)) != 0) return CloudState.OnlineOnly;
            if ((attr & Native.AttrPinned) != 0) return CloudState.Pinned;
            if ((attr & Native.AttrUnpinned) != 0) return CloudState.FreeingUp;
            return inCloudFolder ? CloudState.Local : CloudState.None;
        }
        static List<string> roots;
        public static List<string> FakeRoots;   // --snap / tests
        public static List<string> Roots
        {
            get
            {
                if (FakeRoots != null) return FakeRoots;
                if (roots == null)
                {
                    var l = new List<string>();
                    foreach (var v in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
                    {
                        var p = Environment.GetEnvironmentVariable(v);
                        if (!string.IsNullOrEmpty(p)) l.Add(p.TrimEnd('\\') + "\\");
                    }
                    roots = l.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                }
                return roots;
            }
        }
        public static bool InCloudFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return false;
            var f = folder.TrimEnd('\\') + "\\";
            foreach (var r in Roots) if (f.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        public static Geometry Icon(CloudState s)
        {
            switch (s)
            {
                case CloudState.OnlineOnly: case CloudState.FreeingUp: return Icons.Get("cloud");
                case CloudState.Pinned: return Icons.Get("circle-check");
                case CloudState.Local: return Icons.Get("check");
                default: return null;
            }
        }
        static readonly Brush blue = Pal.B("#5BA8F0"), green = Pal.B("#3FAE6A"), gray = Pal.B("#8A8598");
        public static Brush Brush(CloudState s) { return s == CloudState.OnlineOnly ? blue : s == CloudState.FreeingUp ? gray : green; }
        public static string Text(CloudState s)
        {
            switch (s)
            {
                case CloudState.OnlineOnly: return "Online only - opening it downloads it";
                case CloudState.Pinned: return "Always kept on this device";
                case CloudState.FreeingUp: return "Free up space was asked for - it becomes online only";
                case CloudState.Local: return "Available on this device";
                default: return null;
            }
        }
        // the cloud provider's own menu entries that Hallow puts at the top of the right-click menu (found by their text)
        public static readonly string[] Verbs = { "Always keep on this device", "Free up space" };
        public static bool IsCloudVerb(string menuText)
        {
            if (string.IsNullOrEmpty(menuText)) return false;
            var t = menuText.Replace("&", "").Split('\t')[0].Trim();
            return Verbs.Any(v => string.Equals(t, v, StringComparison.OrdinalIgnoreCase));
        }
    }

    public static class PropCache
    {
        static readonly HashSet<string> Image = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic", ".heif", ".avif", ".ico", ".jxr", ".dng", ".cr2", ".nef", ".arw" };
        static readonly HashSet<string> Media = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".mov", ".avi", ".wmv", ".webm", ".m4v", ".mpg", ".mpeg", ".ts", ".mp3", ".flac", ".wav", ".m4a", ".aac", ".ogg", ".opus", ".wma" };
        public static bool Wants(string ext) { return ext != null && (Image.Contains(ext) || Media.Contains(ext)); }
        static Dispatcher ui; static readonly List<FileEntry> stack = new List<FileEntry>(); static readonly AutoResetEvent wake = new AutoResetEvent(false); static bool started;
        public static int Read;   // tests
        public static void Init(Dispatcher d) { ui = d; }
        public static void Request(FileEntry e)
        {
            if (ui == null || Snap.On) return;
            lock (stack)
            {
                stack.Add(e); if (stack.Count > 3000) stack.RemoveRange(0, stack.Count - 3000);
                if (!started)
                {
                    started = true;
                    var t = new Thread(Run) { IsBackground = true, Name = "properties", Priority = ThreadPriority.BelowNormal };
                    t.SetApartmentState(ApartmentState.STA); t.Start();
                }
            }
            wake.Set();
        }
        static void Run()
        {
            while (true)
            {
                FileEntry e = null;
                lock (stack) if (stack.Count > 0) { e = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1); }
                if (e == null) { wake.WaitOne(); continue; }
                string dims = null, dur = null; long px = 0, ticks = 0;
                try { ReadProps(e.FullPath, out dims, out px, out dur, out ticks); } catch { }
                Interlocked.Increment(ref Read);
                var ee = e;
                ui.BeginInvoke(new Action(() => ee.PropsArrived(dims, px, dur, ticks)), DispatcherPriority.Background);
            }
        }
        // read only: the item's property store through IShellItem2
        public static void ReadProps(string path, out string dims, out long pixels, out string duration, out long ticks)
        {
            dims = null; duration = null; pixels = 0; ticks = 0;
            var it = Shell.Item(path) as IShellItem2; if (it == null) return;
            try
            {
                string s; uint a, b; ulong u;
                var k = Shell.PK_ImageDims;
                if (it.GetString(ref k, out s) == 0 && !string.IsNullOrWhiteSpace(s))
                {
                    dims = Regex.Replace(s, "[‎‏‪-‮]", "").Trim();
                    var m = Regex.Match(dims, @"(\d+)\D+(\d+)"); if (m.Success) pixels = long.Parse(m.Groups[1].Value) * long.Parse(m.Groups[2].Value);
                }
                else
                {
                    k = Shell.PK_FrameWidth; var k2 = Shell.PK_FrameHeight;
                    if (it.GetUInt32(ref k, out a) == 0 && it.GetUInt32(ref k2, out b) == 0 && a > 0) { dims = a + " x " + b; pixels = (long)a * b; }
                }
                k = Shell.PK_Duration;
                if (it.GetUInt64(ref k, out u) == 0 && u > 0) { ticks = (long)u; duration = FormatDuration(ticks); }
            }
            finally { Shell.Release(it); }
        }
        public static string FormatDuration(long ticks)
        {
            var t = TimeSpan.FromTicks(ticks);
            return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : t.ToString(@"m\:ss", CultureInfo.InvariantCulture);
        }
    }
}
