// Hallow Files 1.6 - Tidy up: it only ever PROPOSES. Auto-sort suggests moving the loose files of a folder into sub-folders by type
// (Pictures, Videos, Music, Documents, Archives, Installers, Code, Other) or by month ("2026-11"); the junk finder suggests leftover
// partial downloads, old installers, empty folders, duplicates, big old files and old user temp files, grouped with sizes. Nothing
// changes until you tick, press Apply and say yes once more. Removals only ever go to the Recycle Bin (anything that can't go there
// is skipped and listed - never deleted for good instead); moves never overwrite (a clash gets " (2)"); every tidy is logged so Undo
// moves everything back and restores the recycled items through the Recycle Bin code (IRecycleBin.Restore).
// Never touched: folders (by the sort), shortcuts, hidden / system files, files in use, cloud placeholders (online-only files are
// never opened, so never downloaded), anything inside a git repository / project (.git, package.json, *.sln ... up the tree),
// Windows, Program Files, ProgramData, other users, AppData (except the user's own Temp for the temp group) and game libraries.
// Tests (HALLOW_FILES_TESTDIR) get a made-up profile inside the test folder and a FAKE Recycle Bin; nothing outside it is touched.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Threading;

namespace HallowFiles
{
    // ---------------------------------------------------------------- where things are (real, or made up for tests / --snap)
    public class TidyEnv
    {
        public string Windows, UsersRoot, Profile, LocalTemp, Downloads, Desktop;
        public List<string> ProgramDirs = new List<string>();   // Program Files, Program Files (x86), ProgramData
        public List<string> GameRoots = new List<string>();     // Steam / Epic / Xbox ... libraries found on this PC
        public List<string> KnownFolders = new List<string>();  // Documents, Pictures ... (never proposed as "empty")

        static TidyEnv current;
        public static TidyEnv Current { get { if (current == null) current = Paths.TestMode ? ForTest(Paths.TestDir) : Snap.On ? Made() : Real(); return current; } set { current = value; } }

        public static TidyEnv Real()
        {
            var e = new TidyEnv();
            Func<Environment.SpecialFolder, string> sf = f => { try { var p = Environment.GetFolderPath(f); return string.IsNullOrEmpty(p) ? null : p; } catch { return null; } };
            e.Windows = sf(Environment.SpecialFolder.Windows) ?? @"C:\Windows";
            e.Profile = sf(Environment.SpecialFolder.UserProfile);
            e.UsersRoot = e.Profile == null ? @"C:\Users" : Path.GetDirectoryName(e.Profile.TrimEnd('\\'));
            e.LocalTemp = Path.Combine(sf(Environment.SpecialFolder.LocalApplicationData) ?? "", "Temp");
            e.Downloads = Places.DownloadsPath;
            e.Desktop = Places.Known(Places.Desktop) ?? sf(Environment.SpecialFolder.DesktopDirectory);
            foreach (var f in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData }) { var p = sf(f); if (p != null) e.ProgramDirs.Add(p); }
            foreach (var f in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.DesktopDirectory }) { var p = sf(f); if (p != null) e.KnownFolders.Add(p); }
            if (e.Downloads != null) e.KnownFolders.Add(e.Downloads);
            try { e.GameRoots.AddRange(GameCheck.LibraryRoots()); } catch { }
            return e;
        }
        // tests: a made-up C:\ inside the test folder
        public static TidyEnv ForTest(string root)
        {
            var c = Path.Combine(root, "tidy-pc"); var prof = Path.Combine(c, "Users", "you");
            var e = new TidyEnv { Windows = Path.Combine(c, "Windows"), UsersRoot = Path.Combine(c, "Users"), Profile = prof, LocalTemp = Path.Combine(prof, "AppData", "Local", "Temp"), Downloads = Path.Combine(prof, "Downloads"), Desktop = Path.Combine(prof, "Desktop") };
            e.ProgramDirs.Add(Path.Combine(c, "Program Files")); e.ProgramDirs.Add(Path.Combine(c, "Program Files (x86)")); e.ProgramDirs.Add(Path.Combine(c, "ProgramData"));
            e.GameRoots.Add(Path.Combine(c, "SteamLibrary"));
            e.KnownFolders.AddRange(new[] { e.Downloads, e.Desktop, Path.Combine(prof, "Documents"), Path.Combine(prof, "Pictures") });
            return e;
        }
        // --snap: made-up paths (nothing is read)
        public static TidyEnv Made()
        {
            var e = new TidyEnv { Windows = @"C:\Windows", UsersRoot = @"C:\Users", Profile = @"C:\Users\you", LocalTemp = @"C:\Users\you\AppData\Local\Temp", Downloads = @"C:\Users\you\Downloads", Desktop = @"C:\Users\you\Desktop" };
            e.ProgramDirs.AddRange(new[] { @"C:\Program Files", @"C:\Program Files (x86)", @"C:\ProgramData" });
            e.KnownFolders.AddRange(new[] { e.Downloads, e.Desktop, @"C:\Users\you\Documents", @"C:\Users\you\Pictures" });
            return e;
        }
        public bool IsDownloads(string folder) { return Tidy.Same(folder, Downloads); }
        public bool IsDesktop(string folder) { return Tidy.Same(folder, Desktop); }
    }

    // ---------------------------------------------------------------- the proposal
    public class TidyItem
    {
        public string Path, Dest, Note;     // Dest: a move's full new path (clashes already " (2)")
        public bool IsMove, IsDir, On;
        public long Size; public DateTime Modified;
        public string Name { get { return System.IO.Path.GetFileName(Path.TrimEnd('\\')); } }
    }
    public class TidyGroup
    {
        public string Key, Title, Hint, Icon;
        public bool Review;                  // risky: nothing ticked unless you tick it
        public bool Busy;                    // still being worked out (duplicates)
        public List<TidyItem> Items = new List<TidyItem>();
        public long Bytes { get { return Items.Sum(i => Math.Max(0, i.Size)); } }
        public long OnBytes { get { return Items.Where(i => i.On).Sum(i => Math.Max(0, i.Size)); } }
        public int OnCount { get { return Items.Count(i => i.On); } }
    }
    public class TidyPlan
    {
        public string Folder, Mode;          // Mode: "type" | "month" (sort) | "junk"
        public string Blocked;               // why the folder is left alone (a project, Windows ...) - then no groups
        public List<TidyGroup> Groups = new List<TidyGroup>();
        public Dictionary<string, int> Skipped = new Dictionary<string, int>();   // reason -> how many
        public IEnumerable<TidyItem> All { get { return Groups.SelectMany(g => g.Items); } }
        public IEnumerable<TidyItem> Ticked { get { return All.Where(i => i.On); } }
        public void Skip(string why) { int n; Skipped.TryGetValue(why, out n); Skipped[why] = n + 1; }
        public string SkippedText()
        {
            if (Skipped.Count == 0) return null;
            return "Left alone: " + string.Join(", ", Skipped.OrderByDescending(kv => kv.Value).Select(kv => kv.Value.ToString("N0") + " " + (kv.Value == 1 ? One(kv.Key) : kv.Key)));
        }
        // "1 file in use", not "1 files in use"
        static string One(string many) { return string.Join(" ", many.Split(' ').Select(w => w == "files" ? "file" : w == "downloads" ? "download" : w == "shortcuts" ? "shortcut" : w == "links" ? "link" : w)); }
    }

    // ---------------------------------------------------------------- the log (Undo, history)
    [DataContract] public class TidyMove { [DataMember] public string From, To; }
    [DataContract] public class TidyRecycled { [DataMember] public string Path; [DataMember] public long Size; [DataMember] public bool IsDir; [DataMember] public string WhenUtc; }
    [DataContract] public class TidyCopy { [DataMember] public string Path; [DataMember] public bool IsDir; [DataMember(EmitDefaultValue = false)] public long Size, Time; }   // 1.7: a copy a mirror made (1.12: or a sync, with how it looked then)
    [DataContract]
    public class TidyLog
    {
        [DataMember] public string Id, WhenUtc, Title, Folder, Summary;
        [DataMember] public bool Auto, Undone;
        [DataMember] public List<TidyMove> Moves = new List<TidyMove>();
        [DataMember] public List<TidyRecycled> Recycled = new List<TidyRecycled>();
        [DataMember] public List<string> MadeFolders = new List<string>();
        [DataMember] public List<string> Skipped = new List<string>();   // "name - why"
        [DataMember] public List<TidyCopy> Copied = new List<TidyCopy>();   // 1.7: what a folder mirror copied in (Undo sends these to the Recycle Bin)
        // 1.12: a two-way sync's log: its two folders, what it remembers (a file), empty folders it removed, names it changed (null = not a sync)
        [DataMember(EmitDefaultValue = false)] public string SyncLeft, SyncRight, SyncState;
        [DataMember(EmitDefaultValue = false)] public List<string> Removed;
        [DataMember(EmitDefaultValue = false)] public List<TidyMove> Recased;
        [OnDeserializing] void D(StreamingContext c) { Moves = new List<TidyMove>(); Recycled = new List<TidyRecycled>(); MadeFolders = new List<string>(); Skipped = new List<string>(); Copied = new List<TidyCopy>(); }
        public long RecycledBytes { get { return Recycled.Sum(r => Math.Max(0, r.Size)); } }
        public int FolderCount { get { return Moves.Select(m => System.IO.Path.GetDirectoryName(m.To)).Distinct(StringComparer.OrdinalIgnoreCase).Count(); } }
        public DateTime When { get { DateTime t; return DateTime.TryParse(WhenUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t : DateTime.MinValue; } }
        public bool Empty { get { return Moves.Count == 0 && Recycled.Count == 0 && (Copied == null || Copied.Count == 0) && (SyncLeft == null || (MadeFolders.Count == 0 && (Removed == null || Removed.Count == 0) && (Recased == null || Recased.Count == 0))); } }
        // "Moved 42 files into 5 folders · 1.8 GB to the Recycle Bin"
        public string Text()
        {
            var parts = new List<string>();
            if (Copied != null && Copied.Count > 0) parts.Add("Copied " + Fmt.Count(Copied.Count, "item"));
            if (Moves.Count > 0) parts.Add("Moved " + Fmt.Count(Moves.Count, "file") + " into " + Fmt.Count(FolderCount, "folder"));
            if (Recycled.Count > 0) parts.Add((RecycledBytes > 0 ? Fmt.Size(RecycledBytes) : Fmt.Count(Recycled.Count, "item")) + " to the Recycle Bin");
            if (parts.Count == 0) parts.Add("Nothing was changed");
            return string.Join("  ·  ", parts);
        }
    }
    [DataContract]
    public class TidyHistory
    {
        [DataMember] public List<TidyLog> Items = new List<TidyLog>();
        [OnDeserializing] void D(StreamingContext c) { Items = new List<TidyLog>(); }
        public const int Keep = 20;
        public static string FilePath { get { return Path.Combine(Paths.Dir, "tidy-history.json"); } }
        public static TidyHistory Load() { var h = Snap.On ? null : JsonFile.Read<TidyHistory>(FilePath); if (h == null) h = new TidyHistory(); if (h.Items == null) h.Items = new List<TidyLog>(); h.Items.RemoveAll(x => x == null); return h; }
        public void Save() { if (Snap.On || FilesSettings.Frozen) return; JsonFile.Write(FilePath, this); }
        public void Add(TidyLog l) { Items.Insert(0, l); if (Items.Count > Keep) Items.RemoveRange(Keep, Items.Count - Keep); }
        public TidyLog LastUndoable { get { return Items.FirstOrDefault(x => !x.Undone && !x.Empty); } }
    }
    public class TidyUndoResult { public int MovedBack, Restored, Missing, Uncopied; public List<string> Problems = new List<string>(); public string Text() { var s = new List<string>(); if (Uncopied > 0) s.Add("sent " + Fmt.Count(Uncopied, "copy", "copies") + " to the Recycle Bin"); if (MovedBack > 0) s.Add("moved " + Fmt.Count(MovedBack, "file") + " back"); if (Restored > 0) s.Add("restored " + Fmt.Count(Restored, "item") + " from the Recycle Bin"); var t = s.Count == 0 ? "Nothing to put back" : "Undone: " + string.Join(", ", s); if (Problems.Count > 0) t += " (" + Fmt.Count(Problems.Count, "item") + " couldn't be put back)"; return t + "."; } }

    // ---------------------------------------------------------------- the Recycle Bin, and ONLY the Recycle Bin
    public interface ITidyTrash
    {
        string WhyNot(string path, bool isDir, long size);   // null = it can go to the Recycle Bin; else why not (then it's skipped)
        string Recycle(string path, bool isDir);              // null = it's in the Recycle Bin now; else why not (it's still where it was)
    }

    // the real one: IFileOperation with RECYCLEONDELETE, one item at a time. The progress sink refuses any item Windows would delete
    // for good (PreDeleteItem without TSF_DELETE_RECYCLE_IF_POSSIBLE): too big, no bin on that drive, bin turned off - it stays put.
    public class ShellTrash : ITidyTrash
    {
        const uint TSF_DELETE_RECYCLE_IF_POSSIBLE = 0x80;
        public const uint Flags = ShellFileOps.FOF_ALLOWUNDO | ShellFileOps.FOFX_RECYCLEONDELETE | ShellFileOps.FOF_NO_UI;
        readonly IRecycleBin bin;
        public ShellTrash(IRecycleBin bin) { if (Paths.TestMode || Snap.On) throw new InvalidOperationException("The real Recycle Bin is never used in test mode or --snap."); this.bin = bin; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetDriveType(string root);
        public string WhyNot(string path, bool isDir, long size)
        {
            string root; try { root = Path.GetPathRoot(Path.GetFullPath(path)); } catch { return "not a normal path"; }
            if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\")) return "on a network folder (no Recycle Bin there)";
            var t = GetDriveType(root.TrimEnd('\\') + "\\"); if (t != 3) return "on a drive without a Recycle Bin";   // DRIVE_FIXED
            long max = bin == null ? -1 : bin.MaxBytes(root.TrimEnd('\\') + "\\");
            if (max == -2) return "the Recycle Bin is turned off on that drive";
            if (max > 0 && size > max) return "too big for the Recycle Bin";
            return null;
        }
        public string Recycle(string path, bool isDir)
        {
            IFileOperation op = null; IShellItem it = null; var sink = new Sink(); uint cookie = 0;
            try
            {
                it = Shell.Item(path); if (it == null) return "it isn't there any more";
                op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(Shell.CLSID_FileOperation));
                op.SetOperationFlags(Flags);
                cookie = op.Advise(sink);
                op.DeleteItem(it, null);
                int hr = op.PerformOperations();
                if (sink.Refused) return "it can't go to the Recycle Bin (too big, or no bin on that drive)";
                bool gone = isDir ? !Directory.Exists(path) : !File.Exists(path);
                if (gone && sink.Recycled) return null;
                if (gone) return "Windows removed it without saying it went to the Recycle Bin";   // never expected (the sink saw no delete)
                return hr != 0 ? "Windows didn't move it (0x" + hr.ToString("X8") + ")" : "Windows didn't move it";
            }
            catch (Exception e) { return e.Message; }
            finally { if (op != null) { try { if (cookie != 0) op.Unadvise(cookie); } catch { } Shell.Release(op); } Shell.Release(it); }
        }
        [ComVisible(true)]
        class Sink : IFileOperationProgressSink
        {
            public bool Refused, Recycled;
            const int Cancel = unchecked((int)0x800704C7);
            public int StartOperations() { return 0; }
            public int FinishOperations(int hr) { return 0; }
            public int PreRenameItem(uint f, IShellItem it, string n) { return 0; }
            public int PostRenameItem(uint f, IShellItem it, string n, int hr, IShellItem c) { return 0; }
            public int PreMoveItem(uint f, IShellItem it, IShellItem d, string n) { return 0; }
            public int PostMoveItem(uint f, IShellItem it, IShellItem d, string n, int hr, IShellItem c) { return 0; }
            public int PreCopyItem(uint f, IShellItem it, IShellItem d, string n) { return 0; }
            public int PostCopyItem(uint f, IShellItem it, IShellItem d, string n, int hr, IShellItem c) { return 0; }
            // the one that matters: no "recycle if possible" = Windows would delete it for good -> refuse
            public int PreDeleteItem(uint f, IShellItem it) { if ((f & TSF_DELETE_RECYCLE_IF_POSSIBLE) == 0) { Refused = true; return Cancel; } return 0; }
            // recycled = it worked and it was a "recycle if possible" delete (the bin's new item comes back too)
            public int PostDeleteItem(uint f, IShellItem it, int hr, IShellItem c) { if (hr >= 0 && ((f & TSF_DELETE_RECYCLE_IF_POSSIBLE) != 0 || c != null)) Recycled = true; return 0; }
            public int PreNewItem(uint f, IShellItem d, string n) { return Cancel; }
            public int PostNewItem(uint f, IShellItem d, string n, string t, uint a, int hr, IShellItem c) { return 0; }
            public int UpdateProgress(uint total, uint done) { return 0; }
            public int ResetTimer() { return 0; }
            public int PauseTimer() { return 0; }
            public int ResumeTimer() { return 0; }
        }
    }

    // tests and --snap: "recycles" into a FakeRecycleBin (its $R files live in the test folder) - never a real bin, never outside the
    // test folder. Refuse(path) stands in for "this can't go to the Recycle Bin": then the item is left exactly where it was.
    public class FakeTrash : ITidyTrash
    {
        public FakeRecycleBin Bin; public Func<string, string> Refuse;
        public readonly List<string> Recycled = new List<string>(), Refused = new List<string>();
        public int PermanentDeletes;   // stays 0: the tests check there's no "delete for good instead" path
        public FakeTrash(FakeRecycleBin bin) { Bin = bin; }
        public string WhyNot(string path, bool isDir, long size) { return Refuse == null ? null : Refuse(path); }
        public string Recycle(string path, bool isDir)
        {
            if (!Paths.InTestDir(path)) return "outside the test folder";
            var why = Refuse == null ? null : Refuse(path); if (why != null) { Refused.Add(path); return why; }
            var name = Path.GetFileName(path.TrimEnd('\\')); var from = Path.GetDirectoryName(path.TrimEnd('\\'));
            if (isDir)
            {
                if (!Directory.Exists(path)) return "it isn't there any more";
                var files = Directory.GetFiles(path).ToDictionary(f => Path.GetFileName(f), f => File.ReadAllBytes(f));
                if (Directory.GetDirectories(path).Any(d => Directory.GetFileSystemEntries(d, "*", SearchOption.AllDirectories).Any(x => File.Exists(x)))) return "the fake bin only takes flat folders";
                Bin.Add(name, null, files, DateTime.UtcNow, from);
                foreach (var f in Directory.GetFiles(path)) File.Delete(f);
                RemoveEmptyTree(path);
            }
            else
            {
                if (!File.Exists(path)) return "it isn't there any more";
                byte[] data; try { using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) { data = new byte[s.Length]; int n = 0, k; while (n < data.Length && (k = s.Read(data, n, data.Length - n)) > 0) n += k; } }
                catch (IOException) { return "it's in use"; }
                var when = File.GetLastWriteTimeUtc(path); var kept = Bin.Add(name, data, null, DateTime.UtcNow, from).Tag as string;
                if (Paths.InTestDir(kept) && File.Exists(kept)) File.SetLastWriteTimeUtc(kept, when);   // 1.12: the real bin keeps a file's date too
                File.Delete(path);
            }
            Recycled.Add(path); return null;
        }
        static void RemoveEmptyTree(string d) { foreach (var s in Directory.GetDirectories(d)) RemoveEmptyTree(s); Directory.Delete(d, false); }
    }

    // ---------------------------------------------------------------- the rules
    public static class Tidy
    {
        public static readonly string[] SortFolders = { "Pictures", "Videos", "Music", "Documents", "Archives", "Installers", "Code", "Other" };
        static HashSet<string> Set(string s) { return new HashSet<string>(s.Split(' '), StringComparer.OrdinalIgnoreCase); }
        public static readonly HashSet<string> PictureExt = Set(".jpg .jpeg .jpe .jfif .png .gif .bmp .webp .heic .heif .tif .tiff .svg .ico .avif .jxl .raw .cr2 .cr3 .nef .arw .dng .orf .rw2 .raf .psd .xcf");
        public static readonly HashSet<string> VideoExt = Set(".mp4 .mkv .mov .avi .wmv .webm .m4v .flv .mpg .mpeg .3gp .ts .m2ts .mts .vob");
        public static readonly HashSet<string> MusicExt = Set(".mp3 .flac .wav .m4a .aac .ogg .oga .opus .wma .aiff .aif .alac .mid .midi .ape");
        public static readonly HashSet<string> DocumentExt = Set(".pdf .doc .docx .docm .dot .dotx .xls .xlsx .xlsm .xlsb .ppt .pptx .pptm .odt .ods .odp .rtf .txt .md .csv .tsv .epub .mobi .pages .numbers .key .one .xps .oxps .tex .log");
        public static readonly HashSet<string> ArchiveExt = Set(".zip .7z .rar .tar .gz .tgz .bz2 .xz .zst .cab .iso .img .lz .lzma");
        public static readonly HashSet<string> InstallerExt = Set(".exe .msi .msix .msixbundle .appx .appxbundle .msp");
        public static readonly HashSet<string> CodeExt = Set(".cs .py .js .mjs .cjs .ts .tsx .jsx .java .kt .c .h .cpp .hpp .cc .go .rs .rb .php .html .htm .css .scss .json .xml .yaml .yml .toml .ini .ps1 .psm1 .bat .cmd .sh .sql .ipynb .lua .swift .vue .dart .r .gradle");
        // what browsers leave while (or after failing at) downloading
        public static readonly HashSet<string> PartialExt = Set(".crdownload .part .partial .download .tmp .opdownload .!ut .bc!");
        // never sorted, never junk: shortcuts the user made and Windows' own folder files
        public static readonly HashSet<string> ShortcutExt = Set(".lnk .url .pif .website");
        static readonly HashSet<string> WindowsFiles = Set("desktop.ini thumbs.db ehthumbs.db .ds_store");
        // a project / repository folder: any of these in the folder or above it
        static readonly string[] ProjectMarkers = { ".git", ".hg", ".svn", "package.json", "pyproject.toml", "setup.py", "Cargo.toml", "go.mod", "pom.xml", "build.gradle", "build.gradle.kts", "CMakeLists.txt", "composer.json", "Gemfile", "Directory.Build.props", "global.json", ".vs" };
        static readonly string[] ProjectPatterns = { "*.sln", "*.csproj", "*.vbproj", "*.fsproj", "*.vcxproj", "*.xcodeproj", "*.uproject" };
        // folder names that are game libraries (anywhere in the path)
        static readonly HashSet<string> GameNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "steamapps", "SteamLibrary", "Steam", "Epic Games", "XboxGames", "Riot Games", "GOG Games", "GOG Galaxy", "EA Games", "Origin Games", "Ubisoft Game Launcher", "Ubisoft", "Battle.net", "Blizzard", "WindowsApps", "ModifiableWindowsApps", "Rockstar Games", "Games" };
        static readonly HashSet<string> SystemNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "$Recycle.Bin", "System Volume Information", "Recovery", "$WinREAgent", "PerfLogs", "Config.Msi", "$SysReset", "$Windows.~BT", "$Windows.~WS" };
        public const long BigBytes = 500L * 1024 * 1024;
        public const uint CloudAttrs = Native.AttrOffline | Native.AttrRecallOnOpen | Native.AttrRecallOnDataAccess | Native.AttrUnpinned;
        public static Func<string, bool> InUseOverride;   // tests

        public static bool Same(string a, string b) { return a != null && b != null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        public static bool Under(string path, string folder) { if (path == null || string.IsNullOrEmpty(folder)) return false; var f = folder.TrimEnd('\\') + "\\"; return (path.TrimEnd('\\') + "\\").StartsWith(f, StringComparison.OrdinalIgnoreCase); }

        // ---- type
        public static string KindOf(string name)
        {
            var x = Path.GetExtension(name ?? "");
            if (PictureExt.Contains(x)) return "Pictures";
            if (VideoExt.Contains(x)) return "Videos";
            if (MusicExt.Contains(x)) return "Music";
            if (DocumentExt.Contains(x)) return "Documents";
            if (ArchiveExt.Contains(x)) return "Archives";
            if (InstallerExt.Contains(x)) return "Installers";
            if (CodeExt.Contains(x)) return "Code";
            return "Other";
        }
        public static string IconOf(string kind)
        {
            switch (kind) { case "Pictures": return "image"; case "Videos": return "film"; case "Music": return "music"; case "Documents": return "file-lines"; case "Archives": return "file-zipper"; case "Installers": return "box-open"; case "Code": return "code"; case "Other": return "file"; default: return "calendar-days"; }
        }
        public static string MonthOf(DateTime localTime) { return localTime.ToString("yyyy-MM", CultureInfo.InvariantCulture); }
        public static bool IsPartial(string name) { return PartialExt.Contains(Path.GetExtension(name ?? "")); }
        public static bool IsCloudPlaceholder(uint attrs) { return (attrs & CloudAttrs) != 0; }
        public static bool IsHiddenOrSystem(uint attrs) { return (attrs & (Native.AttrHidden | Native.AttrSystem)) != 0; }

        // ---- never touch: the reason, or null
        public static string Protected(string path, TidyEnv env)
        {
            if (string.IsNullOrEmpty(path)) return "not a folder";
            string full; try { full = Path.GetFullPath(path); } catch { return "not a normal path"; }
            if (Paths.TestMode && !Paths.InTestDir(full)) return "outside the test folder";
            if (full.StartsWith(@"\\?\") || full.StartsWith(@"\\.\")) return "a device path";
            if (Under(full, env.Windows)) return "Windows' own folder";
            foreach (var p in env.ProgramDirs) if (Under(full, p)) return "installed programs";
            if (env.UsersRoot != null && Under(full, env.UsersRoot) && !Under(full, env.Profile)) return "another user's files";
            if (env.Profile != null && Under(full, Path.Combine(env.Profile, "AppData")) && !Under(full, env.LocalTemp)) return "app data";
            foreach (var g in env.GameRoots) if (Under(full, g)) return "a game library";
            var parts = full.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < parts.Length; i++) { if (GameNames.Contains(parts[i])) return "a game library"; if (SystemNames.Contains(parts[i])) return "Windows' own folder"; }
            return null;
        }
        // the folder (this one or one above it) that is a git repository / project, or null
        // (stops below the user's profile folder and the drive root: a stray package.json in your home folder doesn't make all of it a project)
        public static string ProjectRoot(string folder) { return ProjectRoot(folder, TidyEnv.Current); }
        public static string ProjectRoot(string folder, TidyEnv env)
        {
            try
            {
                var d = new DirectoryInfo(folder);
                while (d != null && d.Parent != null)
                {
                    if (env != null && (Same(d.FullName, env.Profile) || Same(d.FullName, env.UsersRoot))) break;
                    if (Paths.TestMode && !Paths.InTestDir(d.FullName)) break;
                    if (IsProjectDir(d.FullName)) return d.FullName;
                    d = d.Parent;
                }
            }
            catch { }
            return null;
        }
        public static bool IsProjectDir(string dir)
        {
            foreach (var m in ProjectMarkers) { var p = Path.Combine(dir, m); if (File.Exists(p) || Directory.Exists(p)) return true; }
            try { var di = new DirectoryInfo(dir); foreach (var pat in ProjectPatterns) if (di.EnumerateFileSystemInfos(pat).Any()) return true; } catch { }
            return false;
        }
        // open by someone else? (only asked of real local files, never of cloud placeholders - that would download them)
        public static bool InUse(string path)
        {
            if (InUseOverride != null) return InUseOverride(path);
            try { using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) { } return false; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }
        // "name", else "name (2)", "name (3)"... - never an existing file / folder, never one already planned
        public static string FreeName(string folder, string name, ICollection<string> taken)
        {
            Func<string, bool> free = p => !File.Exists(p) && !Directory.Exists(p) && (taken == null || !taken.Contains(p));
            var path = Path.Combine(folder, name); if (free(path)) return path;
            var bare = Path.GetFileNameWithoutExtension(name); var ext = Path.GetExtension(name);
            for (int i = 2; i < 100000; i++) { path = Path.Combine(folder, bare + " (" + i + ")" + ext); if (free(path)) return path; }
            return Path.Combine(folder, bare + " " + Guid.NewGuid().ToString("N").Substring(0, 6) + ext);
        }
        // a folder name to sort into: the folder if it's there (or free); a FILE of that name gets "Pictures (2)"
        static string SortDir(string folder, string name, Dictionary<string, string> chosen)
        {
            string d; if (chosen.TryGetValue(name, out d)) return d;
            d = Path.Combine(folder, name);
            if (File.Exists(d)) { for (int i = 2; i < 1000; i++) { var t = Path.Combine(folder, name + " (" + i + ")"); if (!File.Exists(t)) { d = t; break; } } }
            chosen[name] = d; return d;
        }

        static FileInfo[] Files(string folder) { try { return new DirectoryInfo(folder).GetFiles(); } catch { return new FileInfo[0]; } }
        static DateTime Newest(FileInfo f) { var a = f.LastWriteTimeUtc; var b = f.CreationTimeUtc; return a > b ? a : b; }

        // ---- 1. auto-sort: the loose files of one folder into sub-folders (by type or by month)
        public static TidyPlan PlanSort(string folder, string mode, TidyEnv env) { return PlanSort(folder, mode, env, null); }
        // minAge: only files at least this old (the "keep sorting new downloads" rule: 1 minute)
        public static TidyPlan PlanSort(string folder, string mode, TidyEnv env, TimeSpan? minAge) { return PlanSort(folder, mode, env, minAge, DateTime.UtcNow); }
        public static TidyPlan PlanSort(string folder, string mode, TidyEnv env, TimeSpan? minAge, DateTime nowUtc) { return PlanSort(folder, mode, env, minAge, nowUtc, null); }
        // sinceUtc: only files that arrived after this (the rule: after it was turned on)
        public static TidyPlan PlanSort(string folder, string mode, TidyEnv env, TimeSpan? minAge, DateTime nowUtc, DateTime? sinceUtc)
        {
            mode = mode == "month" ? "month" : "type";
            var plan = new TidyPlan { Folder = folder, Mode = mode };
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { plan.Blocked = "That folder isn't there."; return plan; }
            var why = Protected(folder, env); if (why != null) { plan.Blocked = "Tidy up leaves this folder alone (" + why + ")."; return plan; }
            var proj = ProjectRoot(folder, env); if (proj != null) { plan.Blocked = "This folder is inside a project or git repository (" + Places.Pretty(proj) + ") - Tidy up never moves files there."; return plan; }
            var files = Files(folder);
            var names = new HashSet<string>(files.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            var groups = new Dictionary<string, TidyGroup>(StringComparer.OrdinalIgnoreCase);
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var dirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var a = (uint)f.Attributes;
                if (IsCloudPlaceholder(a)) { plan.Skip("online-only cloud files"); continue; }
                if ((a & Native.AttrReparse) != 0) { plan.Skip("links"); continue; }
                if (IsHiddenOrSystem(a) || WindowsFiles.Contains(f.Name)) { plan.Skip("hidden or system files"); continue; }
                if (ShortcutExt.Contains(f.Extension)) { plan.Skip("shortcuts"); continue; }
                if (IsPartial(f.Name) || PartialExt.Any(px => names.Contains(f.Name + px))) { plan.Skip("downloads still in progress"); continue; }
                if (sinceUtc.HasValue && Newest(f) < sinceUtc.Value) { plan.Skip("files from before the rule was on"); continue; }
                if (minAge.HasValue && nowUtc - Newest(f) < minAge.Value) { plan.Skip("files newer than a minute"); continue; }
                if (InUse(f.FullName)) { plan.Skip("files in use"); continue; }
                var key = mode == "month" ? MonthOf(f.LastWriteTime) : KindOf(f.Name);
                var dir = SortDir(folder, key, dirs);
                var dest = FreeName(dir, f.Name, taken); taken.Add(dest);
                TidyGroup g; if (!groups.TryGetValue(key, out g)) groups[key] = g = new TidyGroup { Key = key, Title = Path.GetFileName(dir), Icon = IconOf(mode == "month" ? "month" : key), Hint = "into " + Path.GetFileName(dir) + "\\" + (Directory.Exists(dir) ? " (already there)" : " (new folder)") };
                g.Items.Add(new TidyItem { Path = f.FullName, Dest = dest, IsMove = true, On = true, Size = f.Length, Modified = f.LastWriteTime, Note = Path.GetFileName(dest) != f.Name ? "renamed " + Path.GetFileName(dest) + " (a file with that name is already there)" : null });
            }
            plan.Groups = mode == "month" ? groups.Values.OrderByDescending(g => g.Key, StringComparer.Ordinal).ToList() : groups.Values.OrderBy(g => Array.IndexOf(SortFolders, g.Key)).ToList();
            return plan;
        }
        // the rule for Downloads: files at least a minute old, never a download in progress
        public static readonly TimeSpan RuleMinAge = TimeSpan.FromMinutes(1);
        public static TidyPlan PlanRule(string downloads, TidyEnv env, DateTime nowUtc, DateTime? sinceUtc) { return PlanSort(downloads, "type", env, RuleMinAge, nowUtc, sinceUtc); }
        public static DateTime? ParseUtc(string s) { DateTime t; return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t : (DateTime?)null; }

        // ---- 2. junk: proposals in groups (risky groups are never ticked)
        public static TidyPlan PlanJunk(string folder, TidyEnv env, DateTime nowUtc, CancellationToken stop)
        {
            var plan = new TidyPlan { Folder = folder, Mode = "junk" };
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { plan.Blocked = "That folder isn't there."; return plan; }
            var why = Protected(folder, env); if (why != null) { plan.Blocked = "Tidy up leaves this folder alone (" + why + ")."; return plan; }
            var proj = ProjectRoot(folder, env); if (proj != null) { plan.Blocked = "This folder is inside a project or git repository (" + Places.Pretty(proj) + ") - Tidy up doesn't look for junk there."; return plan; }
            if (env.IsDownloads(folder))
            {
                plan.Groups.Add(Partials(folder, env, nowUtc, plan));
                plan.Groups.Add(OldInstallers(folder, env, nowUtc, plan));
            }
            plan.Groups.Add(EmptyFolders(folder, env, plan, stop));
            plan.Groups.Add(new TidyGroup { Key = "dupes", Title = "Duplicates", Icon = "clone", Review = true, Busy = true, Hint = "Identical files - the copy in the better place (else the newest) is kept" });
            plan.Groups.Add(BigOld(folder, env, nowUtc, plan, stop));
            plan.Groups.Add(OldTemp(env, nowUtc, plan, stop));
            return plan;
        }
        // leftover partial downloads in Downloads, older than a day - ticked
        public static TidyGroup Partials(string folder, TidyEnv env, DateTime nowUtc, TidyPlan plan)
        {
            var g = new TidyGroup { Key = "partial", Title = "Leftover partial downloads", Icon = "file-arrow-down", Hint = "Unfinished downloads older than a day" };
            foreach (var f in Files(folder))
            {
                if (!IsPartial(f.Name)) continue;
                var a = (uint)f.Attributes; if (IsCloudPlaceholder(a) || IsHiddenOrSystem(a) || (a & Native.AttrReparse) != 0) continue;
                if (nowUtc - Newest(f) < TimeSpan.FromDays(1)) { if (plan != null) plan.Skip("downloads newer than a day"); continue; }
                if (InUse(f.FullName)) { if (plan != null) plan.Skip("files in use"); continue; }
                g.Items.Add(new TidyItem { Path = f.FullName, Size = f.Length, Modified = f.LastWriteTime, On = true, Note = Ago(Newest(f), nowUtc) });
            }
            return g;
        }
        // installers in Downloads older than 30 days - ticked
        public static TidyGroup OldInstallers(string folder, TidyEnv env, DateTime nowUtc, TidyPlan plan)
        {
            var g = new TidyGroup { Key = "installers", Title = "Old installers", Icon = "box-open", Hint = "Setup files downloaded more than 30 days ago" };
            foreach (var f in Files(folder))
            {
                if (!InstallerExt.Contains(f.Extension)) continue;
                var a = (uint)f.Attributes; if (IsCloudPlaceholder(a) || IsHiddenOrSystem(a) || (a & Native.AttrReparse) != 0) continue;
                if (nowUtc - Newest(f) < TimeSpan.FromDays(30)) continue;
                if (InUse(f.FullName)) { if (plan != null) plan.Skip("files in use"); continue; }
                g.Items.Add(new TidyItem { Path = f.FullName, Size = f.Length, Modified = f.LastWriteTime, On = true, Note = Ago(Newest(f), nowUtc) });
            }
            return g;
        }
        // empty folders under folder (not folder itself): a folder holding only empty folders counts as one (the top one) - ticked
        public static TidyGroup EmptyFolders(string folder, TidyEnv env, TidyPlan plan, CancellationToken stop)
        {
            var g = new TidyGroup { Key = "empty", Title = "Empty folders", Icon = "folder-open", Hint = "Folders with nothing in them" };
            var found = new List<string>();
            foreach (var d in Subdirs(folder)) { if (stop.IsCancellationRequested) break; Walk(d, env, found, 0); }
            foreach (var d in found) g.Items.Add(new TidyItem { Path = d, IsDir = true, On = true, Size = 0, Modified = SafeTime(d) });
            return g;
        }
        static DirectoryInfo[] Subdirs(string folder) { try { return new DirectoryInfo(folder).GetDirectories(); } catch { return new DirectoryInfo[0]; } }
        static DateTime SafeTime(string d) { try { return Directory.GetLastWriteTime(d); } catch { return DateTime.MinValue; } }
        // true = this folder is empty (and fit to propose); found gets the topmost empty folders
        static bool Walk(DirectoryInfo d, TidyEnv env, List<string> found, int depth)
        {
            var a = (uint)d.Attributes;
            if ((a & Native.AttrReparse) != 0 || IsHiddenOrSystem(a) || IsCloudPlaceholder(a) || depth > 24) return false;
            if (Protected(d.FullName, env) != null || IsProjectDir(d.FullName)) return false;
            bool known = env.KnownFolders.Any(k => Same(k, d.FullName));   // looked inside, never proposed itself
            FileSystemInfo[] items; try { items = d.GetFileSystemInfos(); } catch { return false; }
            bool empty = true; var emptyKids = new List<string>();
            foreach (var it in items)
            {
                var sub = it as DirectoryInfo;
                if (sub == null) { empty = false; continue; }   // any file, even desktop.ini, means it isn't empty
                var before = found.Count;
                if (Walk(sub, env, found, depth + 1)) { found.RemoveRange(before, found.Count - before); emptyKids.Add(sub.FullName); } else empty = false;
            }
            if (empty && !known) { found.Add(d.FullName); return true; }
            found.AddRange(emptyKids); return false;
        }
        // big old files: over 500 MB, not opened (or changed) for 6 months - review only, never ticked
        public static TidyGroup BigOld(string folder, TidyEnv env, DateTime nowUtc, TidyPlan plan, CancellationToken stop)
        {
            var g = new TidyGroup { Key = "big", Title = "Big files not opened in 6 months", Icon = "hard-drive", Review = true, Hint = "Over 500 MB - for you to look at; nothing is ticked" };
            var cutoff = nowUtc.AddMonths(-6); int looked = 0;
            var stack = new Stack<string>(); stack.Push(folder);
            while (stack.Count > 0 && !stop.IsCancellationRequested && looked < 200000)
            {
                var d = stack.Pop(); DirectoryInfo di = new DirectoryInfo(d); FileSystemInfo[] items;
                try { items = di.GetFileSystemInfos(); } catch { continue; }
                foreach (var it in items)
                {
                    looked++;
                    var a = (uint)it.Attributes;
                    if ((a & Native.AttrReparse) != 0 || (IsHiddenOrSystem(a) && (a & Native.AttrSystem) != 0) || IsCloudPlaceholder(a)) continue;
                    var sub = it as DirectoryInfo;
                    if (sub != null) { if (Protected(sub.FullName, env) == null && !IsProjectDir(sub.FullName)) stack.Push(sub.FullName); continue; }
                    var f = (FileInfo)it; if (f.Length <= BigBytes) continue;
                    var used = new[] { f.LastAccessTimeUtc, f.LastWriteTimeUtc, f.CreationTimeUtc }.Max();
                    if (used > cutoff) continue;
                    g.Items.Add(new TidyItem { Path = f.FullName, Size = f.Length, Modified = f.LastWriteTime, On = false, Note = "last used " + Ago(used, nowUtc) });
                }
            }
            g.Items = g.Items.OrderByDescending(i => i.Size).ToList();
            return g;
        }
        // the user's own temp files (%LOCALAPPDATA%\Temp) older than 7 days, not in use - never ticked
        public static TidyGroup OldTemp(TidyEnv env, DateTime nowUtc, TidyPlan plan, CancellationToken stop)
        {
            var g = new TidyGroup { Key = "temp", Title = "Old temporary files", Icon = "clock-rotate-left", Review = true, Hint = "Your own temp folder, older than 7 days and not in use" };
            if (string.IsNullOrEmpty(env.LocalTemp) || !Directory.Exists(env.LocalTemp) || (Paths.TestMode && !Paths.InTestDir(env.LocalTemp))) return g;
            var cutoff = nowUtc.AddDays(-7);
            var stack = new Stack<KeyValuePair<string, int>>(); stack.Push(new KeyValuePair<string, int>(env.LocalTemp, 0));
            while (stack.Count > 0 && !stop.IsCancellationRequested && g.Items.Count < 5000)
            {
                var kv = stack.Pop(); FileSystemInfo[] items;
                try { items = new DirectoryInfo(kv.Key).GetFileSystemInfos(); } catch { continue; }
                foreach (var it in items)
                {
                    var a = (uint)it.Attributes;
                    if ((a & Native.AttrReparse) != 0 || IsHiddenOrSystem(a) || IsCloudPlaceholder(a)) continue;
                    var sub = it as DirectoryInfo;
                    if (sub != null) { if (kv.Value < 3) stack.Push(new KeyValuePair<string, int>(sub.FullName, kv.Value + 1)); continue; }
                    var f = (FileInfo)it;
                    if (WindowsFiles.Contains(f.Name)) continue;
                    var t = new[] { f.LastWriteTimeUtc, f.CreationTimeUtc }.Max(); if (t > cutoff) continue;
                    if (InUse(f.FullName)) continue;
                    g.Items.Add(new TidyItem { Path = f.FullName, Size = f.Length, Modified = f.LastWriteTime, On = false, Note = Ago(t, nowUtc) });
                }
            }
            return g;
        }
        // duplicates (the existing finder): keep the copy in the better place, else the newest; the others are suggested, not ticked
        public static TidyGroup Duplicates(DupResult r, TidyEnv env)
        {
            var g = new TidyGroup { Key = "dupes", Title = "Duplicates", Icon = "clone", Review = true, Hint = "Identical files - the copy in the better place (else the newest) is kept" };
            if (r == null) return g;
            foreach (var grp in r.Groups)
            {
                var files = grp.Files.Where(f => Protected(f.Path, env) == null).ToList();
                if (files.Count < 2) continue;
                var keep = Keep(files, env);
                var kept = env.Profile != null && Under(keep.Path, env.Profile) ? "~" + keep.Path.Substring(env.Profile.TrimEnd('\\').Length) : keep.Path;
                foreach (var f in files) if (f != keep && !InProjectCached(f.Path)) g.Items.Add(new TidyItem { Path = f.Path, Size = f.Size, Modified = f.Modified, On = false, Note = "same as " + kept + " (kept)" });
            }
            projectCache.Clear();
            return g;
        }
        static readonly Dictionary<string, bool> suggestCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        // the suggestion bar asks this for every folder shown: remembered (a project rarely stops being one)
        static bool InProjectFolder(string folder)
        {
            if (Snap.On) return false;   // --snap: made-up folders, no disk
            bool v; lock (suggestCache) { if (suggestCache.TryGetValue(folder, out v)) return v; }
            v = ProjectRoot(folder) != null; lock (suggestCache) { if (suggestCache.Count > 500) suggestCache.Clear(); suggestCache[folder] = v; } return v;
        }
        static readonly Dictionary<string, bool> projectCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        static bool InProjectCached(string file)
        {
            var d = Path.GetDirectoryName(file); if (d == null) return false; bool v;
            lock (projectCache) { if (projectCache.TryGetValue(d, out v)) return v; }
            v = ProjectRoot(d) != null; lock (projectCache) projectCache[d] = v; return v;
        }
        // the copy to keep: the best place first (not Downloads / Desktop / temp, then Desktop, then Downloads, temp last), a name without
        // " (1)" / " - Copy", then the newest
        public static DupFile Keep(List<DupFile> files, TidyEnv env)
        {
            return files.OrderBy(f => PlaceRank(f.Path, env)).ThenBy(f => CopyName(f.Path) ? 1 : 0).ThenByDescending(f => f.Modified).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).First();
        }
        public static int PlaceRank(string path, TidyEnv env)
        {
            if (Under(path, env.LocalTemp)) return 3;
            if (Under(path, env.Downloads)) return 2;
            if (Under(path, env.Desktop)) return 1;
            return 0;
        }
        static readonly System.Text.RegularExpressions.Regex CopyRx = new System.Text.RegularExpressions.Regex(@"( \(\d+\)| - Copy( \(\d+\))?|_copy| copy)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        public static bool CopyName(string path) { return CopyRx.IsMatch(Path.GetFileNameWithoutExtension(path) ?? ""); }

        public static string Ago(DateTime utc, DateTime nowUtc)
        {
            var d = nowUtc - utc;
            if (d.TotalDays >= 365) return Fmt.Count((int)(d.TotalDays / 365), "year") + " ago";
            if (d.TotalDays >= 60) return Fmt.Count((int)(d.TotalDays / 30), "month") + " ago";
            if (d.TotalDays >= 1) return Fmt.Count((int)d.TotalDays, "day") + " ago";
            if (d.TotalHours >= 1) return Fmt.Count((int)d.TotalHours, "hour") + " ago";
            return "just now";
        }

        // ---- 3. apply: moves (never overwriting) and Recycle Bin only (anything that can't go there is skipped)
        public static TidyLog Apply(IEnumerable<TidyItem> items, ITidyTrash trash, string title, string folder, TidyEnv env, Action<int, int> progress)
        {
            var log = new TidyLog { Id = Guid.NewGuid().ToString("N").Substring(0, 12), WhenUtc = AutoClean.Stamp(DateTime.UtcNow), Title = title, Folder = folder };
            var list = items.Where(i => i.On).ToList(); int done = 0;
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in list.Where(i => i.IsMove))
            {
                if (progress != null) progress(++done, list.Count);
                var why = MoveOne(it, env, taken, log);
                if (why != null) log.Skipped.Add(it.Name + " - " + why);
            }
            foreach (var it in list.Where(i => !i.IsMove))
            {
                if (progress != null) progress(++done, list.Count);
                var why = RecycleOne(it, trash, env, log);
                if (why != null) log.Skipped.Add(it.Name + " - " + why);
            }
            log.Summary = log.Text();
            return log;
        }
        static string MoveOne(TidyItem it, TidyEnv env, HashSet<string> taken, TidyLog log)
        {
            try
            {
                if (!File.Exists(it.Path)) return "it isn't there any more";
                var why = Protected(it.Path, env) ?? Protected(it.Dest, env); if (why != null) return "left alone (" + why + ")";
                var a = (uint)File.GetAttributes(it.Path);
                if (IsCloudPlaceholder(a)) return "an online-only cloud file";
                if (InUse(it.Path)) return "it's in use";
                var dir = Path.GetDirectoryName(it.Dest);
                if (File.Exists(dir)) return "a file is in the way of the folder " + Path.GetFileName(dir);
                if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); log.MadeFolders.Add(dir); }
                // looked at again: something may have arrived since the preview - then the next free name after the file's own
                var dest = File.Exists(it.Dest) || Directory.Exists(it.Dest) || taken.Contains(it.Dest) ? FreeName(dir, Path.GetFileName(it.Path), taken) : it.Dest;
                File.Move(it.Path, dest);                                      // File.Move never overwrites
                taken.Add(dest);
                log.Moves.Add(new TidyMove { From = it.Path, To = dest });
                return null;
            }
            catch (Exception e) { return e.Message; }
        }
        static string RecycleOne(TidyItem it, ITidyTrash trash, TidyEnv env, TidyLog log)
        {
            try
            {
                bool there = it.IsDir ? Directory.Exists(it.Path) : File.Exists(it.Path);
                if (!there) return "it isn't there any more";
                var why = Protected(it.Path, env); if (why != null) return "left alone (" + why + ")";
                var a = (uint)File.GetAttributes(it.Path);
                if (IsCloudPlaceholder(a)) return "an online-only cloud file";
                if (it.IsDir) { if (Directory.EnumerateFileSystemEntries(it.Path, "*", SearchOption.AllDirectories).Any(x => File.Exists(x))) return "it isn't empty any more"; }
                else if (InUse(it.Path)) return "it's in use";
                long size = it.IsDir ? 0 : new FileInfo(it.Path).Length;
                var not = trash.WhyNot(it.Path, it.IsDir, size); if (not != null) return not + " - skipped, nothing was deleted";
                var err = trash.Recycle(it.Path, it.IsDir); if (err != null) return err + " - skipped, nothing was deleted";
                log.Recycled.Add(new TidyRecycled { Path = it.Path, Size = size, IsDir = it.IsDir, WhenUtc = AutoClean.Stamp(DateTime.UtcNow) });
                return null;
            }
            catch (Exception e) { return e.Message; }
        }

        // ---- 4. undo: moves back (newest first), the folders Tidy made (if still empty), and the recycled items through the bin
        public static TidyUndoResult Undo(TidyLog log, IRecycleBin bin, System.Windows.Window owner) { return Undo(log, bin, owner, null); }
        // 1.7: a folder mirror's log also lists what it copied in - those go to the Recycle Bin first (through `trash`, never deleted for
        // good), so the old copies it replaced can come back under their own names
        public static TidyUndoResult Undo(TidyLog log, IRecycleBin bin, System.Windows.Window owner, ITidyTrash trash)
        {
            var r = new TidyUndoResult();
            if (log == null || log.Undone) return r;
            var stay = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // copies that couldn't go: what they replaced stays in the bin
            // the bin is read first: the copies sent there below have the same names and are newer, and must never be taken for the originals
            List<FileEntry> all = null;
            if (log.Recycled.Count > 0 && bin != null) { try { all = bin.List(); } catch (Exception e) { all = new List<FileEntry>(); r.Problems.Add("the Recycle Bin couldn't be read: " + e.Message); } }
            if (log.Copied != null)
                foreach (var cp in log.Copied.AsEnumerable().Reverse())
                {
                    bool there = cp.IsDir ? Directory.Exists(cp.Path) : File.Exists(cp.Path);
                    if (!there) continue;   // already gone: nothing to take back
                    if (trash == null) { r.Problems.Add(Path.GetFileName(cp.Path) + " - the copy was left where it is"); continue; }
                    long size = 0; try { if (!cp.IsDir) size = new FileInfo(cp.Path).Length; } catch { }
                    var why = trash.WhyNot(cp.Path, cp.IsDir, size) ?? trash.Recycle(cp.Path, cp.IsDir);
                    if (why != null) { r.Problems.Add(Path.GetFileName(cp.Path) + " - " + why + " (the copy was left where it is)"); stay.Add(cp.Path.TrimEnd('\\')); }
                    else r.Uncopied++;
                }
            for (int i = log.Moves.Count - 1; i >= 0; i--)
            {
                var m = log.Moves[i];
                try
                {
                    if (!File.Exists(m.To)) { r.Problems.Add(Path.GetFileName(m.To) + " - it isn't there any more"); continue; }
                    if (Paths.TestMode && (!Paths.InTestDir(m.To) || !Paths.InTestDir(m.From))) { r.Problems.Add(Path.GetFileName(m.To) + " - outside the test folder"); continue; }
                    var back = FreeName(Path.GetDirectoryName(m.From), Path.GetFileName(m.From), null);
                    Directory.CreateDirectory(Path.GetDirectoryName(back));
                    File.Move(m.To, back); r.MovedBack++;
                }
                catch (Exception e) { r.Problems.Add(Path.GetFileName(m.To) + " - " + e.Message); }
            }
            foreach (var d in log.MadeFolders.OrderByDescending(x => x.Length))
                try { if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any() && (!Paths.TestMode || Paths.InTestDir(d))) Directory.Delete(d, false); } catch { }
            if (log.Recycled.Count > 0 && bin != null)
            {
                var pick = new List<FileEntry>(); var used = new HashSet<FileEntry>();
                foreach (var rec in log.Recycled)
                {
                    if (stay.Contains(rec.Path.TrimEnd('\\'))) { r.Problems.Add(Path.GetFileName(rec.Path) + " - left in the Recycle Bin (the copy is still in its place)"); continue; }
                    var hit = FindInBin(all, rec, used);
                    if (hit == null) { r.Missing++; r.Problems.Add(Path.GetFileName(rec.Path) + " - not in the Recycle Bin any more"); continue; }
                    used.Add(hit); pick.Add(hit);
                }
                if (pick.Count > 0)
                {
                    var err = bin.Restore(pick, owner);
                    if (err != null) r.Problems.Add(err);
                    else r.Restored = pick.Count;
                }
            }
            log.Undone = true;
            return r;
        }
        // the bin item for a recycled path: same name, deleted from the same folder, deleted at (or just after) the tidy - the newest such
        public static FileEntry FindInBin(IEnumerable<FileEntry> items, TidyRecycled rec, ICollection<FileEntry> used)
        {
            var name = Path.GetFileName(rec.Path.TrimEnd('\\')); var from = Path.GetDirectoryName(rec.Path.TrimEnd('\\'));
            DateTime when; if (!DateTime.TryParse(rec.WhenUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when)) when = DateTime.MinValue;
            var after = when == DateTime.MinValue ? 0 : when.AddMinutes(-2).ToFileTimeUtc();
            return items.Where(e => (used == null || !used.Contains(e)) && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase) && Same(e.RelFolder, from) && e.Modified >= after)
                        .OrderByDescending(e => e.Modified).FirstOrDefault();
        }

        // ---- the quiet suggestion above a folder that would benefit (Downloads / Desktop with many loose files, or a crowded folder)
        public const int SuggestKnown = 12, SuggestOther = 60;
        public static string Suggest(string folder, IEnumerable<FileEntry> all, TidyEnv env, IList<string> dismissed)
        {
            if (string.IsNullOrEmpty(folder) || all == null) return null;
            var entries = all.ToList();
            if (dismissed != null && dismissed.Any(d => Same(d, folder))) return null;
            bool known = env.IsDownloads(folder) || env.IsDesktop(folder);
            var loose = entries.Where(e => !e.IsDir && !e.Virtual && !IsHiddenOrSystem(e.Attr) && !IsCloudPlaceholder(e.Attr) && !ShortcutExt.Contains(e.Ext) && !WindowsFiles.Contains(e.Name) && !IsPartial(e.Name)).ToList();
            if (entries.Any(e => ProjectMarkers.Contains(e.Name, StringComparer.OrdinalIgnoreCase) || e.Ext == ".sln" || e.Ext == ".csproj")) return null;
            int kinds = loose.Select(e => KindOf(e.Name)).Distinct().Count();
            if (known ? loose.Count < SuggestKnown : (loose.Count < SuggestOther || kinds < 3)) return null;
            if (Protected(folder, env) != null || InProjectFolder(folder)) return null;
            return Fmt.Count(loose.Count, "loose file") + " here. Tidy up can sort them into folders by type and find leftovers to clear - nothing changes until you say so.";
        }
    }
}
