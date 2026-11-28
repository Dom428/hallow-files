// Hallow Files 1.2 tests (same strict rules as FilesTests.cs): colour tags by file ID (renames and moves made by Hallow and by
// others, deleted files, tags.json), the "tag:" filter and search, folder compare and "copy newer" (the real IFileOperation, which in
// test mode refuses anything outside the test folder and shows no dialog), batch resize / convert through staging, Hallow Notes'
// menu item (never started - a made-up exe stands in), the right-click menu's new entries. Everything is inside the test folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static string W12(string rel, string text) { var p = Path.Combine(Dir, "v12", rel); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text); return p; }
        static void New12() { TagIds(); TagFilterAndSearch(); CompareFolders(); Resizing(); NotesAndMenu(); }

        // ---------------- tags follow the file's ID
        static void TagIds()
        {
            var a = W12(@"tags\report.txt", "a"); var b = W12(@"tags\photo.txt", "b");
            var id = FileIds.Of(a);
            Ok(id != null && id.Item1.Length == 16 && id.Item2.Length == 32, "file ID: volume serial + 128-bit ID (" + (id == null ? "none" : id.Item1 + ":" + id.Item2.Substring(0, 8) + "...") + ")");
            var tf = Path.Combine(Dir, "v12", "tags.json");
            var st = new TagStore(tf); var changed = new List<string>(); st.Changed += p => changed.AddRange(p);
            Ok(st.Set(new[] { a }, "red", true) == null && st.For(a).SequenceEqual(new[] { "red" }) && changed.Contains(a), "tag a file red");
            st.Set(new[] { a, b }, "blue", true);
            Ok(st.For(a).SequenceEqual(new[] { "red", "blue" }) && st.For(b).SequenceEqual(new[] { "blue" }) && st.Counts()["blue"] == 2, "several tags, in colour order; counts");
            Ok(!File.ReadAllText(a).Contains("red") && File.ReadAllText(a) == "a" && !File.Exists(a + ":tags"), "nothing is written to the file itself");
            // renamed outside Hallow Files (File.Move): found again by its ID
            var a2 = Path.Combine(Path.GetDirectoryName(a), "report-final.txt"); File.Move(a, a2);
            Ok(st.For(a2).Count == 0, "(before looking again the old path still holds the tags)");
            int moved = st.Resolve();
            Ok(moved > 0 && st.For(a2).SequenceEqual(new[] { "red", "blue" }) && st.For(a).Count == 0, "renamed in another app: the tags follow (OpenFileById)");
            var sub = Path.Combine(Path.GetDirectoryName(a), "archive"); Directory.CreateDirectory(sub); var a3 = Path.Combine(sub, "report-final.txt"); File.Move(a2, a3);
            st.Resolve(); Ok(st.For(a3).Contains("red"), "moved to a subfolder in another app: the tags follow");
            // renamed / moved by Hallow Files: followed at once (also inside a renamed folder)
            st.Moved(new[] { new KeyValuePair<string, string>(sub, sub + "-2026") });
            var a4 = Path.Combine(sub + "-2026", "report-final.txt");
            Ok(st.For(a4).Contains("red") && st.For(a3).Count == 0, "a folder renamed by Hallow: tagged files inside follow at once");
            Directory.Move(sub, sub + "-2026"); st.Resolve(); Ok(st.For(a4).Contains("red"), "... and the IDs agree afterwards");
            // persisted
            var st2 = new TagStore(tf); st2.Load();
            Ok(st2.Count == 2 && st2.For(a4).SequenceEqual(new[] { "red", "blue" }), "tags.json round trip");
            // a deleted file loses its tags; untagging the last tag drops the entry
            File.Delete(b); st2.Resolve();
            Ok(st2.Count == 1 && st2.Tagged("blue", null).Count == 1, "a deleted file's tags go away");
            st2.Set(new[] { a4 }, "red", false); st2.Set(new[] { a4 }, "blue", false);
            Ok(st2.Count == 0 && st2.For(a4).Count == 0, "untagged: nothing kept");
            Ok(st2.Set(new[] { Path.Combine(Dir, "v12", "nope.txt") }, "red", true) != null && st2.Set(new[] { a4 }, "pink", true) != null, "no file / unknown colour: a message");
            Ok(TagColors.Normalize("Gray") == "grey" && TagColors.All.Length == 7 && TagStore.TagOfQuery("tag:Red") == "red" && TagStore.TagOfQuery("tag:nope") == null && TagStore.TagOfQuery("red") == null, "tag names and \"tag:\" queries");
            Ok(TagStore.CommonRoot(new[] { @"C:\a\b\x.txt", @"C:\a\c\y.txt" }) == @"C:\a" && TagStore.CommonRoot(new[] { @"C:\a\x.txt", @"D:\y.txt" }) == null, "the folder tagged items share");
            // Hallow's own rename through the real copy engine moves the tag (Operations.Finished)
            var c = new Controller(false, null);
            var r1 = W12(@"tags\rename-me.txt", "r"); c.Tags.Set(new[] { r1 }, "green", true);
            var done = false; c.Ops.Start(new OpRequest { Kind = OpKind.Rename, Sources = new List<string> { r1 }, NewNames = new List<string> { "renamed.txt" } }, x => done = true);
            WaitFor(() => done, 10000);
            Ok(c.Tags.For(Path.Combine(Path.GetDirectoryName(r1), "renamed.txt")).Contains("green"), "renamed with F2 (IFileOperation): the tag moves with it at once");
            var fe = DirLister.Stat(Path.Combine(Path.GetDirectoryName(r1), "renamed.txt"));
            Ok(fe.TagNames != null && fe.TagNames.Contains("green") && fe.TagBrushes.Count == 1, "the list row gets its colour dot");
            c.Tags.Clear(new[] { Path.Combine(Path.GetDirectoryName(r1), "renamed.txt") });
            Ok(c.StatusJson().Contains("\"taggedItems\":0") && !c.StatusJson().Contains("renamed"), "status: a count only");
        }

        static void TagFilterAndSearch()
        {
            var c = new Controller(false, new FakeFileOps());
            var root = Path.Combine(Dir, "v12", "tagview");
            var x = W12(@"tagview\x.txt", "x"); var y = W12(@"tagview\y.txt", "y"); var z = W12(@"tagview\deep\z.txt", "z");
            c.Tags.Set(new[] { x, z }, "purple", true);
            var m = new FolderModel(root, System.Windows.Threading.Dispatcher.CurrentDispatcher);
            m.Load(); WaitFor(() => !m.Loading, 5000);
            m.Filter = "tag:purple";
            Ok(m.View.Count == 1 && ((FileEntry)m.View[0]).Name == "x.txt", "filter box \"tag:purple\": only the tagged items in this folder");
            m.Filter = ""; Ok(m.View.Count == 3, "clear the filter: everything again"); m.Dispose();
            var s = new FolderModel(root, System.Windows.Threading.Dispatcher.CurrentDispatcher) { IsSearch = true };
            Searcher.Start(s, root, "tag:purple", System.Windows.Threading.Dispatcher.CurrentDispatcher, false);
            WaitFor(() => !s.Loading, 5000);
            var names = s.All.Select(e => e.Name).OrderBy(n => n).ToList();
            Ok(names.SequenceEqual(new[] { "x.txt", "z.txt" }) && s.SearchVia == "tags" && s.All.Any(e => e.RelFolder == "deep"), "search \"tag:purple\" (Enter): tagged items in subfolders too");
            s.Dispose();
            c.Tags.Clear(new[] { x, z });
        }

        // ---------------- folder compare and "copy newer"
        static void Stamp(string p, DateTime t) { File.SetLastWriteTimeUtc(p, t); }
        static void CompareFolders()
        {
            var t = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);
            var L = Path.Combine(Dir, "v12", "left"); var R = Path.Combine(Dir, "v12", "right");
            Stamp(W12(@"left\same.txt", "same"), t); Stamp(W12(@"right\same.txt", "same"), t);
            Stamp(W12(@"left\newer.txt", "new text"), t.AddHours(2)); Stamp(W12(@"right\newer.txt", "old"), t);
            Stamp(W12(@"left\older.txt", "old"), t); Stamp(W12(@"right\older.txt", "newer one"), t.AddDays(1));
            Stamp(W12(@"left\sneaky.txt", "abcd"), t); Stamp(W12(@"right\sneaky.txt", "abce"), t.AddSeconds(1));
            Stamp(W12(@"left\only-left.txt", "L"), t); Stamp(W12(@"right\only-right.txt", "R"), t);
            Stamp(W12(@"left\sub\inner.txt", "inner new"), t.AddHours(1)); Stamp(W12(@"right\sub\inner.txt", "inner"), t);
            Stamp(W12(@"left\newdir\a.txt", "a"), t); Stamp(W12(@"left\newdir\b.txt", "b"), t);
            var res = FolderCompare.Run(L, R, true, false, CancellationToken.None, null);
            Func<string, string> st = rel => { var i = res.Items.FirstOrDefault(x => x.Rel == rel); return i == null ? "(none)" : i.State; };
            Ok(st("same.txt") == "same" && st("newer.txt") == "left-newer" && st("older.txt") == "right-newer" && st("only-left.txt") == "left-only" && st("only-right.txt") == "right-only", "compare: same / newer on either side / only on one side");
            Ok(st("sneaky.txt") == "same", "same size, times within 2 s: the same by name, size and date");
            Ok(st(@"sub\inner.txt") == "left-newer" && st("newdir") == "left-only" && st(@"newdir\a.txt") == "(none)", "subfolders: compared inside; a folder only on one side is one row");
            var shallow = FolderCompare.Run(L, R, false, false, CancellationToken.None, null);
            Ok(!shallow.Items.Any(x => x.Rel.Contains("\\")), "without subfolders: only the top level");
            var deep = FolderCompare.Run(L, R, true, true, CancellationToken.None, null);
            Ok(deep.Items.First(x => x.Rel == "sneaky.txt").State == "differ" && deep.Items.First(x => x.Rel == "same.txt").State == "same", "compare contents (SHA-256): same size and date but different bytes is found");
            Ok(FolderCompare.State(10, t, 10, t.AddSeconds(2)) == "same" && FolderCompare.State(10, t, 11, t) == "differ" && FolderCompare.State(10, t.AddMinutes(1), 10, t) == "left-newer", "the 2-second rule");
            var plan = FolderCompare.Plan(res.Items, L, R, true, IntPtr.Zero);
            var srcs = plan.SelectMany(p => p.Sources.Select(s => s.Substring(L.Length + 1))).OrderBy(s => s).ToList();
            Ok(string.Join(",", srcs) == "newdir,newer.txt,only-left.txt,sub\\inner.txt" && plan.All(p => p.Kind == OpKind.Copy) && plan.Any(p => p.DestFolder == Path.Combine(R, "sub")), "copy newer to the right: missing and newer items, each into its folder (" + string.Join(",", srcs) + ")");
            Ok(!plan.Any(p => p.Sources.Any(s => s.EndsWith("older.txt") || s.EndsWith("only-right.txt"))) && !plan.Any(p => p.Kind != OpKind.Copy), "never older files, never anything deleted");
            // run it through the real copy engine (test mode: no dialogs, only inside the test folder)
            var c = new Controller(false, null); bool done = false; OpResult last = null;
            c.Ops.Start(plan, x => { last = x; done = true; });
            WaitFor(() => done, 20000);
            Ok(last != null && last.Ok && File.ReadAllText(Path.Combine(R, "newer.txt")) == "new text" && File.Exists(Path.Combine(R, @"newdir\b.txt")) && File.ReadAllText(Path.Combine(R, @"sub\inner.txt")) == "inner new", "copied with IFileOperation: the right side has the newer files and the new folder");
            Ok(File.ReadAllText(Path.Combine(R, "older.txt")) == "newer one" && File.Exists(Path.Combine(R, "only-right.txt")), "the right side's own newer file and extra file are untouched");
            var again = FolderCompare.Run(L, R, true, false, CancellationToken.None, null);
            Ok(FolderCompare.ToCopy(again.Items, true).Count == 0 && FolderCompare.ToCopy(again.Items, false).Count == 2, "compared again: nothing left to copy right; the left can still get 2");
            // the window on that result
            var w = new CompareWindow(c, L, R, null) { Sync = true };
            w.Start();
            Ok(w.Result != null && w.Result.Items.Count > 0, "the compare window runs the comparison");
            w.Close();
        }

        // ---------------- resize / convert
        static string MakeJpeg(string path, int w, int h, int orientation)
        {
            var px = new byte[w * h * 4]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; px[i] = (byte)(x * 255 / w); px[i + 1] = (byte)(y * 255 / h); px[i + 2] = 120; px[i + 3] = 255; }
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            var meta = new BitmapMetadata("jpg"); if (orientation > 1) meta.SetQuery("/app1/ifd/{ushort=274}", (ushort)orientation);
            var enc = new JpegBitmapEncoder { QualityLevel = 90 }; enc.Frames.Add(BitmapFrame.Create(b, null, meta, null));
            Directory.CreateDirectory(Path.GetDirectoryName(path)); using (var f = File.Create(path)) enc.Save(f); return path;
        }
        static void Resizing()
        {
            var o = new ResizeOptions { LongSide = 1000 };
            var s = ImageBatch.Target(4000, 3000, o); Ok(s.Width == 1000 && s.Height == 750, "long side 1000: 4000 x 3000 -> 1000 x 750");
            s = ImageBatch.Target(800, 600, o); Ok(s.Width == 800 && s.Height == 600, "never made bigger");
            s = ImageBatch.Target(4000, 3000, new ResizeOptions { Percent = 25 }); Ok(s.Width == 1000 && s.Height == 750, "25 %");
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Ok(ImageBatch.OutName(@"C:\a\x.png", "jpg", taken) == "x.jpg" && ImageBatch.OutName(@"C:\a\x.jpeg", "jpg", taken) == "x (2).jpg" && ImageBatch.OutName(@"C:\a\y.webp", "same", taken) == "y.png", "names: the new format's extension, no clashes, WebP -> PNG");
            var src = Path.Combine(Dir, "v12", "pics");
            var portrait = MakeJpeg(Path.Combine(src, "portrait.jpg"), 400, 300, 6);   // stored landscape, shown portrait (EXIF 6)
            var plain = MakeJpeg(Path.Combine(src, "plain.jpg"), 400, 300, 1);
            var png = Path.Combine(src, "logo.png"); { var b = BitmapSource.Create(200, 100, 96, 96, PixelFormats.Bgra32, null, new byte[200 * 100 * 4], 800); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (var f = File.Create(png)) e.Save(f); }
            var bad = W12(@"pics\broken.jpg", "not a picture");
            var before = File.ReadAllBytes(plain);
            var made = ImageBatch.Make(portrait, new ResizeOptions { LongSide = 200 });
            Ok(made.PixelWidth == 150 && made.PixelHeight == 200, "EXIF orientation applied, then resized (portrait 150 x 200, from " + made.PixelWidth + " x " + made.PixelHeight + ")");
            // through the controller: staging, then one copy of the "Resized" folder into the picture folder
            var c = new Controller(false, null); bool done = false; OpResult res = null; int failed = -1;
            c.ResizeImages(new List<string> { portrait, plain, png, bad }, src, new ResizeOptions { Format = "png", LongSide = 100, Folder = "Small" }, IntPtr.Zero, (r, f) => { res = r; failed = f; done = true; });
            WaitFor(() => done, 30000);
            var outDir = Path.Combine(src, "Small");
            var outs = Directory.Exists(outDir) ? Directory.GetFiles(outDir).Select(Path.GetFileName).OrderBy(n => n).ToList() : new List<string>();
            Ok(res != null && res.Ok && failed == 1 && string.Join(",", outs) == "logo.png,plain.png,portrait.png", "resize / convert: 3 PNGs in the \"Small\" subfolder; the broken one is counted, not fatal (" + string.Join(",", outs) + ")");
            BitmapFrame pf = null; if (outs.Contains("portrait.png")) using (var f = File.OpenRead(Path.Combine(outDir, "portrait.png"))) pf = BitmapDecoder.Create(f, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            Ok(pf != null && pf.PixelWidth == 75 && pf.PixelHeight == 100, "the made picture is the new size and the right way up");
            Ok(File.ReadAllBytes(plain).SequenceEqual(before) && File.Exists(portrait), "the originals aren't touched");
            var jpgDir = Path.Combine(Dir, "v12", "pics2"); var j = MakeJpeg(Path.Combine(jpgDir, "with-alpha.png"), 50, 40, 1);
            var tb = ImageBatch.Make(j, new ResizeOptions()); var jp = Path.Combine(jpgDir, "out.jpg"); ImageBatch.Save(tb, jp, new ResizeOptions { Quality = 70 });
            using (var f = File.OpenRead(jp)) Ok(BitmapDecoder.Create(f, BitmapCreateOptions.None, BitmapCacheOption.OnLoad) is JpegBitmapDecoder, "JPG output is a real JPG");
        }

        // ---------------- Hallow Notes and the new right-click entries
        static void NotesAndMenu()
        {
            Ok(HallowNotes.DefaultExe.EndsWith(@"\AppData\Local\Programs\Hallow Notes\HallowNotes.exe", StringComparison.OrdinalIgnoreCase), "Hallow Notes: looked for at %LOCALAPPDATA%\\Programs\\Hallow Notes\\HallowNotes.exe");
            HallowNotes.ExeOverride = Path.Combine(Dir, "v12", "no-notes", "HallowNotes.exe");
            Ok(HallowNotes.Find() == null, "not installed: no menu entry");
            var fake = W12(@"notes-app\HallowNotes.exe", "not a program"); HallowNotes.ExeOverride = fake;
            Ok(HallowNotes.Find() == fake && HallowNotes.CanOpen("a.md") && HallowNotes.CanOpen("b.TXT") && !HallowNotes.CanOpen("c.png"), "installed: offered for text / Markdown files");
            var si = HallowNotes.StartInfo(fake, @"C:\x\todo.md"); Ok(si.Arguments == "\"C:\\x\\todo.md\"" && !si.UseShellExecute, "started with just the file");
            Ok(HallowNotes.Open(@"C:\x\todo.md") != null, "never started in test mode");
            var c = new Controller(false, new FakeFileOps());
            var folder = Path.Combine(Dir, "v12", "menu"); var md = W12(@"menu\todo.md", "# todo"); MakeJpeg(Path.Combine(folder, "pic.jpg"), 20, 20, 1);
            var w = TestWindow(c, folder, false); var p = w.Panes[0];
            var sel = p.Active.Model.All.Where(e => e.Name == "todo.md").ToList();
            var items = w.V12Items(p, sel);
            var tags = items.FirstOrDefault(i => i.Label == "Tags");
            Ok(tags != null && tags.Children.Count(x => !x.Separator) == 8 && tags.Children[0].Label == "Red", "right-click: a Tags submenu (7 colours + Remove all tags)");
            Ok(items.Any(i => i.Label == "Open in Hallow Notes") && !items.Any(i => i.Label.StartsWith("Resize")), "a Markdown file: Open in Hallow Notes (no resize)");
            tags.Children.First(x => x.Label == "Orange").Run();
            Ok(c.Tags.For(md).Contains("orange") && w.V12Items(p, sel).First(i => i.Label == "Tags").Children.First(x => x.Label == "Orange").Checked, "choosing a colour tags it (and it shows checked next time)");
            var pics = p.Active.Model.All.Where(e => e.Name == "pic.jpg").ToList();
            var pi = w.V12Items(p, pics);
            Ok(pi.Any(i => i.Label == "Resize or convert picture...") && !pi.Any(i => i.Label == "Open in Hallow Notes"), "a picture: Resize or convert");
            HallowNotes.ExeOverride = Path.Combine(Dir, "v12", "no-notes", "HallowNotes.exe");
            Ok(!w.V12Items(p, sel).Any(i => i.Label == "Open in Hallow Notes"), "Hallow Notes not installed: the entry is hidden");
            HallowNotes.ExeOverride = null;
            c.Tags.Clear(new[] { md });
            Close(w);
            var s = new FilesSettings(); s.Fix(); Ok(s.CompareDeep && !s.CompareContents, "settings: compare with subfolders, contents off by default");
        }
    }
}
