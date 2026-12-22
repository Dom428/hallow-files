// Hallow Files settings: %APPDATA%\HallowFiles\settings.json (look, view choices, pins, recent folders), session.json (the open
// windows and tabs, restored at the next start), status.json (counts only), crashes\. Nothing here is ever sent anywhere.
// Developer tests: HALLOW_FILES_TESTDIR = the data folder; then no shell registry change is possible (a fake registry file in the
// test folder stands in), no update check, its own pipe and mutex, and file operations refuse any path outside the test folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace HallowFiles
{
    public static class Paths
    {
        static string Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrWhiteSpace(v) ? null : v.Trim(); }
        public static string TestDir { get { return Env("HALLOW_FILES_TESTDIR"); } }
        public static bool TestMode { get { return TestDir != null; } }
        public static string Dir { get { return TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowFiles"); } }
        public static string Session { get { return Path.Combine(Dir, "session.json"); } }
        // Hallow Find's index (read only): %LOCALAPPDATA%\HallowFind\index.bin; tests: <test dir>\HallowFind\index.bin
        public static string FindIndex
        {
            get
            {
                var e = Env("HALLOW_FILES_FIND_INDEX"); if (e != null) return e;
                if (TestMode) return Path.Combine(TestDir, "HallowFind", "index.bin");
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HallowFind", "index.bin");
            }
        }
        // true when path is the test folder or inside it (file operations in test mode are limited to it)
        public static bool InTestDir(string path)
        {
            if (!TestMode || string.IsNullOrEmpty(path)) return false;
            try
            {
                var t = Path.GetFullPath(TestDir).TrimEnd('\\') + "\\"; var p = Path.GetFullPath(path).TrimEnd('\\') + "\\";
                return p.StartsWith(t, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
    }

    [DataContract]
    public class TabState
    {
        [DataMember] public string Path;            // null / "" = Home
        [DataMember] public string View = "details";   // details | icons
        [DataMember] public string Sort = "name";   // name | date | type | size
        [DataMember] public bool Desc;
        [DataMember] public string FoldersOnTop;    // 1.8: this tab's own "Keep folders on top" (auto / always / never; null = the global choice)
        [DataMember] public string GroupByDate;     // 1.8: this tab's own "Group by date" (on / off; null = the global choice)
        [OnDeserializing] void D(StreamingContext c) { View = "details"; Sort = "name"; }
    }
    // 1.1: what a folder looked like when you last changed its view, sort or columns (per-folder view memory; settings.json only)
    [DataContract]
    public class FolderView
    {
        [DataMember] public string View = "details", Sort = "name";
        [DataMember] public bool Desc;
        [DataMember] public List<string> Columns;   // besides Name, in order: status date created type size dims duration (null = the default set)
        [DataMember] public long Used;              // last change (UTC ticks) - the oldest are dropped past 500 folders
        [DataMember] public string FoldersOnTop;    // 1.8: the folder's own "Keep folders on top" (null = the global choice; 1.7 files have none)
        [DataMember] public string GroupByDate;     // 1.8: the folder's own "Group by date" (on / off; null = the global choice)
    }
    [DataContract]
    public class PaneState
    {
        [DataMember] public List<TabState> Tabs = new List<TabState>();
        [DataMember] public int Active;
        [OnDeserializing] void D(StreamingContext c) { Tabs = new List<TabState>(); }
    }
    [DataContract]
    public class WindowState
    {
        [DataMember] public double Left = double.NaN, Top = double.NaN, Width = 1280, Height = 800;
        [DataMember] public bool Maximized, Dual, Preview;
        [DataMember] public int ActivePane;
        [DataMember] public List<PaneState> Panes = new List<PaneState>();
        [OnDeserializing] void D(StreamingContext c) { Left = Top = double.NaN; Width = 1280; Height = 800; Panes = new List<PaneState>(); }
    }
    // 1.3: a named set of tabs (both panes) - settings.json
    [DataContract]
    public class Workspace
    {
        [DataMember] public string Name;
        [DataMember] public bool Dual;
        [DataMember] public int ActivePane;
        [DataMember] public List<PaneState> Panes = new List<PaneState>();
        [DataMember] public string Saved;   // when (ISO, local)
        [OnDeserializing] void D(StreamingContext c) { Panes = new List<PaneState>(); }
        public int TabCount { get { return Panes.Take(Dual ? 2 : 1).Sum(p => p.Tabs.Count); } }
    }
    [DataContract]
    public class SessionData
    {
        [DataMember] public List<WindowState> Windows = new List<WindowState>();
        [OnDeserializing] void D(StreamingContext c) { Windows = new List<WindowState>(); }
        public static SessionData Load() { var s = JsonFile.Read<SessionData>(Paths.Session); if (s == null) s = new SessionData(); if (s.Windows == null) s.Windows = new List<WindowState>(); s.Windows.RemoveAll(w => w == null || w.Panes == null || w.Panes.Count == 0); return s; }
        public bool Save() { return !FilesSettings.Frozen && JsonFile.Write(Paths.Session, this); }
    }

    [DataContract]
    public class FilesSettings
    {
        public static bool Frozen;   // --snap: never saved
        static string FilePath { get { return Path.Combine(Paths.Dir, "settings.json"); } }

        // ---- view
        [DataMember] public bool ShowHidden;                 // hidden files (Explorer's default: off); protected system files stay hidden
        [DataMember] public bool ShowExtensions = true;      // ".txt" in names (Explorer's default hides them - Hallow shows them)
        [DataMember] public bool TypingFilters = true;       // typing in the list filters it (off = jump to the name, like Explorer)
        [DataMember] public string DefaultView = "details";
        [DataMember] public double SidebarWidth = 210, PreviewWidth = 330;
        [DataMember] public bool SizeColumn;                 // folder sizes in the Size column, worked out in the background
        [DataMember] public bool PreviewHandlers = true;     // PDFs / Office files through Windows' preview handlers
        [DataMember] public bool ConfirmDualCopy = true;     // F5 / F6 in dual-pane mode ask first
        [DataMember] public bool RestoreSession = true;
        // ---- 1.1
        [DataMember] public bool RememberFolderViews = true; // each folder keeps its own view, sort and columns
        [DataMember] public Dictionary<string, FolderView> FolderViews;
        [DataMember] public List<string> Columns;            // the default columns besides Name (null = Date modified, Type, Size)
        [DataMember] public bool OpenZipsInside = true;      // a .zip opens as a read-only folder (off = with whatever Windows opens zips with)
        // ---- 1.2
        [DataMember] public bool CompareDeep = true;         // compare folders: with every subfolder
        [DataMember] public bool CompareContents;            // compare folders: also the contents (SHA-256) of files that look the same
        [DataMember] public ResizeOptions Resize;            // the last resize / convert choices
        [DataMember] public List<string> RecentFiles;        // files opened from Hallow Files, newest first, at most 20 (Home)
        // ---- 1.3
        [DataMember] public List<Workspace> Workspaces;      // saved sets of tabs (both panes), by name
        [DataMember] public long DupesMinSize = 1;           // find duplicates: files smaller than this are left out (bytes)
        // ---- 1.4: the Recycle Bin
        [DataMember] public bool BigDeleteWarn = true;       // ask before Hallow moves more than BigDeleteItems items / BigDeleteGB to the bin
        [DataMember] public int BigDeleteItems = 1000;
        [DataMember] public double BigDeleteGB = 10;
        [DataMember] public bool AutoClean;                  // empty bin items deleted more than AutoCleanDays ago (off unless you turn it on)
        [DataMember] public int AutoCleanDays = 30;
        [DataMember] public string AutoCleanLast;            // the last run (UTC, ISO) - at most once a day
        [DataMember] public string AutoCleanNote;            // what it removed then (one line)
        // ---- 1.6: Tidy up
        [DataMember] public bool TidyRule;                   // keep sorting new downloads (off unless you turn it on)
        [DataMember] public string TidyRuleSince;            // when it was turned on (UTC, ISO): only files that arrive after that are sorted
        [DataMember] public string TidyMode = "type";        // sort by type | month
        [DataMember] public List<string> TidyDismissed;      // folders whose "Tidy up?" suggestion you closed
        // ---- 1.7
        [DataMember] public Dictionary<string, string> TagNames;   // your own names for the colour tags ("red" -> "Urgent"); missing = the colour's name
        [DataMember] public List<NetPlace> NetPlaces;        // network locations you added to the sidebar (paths only - never a password)
        // ---- 1.8
        [DataMember] public string FoldersOnTop = FolderOrder.Auto;   // Keep folders on top: auto (like Explorer: not when sorting by a date) | always | never
        [DataMember] public bool GroupByDate = true;         // Today / Yesterday / ... groups when sorting by a date
        [DataMember] public bool ShowTorrents = true;        // Hallow Torrents' state on the files it downloads (badges, the Torrent column)
        [DataMember] public bool CompactMenu = true;         // 1.11: right-click shows Hallow's short menu first ("Show more options" = Windows' full one)
        [DataMember] public bool ContentIndex = true;        // 1.11: searches inside files use Windows Search's index when it covers the folder (off: always read the files)
        // ---- 1.9: Gloam (its Jellyfin server) - off until set up
        [DataMember] public bool GloamOn;                    // "On Gloam" badges on video files and release folders
        [DataMember] public string GloamServer;              // Jellyfin's address (http://host:8096)
        [DataMember] public string GloamKey;                 // the API key, encrypted with Windows' DPAPI for this Windows user ("dpapi:..."); never in plain text
        // ---- Home
        [DataMember] public List<string> Pins;               // null = the default pins (Desktop, Downloads, Documents, Pictures)
        [DataMember] public List<string> Recent;             // newest first, at most 24
        // ---- "Open folders with Hallow Files": what was in the registry before (so Undo puts it back exactly)
        [DataMember] public Dictionary<string, string> FmBackup;
        [DataMember] public List<string> FmCreatedKeys;
        // ---- family
        [DataMember] public bool UseHallowAccent = true;
        [DataMember] public string Look = HallowFiles.Look.Follow;
        [DataMember] public string LastUpdateCheck;
        [DataMember] public string LastCrashShown;

        [OnDeserializing] void Defaults(StreamingContext c) { ShowExtensions = true; TypingFilters = true; DefaultView = "details"; SidebarWidth = 210; PreviewWidth = 330; PreviewHandlers = true; ConfirmDualCopy = true; RestoreSession = true; RememberFolderViews = true; OpenZipsInside = true; CompareDeep = true; DupesMinSize = 1; BigDeleteWarn = true; BigDeleteItems = 1000; BigDeleteGB = 10; AutoCleanDays = 30; TidyMode = "type"; FoldersOnTop = FolderOrder.Auto; GroupByDate = true; ShowTorrents = true; CompactMenu = true; ContentIndex = true; UseHallowAccent = true; Look = HallowFiles.Look.Follow; }

        public void Fix()
        {
            if (Recent == null) Recent = new List<string>();
            if (Workspaces == null) Workspaces = new List<Workspace>();
            Workspaces = Workspaces.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Name) && x.Panes != null && x.Panes.Count > 0).GroupBy(x => x.Name.Trim(), StringComparer.OrdinalIgnoreCase).Select(g => g.Last()).Take(50).ToList();
            if (DupesMinSize < 0) DupesMinSize = 1;
            if (BigDeleteItems < 1) BigDeleteItems = 1000;
            if (BigDeleteGB <= 0 || double.IsNaN(BigDeleteGB) || double.IsInfinity(BigDeleteGB)) BigDeleteGB = 10;
            if (AutoCleanDays < 1 || AutoCleanDays > 3650) AutoCleanDays = 30;
            if (TidyMode != "month") TidyMode = "type";
            FoldersOnTop = FolderOrder.Normalize(FoldersOnTop);
            if (TidyDismissed == null) TidyDismissed = new List<string>();
            TidyDismissed = TidyDismissed.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase).Take(200).ToList();
            if (TagNames == null) TagNames = new Dictionary<string, string>();
            TagNames = TagNames.Where(kv => kv.Key != null && TagColors.All.Contains(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value)).ToDictionary(kv => kv.Key, kv => TagColors.CleanName(kv.Value));
            if (NetPlaces == null) NetPlaces = new List<NetPlace>();
            NetPlaces = NetPlaces.Where(n => n != null && n.Path != null && NetLocations.Check(n.Path, false) == null).GroupBy(n => n.Path.TrimEnd('\\'), StringComparer.OrdinalIgnoreCase).Select(g => g.First()).Take(50).ToList();
            foreach (var n in NetPlaces) if (string.IsNullOrWhiteSpace(n.Name)) n.Name = NetLocations.DefaultName(n.Path);
            if (RecentFiles == null) RecentFiles = new List<string>();
            RecentFiles = RecentFiles.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList();
            if (FolderViews == null) FolderViews = new Dictionary<string, FolderView>(StringComparer.OrdinalIgnoreCase);
            else if (!(FolderViews.Comparer is StringComparer)) FolderViews = new Dictionary<string, FolderView>(FolderViews.Where(kv => kv.Key != null && kv.Value != null).GroupBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Value), StringComparer.OrdinalIgnoreCase);
            if (Columns != null) Columns = Cols.Clean(Columns);
            Recent = Recent.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase).Take(24).ToList();
            if (Pins != null) Pins = Pins.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (FmBackup == null) FmBackup = new Dictionary<string, string>();
            if (FmCreatedKeys == null) FmCreatedKeys = new List<string>();
            if (DefaultView != "icons") DefaultView = "details";
            if (SidebarWidth < 140 || SidebarWidth > 480) SidebarWidth = 210;
            if (PreviewWidth < 200 || PreviewWidth > 900) PreviewWidth = 330;
            Look = HallowFiles.Look.Normalize(Look);
        }
        public void AddRecentFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            RecentFiles.RemoveAll(r => string.Equals(r, path, StringComparison.OrdinalIgnoreCase));
            RecentFiles.Insert(0, path); if (RecentFiles.Count > 20) RecentFiles.RemoveRange(20, RecentFiles.Count - 20);
        }
        public static string ViewKey(string folder) { return folder == null ? null : folder.TrimEnd('\\').ToLowerInvariant(); }
        public FolderView ViewFor(string folder) { FolderView v; return folder != null && RememberFolderViews && FolderViews.TryGetValue(ViewKey(folder), out v) ? v : null; }
        public void RememberView(string folder, string view, string sort, bool desc, List<string> columns) { RememberView(folder, view, sort, desc, columns, null, null); }
        public void RememberView(string folder, string view, string sort, bool desc, List<string> columns, string foldersOnTop, string groupByDate)
        {
            if (folder == null || !RememberFolderViews) return;
            FolderViews[ViewKey(folder)] = new FolderView { View = view, Sort = sort, Desc = desc, Columns = columns == null ? null : columns.ToList(), Used = NextUsed(), FoldersOnTop = foldersOnTop, GroupByDate = groupByDate };
            if (FolderViews.Count > 500) foreach (var k in FolderViews.OrderBy(kv => kv.Value.Used).Take(FolderViews.Count - 500).Select(kv => kv.Key).ToList()) FolderViews.Remove(k);
        }
        // strictly increasing, so "the oldest go" never depends on two folders getting the same clock tick (1.2 fix: a flaky test)
        static long lastUsed;
        static long NextUsed() { var n = DateTime.UtcNow.Ticks; if (n <= lastUsed) n = lastUsed + 1; lastUsed = n; return n; }
        public List<string> DefaultColumns { get { return Columns ?? Cols.Default.ToList(); } }
        public void AddRecent(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            Recent.RemoveAll(r => string.Equals(r, path, StringComparison.OrdinalIgnoreCase));
            Recent.Insert(0, path); if (Recent.Count > 24) Recent.RemoveRange(24, Recent.Count - 24);
        }

        static DataContractJsonSerializer Ser() { return new DataContractJsonSerializer(typeof(FilesSettings), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }); }
        public static FilesSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    using (var f = File.OpenRead(FilePath)) { var s = (FilesSettings)Ser().ReadObject(f); if (s != null) { s.Fix(); return s; } }
            }
            catch { }
            var d = new FilesSettings(); d.Fix(); return d;
        }
        static readonly object saveLock = new object();
        public void Save()
        {
            if (Frozen) return;
            lock (saveLock)
            {
                try
                {
                    Directory.CreateDirectory(Paths.Dir);
                    var tmp = FilePath + ".tmp";
                    using (var f = File.Create(tmp)) Ser().WriteObject(f, this);
                    if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                }
                catch { }
            }
        }
    }

    // 1.7: a network location in the sidebar - a UNC folder or a mapped drive; Windows keeps any password (never Hallow)
    [DataContract]
    public class NetPlace
    {
        [DataMember] public string Name, Path;
    }

    // the list's columns besides Name (in display order)
    public static class Cols
    {
        public static readonly string[] All = { "git", "tags", "torrent", "status", "date", "created", "type", "size", "dims", "duration" };   // 1.3: git (only in a Git working tree); 1.7: tags; 1.8: torrent (Hallow Torrents)
        public static readonly string[] Default = { "date", "type", "size" };
        public static string Label(string k)
        {
            switch (k) { case "git": return "Git"; case "tags": return "Tags"; case "torrent": return "Torrent"; case "status": return "Status"; case "date": return "Date modified"; case "created": return "Date created"; case "type": return "Type"; case "size": return "Size"; case "dims": return "Dimensions"; case "duration": return "Duration"; default: return k; }
        }
        public static List<string> Clean(IEnumerable<string> keys) { var set = new HashSet<string>(keys ?? new string[0]); return All.Where(set.Contains).ToList(); }
    }

    // small JSON file helper (atomic write: temp file, then replace)
    public static class JsonFile
    {
        public static T Read<T>(string path) where T : class
        {
            try { if (File.Exists(path)) using (var f = File.OpenRead(path)) return (T)new DataContractJsonSerializer(typeof(T), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).ReadObject(f); }
            catch { }
            return null;
        }
        public static bool Write<T>(string path, T value)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var tmp = path + ".tmp";
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    new DataContractJsonSerializer(typeof(T), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).WriteObject(f, value);
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                return true;
            }
            catch { return false; }
        }
    }
}
