// Hallow Files 1.11 - writable zips: add, delete, rename and new folders inside a .zip (7z / rar / tar stay read only).
// The zip is never changed in place. ZipEdit.Rewrite reads the original (read only) and writes a NEW zip into Hallow's staging
// folder with the change applied; ZipEdit.Verify opens that new zip again and checks every entry is there with the right size.
// Only then ZipSwap puts it in place through Windows' copy engine: (1) the new zip is moved next to the old one under a
// temporary name (IFileOperation; a full disk stops here, nothing changed), (2) the OLD zip goes to the Recycle Bin (Tidy up's
// recycle-only layer: an item Windows would delete for good is refused, and then the temporary new zip is taken away again and
// the old one is untouched), (3) the new zip is renamed to the zip's name (IFileOperation). If step 3 fails the old zip is
// restored from the Recycle Bin. Undo (Ctrl+Z) sends the changed zip to the Recycle Bin and restores the old one from it - only
// while the zip is still exactly the one Hallow wrote. Encrypted entries can't be read by System.IO.Compression: the rewrite
// fails and nothing changes. Entry names that aren't safe to extract ("..", "C:") are copied over untouched, never acted on.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Windows;

namespace HallowFiles
{
    // one change to a zip (one of: Add, Delete, Rename, NewFolder)
    public class ZipChange
    {
        public string Inner = "";                          // the folder inside the zip it happens in ("" = the zip's root, else "docs/sub")
        public List<string> Add = new List<string>();      // files / folders on disk, added into Inner (only read, never changed)
        public List<string> Delete = new List<string>();   // entries: "a/b.txt" (a file), "a/" (a folder and everything in it)
        public string RenameFrom, RenameTo;                // one entry ("a/b.txt" or "a/") -> its new last name ("c.txt")
        public string NewFolder;                           // a new empty folder's name in Inner
        public bool Replace;                               // adding over names that are already in Inner: replace them (else refused)
        public string What
        {
            get
            {
                if (Add.Count > 0) return "add " + Fmt.Count(Add.Count, "item");
                if (Delete.Count > 0) return "delete " + Fmt.Count(Delete.Count, "item");
                if (RenameFrom != null) return "rename \"" + ZipEdit.LastName(RenameFrom) + "\"";
                if (NewFolder != null) return "new folder";
                return "change";
            }
        }
    }

    public class ZipEditResult
    {
        public int Entries;                                // entries in the new zip
        public long Bytes;                                 // uncompressed bytes written
        public readonly List<string> Made = new List<string>();      // names shown in Inner afterwards that were added / renamed / made (to select)
        public readonly Dictionary<string, long> Expect = new Dictionary<string, long>(StringComparer.Ordinal);   // entry name -> size (for Verify)
    }

    public static class ZipEdit
    {
        public static string Prefix(string inner) { inner = (inner ?? "").Replace('\\', '/').Trim('/'); return inner.Length == 0 ? "" : inner + "/"; }
        public static string LastName(string entry) { var t = (entry ?? "").TrimEnd('/'); int i = t.LastIndexOf('/'); return i < 0 ? t : t.Substring(i + 1); }
        static string ParentPrefix(string entry) { var t = (entry ?? "").TrimEnd('/'); int i = t.LastIndexOf('/'); return i < 0 ? "" : t.Substring(0, i + 1); }
        static string Norm(string n) { return (n ?? "").Replace('\\', '/'); }

        // the names directly in a folder of the zip (files and folders, also folders only implied by longer names)
        public static Dictionary<string, bool> Children(IEnumerable<ArcEntry> entries, string inner)
        {
            var pre = Prefix(inner); var r = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);   // name -> is a folder
            foreach (var e in entries)
            {
                var n = Norm(e.Path); if (!n.StartsWith(pre, StringComparison.OrdinalIgnoreCase)) continue;
                var rest = n.Substring(pre.Length); if (rest.Length == 0) continue;
                int s = rest.IndexOf('/');
                if (s < 0) { if (!r.ContainsKey(rest)) r[rest] = false; }
                else r[rest.Substring(0, s)] = true;
            }
            return r;
        }
        // the names an Add would put over something already in the zip (Hallow asks "Replace?" first)
        public static List<string> Clashes(IList<ArcEntry> entries, ZipChange ch)
        {
            var have = Children(entries, ch.Inner);
            return ch.Add.Select(p => Path.GetFileName(p.TrimEnd('\\'))).Where(n => have.ContainsKey(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        // null = the change can be made; else why not (nothing has been written)
        public static string Check(string zip, IList<ArcEntry> entries, ZipChange ch)
        {
            if (!ZipPath.IsZipKind(zip)) return "Only .zip files can be changed - " + Path.GetExtension(zip) + " archives are read only.";
            if (entries.Any(e => e.Encrypted)) return "This zip has files protected with a password - Hallow Files can open them, but not change the zip.";   // 1.12
            var pre = Prefix(ch.Inner);
            if (pre.Length > 0 && !ZipPath.SafeName(pre)) return "That folder of the zip has a name Windows can't use.";
            var have = Children(entries, ch.Inner);
            int kinds = (ch.Add.Count > 0 ? 1 : 0) + (ch.Delete.Count > 0 ? 1 : 0) + (ch.RenameFrom != null ? 1 : 0) + (ch.NewFolder != null ? 1 : 0);
            if (kinds != 1) return "One change at a time.";
            if (ch.Add.Count > 0)
            {
                var zipFull = Full(zip); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in ch.Add)
                {
                    var name = Path.GetFileName(s.TrimEnd('\\'));
                    if (string.IsNullOrEmpty(name)) return "A whole drive can't go into a zip.";
                    if (!File.Exists(s) && !Directory.Exists(s)) return "\"" + name + "\" isn't there any more.";
                    var sf = Full(s);
                    if (string.Equals(sf, zipFull, StringComparison.OrdinalIgnoreCase)) return "A zip can't be added to itself.";
                    if (Directory.Exists(s) && zipFull.StartsWith(sf.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return "\"" + name + "\" holds the zip itself - it can't go inside it.";
                    if (!names.Add(name)) return "Two items called \"" + name + "\" can't both go into the same folder of the zip.";
                    if (!ZipPath.SafeName(pre + name)) return "\"" + name + "\" isn't a name a zip can hold safely.";
                    if (have.ContainsKey(name) && !ch.Replace) return "\"" + name + "\" is already in the zip.";
                }
                return null;
            }
            if (ch.Delete.Count > 0)
            {
                foreach (var d in ch.Delete)
                {
                    var n = Norm(d);
                    if (!ZipPath.SafeName(n)) return "\"" + LastName(n) + "\" has a name that isn't safe - Hallow Files leaves it alone.";
                    bool there = n.EndsWith("/") ? entries.Any(e => Norm(e.Path).StartsWith(n, StringComparison.OrdinalIgnoreCase)) : entries.Any(e => string.Equals(Norm(e.Path), n, StringComparison.OrdinalIgnoreCase));
                    if (!there) return "\"" + LastName(n) + "\" isn't in the zip any more.";
                }
                return null;
            }
            if (ch.RenameFrom != null)
            {
                var from = Norm(ch.RenameFrom); var to = (ch.RenameTo ?? "").Trim();
                var bad = BulkRename.Invalid(to); if (bad != null) return bad + ".";
                if (!ZipPath.SafeName(from)) return "That entry's name isn't safe - Hallow Files leaves it alone.";
                var parent = ParentPrefix(from); var sib = Children(entries, parent.TrimEnd('/'));
                if (!sib.ContainsKey(LastName(from))) return "\"" + LastName(from) + "\" isn't in the zip any more.";
                if (sib.ContainsKey(to) && !string.Equals(to, LastName(from), StringComparison.OrdinalIgnoreCase)) return "There's already something called \"" + to + "\" in that folder of the zip.";
                if (to == LastName(from)) return "That's its name already.";
                return null;
            }
            {
                var n = (ch.NewFolder ?? "").Trim();
                var bad = BulkRename.Invalid(n); if (bad != null) return bad + ".";
                if (have.ContainsKey(n)) return "There's already something called \"" + n + "\" here.";
                return null;
            }
        }
        static string Full(string p) { try { return Path.GetFullPath(p).TrimEnd('\\'); } catch { return p; } }
        // a folder name that isn't taken in that folder of the zip: "New folder", "New folder (2)" ...
        public static string FreeFolderName(IList<ArcEntry> entries, string inner, string name)
        {
            var have = Children(entries, inner);
            if (!have.ContainsKey(name)) return name;
            for (int i = 2; i < 10000; i++) { var n = name + " (" + i + ")"; if (!have.ContainsKey(n)) return n; }
            return name + " " + Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        // writes outZip (a NEW file, in staging) = zip with the change applied. The original is only read.
        public static ZipEditResult Rewrite(string zip, ZipChange ch, string outZip, CancellationToken stop, Action<long> bytes)
        {
            var res = new ZipEditResult(); long done = 0;
            var pre = Prefix(ch.Inner);
            var dels = ch.Delete.Select(Norm).ToList();
            var addNames = new HashSet<string>(ch.Add.Select(p => Path.GetFileName(p.TrimEnd('\\'))), StringComparer.OrdinalIgnoreCase);
            string renFrom = ch.RenameFrom == null ? null : Norm(ch.RenameFrom), renTo = null;
            if (renFrom != null) renTo = ParentPrefix(renFrom) + ch.RenameTo.Trim() + (renFrom.EndsWith("/") ? "/" : "");
            var written = new List<string>();
            using (var src = ZipFile.OpenRead(zip))
            using (var fs = new FileStream(outZip, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var dst = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (var e in src.Entries)
                {
                    if (stop.IsCancellationRequested) throw new OperationCanceledException();
                    var n = Norm(e.FullName);
                    if (dels.Any(d => d.EndsWith("/") ? n.StartsWith(d, StringComparison.OrdinalIgnoreCase) : string.Equals(n, d, StringComparison.OrdinalIgnoreCase))) continue;
                    if (addNames.Count > 0 && n.StartsWith(pre, StringComparison.OrdinalIgnoreCase))
                    {
                        var rest = n.Substring(pre.Length); int s = rest.IndexOf('/'); var top = s < 0 ? rest : rest.Substring(0, s);
                        if (top.Length > 0 && addNames.Contains(top)) continue;   // replaced by what's added (Replace was chosen)
                    }
                    var name = e.FullName;
                    if (renFrom != null)
                    {
                        if (renFrom.EndsWith("/") ? n.StartsWith(renFrom, StringComparison.OrdinalIgnoreCase) : string.Equals(n, renFrom, StringComparison.OrdinalIgnoreCase))
                            name = renTo + n.Substring(renFrom.Length);
                    }
                    Copy(e, dst, name, stop, ref done, bytes); written.Add(Norm(name)); res.Expect[name] = e.Length;
                }
                // new things
                foreach (var s in ch.Add)
                {
                    if (stop.IsCancellationRequested) throw new OperationCanceledException();
                    var nm = Path.GetFileName(s.TrimEnd('\\'));
                    if (File.Exists(s)) { AddFile(dst, s, pre + nm, stop, ref done, bytes, res); written.Add(pre + nm); }
                    else AddFolder(dst, s, pre + nm, stop, ref done, bytes, res, written);
                    res.Made.Add(nm);
                }
                if (ch.NewFolder != null) { var d = pre + ch.NewFolder.Trim() + "/"; dst.CreateEntry(d); written.Add(d); res.Expect[d] = 0; res.Made.Add(ch.NewFolder.Trim()); }
                if (renTo != null) res.Made.Add(LastName(renTo));
                // a folder emptied by a delete stays (as its own entry), so the folder you're looking at doesn't vanish
                foreach (var d in dels)
                {
                    var parent = ParentPrefix(d);
                    if (parent.Length == 0 || !ZipPath.SafeName(parent) || written.Any(w => w.StartsWith(parent, StringComparison.OrdinalIgnoreCase))) continue;
                    dst.CreateEntry(parent); written.Add(parent); res.Expect[parent] = 0;
                }
                res.Entries = written.Count;
            }
            res.Bytes = done;
            return res;
        }
        static void Copy(ZipArchiveEntry e, ZipArchive dst, string name, CancellationToken stop, ref long done, Action<long> bytes)
        {
            bool dir = Norm(name).EndsWith("/") && e.Length == 0;
            // stored entries (pictures, nested zips) stay stored: no time spent squeezing what doesn't squeeze
            var ne = dst.CreateEntry(name, e.CompressedLength >= e.Length ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
            try { ne.LastWriteTime = e.LastWriteTime; } catch { }
            try { ne.ExternalAttributes = e.ExternalAttributes; } catch { }
            if (dir) return;
            using (var a = e.Open()) using (var b = ne.Open()) Pump(a, b, stop, ref done, bytes);
        }
        static void Pump(Stream a, Stream b, CancellationToken stop, ref long done, Action<long> bytes)
        {
            var buf = new byte[81920]; int k;
            while ((k = a.Read(buf, 0, buf.Length)) > 0)
            {
                b.Write(buf, 0, k); done += k; if (bytes != null) bytes(done);
                if (stop.IsCancellationRequested) throw new OperationCanceledException();
            }
        }
        static void AddFile(ZipArchive z, string file, string name, CancellationToken stop, ref long done, Action<long> bytes, ZipEditResult res)
        {
            var e = z.CreateEntry(name, CompressionLevel.Optimal);
            try { e.LastWriteTime = File.GetLastWriteTime(file); } catch { }
            long len = 0;
            using (var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var dst = e.Open()) { len = src.Length; Pump(src, dst, stop, ref done, bytes); }
            res.Expect[name] = len;
        }
        // a folder and everything under it (junctions / links are not followed; empty folders are kept)
        static void AddFolder(ZipArchive z, string dir, string name, CancellationToken stop, ref long done, Action<long> bytes, ZipEditResult res, List<string> written)
        {
            var stack = new Stack<KeyValuePair<string, string>>(); stack.Push(new KeyValuePair<string, string>(dir, name));
            while (stack.Count > 0)
            {
                if (stop.IsCancellationRequested) throw new OperationCanceledException();
                var cur = stack.Pop(); bool any = false;
                foreach (var d in Directory.GetDirectories(cur.Key))
                {
                    if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                    stack.Push(new KeyValuePair<string, string>(d, cur.Value + "/" + Path.GetFileName(d))); any = true;
                }
                foreach (var f in Directory.GetFiles(cur.Key)) { var n = cur.Value + "/" + Path.GetFileName(f); AddFile(z, f, n, stop, ref done, bytes, res); written.Add(n); any = true; }
                if (!any) { var n = cur.Value + "/"; z.CreateEntry(n); written.Add(n); res.Expect[n] = 0; }
            }
        }
        // opens the new zip again: null = every entry is there with the size it should have
        public static string Verify(string outZip, ZipEditResult r)
        {
            try
            {
                using (var z = ZipFile.OpenRead(outZip))
                {
                    if (z.Entries.Count != r.Entries) return "the new zip has " + z.Entries.Count + " entries, " + r.Entries + " expected";
                    var have = new Dictionary<string, long>(StringComparer.Ordinal);
                    foreach (var e in z.Entries) have[e.FullName] = e.Length;
                    foreach (var kv in r.Expect) { long len; if (!have.TryGetValue(kv.Key, out len) || len != kv.Value) return "\"" + LastName(kv.Key) + "\" didn't come out right in the new zip"; }
                }
                return null;
            }
            catch (Exception e) { return "the new zip doesn't open (" + e.Message + ")"; }
        }
    }

    // what Undo needs: the zip Hallow wrote (to check it's still that one) and when the old one went to the Recycle Bin
    public class ZipSwapRecord { public string Zip; public long Length; public DateTime WrittenUtc; public DateTime RecycledUtc; }

    public static class ZipSwap
    {
        public const string TempSuffix = ".hallow-new";
        // staged = the new zip in Hallow's staging folder. null = the new zip is in place and the old one is in the Recycle Bin; else
        // why not - and then the zip is exactly as it was (or, only if both a rename and a restore failed, the old one is in the
        // Recycle Bin and the new one sits next to it as "<name>.hallow-new" - the message says so). owner = Windows' dialogs' window.
        public static string Run(string zip, string staged, IFileOpEngine engine, ITidyTrash trash, IRecycleBin bin, IntPtr owner, long origLen, DateTime origWriteUtc, out ZipSwapRecord rec)
        {
            rec = null;
            var folder = Path.GetDirectoryName(zip); var name = Path.GetFileName(zip);
            if (!File.Exists(zip)) return "The zip isn't there any more.";
            var fi = new FileInfo(zip);
            if (fi.Length != origLen || fi.LastWriteTimeUtc != origWriteUtc) return "The zip changed while Hallow Files was working on it - nothing was changed.";
            if ((fi.Attributes & FileAttributes.ReadOnly) != 0) return "The zip is marked read-only - nothing was changed.";
            var why = trash.WhyNot(zip, false, origLen); if (why != null) return "The old zip couldn't go to the Recycle Bin (" + why + ") - nothing was changed.";
            long newLen = new FileInfo(staged).Length;
            // 0. a temporary name nobody uses, given in staging (Hallow's own temp folder)
            var tmpName = name + TempSuffix; for (int i = 2; File.Exists(Path.Combine(folder, tmpName)) || Directory.Exists(Path.Combine(folder, tmpName)); i++) tmpName = name + "." + i + TempSuffix;
            var stagedTmp = Path.Combine(Path.GetDirectoryName(staged), tmpName);
            File.Move(staged, stagedTmp);
            var inFolder = Path.Combine(folder, tmpName);
            // 1. the new zip next to the old one (a full disk or a refused folder stops here)
            var r1 = engine.Run(new OpRequest { Kind = OpKind.Move, Sources = new List<string> { stagedTmp }, DestFolder = folder, Owner = owner, NoUi = Paths.TestMode, Undoable = false, Title = "Updating " + name }, null);
            if (!r1.Ok || !File.Exists(inFolder) || new FileInfo(inFolder).Length != newLen)
            {
                if (File.Exists(inFolder) && !File.Exists(stagedTmp)) TakeBack(engine, inFolder, Path.GetDirectoryName(staged), owner);
                return "Windows didn't put the new zip next to the old one" + Err(r1) + " - nothing was changed.";
            }
            // 2. the old zip to the Recycle Bin (only the Recycle Bin: a for-good delete is refused)
            var since = DateTime.UtcNow.AddSeconds(-2);
            var rc = trash.Recycle(zip, false);
            if (rc != null || File.Exists(zip))
            {
                TakeBack(engine, inFolder, Path.GetDirectoryName(staged), owner);
                return "The old zip couldn't go to the Recycle Bin (" + (rc ?? "it's still there") + ") - nothing was changed.";
            }
            // 3. the new zip gets the zip's name
            var r3 = engine.Run(new OpRequest { Kind = OpKind.Rename, Sources = new List<string> { inFolder }, NewNames = new List<string> { name }, Owner = owner, NoUi = Paths.TestMode, Undoable = false, Title = "Updating " + name }, null);
            if (!r3.Ok || !File.Exists(zip) || new FileInfo(zip).Length != newLen)
            {
                var back = RestoreOld(bin, zip, since, null);
                if (back == null && File.Exists(zip)) { TakeBack(engine, inFolder, Path.GetDirectoryName(staged), owner); return "Windows didn't rename the new zip" + Err(r3) + " - the old zip is back where it was, nothing was changed."; }
                return "Windows didn't rename the new zip" + Err(r3) + ". The old zip is in the Recycle Bin (Restore puts it back); the changed one is next to it as \"" + tmpName + "\".";
            }
            rec = new ZipSwapRecord { Zip = zip, Length = newLen, WrittenUtc = File.GetLastWriteTimeUtc(zip), RecycledUtc = since };
            return null;
        }
        static string Err(OpResult r) { return r != null && r.Error != null ? " (" + r.Error + ")" : ""; }
        // the temporary new zip back into staging (where it's cleaned up with the rest) - the folder looks as it did
        static void TakeBack(IFileOpEngine engine, string inFolder, string stage, IntPtr owner)
        {
            try { engine.Run(new OpRequest { Kind = OpKind.Move, Sources = new List<string> { inFolder }, DestFolder = stage, Owner = owner, NoUi = Paths.TestMode, Undoable = false }, null); } catch { }
        }
        // the old zip's item in the Recycle Bin: same name, same folder, deleted since 'since' (the newest such)
        public static FileEntry FindOld(IRecycleBin bin, string zip, DateTime sinceUtc)
        {
            var folder = Path.GetDirectoryName(zip).TrimEnd('\\'); var name = Path.GetFileName(zip); var bare = Path.GetFileNameWithoutExtension(zip);
            long since = sinceUtc.ToFileTimeUtc();
            try
            {
                return bin.List().Where(e => !e.IsDir && (string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(e.Name, bare, StringComparison.OrdinalIgnoreCase))
                    && string.Equals((e.RelFolder ?? "").TrimEnd('\\'), folder, StringComparison.OrdinalIgnoreCase) && e.Modified >= since)
                    .OrderByDescending(e => e.Modified).FirstOrDefault();
            }
            catch { return null; }
        }
        static string RestoreOld(IRecycleBin bin, string zip, DateTime sinceUtc, Window owner)
        {
            var it = FindOld(bin, zip, sinceUtc); if (it == null) return "not found";
            try { return bin.Restore(new List<FileEntry> { it }, owner); } catch (Exception e) { return e.Message; }
        }
        // Undo: the changed zip to the Recycle Bin, the old one back from it - only while the zip is still the one Hallow wrote
        public static string Undo(ZipSwapRecord rec, ITidyTrash trash, IRecycleBin bin, Window owner)
        {
            if (rec == null) return "Nothing to undo.";
            var name = Path.GetFileName(rec.Zip);
            if (!File.Exists(rec.Zip)) return name + " isn't there any more.";
            var fi = new FileInfo(rec.Zip);
            if (fi.Length != rec.Length || fi.LastWriteTimeUtc != rec.WrittenUtc) return name + " has changed since - not undone (the old one is still in the Recycle Bin).";
            var old = FindOld(bin, rec.Zip, rec.RecycledUtc);
            if (old == null) return "The old " + name + " isn't in the Recycle Bin any more.";
            var rc = trash.Recycle(rec.Zip, false); if (rc != null) return "The changed zip couldn't go to the Recycle Bin (" + rc + ").";
            var rs = bin.Restore(new List<FileEntry> { old }, owner);
            if (rs != null) return "The old zip didn't come back (" + rs + ") - both are in the Recycle Bin.";
            return null;
        }
    }
}
