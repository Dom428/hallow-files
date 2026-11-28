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
        [OnDeserializing] void D(StreamingContext c) { View = "details"; Sort = "name"; }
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

        [OnDeserializing] void Defaults(StreamingContext c) { ShowExtensions = true; TypingFilters = true; DefaultView = "details"; SidebarWidth = 210; PreviewWidth = 330; PreviewHandlers = true; ConfirmDualCopy = true; RestoreSession = true; UseHallowAccent = true; Look = HallowFiles.Look.Follow; }

        public void Fix()
        {
            if (Recent == null) Recent = new List<string>();
            Recent = Recent.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase).Take(24).ToList();
            if (Pins != null) Pins = Pins.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (FmBackup == null) FmBackup = new Dictionary<string, string>();
            if (FmCreatedKeys == null) FmCreatedKeys = new List<string>();
            if (DefaultView != "icons") DefaultView = "details";
            if (SidebarWidth < 140 || SidebarWidth > 480) SidebarWidth = 210;
            if (PreviewWidth < 200 || PreviewWidth > 900) PreviewWidth = 330;
            Look = HallowFiles.Look.Normalize(Look);
        }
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
