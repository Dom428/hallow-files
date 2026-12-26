// Hallow Files - fast folder listing. FindFirstFileEx(FindExInfoBasic, FIND_FIRST_EX_LARGE_FETCH) on a background thread hands
// entries over in batches (the first one after ~250 entries or 15 ms, so something shows at once); the list the window shows is a
// plain IList (EntryList) that raises Reset / single Add / Remove, so WPF's recycling virtualization only ever builds the rows on
// screen. Sorting is natural ("file2" before "file10"), folders first. A FileSystemWatcher keeps it current: events are merged
// every 120 ms and each changed name is looked at again, so repeated / out-of-order events are harmless; an overflow re-lists.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public sealed partial class FileEntry : INotifyPropertyChanged
    {
        public static bool ShowExtensions = true;
        public string Name, Folder;          // Folder = the folder it's in (shared string)
        public uint Attr; public long Size, Modified;   // Modified = FILETIME (UTC)
        public long Created;                  // FILETIME (UTC), from the same FindFirstFileEx record (free)
        public bool Virtual;                  // not a file on disk: an entry inside a zip, or an item in the Recycle Bin
        public string ZipEntry;               // inside a zip: the entry's full name ("docs/a.txt"; folders end with "/")
        public string DevObject;              // 1.3: on a phone / camera: the object's ID on the device (WPD)
        public string Git;                    // 1.3: the Git badge (M, A, D, R, ??, U) - null = clean / not in a repository
        public long FolderSize = -1;          // folders: worked out on demand (-1 = not yet, -2 = working)
        public string RelFolder;              // search results: the folder relative to where the search started
        public double Share;                  // "What's using space": share of the folder (0..1)
        public object Tag;
        public event PropertyChangedEventHandler PropertyChanged;

        public FileEntry() { }
        public FileEntry(string folder, string name, uint attr, long size, long modified) { Folder = folder; Name = name; Attr = attr; Size = size; Modified = modified; }

        public bool IsDir { get { return (Attr & Native.AttrDirectory) != 0; } }
        public bool IsHidden { get { return (Attr & Native.AttrHidden) != 0; } }
        public bool IsSystemHidden { get { return (Attr & (Native.AttrHidden | Native.AttrSystem)) == (Native.AttrHidden | Native.AttrSystem); } }
        public bool IsCloudOnly { get { return (Attr & (Native.AttrRecallOnDataAccess | Native.AttrOffline)) != 0; } }
        public string FullPath { get { return Folder == null ? Name : Folder.EndsWith("\\") ? Folder + Name : Folder + "\\" + Name; } }
        string ext;
        public string Ext { get { if (ext == null) { if (IsDir) ext = ""; else { int i = Name.LastIndexOf('.'); ext = i > 0 ? Name.Substring(i).ToLowerInvariant() : ""; } } return ext; } }
        public string BaseName { get { if (IsDir) return Name; int i = Name.LastIndexOf('.'); return i > 0 ? Name.Substring(0, i) : Name; } }

        // ---- what the list shows (computed when a row first needs it, then kept)
        public string DisplayName { get { return ShowExtensions || IsDir ? Name : BaseName; } }
        string dateText, typeText;
        public string DateText { get { if (dateText == null) dateText = Fmt.Date(Modified); return dateText; } }
        public string TypeText { get { if (typeText == null) typeText = Types.Name(this); return typeText; } }
        public string SizeText { get { if (IsDir) return FolderSize >= 0 ? Fmt.Size(FolderSize) : FolderSize == -2 ? "..." : Size > 0 ? Fmt.Size(Size) : ""; return Fmt.Size(Size); } }   // a folder in the Recycle Bin has its size from the shell
        public string FolderText { get { return RelFolder ?? ""; } }
        public double Opacity { get { return IsHidden ? 0.55 : 1.0; } }
        public string ShareText { get { return Share > 0 ? (Share * 100).ToString(Share < 0.1 ? "0.0" : "0", CultureInfo.CurrentCulture) + "%" : ""; } }
        public double SharePct { get { return Share * 100; } }
        public long SortSize { get { return IsDir ? (FolderSize >= 0 ? FolderSize : Math.Max(0, Size)) : Size; } }
        public string Tip { get { return Name + "\n" + TypeText + (IsDir ? "" : "\n" + Fmt.Size(Size)) + "\n" + DateText + (IsCloudOnly ? "\nOnline only (OneDrive / cloud) - opening downloads it" : "") + (Snippet != null ? "\n\nFound: " + Snippet : ""); } }

        // ---- 1.1 columns: Date created (free), cloud status (from the attributes), dimensions / duration (property system, lazily)
        string createdText;
        public string CreatedText { get { if (createdText == null) createdText = Fmt.Date(Created); return createdText; } }
        public CloudState Cloud { get { return Virtual ? CloudState.None : CloudStatus.Of(Attr, CloudStatus.InCloudFolder(Folder)); } }
        public Geometry StatusGeo { get { return CloudStatus.Icon(Cloud); } }
        public Brush StatusBrush { get { return CloudStatus.Brush(Cloud); } }
        public string StatusText { get { return CloudStatus.Text(Cloud); } }
        int props;                            // 0 = not asked, 1 = asked, 2 = known
        public string Dims, Duration; public long DimsPixels, DurationTicks;
        public string DimsText { get { AskProps(); return Dims ?? ""; } }
        public string DurationText { get { AskProps(); return Duration ?? ""; } }
        void AskProps() { if (props == 0 && !Virtual && !IsDir && PropCache.Wants(Ext)) { props = 1; PropCache.Request(this); } }
        public bool PropsKnown { get { return props == 2; } }
        public void PropsArrived(string dims, long pixels, string duration, long ticks) { Dims = dims; DimsPixels = pixels; Duration = duration; DurationTicks = ticks; props = 2; Raise("DimsText"); Raise("DurationText"); }

        ImageSource icon, thumb;
        // a placeholder is never kept: a recycled row asks again, so nothing waits forever on a dropped request
        public ImageSource Icon { get { if (icon != null) return icon; var s = IconCache.Small(this); if (!IconCache.IsPlaceholder(s)) icon = s; return s; } set { icon = value; Raise("Icon"); } }
        public ImageSource Thumb { get { if (thumb != null) return thumb; var s = IconCache.Large(this); if (!IconCache.IsPlaceholder(s)) thumb = s; return s; } set { thumb = value; Raise("Thumb"); } }
        public bool HasIcon { get { return icon != null && !IconCache.IsPlaceholder(icon); } }
        public bool HasThumb { get { return thumb != null && !IconCache.IsPlaceholder(thumb); } }

        bool editing; public string EditText;
        public bool IsEditing { get { return editing; } set { if (editing == value) return; editing = value; Raise("IsEditing"); Raise("NotEditing"); } }
        public bool NotEditing { get { return !editing; } }

        public void Raise(string p) { var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(p)); }
        public void Refresh(uint attr, long size, long modified)
        {
            bool sizeChanged = size != Size, dateChanged = modified != Modified, attrChanged = attr != Attr;
            Attr = attr; Size = size; Modified = modified;
            if (dateChanged) { dateText = null; Raise("DateText"); }
            if (sizeChanged) Raise("SizeText");
            if (attrChanged) { Raise("Opacity"); Raise("StatusGeo"); Raise("StatusBrush"); Raise("StatusText"); }
            if (sizeChanged || dateChanged) { if (thumb != null && !IconCache.IsPlaceholder(thumb)) { thumb = null; Raise("Thumb"); } }
        }
        public void SizeKnown(long bytes) { FolderSize = bytes; Raise("SizeText"); }
        public void ShareKnown(double s) { Share = s; Raise("ShareText"); Raise("SharePct"); }
        public void RenameTo(string name) { Name = name; ext = null; typeText = null; icon = null; thumb = null; Raise("DisplayName"); Raise("TypeText"); Raise("Icon"); Raise("Thumb"); }
        public override string ToString() { return Name; }
        public string GitText { get { return Git ?? ""; } }
        public Brush GitBrush { get { return GitStatus.Brush(Git); } }
        public string GitTip { get { return Git == null ? null : GitStatus.Text(Git); } }
        public void SetGit(string badge) { if (badge == Git) return; Git = badge; Raise("GitText"); Raise("GitBrush"); Raise("GitTip"); }
        // 1.2: colour tags (null = none; looked up by path in the tag store, which follows the file's ID)
        public static Func<string, List<string>> TagLookup;
        public List<string> TagNames { get { if (Virtual || TagLookup == null) return null; var t = TagLookup(FullPath); return t == null || t.Count == 0 ? null : t; } }
        public List<Brush> TagBrushes { get { var t = TagNames; return t == null ? null : t.Select(x => (Brush)TagColors.Brush(x)).ToList(); } }
        // 1.7: the Tags column (names - your own or the colour's) and its sort key
        public string TagText { get { var t = TagNames; return t == null ? "" : string.Join(", ", t.Select(TagColors.Name)); } }
        public int TagSort { get { return TagColors.SortKey(TagNames); } }
        // 1.8: the date group this entry is in (worked out by its folder before each date sort - see DateGroups)
        public int GroupRank;
        // 1.8: Hallow Torrents' state for this file / folder (a torrent's top-level item; null = not a torrent's, or Torrents isn't running)
        public TorrentItem Torrent;
        public void SetTorrent(TorrentItem t)
        {
            bool same = TorrentItem.Same(Torrent, t); Torrent = t; if (same) return;
            foreach (var p in new[] { "TorrentText", "TorrentGeo", "TorrentBrush", "TorrentTip", "TorrentVis", "TorrentPct" }) Raise(p);
        }
        public string TorrentText { get { return Torrent == null ? "" : Torrent.Text; } }
        public string TorrentPct { get { return Torrent == null ? "" : Torrent.Pct; } }
        public Geometry TorrentGeo { get { return Torrent == null ? null : Icons.Get(Torrent.Icon); } }
        public Brush TorrentBrush { get { return Torrent == null ? null : Torrent.Brush; } }
        public string TorrentTip { get { return Torrent == null ? null : Torrent.Tip; } }
        public System.Windows.Visibility TorrentVis { get { return Torrent == null ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible; } }
        public int TorrentSort { get { return Torrent == null ? int.MaxValue : Torrent.SortKey; } }
    }

    public static class Fmt
    {
        public static string Size(long b)
        {
            var c = CultureInfo.CurrentCulture;
            if (b < 1024) return b.ToString("N0", c) + (b == 1 ? " byte" : " bytes");
            double v = b / 1024.0; string[] u = { "KB", "MB", "GB", "TB", "PB" }; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return v.ToString(v < 10 ? "0.0" : "0", c) + " " + u[i];
        }
        public static string Date(long ft)
        {
            if (ft <= 0) return "";
            var d = Native.FromFileTime(ft); if (d == DateTime.MinValue) return "";
            return d.ToString("d", CultureInfo.CurrentCulture) + " " + d.ToString("t", CultureInfo.CurrentCulture);
        }
        public static string Count(int n, string one) { return n.ToString("N0", CultureInfo.CurrentCulture) + " " + (n == 1 ? one : one + "s"); }
        public static string Count(int n, string one, string many) { return n.ToString("N0", CultureInfo.CurrentCulture) + " " + (n == 1 ? one : many); }
    }

    // friendly type names ("Text Document"), one shell call per extension
    public static class Types
    {
        static readonly Dictionary<string, string> cache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static string Name(FileEntry e)
        {
            if (e.IsDir) return "File folder";
            var x = e.Ext; string n;
            lock (cache) if (cache.TryGetValue(x, out n)) return n;
            n = null;
            if (!Snap.On)
            {
                try
                {
                    var fi = new Native.SHFILEINFO();
                    Native.SHGetFileInfo(x.Length == 0 ? "file" : "file" + x, Native.AttrNormal, ref fi, (uint)System.Runtime.InteropServices.Marshal.SizeOf(fi), Native.SHGFI_TYPENAME | Native.SHGFI_USEFILEATTRIBUTES);
                    n = fi.szTypeName;
                }
                catch { }
            }
            if (string.IsNullOrEmpty(n)) n = x.Length == 0 ? "File" : x.TrimStart('.').ToUpperInvariant() + " File";
            lock (cache) cache[x] = n;
            return n;
        }
    }

    // Natural order like Explorer: digit runs compare as numbers, case is ignored; letters / digits compare fast (ordinal),
    // anything else falls back to the current culture for that one character pair.
    public static class Natural
    {
        static readonly CompareInfo ci = CultureInfo.CurrentCulture.CompareInfo;
        static bool D(char c) { return c >= '0' && c <= '9'; }
        static bool Alnum(char c) { return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'); }
        public static int Compare(string a, string b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return -1; if (b == null) return 1;
            int i = 0, j = 0, la = a.Length, lb = b.Length, zeros = 0;
            while (i < la && j < lb)
            {
                char ca = a[i], cb = b[j];
                if (D(ca) && D(cb))
                {
                    int si = i, sj = j;
                    while (si < la && a[si] == '0') si++;
                    while (sj < lb && b[sj] == '0') sj++;
                    int ei = si, ej = sj;
                    while (ei < la && D(a[ei])) ei++;
                    while (ej < lb && D(b[ej])) ej++;
                    int na = ei - si, nb = ej - sj;
                    if (na != nb) return na < nb ? -1 : 1;
                    for (int k = 0; k < na; k++) if (a[si + k] != b[sj + k]) return a[si + k] < b[sj + k] ? -1 : 1;
                    if (zeros == 0) zeros = (si - i) - (sj - j);
                    i = ei; j = ej; continue;
                }
                if (ca != cb)
                {
                    char ua = char.ToUpperInvariant(ca), ub = char.ToUpperInvariant(cb);
                    if (ua != ub)
                    {
                        if (Alnum(ca) && Alnum(cb)) return ua < ub ? -1 : 1;
                        int c = ci.Compare(a, i, 1, b, j, 1, CompareOptions.IgnoreCase);
                        if (c != 0) return c;
                        c = ua.CompareTo(ub); if (c != 0) return c;
                    }
                }
                i++; j++;
            }
            if (i < la) return 1;
            if (j < lb) return -1;
            if (zeros != 0) return zeros > 0 ? 1 : -1;
            return string.CompareOrdinal(a, b);
        }
    }

    public static class Sorter
    {
        public static Comparison<FileEntry> For(string key, bool desc, bool foldersFirst) { return For(key, desc, foldersFirst, false); }
        // 1.8: grouped = by date group first (FileEntry.GroupRank, the newest group first when descending), then folders on top if asked,
        // then the column - so "Keep folders on top: Always" keeps them on top inside each date group
        public static Comparison<FileEntry> For(string key, bool desc, bool foldersFirst, bool grouped)
        {
            Comparison<FileEntry> k;
            switch (key)
            {
                case "date": k = (a, b) => a.Modified.CompareTo(b.Modified); break;
                case "created": k = (a, b) => a.Created.CompareTo(b.Created); break;
                case "dims": k = (a, b) => a.DimsPixels.CompareTo(b.DimsPixels); break;
                case "duration": k = (a, b) => a.DurationTicks.CompareTo(b.DurationTicks); break;
                case "status": k = (a, b) => ((int)a.Cloud).CompareTo((int)b.Cloud); break;
                case "size": k = (a, b) => a.SortSize.CompareTo(b.SortSize); break;
                case "type": k = (a, b) => string.Compare(a.TypeText, b.TypeText, StringComparison.CurrentCultureIgnoreCase); break;
                case "folder": k = (a, b) => Natural.Compare(a.RelFolder, b.RelFolder); break;
                case "git": k = (a, b) => string.CompareOrdinal(a.Git ?? "", b.Git ?? ""); break;
                case "tags": k = (a, b) => a.TagSort.CompareTo(b.TagSort); break;   // 1.7: by colour order, untagged last
                case "torrent": k = (a, b) => a.TorrentSort.CompareTo(b.TorrentSort); break;   // 1.8: Hallow Torrents' state
                default: k = null; break;
            }
            return (a, b) =>
            {
                if (grouped && a.GroupRank != b.GroupRank) return desc ? a.GroupRank.CompareTo(b.GroupRank) : b.GroupRank.CompareTo(a.GroupRank);
                if (foldersFirst && a.IsDir != b.IsDir) return a.IsDir ? -1 : 1;
                int c = k == null ? 0 : k(a, b);
                if (c == 0) c = Natural.Compare(a.Name, b.Name);
                return desc ? -c : c;
            };
        }
    }

    // The list the ListView shows: IList (so WPF virtualizes by index) + Reset / Add / Remove notifications.
    public sealed class EntryList : IList, INotifyCollectionChanged
    {
        List<FileEntry> items = new List<FileEntry>();
        public event NotifyCollectionChangedEventHandler CollectionChanged;
        public List<FileEntry> Items { get { return items; } }
        public void ResetTo(List<FileEntry> list) { items = list ?? new List<FileEntry>(); Fire(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset)); }
        public void InsertAt(int i, FileEntry e) { items.Insert(i, e); Fire(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, e, i)); }
        public void RemoveAtIndex(int i) { var e = items[i]; items.RemoveAt(i); Fire(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, e, i)); }
        void Fire(NotifyCollectionChangedEventArgs a) { var h = CollectionChanged; if (h != null) h(this, a); }
        public int Count { get { return items.Count; } }
        public object this[int i] { get { return items[i]; } set { throw new NotSupportedException(); } }
        public bool IsReadOnly { get { return true; } }
        public bool IsFixedSize { get { return false; } }
        public object SyncRoot { get { return this; } }
        public bool IsSynchronized { get { return false; } }
        public int Add(object v) { throw new NotSupportedException(); }
        public void Clear() { throw new NotSupportedException(); }
        public bool Contains(object v) { return IndexOf(v) >= 0; }
        public int IndexOf(object v) { var e = v as FileEntry; return e == null ? -1 : items.IndexOf(e); }
        public void Insert(int i, object v) { throw new NotSupportedException(); }
        public void Remove(object v) { throw new NotSupportedException(); }
        public void RemoveAt(int i) { throw new NotSupportedException(); }
        public void CopyTo(Array a, int i) { ((ICollection)items).CopyTo(a, i); }
        public IEnumerator GetEnumerator() { return items.GetEnumerator(); }
    }

    // FindFirstFileEx walker (also used by search and folder sizes)
    public static class DirLister
    {
        // calls batch with new entries; returns null or an error message ("Access is denied.")
        public static string List(string folder, CancellationToken stop, Action<List<FileEntry>> batch, int firstBatch, int firstMs)
        {
            Native.FindData d;
            var pattern = Native.Long(folder.EndsWith("\\") ? folder + "*" : folder + "\\*");
            var h = Native.FindFirstFileEx(pattern, Native.FindExInfoBasic, out d, Native.FindExSearchNameMatch, IntPtr.Zero, Native.FindFirstExLargeFetch);
            if (h == Native.Invalid)
            {
                int err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                if (err == 2 || err == 18) return null;   // empty (no files at all, e.g. an empty drive root)
                return new System.ComponentModel.Win32Exception(err).Message;
            }
            try
            {
                var list = new List<FileEntry>(Math.Max(16, firstBatch)); var sw = Stopwatch.StartNew(); bool first = true;
                do
                {
                    var n = d.Name;
                    if (n == "." || n == "..") continue;
                    list.Add(new FileEntry(folder, n, d.Attributes, ((long)d.SizeHigh << 32) | d.SizeLow, ((long)d.WrittenHigh << 32) | d.WrittenLow) { Created = ((long)d.CreatedHigh << 32) | d.CreatedLow });
                    if ((first && (list.Count >= firstBatch || sw.ElapsedMilliseconds >= firstMs)) || list.Count >= 8192)
                    {
                        if (stop.IsCancellationRequested) return null;
                        batch(list); list = new List<FileEntry>(8192); first = false;
                    }
                } while (Native.FindNextFile(h, out d));
                if (stop.IsCancellationRequested) return null;
                if (list.Count > 0 || first) batch(list);
                return null;
            }
            finally { Native.FindClose(h); }
        }
        // one entry by full path (null = not there)
        public static FileEntry Stat(string full)
        {
            Native.FindData d;
            var h = Native.FindFirstFileEx(Native.Long(full), Native.FindExInfoBasic, out d, Native.FindExSearchNameMatch, IntPtr.Zero, 0);
            if (h == Native.Invalid) return null;
            Native.FindClose(h);
            var folder = Path.GetDirectoryName(full); if (folder == null) return null;
            return new FileEntry(folder, d.Name, d.Attributes, ((long)d.SizeHigh << 32) | d.SizeLow, ((long)d.WrittenHigh << 32) | d.WrittenLow) { Created = ((long)d.CreatedHigh << 32) | d.CreatedLow };
        }
    }

    // One folder (or one search) as the window sees it: every entry, the filtered + sorted view, the watcher.
    public class FolderModel : IDisposable
    {
        public readonly string Path;
        public readonly EntryList View = new EntryList();
        List<FileEntry> all = new List<FileEntry>();
        Dictionary<string, FileEntry> byName = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);
        public string Sort = "name"; public bool Desc; public bool ShowHidden; public bool SpaceMode;
        public string FoldersOnTop = FolderOrder.Auto; public bool GroupDates = true;   // 1.8 (the tab's choices)
        string filter = ""; Regex filterRx; string filterTag;
        public bool Loading { get; private set; }
        public string Error { get; private set; }
        public bool NeedsPassword, PasswordWrong;         // 1.12: an archive whose names are encrypted: no password yet / the last one didn't work
        public double FirstBatchMs = -1, FullMs = -1;     // the last load (tests and the status line)
        public event Action Changed;                      // counts / loading state / error
        public event Action ViewReset;                    // the view was rebuilt (the window keeps its selection by name)
        public bool IsSearch; public string Query; public string SearchVia; public bool SearchCapped; public string SearchNote;   // 1.11: SearchNote = how a content search went
        readonly Dispatcher ui;
        CancellationTokenSource cts; FileSystemWatcher watcher; DispatcherTimer flush;
        readonly object qLock = new object(); readonly HashSet<string> pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase); bool overflow;
        Stopwatch clock; DateTime lastRebuild;

        public readonly string Kind;                      // fs | zip (zips and 7-Zip archives) | recycle | mtp (phones, 1.3)
        public IRecycleBin RecycleSource;                 // the Recycle Bin view's source (real, or a fake in tests)
        public Func<FileEntry, bool> Extra;               // 1.4: a filter besides the name (the Recycle Bin's when / kind / size / from)
        public FolderModel(string path, Dispatcher dispatcher)
        {
            Path = path; ui = dispatcher;
            Kind = path == RecycleBin.Key ? "recycle" : MtpPath.Is(path) ? "mtp" : ZipPath.IsZip(path) ? "zip" : "fs";
            if (Kind == "fs" && GitStatus.Available) GitRoot = GitStatus.RepoRoot(path);   // 1.3: inside a Git working tree?
        }
        public bool IsVirtual { get { return Kind != "fs"; } }
        // folders before files - except in "What's using space" and the Recycle Bin (1.4: "biggest first" means biggest, folders or not)
        // 1.8: and only when "Keep folders on top" says so (Automatic: not when sorting by a date, like Explorer)
        public bool FoldersFirst { get { return !SpaceMode && Kind != "recycle" && FolderOrder.KeepFolders(FoldersOnTop, Sort); } }
        // 1.8: date groups (Today, Yesterday, ...) when sorting by Date modified / Date created and "Group by date" is on
        public bool Grouped { get { return GroupDates && !SpaceMode && FolderOrder.IsDateKey(Sort); } }
        public DateGroups Groups { get; private set; }
        DateGroups FreshGroups() { if (Groups == null || Groups.Stale) Groups = DateGroups.Current(); return Groups; }
        static void RankAll(List<FileEntry> list, DateGroups g, bool created) { if (g == null) return; foreach (var e in list) e.GroupRank = g.Rank(created ? e.Created : e.Modified); }
        public Comparison<FileEntry> Cmp() { return Sorter.For(Sort, Desc, FoldersFirst, Grouped); }
        public int TotalCount { get { return all.Count(e => Visible(e)); } }
        public IEnumerable<FileEntry> All { get { return all; } }
        public string Filter { get { return filter; } set { SetFilter(value); } }

        public bool Visible(FileEntry e)
        {
            if (e.IsHidden && !ShowHidden) return false;
            if (e.IsSystemHidden) return false;   // protected OS files (hidden + system) stay hidden, like Explorer's default
            return true;
        }
        bool Passes(FileEntry e)
        {
            if (!Visible(e)) return false;
            if (Extra != null && !Extra(e)) return false;   // 1.4: the Recycle Bin's filters
            if (filter.Length == 0) return true;
            if (filterTag != null) { var t = e.TagNames; return t != null && t.Contains(filterTag); }   // 1.2: "tag:red"
            if (filterRx != null) return filterRx.IsMatch(e.Name);
            return e.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }
        void SetFilter(string f)
        {
            f = (f ?? "").Trim(); if (f == filter) return;
            filter = f; filterTag = TagStore.TagOfQuery(f);
            filterRx = f.IndexOfAny(new[] { '*', '?' }) >= 0 ? new Regex("^" + Regex.Escape(f).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) : null;
            Rebuild();
        }

        // ---- loading
        public void Load()
        {
            Stop();
            var stop = (cts = new CancellationTokenSource()).Token;
            all.Clear(); byName.Clear(); View.ResetTo(new List<FileEntry>());
            Loading = true; Error = null; FirstBatchMs = FullMs = -1; clock = Stopwatch.StartNew(); lastRebuild = DateTime.MinValue;
            Fire();
            var path = Path; var sortKey = Sort; var desc = Desc; var foldersFirst = FoldersFirst; var groups = Grouped ? FreshGroups() : null; bool created = Sort == "created";
            if (Kind == "mtp" && !IsSearch)
            {
                // 1.3: a phone / camera folder - rows show up as the device answers (it can be slow); no watcher
                var mt = new Thread(() =>
                {
                    string err = null; var acc = new List<FileEntry>(); var sent = Stopwatch.StartNew(); bool first = true; int sentUpTo = 0;
                    try
                    {
                        err = MtpBrowse.List(path, stop, b =>
                        {
                            acc.AddRange(b);
                            if (first || sent.ElapsedMilliseconds > 300) { first = false; sent.Restart(); var copy = acc.GetRange(sentUpTo, acc.Count - sentUpTo); sentUpTo = acc.Count; ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) AddBatch(copy); }), DispatcherPriority.Normal); }
                        });
                    }
                    catch (Exception e) { err = e.Message; }
                    if (stop.IsCancellationRequested) return;
                    var dict = new Dictionary<string, FileEntry>(acc.Count, StringComparer.OrdinalIgnoreCase); var unique = new List<FileEntry>(acc.Count);
                    foreach (var e in acc) if (!dict.ContainsKey(e.Name)) { dict[e.Name] = e; unique.Add(e); }
                    try { RankAll(unique, groups, created); unique.Sort(Sorter.For(sortKey, desc, foldersFirst, groups != null)); } catch { }
                    ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) DoneSorted(unique, dict, sortKey, desc, foldersFirst, groups != null, err); }), DispatcherPriority.Normal);
                }) { IsBackground = true, Name = "list phone" };
                mt.Start();
                return;
            }
            if (Kind != "fs" && !IsSearch)
            {
                // a zip (read only, System.IO.Compression) or the Recycle Bin (the shell's namespace): listed whole, no watcher
                var kind = Kind; var bin = RecycleSource ?? RecycleBin.Default;
                var vt = new Thread(() =>
                {
                    string err = null; List<FileEntry> got = null; PasswordNeededException pw = null;
                    try { got = kind == "zip" ? ZipBrowse.List(path) : bin.List(); } catch (PasswordNeededException e) { pw = e; err = e.Message; } catch (Exception e) { err = e.Message; }
                    if (got == null) got = new List<FileEntry>();
                    var dict = new Dictionary<string, FileEntry>(got.Count, StringComparer.OrdinalIgnoreCase); var unique = new List<FileEntry>(got.Count);
                    foreach (var e in got) { var key = kind == "recycle" ? e.Name + "\u0001" + e.Tag : e.Name; if (!dict.ContainsKey(key)) { dict[key] = e; unique.Add(e); } }
                    try { RankAll(unique, groups, created); unique.Sort(Sorter.For(sortKey, desc, foldersFirst, groups != null)); } catch { }
                    ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) { NeedsPassword = pw != null; PasswordWrong = pw != null && pw.Wrong; FirstBatchMs = clock.Elapsed.TotalMilliseconds; DoneSorted(unique, dict, sortKey, desc, foldersFirst, groups != null, err); } }), DispatcherPriority.Normal);
                }) { IsBackground = true, Name = "list " + kind };
                vt.SetApartmentState(ApartmentState.STA); vt.Start();
                return;
            }
            if (!IsSearch) StartWatcher();
            // the walker thread also does the heavy part at the end (sorting every entry, the name lookup), so the UI thread only
            // swaps lists: a 100,000-file folder never blocks the window for the length of a sort
            var t = new Thread(() =>
            {
                string err = null; var acc = new List<FileEntry>(); var sent = Stopwatch.StartNew(); bool first = true; int sentUpTo = 0;
                try
                {
                    err = DirLister.List(path, stop, b =>
                    {
                        acc.AddRange(b);
                        if (first || sent.ElapsedMilliseconds > 400)
                        {
                            first = false; sent.Restart();
                            var copy = acc.GetRange(sentUpTo, acc.Count - sentUpTo); sentUpTo = acc.Count;
                            ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) AddBatch(copy); }), DispatcherPriority.Normal);
                        }
                    }, 250, 15);
                }
                catch (Exception e) { err = e.Message; }
                if (stop.IsCancellationRequested) return;
                var dict = new Dictionary<string, FileEntry>(acc.Count, StringComparer.OrdinalIgnoreCase); var unique = new List<FileEntry>(acc.Count);
                foreach (var e in acc) if (!dict.ContainsKey(e.Name)) { dict[e.Name] = e; unique.Add(e); }
                try { RankAll(unique, groups, created); unique.Sort(Sorter.For(sortKey, desc, foldersFirst, groups != null)); } catch { }
                ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) DoneSorted(unique, dict, sortKey, desc, foldersFirst, groups != null, err); }), DispatcherPriority.Normal);
            }) { IsBackground = true, Name = "list folder" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
        void DoneSorted(List<FileEntry> sorted, Dictionary<string, FileEntry> dict, string sortKey, bool desc, bool foldersFirst, bool grouped, string err)
        {
            // entries that came in through AddBatch are the same objects (the batches were copies of the walker's lists)
            all = sorted; byName = dict;
            Loading = false; Error = err; FullMs = clock.Elapsed.TotalMilliseconds;
            if (sortKey != Sort || desc != Desc || foldersFirst != FoldersFirst || grouped != Grouped || (grouped && Groups != null && Groups.Stale)) Rebuild();
            else
            {
                var list = new List<FileEntry>(sorted.Count);
                foreach (var e in sorted) if (Passes(e)) list.Add(e);
                lastRebuild = DateTime.UtcNow; View.ResetTo(list);
                var h = ViewReset; if (h != null) h();
            }
            Fire();
            ApplyPending();
            GitRefreshSoon();
        }

        // ---- 1.3: Git badges (git status, read only, off the UI thread; debounced after watcher changes)
        public string GitRoot;
        DispatcherTimer gitSoon; int gitGen; public int GitRuns; public string GitError;   // tests
        public event Action GitUpdated;
        public void GitRefreshSoon()
        {
            if (GitRoot == null || Kind != "fs" || IsSearch || Snap.On && GitStatus.FakeStatus == null) return;
            if (gitSoon == null) { gitSoon = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(600) }; gitSoon.Tick += (s, e) => { gitSoon.Stop(); GitRefreshNow(); }; }
            gitSoon.Stop(); gitSoon.Start();
        }
        public void GitRefreshNow()
        {
            var root = GitRoot; if (root == null) return;
            var gen = ++gitGen; var folder = Path;
            if (GitStatus.FakeStatus != null) { ApplyGit(GitStatus.FakeStatus(root, folder), null); return; }
            var t = new Thread(() =>
            {
                string err; var map = GitStatus.Run(root, folder, 5000, out err);
                ui.BeginInvoke(new Action(() => { if (gen == gitGen && cts != null) ApplyGit(map, err); }));
            }) { IsBackground = true, Name = "git status", Priority = ThreadPriority.BelowNormal };
            t.Start();
        }
        void ApplyGit(Dictionary<string, string> map, string err)
        {
            GitRuns++; GitError = err; if (map == null) return;
            foreach (var e in all) { string b; e.SetGit(map.TryGetValue(e.Name, out b) ? b : null); }
            var h = GitUpdated; if (h != null) h();
        }
        // a search: entries arrive from outside (Search.cs)
        public CancellationToken BeginExternal()
        {
            Stop(); cts = new CancellationTokenSource();
            all.Clear(); byName.Clear(); View.ResetTo(new List<FileEntry>());
            Loading = true; Error = null; clock = Stopwatch.StartNew(); lastRebuild = DateTime.MinValue; FirstBatchMs = FullMs = -1; Fire();
            return cts.Token;
        }
        public void AddBatch(List<FileEntry> batch)
        {
            bool first = all.Count == 0;
            foreach (var e in batch) { if (IsSearch) { all.Add(e); continue; } FileEntry old; if (byName.TryGetValue(e.Name, out old)) continue; byName[e.Name] = e; all.Add(e); }
            if (first) { FirstBatchMs = clock.Elapsed.TotalMilliseconds; Rebuild(); }
            else if ((DateTime.UtcNow - lastRebuild).TotalMilliseconds > 400) Rebuild();
            Fire();
        }
        public void Done(string err)
        {
            Loading = false; Error = err; FullMs = clock.Elapsed.TotalMilliseconds;
            Rebuild(); Fire();
            ApplyPending();
        }
        public void Reload() { if (!IsSearch) Load(); }

        public void Rebuild()
        {
            var list = new List<FileEntry>(all.Count);
            foreach (var e in all) if (Passes(e)) list.Add(e);
            if (Grouped) RankAll(list, FreshGroups(), Sort == "created");
            list.Sort(Cmp());
            lastRebuild = DateTime.UtcNow;
            View.ResetTo(list);
            var h = ViewReset; if (h != null) h();
        }
        public void SetSort(string key, bool desc) { Sort = key; Desc = desc; Rebuild(); }
        void Fire() { var h = Changed; if (h != null) h(); }

        // ---- the watcher
        void StartWatcher()
        {
            try
            {
                if (watcher != null) { watcher.EnableRaisingEvents = false; watcher.Dispose(); watcher = null; }
                if (Snap.On || !Directory.Exists(Path)) return;
                watcher = new FileSystemWatcher(Path) { IncludeSubdirectories = false, InternalBufferSize = 65536,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.Attributes };
                FileSystemEventHandler on = (s, e) => Queue(e.Name);
                watcher.Created += on; watcher.Changed += on; watcher.Deleted += on;
                watcher.Renamed += (s, e) => { Queue(e.OldName); Queue(e.Name); };
                watcher.Error += (s, e) => { lock (qLock) overflow = true; Kick(); };
                watcher.EnableRaisingEvents = true;
            }
            catch { watcher = null; }
        }
        void Queue(string name) { if (string.IsNullOrEmpty(name) || name.IndexOf('\\') >= 0) return; lock (qLock) pending.Add(name); Kick(); }
        void Kick()
        {
            ui.BeginInvoke(new Action(() =>
            {
                if (flush == null) { flush = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(120) }; flush.Tick += (s, e) => { flush.Stop(); ApplyPending(); }; }
                if (!flush.IsEnabled) flush.Start();
            }));
        }
        public int ChangesApplied;   // tests
        public void ApplyPending()
        {
            if (Loading) return;   // applied when the listing finishes
            List<string> names; bool over;
            lock (qLock) { names = pending.ToList(); pending.Clear(); over = overflow; overflow = false; }
            if (over) { Load(); return; }
            if (names.Count == 0) return;
            var changes = new List<KeyValuePair<string, FileEntry>>();
            foreach (var n in names) changes.Add(new KeyValuePair<string, FileEntry>(n, DirLister.Stat(System.IO.Path.Combine(Path, n))));
            Apply(changes);
            GitRefreshSoon();
        }
        // name -> what's there now (null = gone). Small batches change the view in place; big ones rebuild it.
        public void Apply(List<KeyValuePair<string, FileEntry>> changes)
        {
            bool dayChanged = Grouped && (Groups == null || Groups.Stale);   // 1.8: a new day - every entry may change group, so rebuild
            var groups = Grouped ? FreshGroups() : null; bool created = Sort == "created"; var cmp = Cmp();
            bool rebuild = changes.Count > 400 || dayChanged; bool added = false;
            foreach (var c in changes)
            {
                FileEntry old; byName.TryGetValue(c.Key, out old);
                var now = c.Value;
                if (now != null && !string.Equals(now.Name, c.Key, StringComparison.Ordinal) && !string.Equals(now.Name, c.Key, StringComparison.OrdinalIgnoreCase)) now = null;
                if (old == null && now == null) continue;
                ChangesApplied++;
                if (now == null)
                {
                    byName.Remove(old.Name); all.Remove(old);
                    if (!rebuild) { int i = View.Items.IndexOf(old); if (i >= 0) View.RemoveAtIndex(i); }
                    continue;
                }
                if (old == null)
                {
                    byName[now.Name] = now; all.Add(now); added = true; if (groups != null) now.GroupRank = groups.Rank(created ? now.Created : now.Modified);
                    if (!rebuild && Passes(now)) { int i = View.Items.BinarySearch(now, Comparer<FileEntry>.Create(cmp)); View.InsertAt(i < 0 ? ~i : i, now); }
                    continue;
                }
                bool keyChange = (Sort == "date" && old.Modified != now.Modified) || (Sort == "size" && old.Size != now.Size) || old.Attr != now.Attr || old.Name != now.Name;
                if (old.Name != now.Name) { byName.Remove(old.Name); old.RenameTo(now.Name); byName[now.Name] = old; }
                old.Refresh(now.Attr, now.Size, now.Modified);
                if (groups != null) { int r = groups.Rank(created ? old.Created : old.Modified); if (r != old.GroupRank) { old.GroupRank = r; keyChange = true; } }
                if (keyChange && !rebuild)
                {
                    int i = View.Items.IndexOf(old); if (i >= 0) View.RemoveAtIndex(i);
                    if (Passes(old)) { int j = View.Items.BinarySearch(old, Comparer<FileEntry>.Create(cmp)); View.InsertAt(j < 0 ? ~j : j, old); }
                }
            }
            if (rebuild) Rebuild();
            Fire();
            if (added) { var h = Added; if (h != null) h(); }
        }
        public event Action Added;   // 1.8: something new showed up (Hallow Torrents may have started a download here)
        public FileEntry Find(string name) { FileEntry e; return name != null && byName.TryGetValue(name, out e) ? e : null; }

        public void Stop() { if (cts != null) { cts.Cancel(); cts = null; } }
        public void Dispose()
        {
            Stop();
            if (watcher != null) { try { watcher.EnableRaisingEvents = false; watcher.Dispose(); } catch { } watcher = null; }
            if (flush != null) flush.Stop();
            if (gitSoon != null) gitSoon.Stop();
            gitGen++;
        }
        // --snap / tests: made-up entries, no disk
        public void LoadFake(List<FileEntry> entries)
        {
            Stop(); all.Clear(); byName.Clear();
            foreach (var e in entries) { all.Add(e); if (!IsSearch) byName[e.Name] = e; }
            Loading = false; Error = null; Rebuild(); Fire();
        }
    }
}
