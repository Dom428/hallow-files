// Hallow Files 1.12 - two-way sync between two folders: the plan (what would happen, and why) and what was remembered. Nothing here
// changes a file; SyncRun112.cs does, SyncWindow112.cs shows it first.
// How it decides: a saved pair remembers, for every file, the size and date EACH side had when both were last the same. A file that no
// longer looks like that on one side was changed there and goes to the other side; changed on both sides (or different and never seen
// before) = a clash, decided by the person or by "newest" when they say so. Each side is only compared with its own past, so two
// clocks that disagree don't matter. A file missing on one side is copied there - unless the remembered state proves it was on both:
// then it was deleted, and the deletion is offered for the other side.
// What must never read as "everything was deleted": a side that can't be reached, a folder that couldn't be listed to the end, a side
// with no files at all, another drive under the same letter (the volume's id is remembered), junctions, online-only files.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace HallowFiles
{
    // a file or folder on one side. Time = last written (FILETIME, UTC)
    public class SyncFile
    {
        public string Rel; public bool Dir; public long Size, Time, Created; public uint Attr;
        public string Name { get { return SyncDisk.LastName(Rel); } }
        public DateTime When { get { try { return DateTime.FromFileTimeUtc(Time); } catch { return DateTime.MinValue; } } }
    }

    // ---------------------------------------------------------------- the disk: paths of any length, and errors told apart ("it isn't
    // there" is not the same as "it couldn't be read"). In test mode nothing outside the test folder is ever changed.
    public static class SyncDisk
    {
        [StructLayout(LayoutKind.Sequential)] struct AttrData { public uint Attr, CLow, CHigh, ALow, AHigh, WLow, WHigh, SizeHigh, SizeLow; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetFileAttributesEx(string p, int level, out AttrData d);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetFileAttributes(string p, uint a);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateDirectory(string p, IntPtr sa);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool RemoveDirectory(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeleteFile(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileEx(string a, string b, int flags);
        delegate int CopyProgress(long total, long done, long st, long sd, uint stream, uint why, IntPtr a, IntPtr b, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CopyFileEx(string a, string b, CopyProgress cb, IntPtr data, ref bool cancel, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumePathName(string p, StringBuilder root, int len);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumeInformation(string root, IntPtr name, int nlen, out uint serial, out uint maxc, out uint flags, StringBuilder fs, int flen);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string p, uint access, uint share, IntPtr sa, uint mode, uint flags, IntPtr t);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFinalPathNameByHandle(IntPtr h, StringBuilder b, uint len, uint flags);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        public static string LastName(string rel) { int i = rel.LastIndexOf('\\'); return i < 0 ? rel : rel.Substring(i + 1); }
        public static string Parent(string rel) { int i = rel.LastIndexOf('\\'); return i < 0 ? "" : rel.Substring(0, i); }
        public static string Join(string root, string rel) { return rel.Length == 0 ? root : root.TrimEnd('\\') + "\\" + rel; }
        static string Msg(int err) { return new System.ComponentModel.Win32Exception(err).Message.TrimEnd('.'); }
        static void Guard(string p)
        {
            if (!Paths.TestMode) return;
            var t = Path.GetFullPath(Paths.TestDir).TrimEnd('\\') + "\\";
            if (!p.StartsWith(t, StringComparison.OrdinalIgnoreCase) || p.Contains("\\..\\")) throw new InvalidOperationException("Test mode: refused a path outside the test folder.");
        }

        // what's at a path: null with gone = true when it really isn't there; null with gone = false when Windows couldn't say
        public static Func<string, int> FakeError;   // tests: a path that can't be read (its Windows error)
        public static SyncFile Stat(string path, out bool gone)
        {
            gone = false; AttrData d;
            int fake = FakeError == null ? 0 : FakeError(path);
            if (fake != 0 || !GetFileAttributesEx(Native.Long(path), 0, out d)) { int e = fake != 0 ? fake : Marshal.GetLastWin32Error(); gone = e == 2 || e == 3; return null; }
            return new SyncFile { Rel = path, Dir = (d.Attr & Native.AttrDirectory) != 0, Attr = d.Attr, Size = (d.Attr & Native.AttrDirectory) != 0 ? 0 : ((long)d.SizeHigh << 32) | d.SizeLow, Time = ((long)d.WHigh << 32) | d.WLow, Created = ((long)d.CHigh << 32) | d.CLow };
        }
        public static SyncFile Stat(string path) { bool g; return Stat(path, out g); }
        // one folder's entries; an error (also one in the middle of the list) is returned, never swallowed
        public static string List(string dir, Action<Native.FindData> each)
        {
            int fake = FakeError == null ? 0 : FakeError(dir); if (fake != 0) return Msg(fake);
            Native.FindData d; var h = Native.FindFirstFileEx(Native.Long(dir.TrimEnd('\\') + "\\*"), Native.FindExInfoBasic, out d, Native.FindExSearchNameMatch, IntPtr.Zero, Native.FindFirstExLargeFetch);
            if (h == Native.Invalid) { int e = Marshal.GetLastWin32Error(); if (e == 2 && Stat(dir) != null) return null; return Msg(e); }   // 2 = an empty drive root
            try
            {
                while (true)
                {
                    if (d.Name != "." && d.Name != "..") each(d);
                    if (!Native.FindNextFile(h, out d)) { int e = Marshal.GetLastWin32Error(); return e == 18 ? null : Msg(e); }   // 18 = that was all of it
                }
            }
            finally { Native.FindClose(h); }
        }
        // the drive or share a folder is on: serial number + file system, and for a drive letter that's a network folder also which one
        public static Func<string, string> FakeVolume;   // tests
        public static string Volume(string path)
        {
            if (FakeVolume != null) return FakeVolume(path);
            var root = new StringBuilder(1024); if (!GetVolumePathName(path, root, root.Capacity)) return null;
            uint serial, m, f; var fs = new StringBuilder(64); if (!GetVolumeInformation(root.ToString(), IntPtr.Zero, 0, out serial, out m, out f, fs, fs.Capacity)) return null;
            var id = serial.ToString("X8") + " " + fs;
            var final = Final(path); if (final.StartsWith(@"\\") && !path.StartsWith(@"\\")) id += " " + string.Join("\\", final.Split('\\').Take(4)).ToLowerInvariant();
            return id;
        }
        public static bool IsFat(string volume) { return volume != null && Regex.IsMatch(volume, @"^\w+ FAT", RegexOptions.IgnoreCase); }
        // where a folder really is (through junctions, "subst" drives and mapped letters)
        public static string Final(string path)
        {
            var h = CreateFile(Native.Long(path), 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);   // FILE_FLAG_BACKUP_SEMANTICS: a folder
            if (h == Native.Invalid) return path;
            try
            {
                var b = new StringBuilder(2048); if (GetFinalPathNameByHandle(h, b, (uint)b.Capacity, 0) == 0) return path;
                var s = b.ToString(); return s.StartsWith(@"\\?\UNC\") ? @"\\" + s.Substring(8) : s.StartsWith(@"\\?\") ? s.Substring(4) : s;
            }
            finally { CloseHandle(h); }
        }
        public static long Free(string path) { ulong f, t, a; return Native.GetDiskFreeSpaceEx(path, out f, out t, out a) ? (long)Math.Min(f, long.MaxValue) : -1; }

        // ---- changes: null = done, else why not
        public static string MakeDir(string p, List<string> made)
        {
            Guard(p + "\\"); bool gone; var s = Stat(p, out gone);
            if (s != null) return s.Dir ? null : "there's a file where the folder should go";
            if (!gone) return "the folder can't be read";
            var up = p.LastIndexOf('\\'); if (up > 2) { var e = MakeDir(p.Substring(0, up), made); if (e != null) return e; }
            if (!CreateDirectory(Native.Long(p), IntPtr.Zero)) return Msg(Marshal.GetLastWin32Error());
            if (made != null) made.Add(p); return null;
        }
        public static string RemoveEmptyDir(string p) { Guard(p); return RemoveDirectory(Native.Long(p)) ? null : Msg(Marshal.GetLastWin32Error()); }
        public static string Move(string a, string b) { Guard(a); Guard(b); return MoveFileEx(Native.Long(a), Native.Long(b), 8 /* write through; never replaces, never copies to another drive */) ? null : Msg(Marshal.GetLastWin32Error()); }
        // only ever used on Hallow's own temporary copies
        public static void DeleteTemp(string p) { if (!IsTemp(LastName(p))) return; Guard(p); SetFileAttributes(Native.Long(p), Native.AttrNormal); DeleteFile(Native.Long(p)); }
        // 1.13: an old copy a sync kept (SyncOld): only inside one of its own run folders
        public static string DeleteOld(string p)
        {
            Guard(p); var parts = p.Split('\\'); int i = Array.FindIndex(parts, x => x.Equals(AsideName, StringComparison.OrdinalIgnoreCase));
            if (i < 1 || i + 2 >= parts.Length || !SyncOld.IsRunName(parts[i + 1]) || parts.Contains("..")) return "not an old copy of a sync";
            SetFileAttributes(Native.Long(p), Native.AttrNormal); return DeleteFile(Native.Long(p)) ? null : Msg(Marshal.GetLastWin32Error());
        }
        public static Action<string> CopyHook;   // tests: called with the temporary file when its copy is done
        public static string Copy(string from, string tmp, CancellationToken stop, Action<long> bytes)
        {
            Guard(tmp); if (!IsTemp(LastName(tmp))) return "not a temporary name";
            bool cancel = false; CopyProgress cb = (total, done, a, b2, n, w, x, y, z) => { if (bytes != null) bytes(done); return stop.IsCancellationRequested ? 1 : 0; };
            bool ok = CopyFileEx(Native.Long(from), Native.Long(tmp), cb, IntPtr.Zero, ref cancel, 1 /* never over something */); int e = ok ? 0 : Marshal.GetLastWin32Error();
            GC.KeepAlive(cb);
            if (ok && CopyHook != null) CopyHook(tmp);
            return ok ? null : stop.IsCancellationRequested ? "stopped" : Msg(e);
        }
        public static string TempName() { return "~hs-" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".hallow-tmp"; }
        public static bool IsTemp(string name) { return Regex.IsMatch(name, @"^~hs-[0-9a-f]{12}\.hallow-tmp$"); }
        // where old copies go on a side without a Recycle Bin (a NAS, a USB stick)
        public const string AsideName = ".hallow-sync-old";

        // names a Windows folder can't hold properly (a NAS may have them)
        public static bool BadName(string n)
        {
            if (n.Length == 0 || n.EndsWith(".") || n.EndsWith(" ") || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return true;
            return Regex.IsMatch(n, @"^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\..*)?$", RegexOptions.IgnoreCase);
        }
    }

    // ---------------------------------------------------------------- one side, listed
    public class SyncSide
    {
        public string Root, Error, Volume; public bool Capped;
        public readonly Dictionary<string, SyncFile> Items = new Dictionary<string, SyncFile>(StringComparer.OrdinalIgnoreCase);
        // left out, with everything inside: why (null = quietly: Windows' own hidden system files). NEVER read as "deleted"
        public readonly Dictionary<string, string> Off = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<SyncFile> Leftovers = new List<SyncFile>();   // Hallow's temporary copies from a run that was cut off
        public int Files { get { return Items.Values.Count(f => !f.Dir); } }

        public static SyncSide List(string root, CancellationToken stop, int max)
        {
            var s = new SyncSide { Root = root }; bool gone; var st = SyncDisk.Stat(root, out gone);
            if (st == null) { s.Error = gone ? "isn't there" : "can't be reached"; return s; }
            if (!st.Dir) { s.Error = "isn't a folder"; return s; }
            s.Volume = SyncDisk.Volume(root);
            var q = new Queue<string>(); q.Enqueue("");
            while (q.Count > 0 && !stop.IsCancellationRequested)
            {
                var rel = q.Dequeue(); var err = SyncDisk.List(SyncDisk.Join(root, rel), d => s.Take(rel, d, q));
                if (err != null) { if (rel.Length == 0) { s.Error = "can't be read (" + err + ")"; return s; } s.Off[rel] = "couldn't be read (" + err + ")"; }
                if (s.Items.Count > max) { s.Capped = true; return s; }
            }
            // a drive that went away while it was listed leaves a short list behind: look at the root once more
            if (SyncDisk.Stat(root) == null || SyncDisk.Volume(root) != s.Volume) s.Error = "went away while it was being read";
            return s;
        }
        void Take(string rel, Native.FindData d, Queue<string> q)
        {
            var r = rel.Length == 0 ? d.Name : rel + "\\" + d.Name; bool dir = (d.Attributes & Native.AttrDirectory) != 0;
            var f = new SyncFile { Rel = r, Dir = dir, Attr = d.Attributes, Size = dir ? 0 : ((long)d.SizeHigh << 32) | d.SizeLow, Time = ((long)d.WrittenHigh << 32) | d.WrittenLow, Created = ((long)d.CreatedHigh << 32) | d.CreatedLow };
            if (rel.Length == 0 && d.Name.Equals(SyncDisk.AsideName, StringComparison.OrdinalIgnoreCase)) return;
            if (!dir && SyncDisk.IsTemp(d.Name)) { Leftovers.Add(f); return; }
            if ((d.Attributes & Native.AttrHidden) != 0 && (d.Attributes & Native.AttrSystem) != 0) { Off[r] = null; return; }
            if (Tidy.IsCloudPlaceholder(d.Attributes)) { Off[r] = "online only - it would have to be downloaded first"; return; }
            if ((d.Attributes & Native.AttrReparse) != 0) { Off[r] = dir ? "a link to another folder (not followed)" : "a link to another file (not followed)"; return; }
            if (SyncDisk.BadName(d.Name)) { Off[r] = "a name Windows can't use everywhere"; return; }
            if (Off.ContainsKey(r) || Items.ContainsKey(r)) { Items.Remove(r); Off[r] = "two names that differ only in capital letters"; return; }
            Items[r] = f; if (dir) q.Enqueue(r);
        }
    }

    // ---------------------------------------------------------------- what's remembered: per file, how it looked on each side when both were the same
    public class SyncEntry
    {
        public string Rel, RName; public bool Dir; public long LSize, LTime, RSize, RTime;   // Rel in the left side's letters, RName = the right side's name
    }
    // A plain text file that's only added to while a sync runs, one finished step per line, written through to the disk - so if the PC
    // stops in the middle it's still true: "B" (this file is about to be replaced) without the "F" after it makes the file unknown, and
    // unknown files are never deleted. At the end it's written again in one piece under a temporary name. A line cut short is ignored.
    public class SyncState
    {
        const string Head = "HALLOWSYNC 1";
        public readonly string File; public string LeftRoot, RightRoot, LeftVolume, RightVolume, LastRun;
        public readonly Dictionary<string, SyncEntry> Items = new Dictionary<string, SyncEntry>(StringComparer.OrdinalIgnoreCase);
        public bool Missing, Damaged;
        FileStream add;
        public SyncState(string file) { File = file; }
        public int FileCount { get { return Items.Values.Count(e => !e.Dir); } }
        public static string Folder { get { return Path.Combine(Paths.Dir, "sync"); } }
        public static string PathOf(string id) { return Path.Combine(Folder, id + ".txt"); }

        internal static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\n", "\\n").Replace("\r", "\\r"); }
        internal static string Un(string s)
        {
            if (s.IndexOf('\\') < 0) return s; var b = new StringBuilder();
            for (int i = 0; i < s.Length; i++) { if (s[i] != '\\' || i + 1 >= s.Length) { b.Append(s[i]); continue; } var c = s[++i]; b.Append(c == 't' ? '\t' : c == 'n' ? '\n' : c == 'r' ? '\r' : c); }
            return b.ToString();
        }
        internal static string Line(SyncEntry e) { return string.Join("\t", new[] { e.Dir ? "D" : "F", Esc(e.Rel), Esc(e.RName), N(e.LSize), N(e.LTime), N(e.RSize), N(e.RTime), "." }); }
        static string N(long n) { return n.ToString(CultureInfo.InvariantCulture); }
        internal static SyncEntry Read(string[] p)
        {
            if (p.Length != 8 || p[7] != "." || (p[0] != "D" && p[0] != "F")) return null;
            long a, b, c, d; if (!long.TryParse(p[3], out a) || !long.TryParse(p[4], out b) || !long.TryParse(p[5], out c) || !long.TryParse(p[6], out d)) return null;
            return new SyncEntry { Dir = p[0] == "D", Rel = Un(p[1]), RName = Un(p[2]), LSize = a, LTime = b, RSize = c, RTime = d };
        }
        public static SyncState Load(string id)
        {
            var s = new SyncState(PathOf(id)); string[] lines;
            try { if (!System.IO.File.Exists(s.File)) { s.Missing = true; return s; } using (var f = new FileStream(s.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Encoding.UTF8)) lines = r.ReadToEnd().Split('\n'); }   // open somewhere else isn't damaged
            catch { s.Damaged = true; return s; }
            if (lines[0].TrimEnd('\r') != Head) { s.Damaged = true; return s; }
            for (int i = 1; i < lines.Length - 1; i++)   // the last piece has no line end: cut short, or empty
            {
                var p = lines[i].Split('\t');
                if (p[0] == "P" && p.Length == 6 && p[5] == ".") { s.LeftRoot = Un(p[1]); s.RightRoot = Un(p[2]); s.LeftVolume = Un(p[3]); s.RightVolume = Un(p[4]); }
                else if (p[0] == "T" && p.Length == 3 && p[2] == ".") s.LastRun = p[1];
                else if ((p[0] == "B" || p[0] == "X") && p.Length == 3 && p[2] == ".") s.Items.Remove(Un(p[1]));
                else { var e = Read(p); if (e != null) s.Items[e.Rel] = e; else if (p.Length > 1) s.Items.Remove(Un(p[1])); }   // a line that makes no sense: that file is unknown
            }
            if (s.LeftRoot == null) { s.Items.Clear(); s.Damaged = true; }
            return s;
        }
        // ---- while a sync runs
        void Add(string line, bool flush)
        {
            if (add == null) return; var b = Encoding.UTF8.GetBytes(line + "\n"); add.Write(b, 0, b.Length); if (flush) add.Flush(true);
        }
        public void Open(string left, string right, string lv, string rv)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)); LeftRoot = left; RightRoot = right; LeftVolume = lv; RightVolume = rv;
            Save(); add = new FileStream(File, FileMode.Append, FileAccess.Write, FileShare.Read);
        }
        public void Put(SyncEntry e) { SyncEntry o; if (Items.TryGetValue(e.Rel, out o) && Line(o) == Line(e)) return; Items.Remove(e.Rel); Items[e.Rel] = e; Add(Line(e), true); }
        public void Begin(string rel) { Items.Remove(rel); Add("B\t" + Esc(rel) + "\t.", true); }
        public void Drop(string rel) { if (Items.Remove(rel)) Add("X\t" + Esc(rel) + "\t.", true); }
        public void Close(bool stampRun, DateTime now) { if (add != null) { add.Dispose(); add = null; } if (stampRun) LastRun = AutoClean.Stamp(now); Save(); }
        public void Abandon() { if (add != null) { add.Dispose(); add = null; } }   // tests: as if the PC had stopped here
        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File));
            var b = new StringBuilder(Head + "\n"); b.Append("P\t" + Esc(LeftRoot) + "\t" + Esc(RightRoot) + "\t" + Esc(LeftVolume) + "\t" + Esc(RightVolume) + "\t.\n");
            if (LastRun != null) b.Append("T\t" + LastRun + "\t.\n");
            foreach (var e in Items.Values.OrderBy(x => x.Rel, StringComparer.OrdinalIgnoreCase)) b.Append(Line(e) + "\n");
            var tmp = File + ".tmp"; using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { var d = Encoding.UTF8.GetBytes(b.ToString()); f.Write(d, 0, d.Length); f.Flush(true); }
            if (System.IO.File.Exists(File)) System.IO.File.Replace(tmp, File, null); else System.IO.File.Move(tmp, File);
        }
    }

    // ---------------------------------------------------------------- saved pairs (names and folders; what's remembered is in sync\<id>.txt)
    [DataContract]
    public class SyncPair { [DataMember] public string Id, Name, Left, Right, LastRun, LastText; }
    [DataContract]
    public class SyncPairs
    {
        [DataMember] public List<SyncPair> Items = new List<SyncPair>();
        static string FilePath { get { return Path.Combine(Paths.Dir, "sync-pairs.json"); } }
        public static SyncPairs Load()
        {
            var p = Snap.On ? null : JsonFile.Read<SyncPairs>(FilePath); if (p == null) p = new SyncPairs(); if (p.Items == null) p.Items = new List<SyncPair>();
            p.Items.RemoveAll(x => x == null || x.Left == null || x.Right == null || x.Id == null || !Regex.IsMatch(x.Id, "^[0-9a-f]{12}$")); return p;
        }
        public void Save() { if (Snap.On || FilesSettings.Frozen) return; JsonFile.Write(FilePath, this); }
        public SyncPair Find(string left, string right) { return Items.FirstOrDefault(p => Tidy.Same(p.Left, left) && Tidy.Same(p.Right, right)); }
        public SyncPair Add(string name, string left, string right) { var p = new SyncPair { Id = Guid.NewGuid().ToString("N").Substring(0, 12), Name = name, Left = left, Right = right }; Items.Add(p); Save(); return p; }
        // the pair and what it remembered; the two folders aren't touched
        public void Remove(SyncPair p) { Items.Remove(p); Save(); Forget(p); }
        public static void Forget(SyncPair p) { foreach (var f in new[] { SyncState.PathOf(p.Id), SyncState.PathOf(p.Id) + ".undo" }) try { if (System.IO.File.Exists(f)) System.IO.File.Delete(f); } catch { } }
    }

    // ---------------------------------------------------------------- the plan
    public class SyncItem
    {
        public string Rel, Kind;          // copy | update | delete | clash | mkdir | rmdir | recase
        public SyncFile L, R;             // null = not on that side
        public int Go, Default;           // 1 = the right becomes like the left, -1 = the left becomes like the right, 0 = left alone
        public string Why; public bool Fixed;   // Fixed = can't be decided here (a file on one side, a folder on the other)
        public bool Dir { get { return (L ?? R).Dir; } }
        public SyncFile From { get { return Go > 0 ? L : Go < 0 ? R : null; } }
        public SyncFile To { get { return Go > 0 ? R : Go < 0 ? L : null; } }
        // what choosing it does: a file there goes away (to the Recycle Bin)
        public bool Deletes { get { return Go != 0 && From == null && !Dir; } }
        public bool Replaces { get { return Go != 0 && From != null && To != null && !Dir && Kind != "recase"; } }
        public bool Copies { get { return Go != 0 && From != null && !Dir && Kind != "recase"; } }
    }
    public class SyncPlan
    {
        public string Left, Right, Blocked; public bool CanStartOver, Cancelled, First, Big;
        public SyncSide L, R; public SyncState State;
        public readonly List<SyncItem> Items = new List<SyncItem>();
        public readonly List<SyncEntry> Same = new List<SyncEntry>();      // the same on both sides: worth remembering
        public readonly List<string> Gone = new List<string>();           // remembered, but on neither side any more
        public readonly List<string> Off = new List<string>(), Notes = new List<string>();   // left out and why; things to know first
        public IEnumerable<SyncItem> Chosen { get { return Items.Where(i => i.Go != 0); } }
        public List<SyncItem> Deletes { get { return Items.Where(i => i.Deletes).ToList(); } }
        public int Undecided { get { return Items.Count(i => i.Kind == "clash" && i.Go == 0 && !i.Fixed); } }
        public long Bytes(bool toRight) { return Items.Where(i => i.Copies && (i.Go > 0) == toRight).Sum(i => i.From.Size); }

        public string Counts()
        {
            var p = new List<string>(); Action<int, string> n = (c, t) => { if (c > 0) p.Add(c.ToString("N0") + " " + t); };
            n(Items.Count(i => i.Copies && i.Go > 0), "to the right"); n(Items.Count(i => i.Copies && i.Go < 0), "to the left");
            n(Items.Count(i => i.Deletes), "to delete"); n(Items.Count(i => i.Kind == "clash" && i.Go == 0), "to decide");
            n(Items.Count(i => i.Go != 0 && (i.Dir || i.Kind == "recase")), "folders and names");
            return p.Count == 0 ? "Nothing to do" : string.Join("  \u00b7  ", p);
        }
        // the summary before anything happens
        public List<string> Lines()
        {
            var l = new List<string>();
            foreach (var right in new[] { true, false })
            {
                var side = right ? "right" : "left"; var go = Items.Where(i => i.Copies && (i.Go > 0) == right).ToList(); int rep = go.Count(i => i.Replaces);
                if (go.Count > 0) l.Add("Copy " + Fmt.Count(go.Count, "file") + " (" + Fmt.Size(go.Sum(i => i.From.Size)) + ") to the " + side + (rep > 0 ? " - " + rep.ToString("N0") + " of them " + (rep == 1 ? "replaces" : "replace") + " an older copy" : ""));
            }
            foreach (var right in new[] { true, false }) { var d = Items.Where(i => i.Deletes && (i.Go > 0) == right).ToList(); if (d.Count > 0) l.Add("Delete " + Fmt.Count(d.Count, "file") + " on the " + (right ? "right" : "left") + " that you deleted on the " + (right ? "left" : "right")); }
            int o = Items.Count(i => i.Go != 0 && (i.Dir || i.Kind == "recase")); if (o > 0) l.Add("Follow " + Fmt.Count(o, "folder or name change", "folder and name changes"));
            int u = Items.Count(i => i.Kind == "clash" && i.Go == 0); if (u > 0) l.Add("Leave " + Fmt.Count(u, "clash", "clashes") + " as " + (u == 1 ? "it is" : "they are"));
            return l;
        }
    }

    public static class SyncPlanner
    {
        public static int MaxItems = 500000;
        const long Sec = 10000000L;
        // the same size and the same date, give or take 2 seconds (FAT and some NAS keep dates that roughly)
        public static bool Alike(long s1, long t1, long s2, long t2) { return s1 == s2 && Math.Abs(t1 - t2) <= 2 * Sec; }
        // one side against its own past. FAT keeps local time: when summer time starts or ends every date there moves by exactly an hour
        public static bool Changed(SyncFile f, long size, long time, bool fat)
        {
            if (Alike(f.Size, f.Time, size, time)) return false;
            return !(fat && f.Size == size && Math.Abs(Math.Abs(f.Time - time) - 3600 * Sec) <= 2 * Sec);
        }
        // the folders themselves: null = fine, else why they can't be synced
        public static string Check(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right)) return "Choose a folder for each side.";
            foreach (var p in new[] { left, right }) if (MtpPath.Is(p) || ZipPath.IsZip(p) || RecycleBin.Is(p) || !Path.IsPathRooted(p)) return "Both sides have to be folders on a drive or a network share.";
            var a = SyncDisk.Final(left).TrimEnd('\\') + "\\"; var b = SyncDisk.Final(right).TrimEnd('\\') + "\\";
            if (a.Equals(b, StringComparison.OrdinalIgnoreCase)) return "Both sides are the same folder.";
            if (a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase)) return "One folder is inside the other. A sync would copy it into itself, so choose two separate folders.";
            foreach (var sys in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                var s = Environment.GetFolderPath(sys).TrimEnd('\\') + "\\"; if (s.Length < 4) continue;
                foreach (var x in new[] { a, b }) if (s.StartsWith(x, StringComparison.OrdinalIgnoreCase) || x.StartsWith(s, StringComparison.OrdinalIgnoreCase)) return "Windows' own folders are in there. Choose a folder with your files.";
            }
            return null;
        }
        static string Under(Dictionary<string, string> off, string rel, out bool hit)
        {
            for (var r = rel; r.Length > 0; r = SyncDisk.Parent(r)) { string why; if (off.TryGetValue(r, out why)) { hit = true; return why; } }
            hit = false; return null;
        }

        // state = what's remembered (null = a pair that isn't saved: nothing is known, so nothing is ever deleted). Reads only.
        public static SyncPlan Make(string left, string right, SyncState state, CancellationToken stop, Action<string> progress)
        {
            var p = new SyncPlan { Left = left, Right = right, State = state };
            Func<string, bool, SyncPlan> block = (why, over) => { p.Blocked = why; p.CanStartOver = over; p.Items.Clear(); p.Same.Clear(); p.Gone.Clear(); return p; };
            Action<string> say = progress ?? (x => { });
            say("Listing both folders...");
            p.L = SyncSide.List(left, stop, MaxItems); p.R = SyncSide.List(right, stop, MaxItems);
            if (stop.IsCancellationRequested) { p.Cancelled = true; return p; }
            foreach (var s in new[] { p.L, p.R })
            {
                var name = "The " + (s == p.L ? "left" : "right") + " folder (" + s.Root + ")";
                if (s.Error != null) return block(name + " " + s.Error + ". Nothing was changed. Connect it and look again - files on it are not taken for deleted.", false);
                if (s.Capped) return block(name + " has more than " + MaxItems.ToString("N0") + " files. That's too many for one sync - choose a smaller folder.", false);
            }
            var check = Check(left, right); if (check != null) return block(check, false);
            var known = new Dictionary<string, SyncEntry>(StringComparer.OrdinalIgnoreCase); p.First = true;
            if (state != null && !state.Missing)
            {
                if (state.Damaged) p.Notes.Add("What was remembered from last time can't be read, so this counts as a first run: nothing is deleted, and files that differ are yours to decide.");
                else
                {
                    if (!Tidy.Same(state.LeftRoot, left) || !Tidy.Same(state.RightRoot, right)) return block("This pair was remembered for other folders.", true);
                    foreach (var s in new[] { p.L, p.R })
                    {
                        var was = s == p.L ? state.LeftVolume : state.RightVolume; var side = s == p.L ? "left" : "right"; int n = state.FileCount;
                        if (s.Volume == null && !string.IsNullOrEmpty(was)) return block("Windows can't say which drive the " + side + " folder is on, so Hallow Files can't be sure it's the one from last time. Nothing was changed.", true);
                        if (!string.IsNullOrEmpty(was) && s.Volume != was) return block("The " + side + " folder is on another drive or share than last time. Files missing there may simply be on the other one, so nothing was changed. If this drive is the new one, start over: what's remembered is forgotten, and nothing is deleted.", true);
                        if (n > 0 && s.Files == 0) return block("The " + side + " folder is empty, but it had " + Fmt.Count(n, "file") + " last time. That looks like a missing drive or share, not like deleted files, so nothing was changed. If you did empty it, start over: the files are copied back from the other side.", true);
                    }
                    known = state.Items; p.First = state.LastRun == null && known.Count == 0;
                }
            }
            bool lf = SyncDisk.IsFat(p.L.Volume), rf = SyncDisk.IsFat(p.R.Volume); long budget = 512L * 1024 * 1024; int hashed = 0;
            var off = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in new[] { p.L, p.R }) foreach (var kv in s.Off) { string o; if (!off.TryGetValue(kv.Key, out o) || o == null) off[kv.Key] = kv.Value; }
            // a file on one side, a folder of that name on the other: neither can win, and what's in the folder waits too
            foreach (var l in p.L.Items.Values)
            {
                SyncFile r; if (!p.R.Items.TryGetValue(l.Rel, out r) || l.Dir == r.Dir) continue; bool h; Under(off, l.Rel, out h); if (h) continue;
                p.Items.Add(new SyncItem { Rel = l.Rel, Kind = "clash", L = l, R = r, Fixed = true, Why = "a " + (l.Dir ? "folder" : "file") + " on the left, a " + (r.Dir ? "folder" : "file") + " on the right - rename one of them" });
            }
            foreach (var i in p.Items) off[i.Rel] = null;
            foreach (var kv in off.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase)) if (kv.Value != null) p.Off.Add(kv.Key + " - " + kv.Value);

            var rels = p.L.Items.Keys.Concat(p.R.Items.Keys).Concat(known.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var rel in rels)
            {
                if (stop.IsCancellationRequested) { p.Cancelled = true; return p; }
                bool skip; Under(off, rel, out skip); if (skip) continue;
                SyncFile l, r; SyncEntry e; p.L.Items.TryGetValue(rel, out l); p.R.Items.TryGetValue(rel, out r); known.TryGetValue(rel, out e);
                if (l == null && r == null) { p.Gone.Add(rel); continue; }
                bool dir = (l ?? r).Dir; if (e != null && e.Dir != dir) e = null;
                var it = new SyncItem { Rel = (l ?? r).Rel, L = l, R = r };
                if (l != null && r != null)
                {
                    if (dir) { Remember(p, e, l, r, it); continue; }
                    if (e != null)
                    {
                        bool lc = Changed(l, e.LSize, e.LTime, lf), rc = Changed(r, e.RSize, e.RTime, rf);
                        if (!lc && !rc) { Remember(p, e, l, r, it); continue; }
                        if (lc != rc) { it.Kind = "update"; it.Default = it.Go = lc ? 1 : -1; it.Why = "changed on the " + (lc ? "left" : "right"); }
                        else { it.Kind = "clash"; it.Why = "changed on both sides since the last sync"; }
                    }
                    else { it.Kind = "clash"; it.Why = p.First ? "different on each side - no sync yet to say which one is right" : "different on each side"; }
                    if (Alike(l.Size, l.Time, r.Size, r.Time)) { Remember(p, null, l, r, it); continue; }
                    // the same size but another date: often the very same file (a NAS that sets its own dates, a run that was cut off)
                    if (it.Kind == "clash" && l.Size == r.Size && l.Size <= 32L * 1024 * 1024 && budget >= l.Size)
                    {
                        budget -= l.Size; if (++hashed % 10 == 0) say("Comparing files that look alike... " + hashed);
                        var a = FolderCompare.Hash(SyncDisk.Join(left, l.Rel), stop); if (a != null && a == FolderCompare.Hash(SyncDisk.Join(right, r.Rel), stop)) { Remember(p, null, l, r, it); continue; }
                    }
                    p.Items.Add(it); continue;
                }
                bool onLeft = l != null; var f = l ?? r; int over = onLeft ? 1 : -1;   // over = copy it to the side that hasn't got it
                if (dir)
                {
                    // a folder that was on both sides was deleted on one: it goes when it's empty. A new one: only listed when nothing's copied into it
                    if (e != null) { it.Kind = "rmdir"; it.Default = it.Go = -over; it.Why = "deleted on the " + (onLeft ? "right" : "left"); }
                    else { it.Kind = "mkdir"; it.Default = it.Go = over; it.Why = "an empty folder"; }
                }
                else if (e == null) { it.Kind = "copy"; it.Default = it.Go = over; it.Why = "only on the " + (onLeft ? "left" : "right"); }
                else if (Changed(f, onLeft ? e.LSize : e.RSize, onLeft ? e.LTime : e.RTime, onLeft ? lf : rf)) { it.Kind = "clash"; it.Why = "changed on the " + (onLeft ? "left" : "right") + ", deleted on the " + (onLeft ? "right" : "left"); }
                else { it.Kind = "delete"; it.Default = it.Go = -over; it.Why = "deleted on the " + (onLeft ? "right" : "left"); }
                p.Items.Add(it);
            }
            // folders that come along with a file in them don't need a row
            var parents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var i in p.Items) if (i.Kind != "delete" && i.Kind != "rmdir") for (var x = SyncDisk.Parent(i.Rel); x.Length > 0 && parents.Add(x); x = SyncDisk.Parent(x)) { }
            p.Items.RemoveAll(i => (i.Kind == "mkdir" || i.Kind == "rmdir") && parents.Contains(i.Rel));
            // a lot of deletions: none is ticked until the person has looked
            int del = p.Items.Count(i => i.Kind == "delete"), had = known.Values.Count(x => !x.Dir);
            p.Big = del >= 50 || (del >= 5 && del * 4 >= had);
            if (p.Big) { foreach (var i in p.Items) if (i.Kind == "delete" || i.Kind == "rmdir") i.Go = i.Default = 0; p.Notes.Add(Fmt.Count(del, "file") + " of " + had.ToString("N0") + " would be deleted. That's a lot, so none of them is ticked. Look through them first."); }
            return p;
        }
        // the same on both sides; also spots a name whose capital letters were changed on one side
        static void Remember(SyncPlan p, SyncEntry e, SyncFile l, SyncFile r, SyncItem it)
        {
            if (e != null && l.Name != r.Name)
            {
                bool lc = l.Name != SyncDisk.LastName(e.Rel), rc = r.Name != e.RName;
                if (lc != rc) { it.Kind = "recase"; it.Default = it.Go = lc ? 1 : -1; it.Why = "capital letters changed on the " + (lc ? "left" : "right"); p.Items.Add(it); return; }
            }
            p.Same.Add(Entry(l, r));
        }
        public static SyncEntry Entry(SyncFile l, SyncFile r) { return new SyncEntry { Rel = l.Rel, RName = r.Name, Dir = l.Dir, LSize = l.Size, LTime = l.Dir ? 0 : l.Time, RSize = r.Size, RTime = r.Dir ? 0 : r.Time }; }

        // "newest wins" for a clash: 1 = left, -1 = right, 0 = can't say (the same date, or a date in the future: a clock is wrong)
        public static int Newest(SyncItem i, DateTime nowUtc)
        {
            if (i.Fixed || i.Kind != "clash") return 0;
            if (i.L == null) return -1; if (i.R == null) return 1;   // changed here, deleted there: the changed file stays
            long limit = nowUtc.AddMinutes(10).ToFileTimeUtc(); if (i.L.Time > limit || i.R.Time > limit) return 0;
            var d = i.L.Time - i.R.Time; return Math.Abs(d) <= 2 * Sec ? 0 : d > 0 ? 1 : -1;
        }
        public static int UseNewest(SyncPlan p, DateTime nowUtc) { int n = 0; foreach (var i in p.Items) if (i.Kind == "clash" && i.Go == 0) { i.Go = Newest(i, nowUtc); if (i.Go != 0) n++; } return n; }
    }
}
