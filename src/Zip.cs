// Hallow Files 1.1 - zip files as folders, read only (System.IO.Compression): a path like "C:\x\photos.zip\2026\june" is the
// "2026/june/" folder inside photos.zip. Listing reads the zip's central directory only. Opening a file inside extracts just that
// file to a temp folder of Hallow's own; "Extract all", "Extract here" and copying out unpack into a temp staging folder first and
// then go through the same IFileOperation copy as everything else (so Windows' own "Replace or skip" dialog, undo record and
// progress panel apply). "Compress to .zip" builds the zip in staging and copies it in the same way. Hallow never writes into a
// zip and never changes the files it compresses (they're only read). Entry names that would land outside the target ("..", "C:",
// rooted names - "zip slip") are skipped.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace HallowFiles
{
    public static class ZipPath
    {
        public static Func<string, bool> FakeFile;   // --snap: made-up zips
        // "C:\a\b.zip\docs\x" -> zip "C:\a\b.zip", inner "docs/x" ("" = the zip's root). False when no part of the path is a .zip file.
        // 1.3: also .7z / .rar / .tar / .gz ... when 7-Zip is installed (SevenZip.cs) - the same read-only folder view
        public static bool Split(string path, out string zip, out string inner)
        {
            zip = null; inner = null;
            if (string.IsNullOrEmpty(path) || MtpPath.Is(path)) return false;
            bool arc = SevenZip.Exts.Any(x => path.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0) && (FakeFile != null || SevenZip.Available);
            if (!arc && path.IndexOf(".zip", StringComparison.OrdinalIgnoreCase) < 0) return false;
            int end = 0;
            while (end < path.Length)
            {
                int next = path.IndexOf('\\', end + 1); if (next < 0) next = path.Length;
                var cand = path.Substring(0, next); end = next;
                if (!IsArchiveName(cand)) continue;
                bool file = false; try { file = FakeFile != null ? FakeFile(cand) : File.Exists(cand); } catch { }
                if (file) { zip = cand; inner = path.Substring(next).Replace('\\', '/').Trim('/'); return true; }
            }
            return false;
        }
        // a name Hallow opens as a folder: .zip always, the 7-Zip kinds when 7-Zip is there
        public static bool IsArchiveName(string name)
        {
            if (name == null) return false;
            if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return true;
            return SevenZip.IsArchiveName(name) && (FakeFile != null || SevenZip.Available);
        }
        public static bool IsZipKind(string archive) { return archive != null && archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase); }
        public static bool IsZip(string path) { string z, i; return Split(path, out z, out i); }
        public static string ArchiveOf(string path) { string z, i; return Split(path, out z, out i) ? z : null; }   // 1.11
        public static bool IsZipFile(string path) { return path != null && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && SafeExists(path); }
        static bool SafeExists(string p) { try { return File.Exists(p); } catch { return false; } }
        // an entry name that stays inside wherever it's extracted to (no "..", no drive / root, no invalid characters)
        public static bool SafeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            var n = name.Replace('\\', '/');
            if (n.StartsWith("/") || n.IndexOf(':') >= 0) return false;
            foreach (var seg in n.TrimEnd('/').Split('/'))
            {
                if (seg.Length == 0 || seg == "." || seg == "..") return false;
                if (seg.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            }
            return true;
        }
    }

    // Hallow's own temp area: %TEMP%\HallowFiles (tests: <test folder>\temp). "open" = files opened from inside a zip, "stage" = staging
    // for extract / compress. Only ever cleaned file by file, and only below this folder.
    public static class TempArea
    {
        public static string Root { get { return Paths.TestMode ? Path.Combine(Paths.TestDir, "temp") : Path.Combine(Path.GetTempPath(), "HallowFiles"); } }
        public static string New(string kind)
        {
            var d = Path.Combine(Root, kind, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(d); return d;
        }
        public static bool Inside(string path)
        {
            try
            {
                var r = Path.GetFullPath(Root).TrimEnd('\\') + "\\"; var p = Path.GetFullPath(path).TrimEnd('\\') + "\\";
                return p.StartsWith(r, StringComparison.OrdinalIgnoreCase) && p.Length > r.Length;
            }
            catch { return false; }
        }
        // removes a staging / open folder: refuses anything outside the temp area; files one by one, then the folders deepest first
        public static void Remove(string dir)
        {
            if (dir == null || !Inside(dir) || !Directory.Exists(dir)) return;
            try
            {
                var dirs = new List<string>(); var stack = new Stack<string>(); stack.Push(dir);
                while (stack.Count > 0)
                {
                    var d = stack.Pop(); dirs.Add(d);
                    foreach (var s in Directory.GetDirectories(d)) { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue; stack.Push(s); }
                }
                foreach (var d in dirs) foreach (var f in Directory.GetFiles(d)) { try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } catch { } }
                foreach (var d in dirs.OrderByDescending(x => x.Length)) { try { Directory.Delete(d, false); } catch { } }
            }
            catch { }
        }
        // at start: staging left over from last time, and opened copies older than two days
        public static void Tidy()
        {
            try
            {
                var stage = Path.Combine(Root, "stage"); if (Directory.Exists(stage)) foreach (var d in Directory.GetDirectories(stage)) Remove(d);
                var open = Path.Combine(Root, "open");
                if (Directory.Exists(open)) foreach (var d in Directory.GetDirectories(open)) if (Directory.GetLastWriteTime(d) < DateTime.Now.AddDays(-2)) Remove(d);
            }
            catch { }
        }
    }

    public static class ZipBrowse
    {
        public static readonly uint FileAttr = Native.AttrArchive | Native.AttrReadOnly;

        // the folder at "path" (a zip, or a folder inside one): its files and its folders (also folders only implied by longer names)
        public static List<FileEntry> List(string path)
        {
            string zip, inner;
            if (!ZipPath.Split(path, out zip, out inner)) throw new IOException("This archive isn't there any more.");
            var prefix = inner.Length > 0 ? inner + "/" : "";
            var list = new List<FileEntry>(); var dirs = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);
            var folder = path.TrimEnd('\\');
            {
                foreach (var e in Entries(zip))
                {
                    var name = e.Path;
                    if (!ZipPath.SafeName(name) || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    var rest = name.Substring(prefix.Length); if (rest.Length == 0) continue;
                    long ft = e.Modified;
                    int slash = rest.IndexOf('/');
                    if (slash >= 0)
                    {
                        var child = rest.Substring(0, slash); FileEntry d;
                        if (!dirs.TryGetValue(child, out d))
                        {
                            d = new FileEntry(folder, child, Native.AttrDirectory | Native.AttrReadOnly, 0, ft) { Virtual = true, ZipEntry = prefix + child + "/", Created = ft };
                            dirs[child] = d; list.Add(d);
                        }
                        if (slash == rest.Length - 1) { d.Modified = ft; d.Created = ft; }   // the folder's own entry carries its date
                        continue;
                    }
                    list.Add(new FileEntry(folder, rest, FileAttr, e.Size, ft) { Virtual = true, ZipEntry = name, Created = ft });
                }
            }
            return list;
        }
        // every entry of the archive: a zip's central directory, or 7-Zip's listing (1.3)
        public static List<ArcEntry> Entries(string archive)
        {
            if (!ZipPath.IsZipKind(archive)) return SevenZip.List(archive);
            var l = new List<ArcEntry>();
            using (var z = ZipFile.OpenRead(archive))
                foreach (var e in z.Entries)
                {
                    long ft = 0; try { ft = e.LastWriteTime.UtcDateTime.ToFileTimeUtc(); } catch { }
                    var n = e.FullName.Replace('\\', '/');
                    l.Add(new ArcEntry { Path = n, IsDir = n.EndsWith("/"), Size = e.Length, Modified = ft, Encrypted = ArchivePassword.Locked(e) });
                }
            return l;
        }
        public static int CountEntries(string zip) { return Entries(zip).Count; }

        // extracts the given entries (files "a/b.txt", folders "a/") into dest, each as a top-level item named after its last part;
        // returns the top-level paths made. Every file written is new, inside dest (Hallow's staging / temp folder).
        public static List<string> Extract(string zip, IList<string> entries, string dest, CancellationToken stop, Action<long> bytes)
        {
            if (!ZipPath.IsZipKind(zip)) return SevenZip.Extract(zip, entries, dest, stop, bytes);
            var tops = new List<string>(); long done = 0;
            using (var z = ZipFile.OpenRead(zip))
            {
                var all = z.Entries.ToList();
                // 1.12: files with a password: .NET can't read them (it would write scrambled bytes) - 7-Zip unpacks those
                if (all.Any(e => ArchivePassword.Locked(e) && entries.Any(w0 => { var w1 = w0.Replace('\\', '/'); var n1 = e.FullName.Replace('\\', '/'); return w1.EndsWith("/") ? n1.StartsWith(w1, StringComparison.OrdinalIgnoreCase) : string.Equals(n1, w1, StringComparison.OrdinalIgnoreCase); })))
                {
                    if (!SevenZip.Available) throw new IOException("It's protected with a password. Hallow Files unlocks those with 7-Zip (7-zip.org), which isn't installed.");
                    var got = SevenZip.Extract(zip, entries, dest, stop, bytes);
                    if (got.Count == 0 && !stop.IsCancellationRequested) throw new IOException("7-Zip couldn't take those files out of it.");
                    return got;
                }
                foreach (var want in entries)
                {
                    if (stop.IsCancellationRequested) break;
                    var w = want.Replace('\\', '/');
                    bool isDir = w.EndsWith("/");
                    var parentLen = w.TrimEnd('/').LastIndexOf('/') + 1;   // what's cut off: the folder the item is in
                    var top = Path.Combine(dest, w.TrimEnd('/').Substring(parentLen).Replace('/', '\\'));
                    if (isDir) Directory.CreateDirectory(top);
                    foreach (var e in all)
                    {
                        if (stop.IsCancellationRequested) break;
                        var n = e.FullName.Replace('\\', '/');
                        if (!ZipPath.SafeName(n)) continue;
                        if (isDir ? !n.StartsWith(w, StringComparison.OrdinalIgnoreCase) : !string.Equals(n, w, StringComparison.OrdinalIgnoreCase)) continue;
                        var target = Path.Combine(dest, n.Substring(parentLen).Replace('/', '\\'));
                        if (n.EndsWith("/")) { Directory.CreateDirectory(target); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        using (var src = e.Open()) using (var f = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            var buf = new byte[81920]; int k;
                            while ((k = src.Read(buf, 0, buf.Length)) > 0) { f.Write(buf, 0, k); done += k; if (bytes != null) bytes(done); if (stop.IsCancellationRequested) break; }
                        }
                        try { File.SetLastWriteTime(target, e.LastWriteTime.LocalDateTime); } catch { }
                    }
                    if (File.Exists(top) || Directory.Exists(top)) tops.Add(top);
                }
            }
            return tops;
        }
        // every entry of the zip (for "Extract all"): the zip's top-level names
        public static List<string> TopEntries(string zip)
        {
            if (!ZipPath.IsZipKind(zip)) return SevenZip.TopEntries(zip);
            var tops = new List<string>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var z = ZipFile.OpenRead(zip))
                foreach (var e in z.Entries)
                {
                    var n = e.FullName.Replace('\\', '/'); if (!ZipPath.SafeName(n)) continue;
                    int s = n.IndexOf('/'); var t = s < 0 ? n : n.Substring(0, s + 1);
                    if (seen.Add(t)) tops.Add(t);
                }
            return tops;
        }
        // one file to Hallow's temp "open" folder (to open it with its app, preview it, or drag it out)
        public static string ToTemp(FileEntry e)
        {
            if (e != null && e.DevObject != null) return MtpBrowse.ToTemp(e);   // 1.3: a file on a phone
            string zip, inner; if (e == null || e.ZipEntry == null || !ZipPath.Split(e.Folder, out zip, out inner)) return null;
            var dir = TempArea.New("open");
            try { return Extract(zip, new[] { e.ZipEntry }, dir, CancellationToken.None, null).FirstOrDefault(); }
            catch { TempArea.Remove(dir); throw; }   // 1.12: a password that's still needed leaves no empty folder behind
        }

        // builds a new zip at zipOut from files and folders (read only on the sources; junctions / links are not followed)
        public static void Compress(IList<string> sources, string zipOut, CancellationToken stop, Action<long> bytes)
        {
            long done = 0;
            using (var fs = new FileStream(zipOut, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (var s in sources)
                {
                    if (stop.IsCancellationRequested) break;
                    var name = Path.GetFileName(s.TrimEnd('\\'));
                    if (File.Exists(s)) { Add(z, s, name, stop, ref done, bytes); continue; }
                    if (!Directory.Exists(s)) continue;
                    var stack = new Stack<KeyValuePair<string, string>>(); stack.Push(new KeyValuePair<string, string>(s, name));
                    while (stack.Count > 0 && !stop.IsCancellationRequested)
                    {
                        var cur = stack.Pop(); bool any = false;
                        foreach (var d in Directory.GetDirectories(cur.Key))
                        {
                            if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                            stack.Push(new KeyValuePair<string, string>(d, cur.Value + "/" + Path.GetFileName(d))); any = true;
                        }
                        foreach (var f in Directory.GetFiles(cur.Key)) { Add(z, f, cur.Value + "/" + Path.GetFileName(f), stop, ref done, bytes); any = true; }
                        if (!any) z.CreateEntry(cur.Value + "/");   // keep empty folders
                    }
                }
            }
        }
        static void Add(ZipArchive z, string file, string name, CancellationToken stop, ref long done, Action<long> bytes)
        {
            var e = z.CreateEntry(name, CompressionLevel.Optimal);
            try { e.LastWriteTime = File.GetLastWriteTime(file); } catch { }
            using (var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var dst = e.Open())
            {
                var buf = new byte[81920]; int k;
                while ((k = src.Read(buf, 0, buf.Length)) > 0) { dst.Write(buf, 0, k); done += k; if (bytes != null) bytes(done); if (stop.IsCancellationRequested) return; }
            }
        }
        // "Compress to .zip": a name for the new zip (the item's name, or the folder's for several items), not taken in dest
        public static string ZipNameFor(IList<string> sources, string dest)
        {
            string baseName;
            if (sources.Count == 1) { var n = Path.GetFileName(sources[0].TrimEnd('\\')); baseName = File.Exists(sources[0]) && Path.GetExtension(n).Length > 0 ? Path.GetFileNameWithoutExtension(n) : n; }
            else { baseName = Path.GetFileName(dest.TrimEnd('\\')); if (string.IsNullOrEmpty(baseName)) baseName = "Archive"; }
            var name = baseName + ".zip";
            for (int i = 2; File.Exists(Path.Combine(dest, name)) || Directory.Exists(Path.Combine(dest, name)); i++) name = baseName + " (" + i + ").zip";
            return name;
        }
    }
}
