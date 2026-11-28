// Hallow Files - icons and thumbnails, never on the UI thread. Small icons come from SHGetFileInfo and are shared per extension
// (one icon for every .txt), except for files that carry their own (exe, lnk, ico, url, ...) and folders with a desktop.ini.
// Big icons / thumbnails (icons view, preview) come from IShellItemImageFactory - the same thumbnails Explorer shows, from
// Windows' thumbnail cache. Only rows that are on screen ask (virtualization), newest request first (LIFO), on STA workers.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowFiles
{
    public static class IconCache
    {
        static readonly HashSet<string> OwnIcon = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".exe", ".lnk", ".ico", ".url", ".cur", ".ani", ".cpl", ".scr", ".msc", ".appref-ms", ".website", ".dll" };
        static readonly Dictionary<string, ImageSource> small = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, ImageSource> large = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        static readonly LinkedList<string> largeOrder = new LinkedList<string>();
        static readonly Dictionary<string, List<FileEntry>> waiting = new Dictionary<string, List<FileEntry>>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<ImageSource> placeholders = new HashSet<ImageSource>();
        static ImageSource phFile, phFolder, phFileBig, phFolderBig;
        public static int LargePx = 96;
        public static int Delivered;   // tests
        static Dispatcher ui;
        static Worker smallW, largeW;

        public static void Init(Dispatcher d)
        {
            ui = d;
            phFile = Placeholder("file", false); phFolder = Placeholder("folder", true);
            phFileBig = phFile; phFolderBig = phFolder;
            if (smallW == null && !Snap.On) { smallW = new Worker("icons", 1); largeW = new Worker("thumbnails", 2); }
        }
        static ImageSource Placeholder(string icon, bool folder)
        {
            var g = Icons.Get(icon);
            var brush = new SolidColorBrush(folder ? Color.FromRgb(0xE8, 0xB8, 0x4A) : Color.FromRgb(0x9A, 0x93, 0xAB)); brush.Freeze();
            var di = new DrawingImage(new GeometryDrawing(brush, null, g)); di.Freeze();
            placeholders.Add(di); return di;
        }
        public static bool IsPlaceholder(ImageSource s) { return s == null || placeholders.Contains(s); }

        static string SmallKey(FileEntry e)
        {
            if (e.IsDir) return (e.Attr & (Native.AttrReadOnly | Native.AttrSystem)) != 0 ? "p:" + e.FullPath : "<dir>";
            return OwnIcon.Contains(e.Ext) ? "p:" + e.FullPath : "e:" + e.Ext;
        }
        public static ImageSource Small(FileEntry e)
        {
            var key = SmallKey(e); ImageSource s;
            lock (small) if (small.TryGetValue(key, out s)) return s;
            if (smallW == null) return e.IsDir ? phFolder : phFile;
            Wait(key, e, () => smallW.Push(new Job { Key = key, Path = e.FullPath, Ext = e.Ext, Attr = e.Attr, Small = true }));
            return e.IsDir ? phFolder : phFile;
        }
        public static ImageSource Large(FileEntry e)
        {
            var key = "t:" + e.FullPath + "|" + e.Modified + "|" + e.Size + "|" + LargePx; ImageSource s;
            lock (large) if (large.TryGetValue(key, out s)) return s;
            if (largeW == null) return e.IsDir ? phFolderBig : phFileBig;
            Wait(key, e, () => largeW.Push(new Job { Key = key, Path = e.FullPath, Attr = e.Attr, Px = LargePx }));
            return e.IsDir ? phFolderBig : phFileBig;
        }
        static void Wait(string key, FileEntry e, Action push)
        {
            bool fresh;
            lock (waiting)
            {
                List<FileEntry> l; fresh = !waiting.TryGetValue(key, out l);
                if (fresh) waiting[key] = l = new List<FileEntry>();
                if (!l.Contains(e)) l.Add(e);
            }
            if (fresh) push(); else push();   // pushing again moves it to the top of the LIFO
        }

        // a worker finished a key: store it, hand it to every row waiting for it (batched onto the UI thread)
        static readonly List<KeyValuePair<Job, ImageSource>> done = new List<KeyValuePair<Job, ImageSource>>();
        static bool flushQueued;
        static void Finished(Job j, ImageSource img)
        {
            lock (done) { done.Add(new KeyValuePair<Job, ImageSource>(j, img)); if (flushQueued) return; flushQueued = true; }
            // one flush per burst: whatever finishes before the UI thread gets to it rides along
            ui.BeginInvoke(new Action(Flush), DispatcherPriority.Background);
        }
        static void Flush()
        {
            List<KeyValuePair<Job, ImageSource>> batch;
            lock (done) { batch = done.ToList(); done.Clear(); flushQueued = false; }
            foreach (var kv in batch)
            {
                var j = kv.Key; var img = kv.Value;
                if (img == null) img = (j.Attr & Native.AttrDirectory) != 0 ? phFolder : phFile;
                if (j.Small) lock (small) small[j.Key] = img;
                else lock (large)
                    {
                        large[j.Key] = img; largeOrder.AddLast(j.Key);
                        while (largeOrder.Count > 3000) { large.Remove(largeOrder.First.Value); largeOrder.RemoveFirst(); }
                    }
                List<FileEntry> l;
                lock (waiting) { if (!waiting.TryGetValue(j.Key, out l)) continue; waiting.Remove(j.Key); }
                foreach (var e in l) { if (j.Small) e.Icon = img; else e.Thumb = img; Delivered++; }
            }
        }
        static bool StillWanted(string key) { lock (waiting) return waiting.ContainsKey(key); }

        // drop the queue (a new folder): rows of the old folder no longer wait
        public static void Forget()
        {
            lock (waiting) waiting.Clear();
            if (smallW != null) smallW.Clear();
            if (largeW != null) largeW.Clear();
        }

        // ---- the work itself
        static ImageSource LoadSmall(Job j)
        {
            var fi = new Native.SHFILEINFO(); uint flags = Native.SHGFI_ICON | Native.SHGFI_SMALLICON; string path = j.Path; uint attrs = 0;
            if (j.Key == "<dir>") { path = "folder"; attrs = Native.AttrDirectory; flags |= Native.SHGFI_USEFILEATTRIBUTES; }
            else if (j.Key.StartsWith("e:")) { path = "file" + j.Ext; attrs = Native.AttrNormal; flags |= Native.SHGFI_USEFILEATTRIBUTES; }
            Native.SHGetFileInfo(path, attrs, ref fi, (uint)Marshal.SizeOf(fi), flags);
            if (fi.hIcon == IntPtr.Zero) return null;
            try { var b = Imaging.CreateBitmapSourceFromHIcon(fi.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; }
            finally { Native.DestroyIcon(fi.hIcon); }
        }
        static ImageSource LoadLarge(Job j)
        {
            if (MtpPath.Is(j.Path)) return DeviceThumb(j);   // 1.3: a phone's own thumbnail
            return Shell.Image(j.Path, j.Px, Shell.SIIGBF_BIGGERSIZEOK);
        }
        // the device's thumbnail resource when it has one (photos usually do), else the big icon for the file type
        static ImageSource DeviceThumb(Job j)
        {
            if ((j.Attr & Native.AttrDirectory) == 0)
            {
                var bytes = MtpBrowse.Thumbnail(j.Path);
                if (bytes != null)
                    try
                    {
                        var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                        b.DecodePixelWidth = j.Px * 2; b.StreamSource = new System.IO.MemoryStream(bytes); b.EndInit(); b.Freeze(); return b;
                    }
                    catch { }
            }
            var fi = new Native.SHFILEINFO(); var ext = (j.Attr & Native.AttrDirectory) != 0 ? "folder" : "file" + System.IO.Path.GetExtension(j.Path);
            Native.SHGetFileInfo(ext, (j.Attr & Native.AttrDirectory) != 0 ? Native.AttrDirectory : Native.AttrNormal, ref fi, (uint)Marshal.SizeOf(fi), Native.SHGFI_ICON | Native.SHGFI_USEFILEATTRIBUTES);
            if (fi.hIcon == IntPtr.Zero) return null;
            try { var b = Imaging.CreateBitmapSourceFromHIcon(fi.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; }
            finally { Native.DestroyIcon(fi.hIcon); }
        }

        class Job { public string Key, Path, Ext; public uint Attr; public bool Small; public int Px; }
        class Worker
        {
            readonly List<Job> stack = new List<Job>(); readonly AutoResetEvent wake = new AutoResetEvent(false);
            public Worker(string name, int threads)
            {
                for (int i = 0; i < threads; i++)
                {
                    var t = new Thread(Run) { IsBackground = true, Name = name, Priority = ThreadPriority.BelowNormal };
                    t.SetApartmentState(ApartmentState.STA); t.Start();
                }
            }
            public void Push(Job j)
            {
                lock (stack) { stack.RemoveAll(x => x.Key == j.Key); stack.Add(j); if (stack.Count > 4000) stack.RemoveRange(0, stack.Count - 4000); }
                wake.Set();
            }
            public void Clear() { lock (stack) stack.Clear(); }
            void Run()
            {
                while (true)
                {
                    Job j = null;
                    lock (stack) if (stack.Count > 0) { j = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1); }
                    if (j == null) { wake.WaitOne(); continue; }
                    if (stack.Count > 0) wake.Set();   // let a sibling thread take the next one
                    if (!StillWanted(j.Key)) continue;
                    ImageSource img = null;
                    try { img = j.Small ? LoadSmall(j) : LoadLarge(j); } catch { }
                    Finished(j, img);
                }
            }
        }
    }
}
