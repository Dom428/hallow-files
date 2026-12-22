// Hallow Files - search the current folder and everything under it. When Hallow Find's index exists
// (%LOCALAPPDATA%\HallowFind\index.bin, format "HFIX" v1 - see HallowFind src\FileIndex.cs) and covers the folder, it's read
// (read only, never written or locked) for instant results; results are then checked against the disk (the index is saved every
// few minutes, so it can be a little behind). Otherwise the folder tree is walked with FindFirstFileEx in the background.
// Matching: every word must appear in the name (case-insensitive); * and ? work as wildcards.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace HallowFiles
{
    // A read-only copy of Hallow Find's index.bin in memory (parallel arrays, like Find's own FileIndex).
    public sealed class FindIndex
    {
        const int Magic = 0x58494648, FormatVersion = 1;
        public int Count; public int[] Parent, NameOff, MTime; public ushort[] NameLen; public byte[] Flags; public long[] Size; public char[] Pool;
        public List<string> Roots = new List<string>(); public DateTime BuiltUtc; public DateTime FileTimeUtc;
        public const byte FDir = 1, FDeleted = 2, FHidden = 4, FSystem = 8, FReparse = 16, FRoot = 32;

        static FindIndex cached; static DateTime cachedStamp; static DateTime lastUse; static readonly object gate = new object(); static Timer dropper;
        // the index, loaded once and kept while searches use it (dropped after 3 idle minutes - it can be 100 MB+)
        public static FindIndex Get(string path)
        {
            lock (gate)
            {
                try
                {
                    if (!File.Exists(path)) { cached = null; return null; }
                    var stamp = File.GetLastWriteTimeUtc(path);
                    if (cached == null || stamp != cachedStamp) { cached = Load(path); cachedStamp = stamp; }
                    lastUse = DateTime.UtcNow;
                    if (dropper == null) dropper = new Timer(_ => { lock (gate) if (cached != null && (DateTime.UtcNow - lastUse).TotalMinutes > 3) { cached = null; GC.Collect(); } }, null, 60000, 60000);
                    return cached;
                }
                catch { return null; }
            }
        }
        public static bool Exists(string path) { try { return File.Exists(path); } catch { return false; } }

        static void ReadArr(BinaryReader r, Array a, int byteCount)
        {
            var buf = new byte[Math.Min(Math.Max(byteCount, 1), 1 << 20)];
            for (int done = 0; done < byteCount; )
            {
                int k = Math.Min(buf.Length, byteCount - done);
                int got = r.Read(buf, 0, k); if (got <= 0) throw new EndOfStreamException();
                Buffer.BlockCopy(buf, 0, a, done, got); done += got;
            }
        }
        // null = missing, damaged or another version (then Hallow Files simply walks the folders)
        public static FindIndex Load(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
                using (var r = new BinaryReader(fs))
                {
                    if (r.ReadInt32() != Magic || r.ReadInt32() != FormatVersion) return null;
                    var ix = new FindIndex { BuiltUtc = new DateTime(r.ReadInt64(), DateTimeKind.Utc), FileTimeUtc = File.GetLastWriteTimeUtc(path) };
                    r.ReadDouble();
                    int rc = r.ReadInt32(); if (rc < 0 || rc > 1000) return null;
                    for (int k = 0; k < rc; k++) ix.Roots.Add(r.ReadString());
                    int n = r.ReadInt32(); if (n < 0 || n > 100000000) return null;
                    ix.Count = n; ix.Parent = new int[n]; ix.Flags = new byte[n]; ix.Size = new long[n]; ix.MTime = new int[n]; ix.NameLen = new ushort[n]; ix.NameOff = new int[n];
                    ReadArr(r, ix.Parent, n * 4); ReadArr(r, ix.Flags, n); ReadArr(r, ix.Size, n * 8); ReadArr(r, ix.MTime, n * 4); ReadArr(r, ix.NameLen, n * 2);
                    long pool = r.ReadInt64(); if (pool < 0 || pool > int.MaxValue / 2) return null;
                    ix.Pool = new char[pool];
                    ReadArr(r, ix.Pool, (int)pool * 2);
                    if (r.ReadInt32() != Magic) return null;
                    int off = 0;
                    for (int i = 0; i < n; i++)
                    {
                        int p = ix.Parent[i]; if (p >= i || p < -1) return null;
                        ix.NameOff[i] = off; off += ix.NameLen[i];
                    }
                    if (off != pool) return null;
                    return ix;
                }
            }
            catch { return null; }
        }
        public string Name(int i) { return new string(Pool, NameOff[i], NameLen[i]); }
        public bool IsDir(int i) { return (Flags[i] & FDir) != 0; }
        bool NameIs(int i, string s) { return NameLen[i] == s.Length && string.Compare(new string(Pool, NameOff[i], NameLen[i]), s, StringComparison.OrdinalIgnoreCase) == 0; }
        // the entry for a folder path, or -1 when the index doesn't cover it
        public int Find(string path)
        {
            path = path.TrimEnd('\\');
            // the root it's under: "C:" for a drive, or a whole folder path when Find indexes a folder as a root (the longest match wins)
            int cur = -1, best = -1;
            for (int i = 0; i < Count; i++)
            {
                if (Parent[i] != -1 || (Flags[i] & FDeleted) != 0) continue;
                var rn = Name(i).TrimEnd('\\');
                if ((path.Length == rn.Length || (path.Length > rn.Length && path[rn.Length] == '\\')) && path.StartsWith(rn, StringComparison.OrdinalIgnoreCase) && rn.Length > best) { cur = i; best = rn.Length; }
            }
            if (cur < 0) return -1;
            var rest = path.Length > best ? path.Substring(best + 1) : "";
            var parts = new[] { "" }.Concat(rest.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries)).ToArray();
            for (int k = 1; k < parts.Length; k++)
            {
                int next = -1;
                for (int i = cur + 1; i < Count; i++) if (Parent[i] == cur && (Flags[i] & FDeleted) == 0 && NameIs(i, parts[k])) { next = i; break; }
                if (next < 0) return -1; cur = next;
            }
            return cur;
        }
        public string FullPath(int i)
        {
            var parts = new List<int>(); for (int x = i; x >= 0; x = Parent[x]) parts.Add(x);
            var sb = new StringBuilder();
            for (int k = parts.Count - 1; k >= 0; k--) { if (sb.Length > 0) sb.Append('\\'); sb.Append(Pool, NameOff[parts[k]], NameLen[parts[k]]); }
            if (parts.Count == 1 && sb.Length == 2 && sb[1] == ':') sb.Append('\\');
            return sb.ToString();
        }
        // every entry under folder (not the folder itself) whose name matches
        public List<int> Under(int folder, Matcher m, int max, CancellationToken stop, out bool capped)
        {
            capped = false; var res = new List<int>();
            var inside = new bool[Count]; inside[folder] = true;
            for (int i = folder + 1; i < Count; i++)
            {
                int p = Parent[i]; if (p < 0 || !inside[p] || (Flags[i] & FDeleted) != 0) continue;
                inside[i] = true;
                if ((i & 0xFFFF) == 0 && stop.IsCancellationRequested) break;
                if (m.IsMatch(Pool, NameOff[i], NameLen[i])) { if (res.Count >= max) { capped = true; break; } res.Add(i); }
            }
            return res;
        }
    }

    public class Matcher
    {
        readonly string[] words; readonly Regex rx;
        public Matcher(string query)
        {
            query = (query ?? "").Trim();
            if (query.IndexOfAny(new[] { '*', '?' }) >= 0) rx = new Regex("^" + Regex.Escape(query).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            else words = query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }
        public bool IsMatch(string name)
        {
            if (rx != null) return rx.IsMatch(name);
            foreach (var w in words) if (name.IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return words.Length > 0;
        }
        public bool IsMatch(char[] pool, int off, int len) { return IsMatch(new string(pool, off, len)); }
    }

    public static class Searcher
    {
        public const int MaxResults = 20000;
        public static Func<string, string, List<string>> TagSource;   // 1.2: (tag, root) -> the tagged paths under root
        // fills model (already in BeginExternal state) on a background thread; returns at once
        public static void Start(FolderModel model, string root, string query, System.Windows.Threading.Dispatcher ui, bool useIndex)
        {
            var stop = model.BeginExternal();
            model.Query = query; model.SearchCapped = false; model.SearchVia = ""; model.SearchNote = null;
            // 1.11: "content:words" - inside the files (Windows Search's index when it covers the folder, else a background grep)
            var cq = ContentQuery.Parse(query);
            if (cq != null) { ContentSearch.Start(model, root, cq, ui, stop); return; }
            var tag = TagStore.TagOfQuery(query);
            if (tag != null && TagSource != null)
            {
                // 1.2: "tag:red" - the tagged files and folders under root (from the tag store, each checked on disk)
                new Thread(() =>
                {
                    var batch = new List<FileEntry>(); string err = null;
                    try { foreach (var p in TagSource(tag, root)) { var e = DirLister.Stat(p); if (e != null) { e.RelFolder = Rel(root, e.Folder); batch.Add(e); } } } catch (Exception x) { err = x.Message; }
                    ui.BeginInvoke(new Action(() => { if (stop.IsCancellationRequested) return; if (batch.Count > 0) model.AddBatch(batch); model.SearchVia = "tags"; model.Done(err); }));
                }) { IsBackground = true, Name = "tag search" }.Start();
                return;
            }
            var m = new Matcher(query);
            new Thread(() =>
            {
                string via = "walk"; bool capped = false; string err = null;
                try
                {
                    FindIndex ix = useIndex ? FindIndex.Get(Paths.FindIndex) : null;
                    int node = ix == null ? -1 : ix.Find(root);
                    if (node >= 0)
                    {
                        via = "index";
                        var hits = ix.Under(node, m, MaxResults, stop, out capped);
                        var batch = new List<FileEntry>(hits.Count);
                        foreach (var i in hits)
                        {
                            var full = ix.FullPath(i); var folder = Path.GetDirectoryName(full);
                            uint attr = (ix.IsDir(i) ? Native.AttrDirectory : 0) | ((ix.Flags[i] & FindIndex.FHidden) != 0 ? Native.AttrHidden : 0) | ((ix.Flags[i] & FindIndex.FSystem) != 0 ? Native.AttrSystem : 0);
                            long ft = DateTime.SpecifyKind(new DateTime(1970, 1, 1).AddMinutes(ix.MTime[i]), DateTimeKind.Utc).ToFileTimeUtc();
                            batch.Add(new FileEntry(folder, ix.Name(i), attr, ix.Size[i], ft) { RelFolder = Rel(root, folder) });
                        }
                        // the index can be a few minutes behind: keep only what's still there (checked on this thread, cheap per item)
                        batch = batch.Where(e => File.Exists(e.FullPath) || Directory.Exists(e.FullPath)).ToList();
                        if (!stop.IsCancellationRequested) ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) model.AddBatch(batch); }));
                    }
                    else capped = Walk(model, root, m, stop, ui);
                }
                catch (Exception e) { err = e.Message; }
                ui.BeginInvoke(new Action(() => { if (stop.IsCancellationRequested) return; model.SearchVia = via; model.SearchCapped = capped; model.Done(err); }));
            }) { IsBackground = true, Name = "search" }.Start();
        }
        static string Rel(string root, string folder)
        {
            var r = root.TrimEnd('\\');
            if (folder.Length > r.Length && folder.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return folder.Substring(r.Length + 1);
            return string.Equals(folder.TrimEnd('\\'), r, StringComparison.OrdinalIgnoreCase) ? "" : folder;
        }
        // breadth first, junctions and symbolic links listed but never followed; true = stopped at MaxResults
        public static bool Walk(FolderModel model, string root, Matcher m, CancellationToken stop, System.Windows.Threading.Dispatcher ui)
        {
            var q = new Queue<string>(); q.Enqueue(root); int found = 0;
            var pending = new List<FileEntry>(); var last = DateTime.UtcNow;
            try { Native.SetThreadPriority(Native.GetCurrentThread(), Native.THREAD_MODE_BACKGROUND_BEGIN); } catch { }
            try
            {
                while (q.Count > 0 && !stop.IsCancellationRequested)
                {
                    var dir = q.Dequeue();
                    DirLister.List(dir, stop, list =>
                    {
                        foreach (var e in list)
                        {
                            if (e.IsDir && (e.Attr & Native.AttrReparse) == 0) q.Enqueue(e.FullPath);
                            if (m.IsMatch(e.Name)) { e.RelFolder = Rel(root, dir); pending.Add(e); found++; }
                        }
                    }, 4096, 1000);
                    if (pending.Count > 0 && (pending.Count > 2000 || (DateTime.UtcNow - last).TotalMilliseconds > 250))
                    {
                        var b = pending; pending = new List<FileEntry>(); last = DateTime.UtcNow;
                        ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) model.AddBatch(b); }));
                    }
                    if (found >= MaxResults) break;
                }
                if (pending.Count > 0) { var b = pending; ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) model.AddBatch(b); })); }
            }
            finally { try { Native.SetThreadPriority(Native.GetCurrentThread(), Native.THREAD_MODE_BACKGROUND_END); } catch { } }
            return found >= MaxResults;
        }
    }
}
