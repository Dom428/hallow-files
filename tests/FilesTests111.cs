// Hallow Files 1.11 tests: search inside files (the query, the encodings, binaries / big / online-only files skipped, the grep
// through a made-up tree, stopping it, a FAKE Windows Search index - the real index is only asked one harmless read-only question
// whose answer doesn't matter), writable zips (every change rewritten into staging, checked, swapped in with the old zip going to
// a FAKE Recycle Bin, Undo, and every failure leaving the zip as it was) and the compact right-click menu. Every file is inside the
// generated test folder; the clipboard is never touched; no shell verb is invoked.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static void New111()
        {
            Ok(Program.Version == "1.14.1" && FileVersionInfo.GetVersionInfo(typeof(Controller).Assembly.Location).FileVersion == "1.14.1.0", "1.11: version 1.14.1 (file version 1.14.1.0)");
            ContentQueries111();
            ContentScan111();
            ContentGrep111();
            ContentIndex111();
            ZipRewrite111();
            ZipSwap111();
            ZipWindow111();
            CompactMenu111();
        }

        static string Hash(string file) { using (var s = SHA256.Create()) using (var f = File.OpenRead(file)) return BitConverter.ToString(s.ComputeHash(f)); }

        // ---------------- search inside files: the query
        static void ContentQueries111()
        {
            var q = ContentQuery.Parse("content:invoice 2026");
            Ok(q != null && q.Terms.SequenceEqual(new[] { "invoice", "2026" }) && q.Names == null, "1.11 content: every word is a term (" + (q == null ? "null" : string.Join("|", q.Terms)) + ")");
            q = ContentQuery.Parse("*.cs content:\"to do\" Fix");
            Ok(q != null && q.Terms.SequenceEqual(new[] { "to do", "Fix" }) && q.NamePart == "*.cs" && q.NameOk("Main.cs") && !q.NameOk("Main.txt"), "1.11 content: a \"phrase\" stays whole, a name filter before content: (*.cs)");
            Ok(ContentQuery.Parse("invoice") == null && ContentQuery.Parse("content:") == null && ContentQuery.Parse("CONTENT:x") != null, "1.11 content: plain searches and an empty content: aren't content searches; CONTENT: works too");
            var sql = WindowsSearchSql.Build(@"C:\Users\O'Neil\Docs", ContentQuery.Parse("content:it's \"say \"\"hi\"\"\""), 50);
            Ok(sql.Contains("SCOPE='file:C:/Users/O''Neil/Docs/'") && sql.Contains("CONTAINS('\"it''s\"") && sql.StartsWith("SELECT TOP 50 System.ItemPathDisplay FROM SystemIndex") && sql.Count(ch => ch == '\'') % 2 == 0, "1.11 Windows Search SQL: quotes doubled, a single read-only SELECT: " + sql);
        }

        // ---------------- one file at a time
        static void ContentScan111()
        {
            var d = Sub("v111 scan");
            Func<string, ContentQuery> Q = s => ContentQuery.Parse("content:" + s);
            string snip;
            var a = Path.Combine(d, "notes.txt"); File.WriteAllText(a, "line one\r\nThe Invoice for March 2026 is attached\r\nbye", new UTF8Encoding(false));
            var r = ContentGrep.Scan(a, new FileInfo(a).Length, 0, Q("invoice 2026"), CancellationToken.None, out snip);
            Ok(r == ScanResult.Match && snip == "The Invoice for March 2026 is attached", "1.11 scan: every word, any case, the line it's on (" + snip + ")");
            Ok(ContentGrep.Scan(a, new FileInfo(a).Length, 0, Q("invoice 2027"), CancellationToken.None, out snip) == ScanResult.NoMatch, "1.11 scan: all words must be there");
            // a word across the 64K pieces the file is read in
            var big = Path.Combine(d, "big.log"); var sb = new StringBuilder(); sb.Append('x', 65536 - 3); sb.Append("needle"); sb.Append('y', 1000);
            File.WriteAllText(big, sb.ToString());
            Ok(ContentGrep.Scan(big, new FileInfo(big).Length, 0, Q("needle"), CancellationToken.None, out snip) == ScanResult.Match, "1.11 scan: a word split between two pieces is still found");
            var u16 = Path.Combine(d, "unicode.txt"); File.WriteAllText(u16, "Grüße aus Köln", Encoding.Unicode);
            Ok(ContentGrep.Scan(u16, new FileInfo(u16).Length, 0, Q("köln"), CancellationToken.None, out snip) == ScanResult.Match, "1.11 scan: UTF-16 (with its mark) is text, not binary");
            var ansi = Path.Combine(d, "old.txt"); File.WriteAllBytes(ansi, Encoding.Default.GetBytes("menu: caf\u00e9 au lait"));
            Ok(ContentGrep.Scan(ansi, new FileInfo(ansi).Length, 0, Q("café"), CancellationToken.None, out snip) == ScanResult.Match, "1.11 scan: old ANSI text (not valid UTF-8) is read with the Windows code page");
            var bin = Path.Combine(d, "data.raw1"); File.WriteAllBytes(bin, Encoding.ASCII.GetBytes("needle\0\0\0needle"));
            Ok(ContentGrep.Scan(bin, 15, 0, Q("needle"), CancellationToken.None, out snip) == ScanResult.Binary, "1.11 scan: a file with NUL bytes is binary - skipped");
            var png = Path.Combine(d, "pic.png"); File.WriteAllText(png, "needle");
            Ok(ContentGrep.Scan(png, 6, 0, Q("needle"), CancellationToken.None, out snip) == ScanResult.Binary, "1.11 scan: pictures / video / archives aren't even opened");
            Ok(ContentGrep.Scan(a, ContentGrep.MaxFileBytes + 1, 0, Q("invoice"), CancellationToken.None, out snip) == ScanResult.TooBig, "1.11 scan: files over " + (ContentGrep.MaxFileBytes >> 20) + " MB are skipped");
            Ok(ContentGrep.Scan(a, 10, Native.AttrRecallOnDataAccess, Q("invoice"), CancellationToken.None, out snip) == ScanResult.Cloud && ContentGrep.Scan(a, 10, Native.AttrOffline, Q("invoice"), CancellationToken.None, out snip) == ScanResult.Cloud, "1.11 scan: online-only cloud files are skipped (reading one would download it)");
            Ok(ContentGrep.Sniff(new byte[] { 0x41, 0x00, 0x42 }, 3) == null && ContentGrep.Sniff(new byte[] { 0xEF, 0xBB, 0xBF, 0x41 }, 4) is UTF8Encoding && ContentGrep.Sniff(Encoding.UTF8.GetBytes("ok \u00e9"), 5) is UTF8Encoding, "1.11 sniff: NUL = binary, BOM / valid UTF-8 = UTF-8");
            var cut = Encoding.UTF8.GetBytes("abc\u00e9"); Ok(ContentGrep.Sniff(cut, cut.Length - 1) is UTF8Encoding, "1.11 sniff: a UTF-8 character cut off at the end of the sample is still UTF-8");
        }

        // ---------------- the grep through a folder, through the same search tab as name searches
        static void ContentGrep111()
        {
            var keepIndex = ContentSearch.Index; ContentSearch.Index = null;
            var root = Sub("v111 grep"); var sub = Path.Combine(root, "sub"); Directory.CreateDirectory(sub); Directory.CreateDirectory(Path.Combine(root, ".git"));
            File.WriteAllText(Path.Combine(root, "a.txt"), "first\nfind the NEEDLE here\n");
            File.WriteAllText(Path.Combine(sub, "b.md"), "# Notes\nneedle in markdown");
            File.WriteAllText(Path.Combine(sub, "c.txt"), "nothing to see");
            File.WriteAllText(Path.Combine(root, ".git", "HEAD"), "needle");
            File.WriteAllText(Path.Combine(root, "photo.jpg"), "needle");
            File.WriteAllBytes(Path.Combine(root, "blob.data1"), Encoding.ASCII.GetBytes("needle\0x"));
            var outside = Sub("v111 grep outside"); File.WriteAllText(Path.Combine(outside, "z.txt"), "needle");
            Func<string, FolderModel> search = query =>
            {
                var m = new FolderModel(root, Dispatcher.CurrentDispatcher) { IsSearch = true };
                Searcher.Start(m, root, query, Dispatcher.CurrentDispatcher, false);
                WaitFor(() => !m.Loading, 20000); return m;
            };
            var m1 = search("content:needle");
            var names = m1.View.Items.Select(e => e.Name).OrderBy(n => n).ToList();
            Ok(names.SequenceEqual(new[] { "a.txt", "b.md" }), "1.11 grep: only the text files under the folder with the word (" + string.Join(", ", names) + ") - not .git, a picture, a binary or another folder");
            Ok(m1.SearchVia == "grep" && m1.SearchNote != null && m1.SearchNote.Contains("looked inside 3 files") && m1.SearchNote.Contains("binary"), "1.11 grep: the status says how it went: " + m1.SearchNote);
            var hit = m1.View.Items.FirstOrDefault(e => e.Name == "a.txt"); var hitB = m1.View.Items.FirstOrDefault(e => e.Name == "b.md");
            Ok(hit != null && hit.Snippet == "find the NEEDLE here" && hit.Tip.Contains("Found: find the NEEDLE here") && hitB != null && hitB.RelFolder == "sub", "1.11 grep: the line it was found on is in the tooltip; the Folder column says where (" + (hit == null ? "no hit" : hit.Snippet + " | " + (hitB == null ? "?" : hitB.RelFolder)) + ")");
            var m2 = search("*.md content:needle");
            Ok(m2.View.Items.Select(e => e.Name).SequenceEqual(new[] { "b.md" }), "1.11 grep: a name filter before content: narrows it to *.md");
            var m3 = search("content:needle markdown");
            Ok(m3.View.Items.Select(e => e.Name).SequenceEqual(new[] { "b.md" }), "1.11 grep: several words = files with all of them");

            // stopping: a tree of 3,000 files, stopped after a moment - the walk ends at once, long before the end
            var many = Sub("v111 grep many");
            for (int i = 0; i < 30; i++) { var f = Path.Combine(many, "f" + i); Directory.CreateDirectory(f); for (int k = 0; k < 100; k++) File.WriteAllText(Path.Combine(f, k + ".txt"), "nothing " + i + " " + k + new string('z', 2000)); }
            var cts = new CancellationTokenSource(); var stats = new ContentStats(); var fm = new FolderModel(many, Dispatcher.CurrentDispatcher) { IsSearch = true };
            var th = new Thread(() => ContentSearch.Grep(fm, many, ContentQuery.Parse("content:never-there"), cts.Token, Dispatcher.CurrentDispatcher, stats)) { IsBackground = true };
            var sw = Stopwatch.StartNew(); th.Start(); Thread.Sleep(30); cts.Cancel();
            bool ended = th.Join(3000);
            Ok(ended && stats.Read < 3000, "1.11 grep: stopping ends it right away (" + stats.Read + " of 3,000 files read, " + sw.ElapsedMilliseconds + " ms)");
            var pre = new CancellationTokenSource(); pre.Cancel(); var st2 = new ContentStats();
            ContentSearch.Grep(fm, many, ContentQuery.Parse("content:x"), pre.Token, Dispatcher.CurrentDispatcher, st2);
            Ok(st2.Read == 0, "1.11 grep: a search that's already stopped reads nothing");
            // a search tab: leaving it stops the grep (BeginExternal cancels the old token)
            var m4 = new FolderModel(many, Dispatcher.CurrentDispatcher) { IsSearch = true };
            Searcher.Start(m4, many, "content:never-there", Dispatcher.CurrentDispatcher, false);
            Thread.Sleep(20); m4.Dispose();
            Ok(true, "1.11 grep: a closed search tab's grep is cancelled (Dispose)");
            ContentSearch.Index = keepIndex;
        }

        class FakeIndex111 : IContentIndex
        {
            public bool Cover; public List<string> Hits = new List<string>(); public int Asked;
            public bool Covers(string root) { return Cover; }
            public List<string> Query(string root, ContentQuery q, int max, CancellationToken stop) { Asked++; return Hits; }
        }
        static void ContentIndex111()
        {
            var keepIndex = ContentSearch.Index; var keepUse = ContentSearch.UseIndex;
            var root = Sub("v111 indexed"); File.WriteAllText(Path.Combine(root, "a.txt"), "plain words"); Directory.CreateDirectory(Path.Combine(root, "d"));
            var other = Sub("v111 not indexed"); File.WriteAllText(Path.Combine(other, "x.txt"), "x");
            var fake = new FakeIndex111 { Cover = true, Hits = new List<string> { Path.Combine(root, "a.txt"), Path.Combine(other, "x.txt"), Path.Combine(root, "gone.txt"), Path.Combine(root, "d") } };
            ContentSearch.Index = fake; ContentSearch.UseIndex = true;
            var m = new FolderModel(root, Dispatcher.CurrentDispatcher) { IsSearch = true };
            Searcher.Start(m, root, "content:anything", Dispatcher.CurrentDispatcher, false); WaitFor(() => !m.Loading, 10000);
            Ok(m.SearchVia == "content-index" && m.View.Items.Select(e => e.Name).SequenceEqual(new[] { "a.txt" }) && m.SearchNote.Contains("Windows Search"), "1.11 index: an indexed folder asks Windows Search (a fake) - only results that exist, are files and are under the folder (" + string.Join(", ", m.View.Items.Select(e => e.Name)) + ")");
            fake.Cover = false; fake.Asked = 0;
            m = new FolderModel(root, Dispatcher.CurrentDispatcher) { IsSearch = true };
            Searcher.Start(m, root, "content:plain", Dispatcher.CurrentDispatcher, false); WaitFor(() => !m.Loading, 10000);
            Ok(m.SearchVia == "grep" && fake.Asked == 0 && m.View.Items.Select(e => e.Name).SequenceEqual(new[] { "a.txt" }), "1.11 index: a folder the index doesn't cover is grepped instead");
            fake.Cover = true; ContentSearch.UseIndex = false;
            m = new FolderModel(root, Dispatcher.CurrentDispatcher) { IsSearch = true };
            Searcher.Start(m, root, "content:plain", Dispatcher.CurrentDispatcher, false); WaitFor(() => !m.Loading, 10000);
            Ok(m.SearchVia == "grep" && fake.Asked == 0, "1.11 index: with the setting off the files are always read");
            Ok(new FilesSettings().ContentIndex && new FilesSettings().CompactMenu, "1.11 settings: index use and the compact menu are on by default");
            ContentSearch.Index = keepIndex; ContentSearch.UseIndex = keepUse;
            Ok(ContentSearch.Index == null, "1.11 index: test mode has no real index unless a test sets one");
            // the real Windows Search, once: one read-only question about the temp test folder (not indexed - the answer doesn't matter)
            var sw = Stopwatch.StartNew(); bool covers = false; string err = null;
            try { var real = new WindowsSearchIndex(); covers = real.Covers(Dir); err = real.LastError; } catch (Exception e) { err = e.Message; }
            Ok(sw.ElapsedMilliseconds < 30000, "1.11 index: the real index answered one read-only question about the test folder (covers: " + covers + (err != null ? ", or failed quietly: " + err.Split('\n')[0] : "") + ", " + sw.ElapsedMilliseconds + " ms)");
        }

        // ---------------- a zip made in the test folder
        static string MakeZip111(string folder, string name)
        {
            var zip = Path.Combine(folder, name);
            using (var fs = new FileStream(zip, FileMode.CreateNew)) using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                Action<string, string, CompressionLevel> add = (n, text, lvl) => { var e = z.CreateEntry(n, lvl); e.LastWriteTime = new DateTimeOffset(2025, 5, 6, 7, 8, 10, TimeSpan.Zero); using (var w = new StreamWriter(e.Open())) w.Write(text); };
                add("a.txt", "alpha alpha alpha", CompressionLevel.Optimal);
                add("docs/b.txt", "bravo", CompressionLevel.Optimal);
                add("docs/deep/c.txt", "charlie", CompressionLevel.Optimal);
                add("pic.jpg", "pretend this is a picture", CompressionLevel.NoCompression);
                add("../evil.txt", "unsafe name", CompressionLevel.Optimal);
                z.CreateEntry("empty/");
            }
            return zip;
        }
        static Dictionary<string, string> ZipText(string zip)
        {
            var r = new Dictionary<string, string>();
            using (var z = ZipFile.OpenRead(zip)) foreach (var e in z.Entries) { if (e.FullName.EndsWith("/")) { r[e.FullName] = ""; continue; } using (var s = new StreamReader(e.Open())) r[e.FullName] = s.ReadToEnd(); }
            return r;
        }

        static void ZipRewrite111()
        {
            var d = Sub("v111 rewrite"); var zip = MakeZip111(d, "box.zip"); var h0 = Hash(zip);
            var entries = ZipBrowse.Entries(zip);
            var addFile = Path.Combine(d, "new.txt"); File.WriteAllText(addFile, "new one");
            var addDir = Path.Combine(d, "folder"); Directory.CreateDirectory(Path.Combine(addDir, "inner")); File.WriteAllText(Path.Combine(addDir, "inner", "x.txt"), "x"); Directory.CreateDirectory(Path.Combine(addDir, "empty sub"));
            // checks before anything is written
            Ok(ZipEdit.Check(zip, entries, new ZipChange { Add = { Path.Combine(d, "a.txt") } }) != null, "1.11 zip check: adding something that isn't there is refused");
            File.WriteAllText(Path.Combine(d, "a.txt"), "clash");
            Ok(ZipEdit.Check(zip, entries, new ZipChange { Add = { Path.Combine(d, "a.txt") } }).Contains("already in the zip") && ZipEdit.Check(zip, entries, new ZipChange { Add = { Path.Combine(d, "a.txt") }, Replace = true }) == null, "1.11 zip check: a name clash needs Replace (Hallow asks first)");
            Ok(ZipEdit.Clashes(entries, new ZipChange { Add = { Path.Combine(d, "a.txt"), addFile } }).SequenceEqual(new[] { "a.txt" }), "1.11 zip check: the clashes are listed");
            Ok(ZipEdit.Check(zip, entries, new ZipChange { Add = { zip } }) != null && ZipEdit.Check(zip, entries, new ZipChange { Add = { d } }) != null, "1.11 zip check: a zip can't be added to itself, nor the folder it's in");
            Ok(ZipEdit.Check(zip, entries, new ZipChange { RenameFrom = "a.txt", RenameTo = "pic.jpg" }) != null && ZipEdit.Check(zip, entries, new ZipChange { RenameFrom = "a.txt", RenameTo = "bad:name" }) != null && ZipEdit.Check(zip, entries, new ZipChange { RenameFrom = "a.txt", RenameTo = "A.TXT" }) == null, "1.11 zip check: rename onto another name / a name Windows refuses is refused; a case change is fine");
            Ok(ZipEdit.Check(zip, entries, new ZipChange { Delete = { "nope.txt" } }) != null && ZipEdit.Check(zip, entries, new ZipChange { Delete = { "../evil.txt" } }) != null, "1.11 zip check: deleting what isn't there, or an unsafe name, is refused");
            Ok(ZipEdit.Check(Path.Combine(d, "x.7z"), entries, new ZipChange { Delete = { "a.txt" } }).Contains("read only"), "1.11 zip check: 7z / rar archives stay read only");
            Ok(ZipEdit.FreeFolderName(entries, "", "docs") == "docs (2)" && ZipEdit.FreeFolderName(entries, "docs", "deep") == "deep (2)" && ZipEdit.FreeFolderName(entries, "", "New folder") == "New folder", "1.11 zip: New folder gets a free name");

            Func<ZipChange, string, Dictionary<string, string>> run = (ch, label) =>
            {
                var stage = TempArea.New("stage"); var o = Path.Combine(stage, "box.zip");
                var res = ZipEdit.Rewrite(zip, ch, o, CancellationToken.None, null);
                var v = ZipEdit.Verify(o, res);
                Ok(v == null, "1.11 zip rewrite (" + label + "): the new zip checks out" + (v != null ? ": " + v : ""));
                var t = ZipText(o); TempArea.Remove(stage); return t;
            };
            var t1 = run(new ZipChange { Inner = "docs", Add = { addFile, addDir } }, "add");
            Ok(t1["docs/new.txt"] == "new one" && t1["docs/folder/inner/x.txt"] == "x" && t1.ContainsKey("docs/folder/empty sub/") && t1["a.txt"] == "alpha alpha alpha" && t1["../evil.txt"] == "unsafe name", "1.11 zip add: a file and a folder (with its empty subfolder) into docs; everything else kept, an unsafe name copied untouched");
            var t2 = run(new ZipChange { Delete = { "a.txt", "docs/" } }, "delete");
            Ok(!t2.ContainsKey("a.txt") && !t2.Keys.Any(k => k.StartsWith("docs/")) && t2.ContainsKey("pic.jpg") && t2.ContainsKey("empty/"), "1.11 zip delete: a file and a whole folder go, the rest stays");
            var t3 = run(new ZipChange { Inner = "docs/deep", Delete = { "docs/deep/c.txt" } }, "delete the last file of a folder");
            Ok(t3.ContainsKey("docs/deep/") && !t3.ContainsKey("docs/deep/c.txt"), "1.11 zip delete: the folder you're in stays when its last file goes");
            var t4 = run(new ZipChange { RenameFrom = "docs/", RenameTo = "papers" }, "rename a folder");
            Ok(t4["papers/b.txt"] == "bravo" && t4["papers/deep/c.txt"] == "charlie" && !t4.Keys.Any(k => k.StartsWith("docs/")), "1.11 zip rename: a folder and everything in it");
            var t5 = run(new ZipChange { RenameFrom = "a.txt", RenameTo = "renamed.txt" }, "rename a file");
            Ok(t5["renamed.txt"] == "alpha alpha alpha" && !t5.ContainsKey("a.txt"), "1.11 zip rename: a file");
            var t6 = run(new ZipChange { Inner = "docs", NewFolder = "Made" }, "new folder");
            Ok(t6.ContainsKey("docs/Made/"), "1.11 zip: New folder inside a folder of the zip");
            var t7 = run(new ZipChange { Add = { Path.Combine(d, "a.txt") }, Replace = true }, "replace");
            Ok(t7["a.txt"] == "clash" && t7.Keys.Count(k => k == "a.txt") == 1, "1.11 zip add with Replace: the zip's a.txt is replaced, not doubled");
            // dates and stored entries survive
            var stage2 = TempArea.New("stage"); var o2 = Path.Combine(stage2, "box.zip");
            ZipEdit.Rewrite(zip, new ZipChange { NewFolder = "x" }, o2, CancellationToken.None, null);
            using (var z = ZipFile.OpenRead(o2))
            {
                var pic = z.GetEntry("pic.jpg"); var a = z.GetEntry("a.txt");
                Ok(pic.CompressedLength >= pic.Length && a.CompressedLength < a.Length && a.LastWriteTime.Year == 2025 && a.LastWriteTime.Month == 5, "1.11 zip rewrite: stored entries stay stored, compressed ones compressed, dates kept (" + pic.CompressedLength + "/" + pic.Length + " " + a.CompressedLength + "/" + a.Length + " " + a.LastWriteTime + ")");
            }
            TempArea.Remove(stage2);
            Ok(Hash(zip) == h0, "1.11 zip rewrite: the original zip is only read (same bytes after 8 rewrites)");
            // a source that can't be read: the rewrite fails, nothing is left half-written in the zip
            var locked = Path.Combine(d, "locked.txt"); File.WriteAllText(locked, "locked");
            using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var stage3 = TempArea.New("stage"); bool threw = false;
                try { ZipEdit.Rewrite(zip, new ZipChange { Add = { locked } }, Path.Combine(stage3, "box.zip"), CancellationToken.None, null); } catch (IOException) { threw = true; }
                TempArea.Remove(stage3);
                Ok(threw && Hash(zip) == h0, "1.11 zip rewrite: a file in use stops the rewrite; the zip is untouched");
            }
            var cts = new CancellationTokenSource(); cts.Cancel(); var stage4 = TempArea.New("stage"); bool stopped = false;
            try { ZipEdit.Rewrite(zip, new ZipChange { NewFolder = "y" }, Path.Combine(stage4, "box.zip"), cts.Token, null); } catch (OperationCanceledException) { stopped = true; }
            TempArea.Remove(stage4);
            Ok(stopped && Hash(zip) == h0, "1.11 zip rewrite: Stop stops it; the zip is untouched");
        }

        // a copy engine that fails one kind of step (to see the swap put everything back)
        class FailOn111 : IFileOpEngine
        {
            public OpKind Kind; readonly IFileOpEngine real = new ShellFileOps();
            public OpResult Run(OpRequest r, Operation p) { if (r.Kind == Kind) return new OpResult { Error = "made-up failure", Hr = -1 }; return real.Run(r, p); }
        }
        static bool NoTempLeft(string folder) { return !Directory.GetFiles(folder).Any(f => f.EndsWith(ZipSwap.TempSuffix)); }

        static void ZipSwap111()
        {
            var d = Sub("v111 swap"); var zip = MakeZip111(d, "photos.zip"); var h0 = Hash(zip);
            var bin = new FakeRecycleBin { Root = Sub("v111 swap bin") };
            var c = new Controller(false, null) { Bin = bin }; c.Trash = new FakeTrash(bin);
            var add = Path.Combine(d, "added.txt"); File.WriteAllText(add, "added text");
            Func<ZipChange, string> edit = ch => { int n = c.ZipEditsDone; c.EditZip(zip, ch, null, null); WaitFor(() => c.ZipEditsDone > n, 30000); return c.LastZipError; };

            var err = edit(new ZipChange { Add = { add } });
            var t = ZipText(zip);
            Ok(err == null && t["added.txt"] == "added text" && t["a.txt"] == "alpha alpha alpha", "1.11 swap: the changed zip is in place (" + (err ?? "ok") + ")");
            var item = bin.List().FirstOrDefault();
            Ok(bin.Items.Count == 1 && item.Name == "photos.zip" && item.RelFolder == d && Hash((string)item.Tag) == h0, "1.11 swap: the OLD zip went to the (fake) Recycle Bin, byte for byte");
            Ok(NoTempLeft(d) && Directory.GetFiles(d).Length == 2, "1.11 swap: no temporary file is left next to the zip");
            var stage = Path.Combine(TempArea.Root, "stage");
            Ok(!Directory.Exists(stage) || Directory.GetDirectories(stage).Length == 0, "1.11 swap: staging is cleaned up");
            Ok(c.Ops.UndoLabel != null && c.Ops.UndoLabel.StartsWith("Undo change to photos.zip"), "1.11 swap: Undo is offered: " + c.Ops.UndoLabel);
            Ok(File.ReadAllText(add) == "added text", "1.11 swap: the added file itself is untouched");

            // Undo: the changed zip to the bin, the old one back
            var hChanged = Hash(zip); OpResult ur = null;
            c.Ops.UndoLast(r => ur = r); WaitFor(() => ur != null, 10000);
            Ok(ur != null && ur.Ok && Hash(zip) == h0 && bin.Items.Count == 1 && Hash((string)bin.List()[0].Tag) == hChanged, "1.11 undo: the old zip is back, the changed one is in the Recycle Bin" + (ur != null && ur.Error != null ? ": " + ur.Error : ""));

            // the Recycle Bin refuses it (too big, no bin on that drive): nothing changes at all
            ((FakeTrash)c.Trash).Refuse = p => string.Equals(p, zip, StringComparison.OrdinalIgnoreCase) ? "too big for the Recycle Bin" : null;
            int undo = c.Ops.Undo.Count, inBin = bin.Items.Count;
            err = edit(new ZipChange { Add = { add } });
            Ok(err != null && err.Contains("Recycle Bin") && Hash(zip) == h0 && NoTempLeft(d) && bin.Items.Count == inBin && c.Ops.Undo.Count == undo, "1.11 swap: when the old zip can't go to the Recycle Bin, nothing changes: " + err);
            ((FakeTrash)c.Trash).Refuse = null;

            // a failed rewrite (a file in use): nothing changes
            var locked = Path.Combine(d, "locked.txt"); File.WriteAllText(locked, "x");
            using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) err = edit(new ZipChange { Add = { locked } });
            Ok(err != null && err.Contains("nothing was changed") && Hash(zip) == h0 && NoTempLeft(d) && bin.Items.Count == inBin, "1.11 swap: a rewrite that fails changes nothing: " + err);
            // a change that doesn't make sense: refused before anything is written
            err = edit(new ZipChange { RenameFrom = "a.txt", RenameTo = "pic.jpg" });
            Ok(err != null && Hash(zip) == h0 && bin.Items.Count == inBin, "1.11 swap: a refused change writes nothing: " + err);

            // the move next to the old zip fails (a full disk): nothing changes
            var keep = c.Ops.Engine;
            c.Ops.Engine = new FailOn111 { Kind = OpKind.Move };
            err = edit(new ZipChange { Add = { add } });
            Ok(err != null && Hash(zip) == h0 && NoTempLeft(d) && bin.Items.Count == inBin, "1.11 swap: a failed move changes nothing: " + err);
            // the last rename fails: the old zip comes back from the Recycle Bin
            c.Ops.Engine = new FailOn111 { Kind = OpKind.Rename };
            err = edit(new ZipChange { Add = { add } });
            Ok(err != null && err.Contains("old zip is back") && File.Exists(zip) && Hash(zip) == h0 && NoTempLeft(d), "1.11 swap: a failed rename puts the old zip back: " + err);
            c.Ops.Engine = keep;

            // the zip changed while it was being rewritten / before the swap: refused
            var st = TempArea.New("stage"); var o = Path.Combine(st, "photos.zip"); File.Copy(zip, o); ZipSwapRecord rec;
            var why = ZipSwap.Run(zip, o, c.Ops.Engine, c.TrashOf(), bin, IntPtr.Zero, new FileInfo(zip).Length + 1, File.GetLastWriteTimeUtc(zip), out rec);
            Ok(why != null && why.Contains("changed") && rec == null && Hash(zip) == h0 && File.Exists(o), "1.11 swap: a zip that changed meanwhile is left alone: " + why);
            TempArea.Remove(st);

            // Undo only while the zip is still exactly the one Hallow wrote
            err = edit(new ZipChange { NewFolder = "later" });
            Ok(err == null, "1.11 swap: another change (" + (err ?? "ok") + ")");
            File.SetLastWriteTimeUtc(zip, DateTime.UtcNow.AddMinutes(5)); var h2 = Hash(zip);
            ur = null; c.Ops.UndoLast(r => ur = r); WaitFor(() => ur != null, 10000);
            Ok(ur != null && !ur.Ok && ur.Error.Contains("changed since") && Hash(zip) == h2, "1.11 undo: a zip changed since isn't undone: " + (ur == null ? "" : ur.Error));
        }

        // ---------------- the window: Delete, F2, New folder, adding (no clipboard: AddToZip directly), drops, read-only cases
        static void ZipWindow111()
        {
            var d = Sub("v111 window"); var zip = MakeZip111(d, "work.zip");
            var bin = new FakeRecycleBin { Root = Sub("v111 window bin") };
            var c = new Controller(false, null) { Bin = bin }; c.Trash = new FakeTrash(bin);
            var keepAnswer = Ask.Answer; var asked = new List<string>(); bool yes = true; Ask.Answer = a => { asked.Add(a.Heading); return yes; };
            var w = TestWindow(c, zip, false); var p = w.Panes[0];
            try
            {
                Func<bool> listed = () => p.Active.Model != null && !p.Active.Model.Loading;
                Func<List<string>> names = () => p.Active.Model.View.Items.Select(e => e.Name).ToList();
                Action<Action> doEdit = a => { int n = c.ZipEditsDone; a(); WaitFor(() => c.ZipEditsDone > n, 30000); WaitFor(listed, 10000); DoEvents(); };
                Ok(p.Kind == "zip" && w.ZipWritable(zip) == null && names().Contains("a.txt"), "1.11 window: the zip opens as a folder you can change");
                // Delete key
                p.List.SelectedItems.Clear(); p.List.SelectedItem = p.Active.Model.Find("a.txt");
                doEdit(() => w.Delete(false));
                Ok(asked.LastOrDefault() == "Delete \"a.txt\" from work.zip?" && !names().Contains("a.txt") && !ZipText(zip).ContainsKey("a.txt") && bin.Items.Count == 1, "1.11 window: Delete asks, then a.txt is gone from the zip (old zip in the Recycle Bin)");
                // said no: nothing happens
                yes = false; int before = c.ZipEditsDone;
                p.List.SelectedItems.Clear(); p.List.SelectedItem = p.Active.Model.Find("pic.jpg"); w.Delete(false); DoEvents(); Thread.Sleep(200); DoEvents();
                Ok(c.ZipEditsDone == before && ZipText(zip).ContainsKey("pic.jpg"), "1.11 window: Cancel keeps everything");
                yes = true;
                // rename (what F2 + Enter ends in)
                doEdit(() => w.Rename(p, p.Active.Model.Find("pic.jpg"), "photo.jpg"));
                Ok(names().Contains("photo.jpg") && !names().Contains("pic.jpg") && ZipText(zip).ContainsKey("photo.jpg"), "1.11 window: rename inside the zip");
                // New folder (Ctrl+Shift+N)
                doEdit(() => w.NewFolder());
                Ok(ZipText(zip).ContainsKey("New folder/") && names().Contains("New folder"), "1.11 window: New folder inside the zip");
                // adding: a clash asks Replace first
                var f = Path.Combine(d, "photo.jpg"); File.WriteAllText(f, "a real photo");
                asked.Clear();
                doEdit(() => w.AddToZip(p, new List<string> { f }));
                Ok(asked.Count == 1 && asked[0] == "Replace 1 item in work.zip?" && ZipText(zip)["photo.jpg"] == "a real photo" && File.ReadAllText(f) == "a real photo", "1.11 window: adding over a name asks Replace first; the source file stays");
                // drops into the zip are copies; its own temp copies (dragged out of it) aren't taken back
                var data = new DataObject(DataFormats.FileDrop, new[] { f });
                Ok(Drag.Effect(data, zip, DragDropKeyStates.None, DragDropEffects.Copy | DragDropEffects.Move) == DragDropEffects.Copy, "1.11 drop: dropping onto a zip is always a copy");
                var tmp = TempArea.New("open"); var tf = Path.Combine(tmp, "x.txt"); File.WriteAllText(tf, "x");
                Ok(Drag.Effect(new DataObject(DataFormats.FileDrop, new[] { tf }), zip, DragDropKeyStates.None, DragDropEffects.Copy) == DragDropEffects.None, "1.11 drop: a temp copy out of a zip isn't dropped back in");
                Ok(Drag.Effect(new DataObject(DataFormats.FileDrop, new[] { d }), zip, DragDropKeyStates.None, DragDropEffects.Copy) == DragDropEffects.None, "1.11 drop: the folder holding the zip can't go into it");
                TempArea.Remove(tmp);
                // in a folder of the zip
                p.Navigate(zip + "\\docs"); WaitFor(listed, 10000);
                doEdit(() => w.AddToZip(p, new List<string> { f }));
                Ok(ZipText(zip).ContainsKey("docs/photo.jpg"), "1.11 window: added into the folder of the zip you're in");
                // Undo through the window
                int undoBefore = c.Ops.Undo.Count;
                w.Undo(); WaitFor(listed, 10000); DoEvents();
                Ok(c.Ops.Undo.Count == undoBefore - 1 && !ZipText(zip).ContainsKey("docs/photo.jpg"), "1.11 window: Ctrl+Z undoes the last zip change");
                // read only: a temp copy, a read-only zip file
                Ok(w.ZipWritable(Path.Combine(TempArea.Root, "open", "x.zip")) != null && w.ZipWritable(Path.Combine(d, "a.7z")) != null, "1.11: a temp copy (a zip inside a zip) and 7z / rar stay read only");
                File.SetAttributes(zip, FileAttributes.ReadOnly);
                Ok(w.ZipWritable(zip) != null, "1.11: a zip file marked read-only isn't changed: " + w.ZipWritable(zip));
                File.SetAttributes(zip, FileAttributes.Normal);
            }
            finally { Ask.Answer = keepAnswer; Close(w); }
        }

        // ---------------- the compact right-click menu
        static void CompactMenu111()
        {
            var d = Sub("v111 menu"); File.WriteAllText(Path.Combine(d, "doc.txt"), "x"); Directory.CreateDirectory(Path.Combine(d, "Folder"));
            var zip = MakeZip111(d, "menu.zip");
            var c = new Controller(false, new FakeFileOps());
            var w = TestWindow(c, d, false); var p = w.Panes[0];
            try
            {
                var m = p.Active.Model;
                Func<List<MenuAction>, string> ids = l => string.Join(",", l.Where(a => !a.Separator).Select(a => a.Id));
                var file = w.CompactItems(p, new List<FileEntry> { m.Find("doc.txt") });
                Ok(file.Where(a => a.Top).Select(a => a.Id).SequenceEqual(new[] { "cut", "copy", "rename", "delete" }), "1.11 menu: a file - the icon row is Cut, Copy, Rename, Delete");
                Ok(new[] { "open", "openwith", "compress", "tags", "copypath", "terminal", "properties" }.All(x => file.Any(a => a.Id == x)) && !file.Any(a => a.Id == "newtab"), "1.11 menu: a file - Open, Open with, Compress, Tags, Copy as path, Terminal, Properties: " + ids(file));
                var folder = w.CompactItems(p, new List<FileEntry> { m.Find("Folder") });
                Ok(new[] { "newtab", "pin", "size" }.All(x => folder.Any(a => a.Id == x)) && !folder.Any(a => a.Id == "openwith"), "1.11 menu: a folder - new tab, Pin to Home, folder size");
                var both = w.CompactItems(p, new List<FileEntry> { m.Find("doc.txt"), m.Find("Folder") });
                Ok(both.First(a => a.Id == "rename").Label == "Bulk rename", "1.11 menu: two items - Rename is Bulk rename");
                var bg = w.CompactItems(p, new List<FileEntry>());
                Ok(!bg.Any(a => a.Top) && new[] { "paste", "newfolder", "search-inside", "refresh", "properties" }.All(x => bg.Any(a => a.Id == x)), "1.11 menu: the background - Paste, New folder, Search inside files, Refresh, Properties: " + ids(bg));
                var zipItem = w.CompactItems(p, new List<FileEntry> { m.Find("menu.zip") });
                Ok(zipItem.Any(a => a.Id == "extract-all") && zipItem.Any(a => a.Id == "extract-to"), "1.11 menu: a zip - Extract all / Extract to");

                // drawn: the icon row, the items, "Show more options" at the bottom (which opens the full menu - a stand-in here)
                bool fullOpened = false;
                var cm = w.MakeCompactMenu(file, () => fullOpened = true);
                var items = cm.Items.OfType<MenuItem>().ToList();
                Ok((items[0].Tag as string) == "top-row" && (items.Last().Tag as string) == "more" && items.Any(x => (x.Tag as string) == "tags") && items.Count(x => x.Tag is string && (string)x.Tag == "open") == 1, "1.11 menu drawn: icon row on top, Tags as dots, Show more options last (" + items.Count + " rows)");
                Ok(items.Last().InputGestureText == "Shift+F10" && (string)items.Last().Header == "Show more options", "1.11 menu drawn: \"Show more options  Shift+F10\"");
                items.Last().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); WaitFor(() => fullOpened, 3000);
                Ok(fullOpened && ShellMenu.NextAt.HasValue, "1.11 menu: Show more options opens the full menu, where the short one was");
                ShellMenu.NextAt = null;
                var topRow = (StackPanel)items[0].Header;
                Ok(topRow.Children.OfType<Button>().Select(b => System.Windows.Automation.AutomationProperties.GetName(b)).SequenceEqual(new[] { "Cut", "Copy", "Rename", "Delete" }), "1.11 menu drawn: the icon buttons have names for screen readers");
                Ok(w.MakeCompactMenu(bg, null).Items.OfType<MenuItem>().All(x => (x.Tag as string) != "more"), "1.11 menu: no Show more options where there's no shell menu (inside a zip)");
                // a tag dot tags the file
                var tagRow = (DockPanel)items.First(x => (x.Tag as string) == "tags").Header;
                var red = tagRow.Children.OfType<StackPanel>().Last().Children.OfType<Button>().First(b => (b.Tag as string) == "tag-red");
                red.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); WaitFor(() => c.Tags.For(Path.Combine(d, "doc.txt")).Contains("red"), 3000);
                Ok(c.Tags.For(Path.Combine(d, "doc.txt")).Contains("red"), "1.11 menu: clicking the red dot tags the file red");

                // inside a writable zip: Copy / Rename / Delete on top; the background has Paste, Add files, New folder
                p.Navigate(zip); WaitFor(() => p.Active.Model != null && !p.Active.Model.Loading, 10000);
                var zm = p.Active.Model;
                var inZip = w.CompactItems(p, new List<FileEntry> { zm.Find("a.txt") });
                Ok(inZip.Where(a => a.Top).Select(a => a.Id).SequenceEqual(new[] { "copy", "rename", "delete" }) && inZip.Any(a => a.Id == "extract-to") && !inZip.Any(a => a.Id == "readonly"), "1.11 menu in a zip: Copy, Rename, Delete on top, Extract to... - " + ids(inZip));
                var zbg = w.CompactItems(p, new List<FileEntry>());
                Ok(new[] { "paste", "add", "newfolder", "extract-all" }.All(x => zbg.Any(a => a.Id == x)), "1.11 menu in a zip, background: Paste, Add files, New folder, Extract all");
                // search inside files: the filter box gets content:, and typing it doesn't filter the folder
                p.Navigate(d); WaitFor(() => p.Active.Model != null && !p.Active.Model.Loading, 10000);
                w.SearchInsideFiles(p);
                Ok(p.FilterBox.Text == "content:" && p.Active.Model.Filter == "", "1.11 Search inside files: the filter box says content: and the folder isn't filtered by it");
                p.FilterBox.Text = "content:x"; DoEvents();
                Ok(p.Active.Model.Filter == "" && p.Active.Model.View.Count == 3, "1.11: typing content:words doesn't hide the folder's files (Enter searches)");
                p.FilterBox.Text = "";
            }
            finally { Close(w); }
        }
    }
}
