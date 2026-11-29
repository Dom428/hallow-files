// Hallow Files 1.2 - colour tags on files and folders. Kept in %APPDATA%\HallowFiles\tags.json (not in an NTFS stream - nothing is
// ever written to the files themselves), keyed by the file's ID (FILE_ID_INFO: the volume serial number + the 128-bit file ID),
// so a tag survives renames and moves on the same volume - also ones made in Explorer: an entry whose path doesn't fit any more is
// found again with OpenFileById, and its new path read back with GetFinalPathNameByHandle. A file that's gone (its volume is
// there, its ID isn't) loses its tags; a drive that isn't plugged in keeps them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows.Media;

namespace HallowFiles
{
    [DataContract]
    public class TagEntry
    {
        [DataMember] public string Vol;          // volume serial number (hex)
        [DataMember] public string Id;           // FILE_ID_128 (hex)
        [DataMember] public string Path;         // where it was last seen
        [DataMember] public List<string> Tags = new List<string>();
        public string Key { get { return Vol + ":" + Id; } }
    }
    [DataContract] class TagFile { [DataMember] public List<TagEntry> Items = new List<TagEntry>(); }

    public static class TagColors
    {
        public static readonly string[] All = { "red", "orange", "yellow", "green", "blue", "purple", "grey" };
        static readonly Dictionary<string, string> hex = new Dictionary<string, string> { { "red", "#E5484D" }, { "orange", "#F08C2E" }, { "yellow", "#E8C547" }, { "green", "#46A758" }, { "blue", "#3E8BF5" }, { "purple", "#8E4EC6" }, { "grey", "#8B8D98" } };
        static readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();
        // 1.7: your own names ("red" -> "Urgent"), from settings.json; the colour stays the key, so tags.json never changes
        public static Dictionary<string, string> Custom = new Dictionary<string, string>();
        public static string ColourName(string tag) { return string.IsNullOrEmpty(tag) ? "" : char.ToUpperInvariant(tag[0]) + tag.Substring(1); }
        public static string Name(string tag) { string n; return tag != null && Custom != null && Custom.TryGetValue(tag, out n) && !string.IsNullOrWhiteSpace(n) ? n : ColourName(tag); }
        public static string Normalize(string s)
        {
            s = (s ?? "").Trim(); var low = s.ToLowerInvariant(); if (low == "gray") low = "grey";
            if (All.Contains(low)) return low;
            if (Custom != null) foreach (var kv in Custom) if (string.Equals(kv.Value, s, StringComparison.OrdinalIgnoreCase)) return kv.Key;
            return null;
        }
        public static string CleanName(string s) { s = (s ?? "").Trim().Replace(":", "").Replace("\t", " "); return s.Length > 24 ? s.Substring(0, 24).Trim() : s; }
        // why a new name can't be used (null = fine): empty, or another tag's colour / name
        public static string RenameProblem(string tag, string name)
        {
            var n = CleanName(name); if (n.Length == 0) return "Type a name.";
            var hit = Normalize(n); if (hit != null && hit != tag) return "\"" + n + "\" is already the name of another tag.";
            return null;
        }
        // the order tags sort in (the colour order); untagged last
        public static int SortKey(List<string> tags) { if (tags == null || tags.Count == 0) return 999; return tags.Select(t => Array.IndexOf(All, t)).Min() * 10 + Math.Min(9, tags.Count - 1); }
        public static SolidColorBrush Brush(string tag)
        {
            SolidColorBrush b; if (brushes.TryGetValue(tag, out b)) return b;
            string h; if (!hex.TryGetValue(tag, out h)) h = "#8B8D98";
            b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); brushes[tag] = b; return b;
        }
    }

    public static class FileIds
    {
        [StructLayout(LayoutKind.Sequential)] struct FILE_ID_INFO { public ulong VolumeSerialNumber; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] FileId; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandleEx(IntPtr h, int cls, out FILE_ID_INFO info, int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenFileById(IntPtr hint, byte[] descriptor, uint access, uint share, IntPtr sec, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int GetFinalPathNameByHandleW(IntPtr h, StringBuilder buf, int size, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumeInformationW(string root, StringBuilder name, int nameSize, out uint serial, out uint maxLen, out uint flags, StringBuilder fs, int fsSize);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        const uint FILE_READ_ATTRIBUTES = 0x80, SHARE_ALL = 7, OPEN_EXISTING = 3, FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
        static readonly IntPtr Bad = new IntPtr(-1);

        // (volume serial, file id) of a file or folder; null when Windows won't say (FAT drives give an ID too, but it changes on defrag)
        public static Tuple<string, string> Of(string path)
        {
            var h = CreateFileW(path, FILE_READ_ATTRIBUTES, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
            if (h == Bad || h == IntPtr.Zero) return null;
            try
            {
                FILE_ID_INFO info;
                if (!GetFileInformationByHandleEx(h, 18 /* FileIdInfo */, out info, Marshal.SizeOf(typeof(FILE_ID_INFO)))) return null;
                return Tuple.Create(info.VolumeSerialNumber.ToString("X16"), BitConverter.ToString(info.FileId).Replace("-", ""));
            }
            finally { CloseHandle(h); }
        }
        // the volume serial (as FILE_ID_INFO reports it - the low 32 bits are GetVolumeInformation's) -> a drive root holding it
        public static string RootOf(string vol, IEnumerable<string> roots)
        {
            foreach (var r in roots)
            {
                try
                {
                    uint serial, max, fl; if (!GetVolumeInformationW(r, null, 0, out serial, out max, out fl, null, 0)) continue;
                    if (vol.EndsWith(serial.ToString("X8"), StringComparison.OrdinalIgnoreCase)) return r;
                }
                catch { }
            }
            return null;
        }
        // where that file ID is now on the volume of `hintPath` (any folder on it); null = not on that volume (deleted)
        public static string PathOfId(string hintPath, string id)
        {
            var hint = CreateFileW(hintPath, FILE_READ_ATTRIBUTES, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
            if (hint == Bad || hint == IntPtr.Zero) return null;
            try
            {
                var desc = new byte[24];
                BitConverter.GetBytes(24).CopyTo(desc, 0); BitConverter.GetBytes(2 /* ExtendedFileIdType */).CopyTo(desc, 4);
                for (int i = 0; i < 16; i++) desc[8 + i] = Convert.ToByte(id.Substring(i * 2, 2), 16);
                var h = OpenFileById(hint, desc, FILE_READ_ATTRIBUTES, SHARE_ALL, IntPtr.Zero, FILE_FLAG_BACKUP_SEMANTICS);
                if (h == Bad || h == IntPtr.Zero) return null;
                try
                {
                    var sb = new StringBuilder(1024); int n = GetFinalPathNameByHandleW(h, sb, sb.Capacity, 0);
                    if (n <= 0 || n >= sb.Capacity) return null;
                    var p = sb.ToString();
                    if (p.StartsWith(@"\\?\UNC\")) p = @"\\" + p.Substring(8); else if (p.StartsWith(@"\\?\")) p = p.Substring(4);
                    return p;
                }
                finally { CloseHandle(h); }
            }
            finally { CloseHandle(hint); }
        }
    }

    public class TagStore
    {
        public readonly string File;
        readonly List<TagEntry> items = new List<TagEntry>();
        Dictionary<string, TagEntry> byPath = new Dictionary<string, TagEntry>(StringComparer.OrdinalIgnoreCase);
        readonly object gate = new object();
        public event Action<List<string>> Changed;   // paths whose tags changed (may be raised on a worker thread)
        public Func<IEnumerable<string>> Roots = () => DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => d.RootDirectory.FullName);
        public TagStore(string file) { File = file; }

        public void Load()
        {
            TagFile f = null;
            try { if (File != null && System.IO.File.Exists(File)) using (var s = System.IO.File.OpenRead(File)) f = (TagFile)new DataContractJsonSerializer(typeof(TagFile)).ReadObject(s); } catch { }
            lock (gate)
            {
                items.Clear();
                if (f != null && f.Items != null) items.AddRange(f.Items.Where(x => x != null && x.Vol != null && x.Id != null && x.Tags != null && x.Tags.Count > 0));
                Index();
            }
        }
        public void Save()
        {
            if (File == null) return;
            TagFile f; lock (gate) f = new TagFile { Items = items.ToList() };
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File));
                var tmp = File + ".tmp"; using (var s = System.IO.File.Create(tmp)) new DataContractJsonSerializer(typeof(TagFile)).WriteObject(s, f);
                if (System.IO.File.Exists(File)) System.IO.File.Replace(tmp, File, null); else System.IO.File.Move(tmp, File);
            }
            catch { }
        }
        void Index() { byPath = new Dictionary<string, TagEntry>(StringComparer.OrdinalIgnoreCase); foreach (var e in items) if (e.Path != null) byPath[Norm(e.Path)] = e; }
        static string Norm(string p) { return p.Length > 3 ? p.TrimEnd('\\') : p; }
        void Fire(List<string> paths) { var h = Changed; if (h != null && paths.Count > 0) try { h(paths); } catch { } }

        public int Count { get { lock (gate) return items.Count; } }
        // --snap: a made-up tagged path (no file ID is read)
        public void AddFake(string path, params string[] tags) { lock (gate) { var e = new TagEntry { Vol = "SNAP", Id = Guid.NewGuid().ToString("N"), Path = Norm(path), Tags = tags.ToList() }; items.Add(e); byPath[e.Path] = e; } }
        public List<TagEntry> Entries { get { lock (gate) return items.Select(e => new TagEntry { Vol = e.Vol, Id = e.Id, Path = e.Path, Tags = e.Tags.ToList() }).ToList(); } }
        static readonly List<string> none = new List<string>();
        public List<string> For(string path) { if (path == null) return none; TagEntry e; lock (gate) return byPath.TryGetValue(Norm(path), out e) ? e.Tags : none; }
        public Dictionary<string, int> Counts() { lock (gate) return TagColors.All.ToDictionary(t => t, t => items.Count(e => e.Tags.Contains(t) && !InBin(e.Path))); }
        static bool InBin(string p) { return p != null && p.IndexOf(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase) >= 0; }
        // the tagged paths with this tag under root (root null = everywhere); never items sitting in the Recycle Bin
        public List<string> Tagged(string tag, string root)
        {
            var r = root == null ? null : root.TrimEnd('\\') + "\\";
            lock (gate) return items.Where(e => e.Tags.Contains(tag) && e.Path != null && !InBin(e.Path) && (r == null || e.Path.StartsWith(r, StringComparison.OrdinalIgnoreCase))).Select(e => e.Path).ToList();
        }

        // add or remove one tag on these paths; null = not possible (no file ID, e.g. inside a zip)
        public string Set(IList<string> paths, string tag, bool on)
        {
            tag = TagColors.Normalize(tag); if (tag == null) return "Unknown tag.";
            var changed = new List<string>(); int failed = 0;
            foreach (var p in paths)
            {
                var id = FileIds.Of(p); if (id == null) { failed++; continue; }
                lock (gate)
                {
                    var e = items.FirstOrDefault(x => x.Vol == id.Item1 && x.Id == id.Item2);
                    if (e == null) { if (!on) continue; e = new TagEntry { Vol = id.Item1, Id = id.Item2 }; items.Add(e); }
                    if (e.Path != null) byPath.Remove(Norm(e.Path));
                    e.Path = Norm(p); byPath[e.Path] = e;
                    if (on && !e.Tags.Contains(tag)) e.Tags.Add(tag);
                    if (!on) e.Tags.Remove(tag);
                    e.Tags.Sort((a, b) => Array.IndexOf(TagColors.All, a).CompareTo(Array.IndexOf(TagColors.All, b)));
                    if (e.Tags.Count == 0) { items.Remove(e); byPath.Remove(e.Path); }
                }
                changed.Add(p);
            }
            Save(); Fire(changed);
            return failed == 0 ? null : failed == paths.Count ? "Tags work on files and folders on a drive (not inside a zip or the Recycle Bin)." : failed + " couldn't be tagged.";
        }
        public void Clear(IList<string> paths) { foreach (var t in TagColors.All) { var with = paths.Where(p => For(p).Contains(t)).ToList(); if (with.Count > 0) Set(with, t, false); } }

        // Hallow Files renamed / moved something: follow at once (a folder's tagged contents move with it)
        public void Moved(IEnumerable<KeyValuePair<string, string>> pairs)
        {
            var changed = new List<string>();
            lock (gate)
            {
                foreach (var kv in pairs)
                {
                    if (kv.Key == null || kv.Value == null) continue;
                    var from = Norm(kv.Key); var to = Norm(kv.Value);
                    foreach (var e in items)
                    {
                        if (e.Path == null) continue;
                        if (string.Equals(e.Path, from, StringComparison.OrdinalIgnoreCase)) { e.Path = to; changed.Add(to); }
                        else if (e.Path.StartsWith(from + "\\", StringComparison.OrdinalIgnoreCase)) { e.Path = to + e.Path.Substring(from.Length); changed.Add(e.Path); }
                    }
                }
                Index();
            }
            if (changed.Count > 0) { Save(); Fire(changed); }
        }
        // after changes made elsewhere (Explorer, other apps): every entry whose path no longer holds its file is looked up by ID.
        // Runs on a worker thread. Returns how many moved / were dropped.
        public int Resolve()
        {
            List<TagEntry> snap; lock (gate) snap = items.ToList();
            var roots = Roots().ToList(); var rootOf = new Dictionary<string, string>();
            var changed = new List<string>(); var drop = new List<TagEntry>();
            foreach (var e in snap)
            {
                var now = e.Path == null ? null : FileIds.Of(e.Path);
                if (now != null && now.Item1 == e.Vol && now.Item2 == e.Id) continue;   // still where it was
                string root; if (!rootOf.TryGetValue(e.Vol, out root)) { root = FileIds.RootOf(e.Vol, roots); rootOf[e.Vol] = root; }
                if (root == null) continue;                                             // that drive isn't here: keep the tags
                var p = FileIds.PathOfId(root, e.Id);
                lock (gate)
                {
                    if (p == null) { drop.Add(e); if (e.Path != null) changed.Add(e.Path); }
                    else if (!string.Equals(p, e.Path, StringComparison.OrdinalIgnoreCase)) { if (e.Path != null) changed.Add(e.Path); e.Path = Norm(p); changed.Add(e.Path); }
                }
            }
            lock (gate) { foreach (var d in drop) items.Remove(d); Index(); }
            if (changed.Count > 0) { Save(); Fire(changed); }
            return changed.Count;
        }
        // "tag:red" in the filter box / a search
        public static string TagOfQuery(string q)
        {
            q = (q ?? "").Trim(); if (!q.StartsWith("tag:", StringComparison.OrdinalIgnoreCase)) return null;
            return TagColors.Normalize(q.Substring(4));
        }
        // the deepest folder every path is in (null when they're on different drives)
        public static string CommonRoot(IList<string> paths)
        {
            if (paths.Count == 0) return null;
            var first = Path.GetDirectoryName(paths[0].TrimEnd('\\')) ?? paths[0];
            var common = first;
            foreach (var p in paths.Skip(1))
            {
                var d = Path.GetDirectoryName(p.TrimEnd('\\')) ?? p;
                while (common != null && !(string.Equals(d, common, StringComparison.OrdinalIgnoreCase) || d.StartsWith(common.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) common = Path.GetDirectoryName(common.TrimEnd('\\'));
                if (common == null) return null;
            }
            return common;
        }
    }
}
