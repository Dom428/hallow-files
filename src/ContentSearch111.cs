// Hallow Files 1.11 - search inside files. "content:invoice 2026" in the filter box (or Shift+Enter, or "Search inside files" on the
// right-click menu / Ctrl+K) finds the files under the folder you're in whose TEXT has every word ("a phrase" in quotes stays
// whole; case doesn't matter). Anything before "content:" is a name filter: "*.cs content:TODO".
// Two ways, chosen per search:
//  - Windows Search's index (SystemIndex through its OLE DB provider, Search.CollatorDSO - read only: one SELECT, nothing is
//    ever written, no setting changed) when it covers the folder (an item under the folder is in the index) and the setting is on.
//    Results are checked on disk and must be under the folder. Windows Search only knows the text of file types it has a filter
//    for, and matches whole words.
//  - otherwise a background grep: every file under the folder (junctions / links not followed, .git skipped) at background I/O
//    priority, cancellable at any moment (leaving the search stops it), skipping binaries (a NUL byte), files over 50 MB and
//    online-only cloud files (reading one would download it). UTF-8 / UTF-16 (BOM) / ANSI text; substring matches.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace HallowFiles
{
    public class ContentQuery
    {
        public const string Key = "content:";
        public readonly List<string> Terms = new List<string>();   // every one must be in the file (phrases keep their spaces)
        public string NamePart = "";                                // what came before "content:" (a name filter, may be empty)
        public Matcher Names;                                       // null = any name
        public string Text { get { return string.Join(" ", Terms.Select(t => t.IndexOf(' ') >= 0 ? "\"" + t + "\"" : t)); } }
        public int Longest { get { return Terms.Count == 0 ? 0 : Terms.Max(t => t.Length); } }

        public static bool Is(string query) { return query != null && query.IndexOf(Key, StringComparison.OrdinalIgnoreCase) >= 0; }
        // null = not a content search, or nothing to look for
        public static ContentQuery Parse(string query)
        {
            if (!Is(query)) return null;
            int at = query.IndexOf(Key, StringComparison.OrdinalIgnoreCase);
            var q = new ContentQuery { NamePart = query.Substring(0, at).Trim() };
            var rest = query.Substring(at + Key.Length);
            var sb = new StringBuilder(); bool quoted = false;
            Action flush = () => { var t = sb.ToString().Trim(); if (t.Length > 0) q.Terms.Add(t); sb.Clear(); };
            foreach (var ch in rest)
            {
                if (ch == '"') { flush(); quoted = !quoted; continue; }
                if (ch == ' ' && !quoted) { flush(); continue; }
                sb.Append(ch);
            }
            flush();
            if (q.Terms.Count == 0) return null;
            if (q.NamePart.Length > 0) q.Names = new Matcher(q.NamePart);
            return q;
        }
        public bool NameOk(string name) { return Names == null || Names.IsMatch(name); }
    }

    public enum ScanResult { NoMatch, Match, Binary, TooBig, Cloud, Unreadable, Stopped }

    public class ContentStats
    {
        public int Read, Binary, TooBig, Cloud, Unreadable, Matched;
        public string Note()
        {
            var skip = new List<string>();
            if (Binary > 0) skip.Add(Binary.ToString("N0") + " binary");
            if (TooBig > 0) skip.Add(TooBig.ToString("N0") + " over " + (ContentGrep.MaxFileBytes / (1024 * 1024)) + " MB");
            if (Cloud > 0) skip.Add(Cloud.ToString("N0") + " online-only");
            if (Unreadable > 0) skip.Add(Unreadable.ToString("N0") + " unreadable");
            return "looked inside " + Fmt.Count(Read, "file") + (skip.Count > 0 ? " (skipped " + string.Join(", ", skip) + ")" : "");
        }
    }

    // the grep: one file at a time, streamed in 64K-character pieces (never the whole file in memory)
    public static class ContentGrep
    {
        public static long MaxFileBytes = 50L * 1024 * 1024;
        // never opened: these are never text (the NUL check would skip them anyway - this saves reading them at all)
        static readonly HashSet<string> BinaryExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".exe", ".dll", ".sys", ".msi", ".pdb", ".obj", ".lib", ".zip", ".7z", ".rar", ".gz", ".tgz", ".bz2", ".xz", ".iso", ".img", ".vhd", ".vhdx",
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".tif", ".tiff", ".heic", ".ico", ".psd", ".raw", ".cr2", ".nef", ".arw", ".dng",
            ".mp3", ".flac", ".wav", ".ogg", ".m4a", ".aac", ".wma", ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".m4v", ".ts",
            ".ttf", ".otf", ".woff", ".woff2", ".pak", ".dat", ".bin", ".cab", ".jar", ".apk", ".class", ".pyc", ".dmp", ".etl", ".db", ".sqlite" };
        public static bool SkipExt(string name) { return BinaryExt.Contains(Path.GetExtension(name ?? "")); }

        public static ScanResult Scan(string path, long size, uint attr, ContentQuery q, CancellationToken stop, out string snippet)
        {
            snippet = null;
            if ((attr & (Native.AttrRecallOnDataAccess | Native.AttrOffline)) != 0) return ScanResult.Cloud;
            if (size > MaxFileBytes) return ScanResult.TooBig;
            if (SkipExt(path)) return ScanResult.Binary;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan))
                {
                    var head = new byte[Math.Min(8192, Math.Max(0L, fs.Length))]; int hn = 0, k;
                    while (hn < head.Length && (k = fs.Read(head, hn, head.Length - hn)) > 0) hn += k;
                    var enc = Sniff(head, hn); if (enc == null) return ScanResult.Binary;
                    fs.Position = 0;
                    return Scan(new StreamReader(fs, enc, true, 65536), q, stop, out snippet);
                }
            }
            catch (OperationCanceledException) { return ScanResult.Stopped; }
            catch { return ScanResult.Unreadable; }
        }
        // the text's encoding from its first bytes; null = binary (a NUL byte in something without a UTF-16 mark)
        public static Encoding Sniff(byte[] b, int n)
        {
            if (n >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return new UTF8Encoding(false);
            if (n >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode;
            if (n >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode;
            for (int i = 0; i < n; i++) if (b[i] == 0) return null;
            // valid UTF-8 (cut off at most mid-character at the end) = UTF-8, else the ANSI code page (old Windows text)
            try { new UTF8Encoding(false, true).GetCharCount(b, 0, TrimPartial(b, n)); return new UTF8Encoding(false); }
            catch (DecoderFallbackException) { return Encoding.Default; }
        }
        static int TrimPartial(byte[] b, int n)
        {
            int i = n - 1, back = 0;
            while (i >= 0 && back < 3 && (b[i] & 0xC0) == 0x80) { i--; back++; }
            if (i >= 0 && b[i] >= 0xC0) return i;   // a lead byte whose sequence runs past the sample
            return n;
        }
        // every term, case-insensitive, across piece boundaries (the last Longest-1 characters are kept for the next piece)
        public static ScanResult Scan(TextReader r, ContentQuery q, CancellationToken stop, out string snippet)
        {
            snippet = null;
            var found = new bool[q.Terms.Count]; int left = found.Length;
            int keep = Math.Max(0, q.Longest - 1);
            var buf = new char[65536]; string carry = "";
            int got;
            while ((got = r.Read(buf, 0, buf.Length)) > 0)
            {
                if (stop.IsCancellationRequested) return ScanResult.Stopped;
                var piece = carry + new string(buf, 0, got);
                if (piece.IndexOf('\0') >= 0 && !(r is StreamReader && IsUtf16(((StreamReader)r).CurrentEncoding))) return ScanResult.Binary;
                for (int i = 0; i < found.Length; i++)
                {
                    if (found[i]) continue;
                    int at = piece.IndexOf(q.Terms[i], StringComparison.OrdinalIgnoreCase);
                    if (at < 0) continue;
                    found[i] = true; left--;
                    if (snippet == null) snippet = LineAround(piece, at, q.Terms[i].Length);
                }
                if (left == 0) return ScanResult.Match;
                carry = keep == 0 ? "" : piece.Length > keep ? piece.Substring(piece.Length - keep) : piece;
            }
            return ScanResult.NoMatch;
        }
        static bool IsUtf16(Encoding e) { return e is UnicodeEncoding; }
        // the line a hit is on, trimmed to about 120 characters around it
        public static string LineAround(string s, int at, int len)
        {
            int a = s.LastIndexOf('\n', Math.Max(0, at - 1)); a = a < 0 ? 0 : a + 1;
            int b = s.IndexOf('\n', at + len); if (b < 0) b = s.Length;
            if (at - a > 60) a = at - 60;
            if (b - (at + len) > 60) b = at + len + 60;
            var line = s.Substring(a, b - a).Replace('\t', ' ').Replace('\r', ' ').Trim();
            return line.Length > 140 ? line.Substring(0, 140) : line;
        }
        // folders the grep never walks into (version-control and system folders)
        public static bool SkipFolder(string name) { return string.Equals(name, ".git", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "System Volume Information", StringComparison.OrdinalIgnoreCase); }
    }

    // Windows Search's index (a fake in tests: tests never depend on the real one)
    public interface IContentIndex
    {
        bool Covers(string root);                                                         // the index has items under this folder
        List<string> Query(string root, ContentQuery q, int max, CancellationToken stop); // paths (may be a little out of date)
    }

    public static class WindowsSearchSql
    {
        // SCOPE + CONTAINS for SystemIndex (single quotes doubled; double quotes inside a term dropped - each term is one "phrase")
        public static string Build(string root, ContentQuery q, int max)
        {
            var cond = string.Join(" AND ", q.Terms.Select(t => "\"" + t.Replace("\"", "").Replace("'", "''") + "\""));
            return "SELECT TOP " + max + " System.ItemPathDisplay FROM SystemIndex WHERE SCOPE='file:" + Scope(root) + "' AND CONTAINS('" + cond + "')";
        }
        public static string CoversSql(string root) { return "SELECT TOP 1 System.ItemUrl FROM SystemIndex WHERE SCOPE='file:" + Scope(root) + "'"; }
        static string Scope(string root) { return root.TrimEnd('\\').Replace("'", "''").Replace('\\', '/') + "/"; }
    }

    public class WindowsSearchIndex : IContentIndex
    {
        const string Conn = "Provider=Search.CollatorDSO;Extended Properties='Application=Windows';";
        readonly Dictionary<string, KeyValuePair<DateTime, bool>> covers = new Dictionary<string, KeyValuePair<DateTime, bool>>(StringComparer.OrdinalIgnoreCase);
        public string LastError;
        public bool Covers(string root)
        {
            if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\")) return false;
            lock (covers) { KeyValuePair<DateTime, bool> c; if (covers.TryGetValue(root, out c) && (DateTime.UtcNow - c.Key).TotalSeconds < 60) return c.Value; }
            bool yes = false;
            try { yes = Rows(WindowsSearchSql.CoversSql(root), 1, CancellationToken.None).Count > 0; } catch (Exception e) { LastError = e.Message; }
            lock (covers) covers[root] = new KeyValuePair<DateTime, bool>(DateTime.UtcNow, yes);
            return yes;
        }
        public List<string> Query(string root, ContentQuery q, int max, CancellationToken stop) { return Rows(WindowsSearchSql.Build(root, q, max), max, stop); }
        // one read-only SELECT through the indexer's OLE DB provider
        static List<string> Rows(string sql, int max, CancellationToken stop)
        {
            var r = new List<string>();
            using (var c = new System.Data.OleDb.OleDbConnection(Conn))
            {
                c.Open();
                using (var cmd = new System.Data.OleDb.OleDbCommand(sql, c) { CommandTimeout = 20 })
                using (var rd = cmd.ExecuteReader())
                    while (rd.Read() && r.Count < max && !stop.IsCancellationRequested) { var v = rd.IsDBNull(0) ? null : rd.GetValue(0) as string; if (!string.IsNullOrEmpty(v)) r.Add(v); }
            }
            return r;
        }
    }

    public static class ContentSearch
    {
        public static bool UseIndex = true;                       // Settings > "Use Windows Search's index for searches inside files"
        static IContentIndex index; static bool indexSet;
        // the real index normally; none in tests and --snap (tests set a fake one)
        public static IContentIndex Index { get { if (!indexSet) { indexSet = true; index = Paths.TestMode || Snap.On ? null : new WindowsSearchIndex(); } return index; } set { index = value; indexSet = true; } }

        // fills model (already in its external / search state) on a background thread; returns at once
        public static void Start(FolderModel model, string root, ContentQuery q, System.Windows.Threading.Dispatcher ui, CancellationToken stop)
        {
            new Thread(() =>
            {
                string via = "grep", err = null; bool capped = false; var stats = new ContentStats();
                try
                {
                    var ix = UseIndex ? Index : null;
                    List<string> hits = null;
                    if (ix != null) { try { if (ix.Covers(root)) hits = ix.Query(root, q, Searcher.MaxResults, stop); } catch { hits = null; } }
                    if (hits != null)
                    {
                        via = "content-index";
                        var r = root.TrimEnd('\\') + "\\";
                        var batch = new List<FileEntry>();
                        foreach (var h in hits)
                        {
                            if (stop.IsCancellationRequested) break;
                            if (!h.StartsWith(r, StringComparison.OrdinalIgnoreCase)) continue;   // only under the folder you're in
                            var e = DirLister.Stat(h); if (e == null || e.IsDir || !q.NameOk(e.Name)) continue;
                            e.RelFolder = Rel(root, e.Folder); batch.Add(e);
                        }
                        stats.Matched = batch.Count; capped = hits.Count >= Searcher.MaxResults;
                        if (!stop.IsCancellationRequested) ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) model.AddBatch(batch); }));
                    }
                    else capped = Grep(model, root, q, stop, ui, stats);
                }
                catch (Exception e) { err = e.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    if (stop.IsCancellationRequested) return;
                    model.SearchVia = via; model.SearchCapped = capped; model.SearchNote = via == "grep" ? stats.Note() : "inside files, from Windows Search's index";
                    model.Done(err);
                }));
            }) { IsBackground = true, Name = "content search" }.Start();
        }
        static string Rel(string root, string folder)
        {
            var r = root.TrimEnd('\\');
            if (folder.Length > r.Length && folder.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return folder.Substring(r.Length + 1);
            return "";
        }
        // breadth first under root at background priority; true = stopped at MaxResults
        public static bool Grep(FolderModel model, string root, ContentQuery q, CancellationToken stop, System.Windows.Threading.Dispatcher ui, ContentStats stats)
        {
            var queue = new Queue<string>(); queue.Enqueue(root);
            var pending = new List<FileEntry>(); var last = DateTime.UtcNow;
            try { Native.SetThreadPriority(Native.GetCurrentThread(), Native.THREAD_MODE_BACKGROUND_BEGIN); } catch { }
            try
            {
                while (queue.Count > 0 && !stop.IsCancellationRequested)
                {
                    var dir = queue.Dequeue(); var files = new List<FileEntry>();
                    DirLister.List(dir, stop, list =>
                    {
                        foreach (var e in list)
                        {
                            if (e.IsDir) { if ((e.Attr & Native.AttrReparse) == 0 && !ContentGrep.SkipFolder(e.Name)) queue.Enqueue(e.FullPath); continue; }
                            files.Add(e);
                        }
                    }, 4096, 1000);
                    foreach (var e in files)
                    {
                        if (stop.IsCancellationRequested) break;
                        if (!q.NameOk(e.Name)) continue;
                        string snip; var res = ContentGrep.Scan(e.FullPath, e.Size, e.Attr, q, stop, out snip);
                        switch (res)
                        {
                            case ScanResult.Binary: stats.Binary++; continue;
                            case ScanResult.TooBig: stats.TooBig++; continue;
                            case ScanResult.Cloud: stats.Cloud++; continue;
                            case ScanResult.Unreadable: stats.Unreadable++; continue;
                            case ScanResult.Stopped: continue;
                        }
                        stats.Read++;
                        if (res != ScanResult.Match) continue;
                        e.RelFolder = Rel(root, dir); e.Snippet = snip; pending.Add(e); stats.Matched++;
                        if (stats.Matched >= Searcher.MaxResults) break;
                    }
                    if (pending.Count > 0 && (pending.Count > 500 || (DateTime.UtcNow - last).TotalMilliseconds > 250))
                    {
                        var b = pending; pending = new List<FileEntry>(); last = DateTime.UtcNow;
                        ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) model.AddBatch(b); }));
                    }
                    if (stats.Matched >= Searcher.MaxResults) break;
                }
                if (pending.Count > 0) { var b = pending; ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) model.AddBatch(b); })); }
            }
            finally { try { Native.SetThreadPriority(Native.GetCurrentThread(), Native.THREAD_MODE_BACKGROUND_END); } catch { } }
            return stats.Matched >= Searcher.MaxResults;
        }
    }

    public sealed partial class FileEntry
    {
        public string Snippet;   // 1.11: a content search result - the line the words were found on (shown in its tooltip)
    }
}
