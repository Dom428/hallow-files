// Hallow Files 1.4 tests (same strict rules as FilesTests.cs): every Recycle Bin rule runs on a FAKE bin - its "$R" files and "$I"
// records are made in the test folder - so nothing is ever restored, emptied or deleted in the real Recycle Bin. Filters and sort,
// the preview and quick look reading a fake $R file (and never restoring it), Restore to... and Undo last delete on the fake bin,
// the big-delete thresholds (a generated folder; the delete itself goes to a FAKE file-operation engine), auto-clean's choice
// (age, never newer, once a day, not during games), per-drive sums, the palette and the settings.
//   tests\FilesTests.exe --probe-bin    one READ-ONLY listing of the real Recycle Bin: counts only, no names
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static string W14(string rel) { var p = Path.Combine(Dir, "v14", rel); Directory.CreateDirectory(p); return p; }
        static void New14()
        {
            var keepNow = BinFilter.Now;
            try
            {
                BinSafety14();
                BinFilters14();
                BinPreview14();
                RestoreTo14();
                UndoLastDelete14();
                BigDelete14();
                AutoClean14();
                PerDrive14();
                Palette14();
            }
            finally { BinFilter.Now = keepNow; GameCheck.Override = null; }
        }
        static MainWindow BinWindow(Controller c, bool preview)
        {
            var ws = new WindowState { Left = -32000, Top = -32000, Width = 1280, Height = 800, Preview = preview };
            ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = RecycleBin.Key } } });
            var w = new MainWindow(c, ws) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000 };
            var p = w.Panes[0]; WaitFor(() => p.Active.Model != null && !p.Active.Model.Loading, 5000);
            return w;
        }
        static List<string> Names(Pane p) { return p.Active.Model.View.Items.Select(e => e.Name).ToList(); }

        // ---------------- the bin layer: what it can do, and the fake's limits
        static void BinSafety14()
        {
            Ok(RecycleBin.Default is FakeRecycleBin, "test mode: the Recycle Bin is a fake (the real one is never restored, emptied or deleted from)");
            var methods = typeof(IRecycleBin).GetMethods().Select(m => m.Name).OrderBy(x => x).ToList();
            Ok(methods.SequenceEqual(new[] { "DataPath", "Delete", "Empty", "List", "MaxBytes", "Restore", "RestoreTo" }), "the bin layer: list, restore, restore to, empty, delete specific items, the $R path to read, the max size - " + string.Join(", ", methods));
            var outside = new FakeRecycleBin { Root = Path.Combine(Path.GetTempPath(), "NotTheTestFolder" + Guid.NewGuid().ToString("N")) };
            var e = outside.Add("x.txt", new byte[] { 1, 2, 3 }, null, DateTime.UtcNow, @"C:\Users\you");
            Ok(!Directory.Exists(outside.Root) && (e.Tag as string).StartsWith("fake:") && outside.DataPath(e) == null, "the fake writes $R files only inside the test folder (a root outside it gets nothing on disk)");
            var s = new FilesSettings(); s.Fix();
            Ok(s.BigDeleteWarn && s.BigDeleteItems == 1000 && s.BigDeleteGB == 10 && !s.AutoClean && s.AutoCleanDays == 30, "defaults: big-delete warning on at 1,000 items / 10 GB; auto-clean OFF, 30 days");
            s.BigDeleteItems = 0; s.BigDeleteGB = -1; s.AutoCleanDays = 0; s.Fix();
            Ok(s.BigDeleteItems == 1000 && s.BigDeleteGB == 10 && s.AutoCleanDays == 30, "nonsense settings go back to the defaults");
            var rec = FakeRecycleBin.InfoRecord(@"C:\Users\you\a.txt", 1234, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));
            Ok(BitConverter.ToInt64(rec, 0) == 2 && BitConverter.ToInt64(rec, 8) == 1234 && DateTime.FromFileTimeUtc(BitConverter.ToInt64(rec, 16)) == new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc) && Encoding.Unicode.GetString(rec, 28, rec.Length - 30) == @"C:\Users\you\a.txt", "the fake's $I records use Windows' version-2 layout (version, size, date deleted, path)");
        }

        // ---------------- filters and sort
        static FakeRecycleBin MixedBin(DateTime nowLocal)
        {
            var bin = new FakeRecycleBin(); var u = nowLocal.ToUniversalTime();
            Func<string, long, double, string, bool, FileEntry> it = (n, size, hoursAgo, from, dir) =>
            {
                var e = new FileEntry(ShellRecycleBin.Folder, n, dir ? Native.AttrDirectory : Native.AttrArchive, size, u.AddHours(-hoursAgo).ToFileTimeUtc()) { Tag = "fake:" + n, RelFolder = from };
                bin.Items.Add(e); return e;
            };
            it("today.jpg", 2 * 1024 * 1024, 1, @"C:\Users\you\Pictures", false);
            it("clip.mp4", 1500L * 1024 * 1024, 2, @"D:\Videos", false);
            it("notes.txt", 500, 30, @"C:\Users\you\Documents", false);      // yesterday-ish (30 h)
            it("report.pdf", 300 * 1024, 24 * 5, @"C:\Users\you\Documents\Work", false);
            it("old.zip", 200L * 1024 * 1024, 24 * 20, @"D:\Downloads", false);
            it("node_modules", 50L * 1024 * 1024, 24 * 40, @"C:\Users\you\Projects\site", true);
            it("song.flac", 30L * 1024 * 1024, 24 * 3, @"\\nas\media\Music", false);
            return bin;
        }
        static void BinFilters14()
        {
            var now = new DateTime(2026, 11, 28, 15, 0, 0, DateTimeKind.Local); BinFilter.Now = () => now;
            var bin = MixedBin(now);
            Func<BinFilter, List<string>> names = f => bin.Items.Where(e => f.Passes(e, now)).Select(e => e.Name).OrderBy(x => x).ToList();
            Ok(names(new BinFilter { When = "today" }).SequenceEqual(new[] { "clip.mp4", "today.jpg" }), "deleted today = since midnight (not 30 hours ago)");
            Ok(names(new BinFilter { When = "week" }).SequenceEqual(new[] { "clip.mp4", "notes.txt", "report.pdf", "song.flac", "today.jpg" }), "this week = the last 7 days");
            Ok(names(new BinFilter { When = "older" }).SequenceEqual(new[] { "node_modules", "old.zip" }), "older = more than 7 days ago");
            Ok(names(new BinFilter { Kind = "pictures" }).SequenceEqual(new[] { "today.jpg" }) && names(new BinFilter { Kind = "video" }).SequenceEqual(new[] { "clip.mp4" }) && names(new BinFilter { Kind = "documents" }).SequenceEqual(new[] { "notes.txt", "report.pdf" })
                && names(new BinFilter { Kind = "archives" }).SequenceEqual(new[] { "old.zip" }) && names(new BinFilter { Kind = "folders" }).SequenceEqual(new[] { "node_modules" }) && names(new BinFilter { Kind = "audio" }).SequenceEqual(new[] { "song.flac" }), "kinds: pictures, video, documents, archives, folders (and audio)");
            Ok(names(new BinFilter { Size = "small" }).SequenceEqual(new[] { "notes.txt", "report.pdf" }) && names(new BinFilter { Size = "huge" }).SequenceEqual(new[] { "clip.mp4" }) && names(new BinFilter { Size = "large" }).SequenceEqual(new[] { "old.zip" }) && names(new BinFilter { Size = "medium" }).SequenceEqual(new[] { "node_modules", "song.flac", "today.jpg" }), "sizes: under 1 MB, 1-100 MB, 100 MB-1 GB, over 1 GB");
            Ok(names(new BinFilter { From = @"D:\" }).SequenceEqual(new[] { "clip.mp4", "old.zip" }) && names(new BinFilter { From = @"C:\Users\you\Documents" }).SequenceEqual(new[] { "notes.txt", "report.pdf" }) && names(new BinFilter { From = @"C:\Users\you\Doc" }).Count == 0, "from a drive, or a folder and what's under it (not a name that only starts the same)");
            Ok(names(new BinFilter { When = "week", Kind = "documents", From = @"C:\Users\you\Documents\Work" }).SequenceEqual(new[] { "report.pdf" }), "filters combine");
            var choices = BinFilter.FromChoices(bin.Items);
            Ok(choices.Take(3).Select(x => x.Key).SequenceEqual(new[] { @"C:\", @"D:\", @"\\NAS\MEDIA" }) && choices.Any(x => x.Key == @"C:\Users\you\Documents" && x.Value.Contains("(1)")), "the From list: each drive (and share), then the folders things came from - " + string.Join(" | ", choices.Select(x => x.Value)));

            // in the view: the bar, the filters, the name box, sorting by date deleted / size / original location
            var c = new Controller(false, new FakeFileOps()) { Bin = bin };
            var w = BinWindow(c, false); var p = w.Panes[0];
            Ok(p.BinBar != null && p.Kind == "recycle" && Names(p).Count == 7 && Names(p)[0] == "today.jpg", "the Recycle Bin view has the bar (sizes, filters, actions); newest deleted first");
            w.ShowBin(t => t.BinFilter.When = "today");
            Ok(Names(p).SequenceEqual(new[] { "today.jpg", "clip.mp4" }) && p.Active.BinFilter.Active, "a filter narrows the list at once");
            p.FilterBox.Text = "clip"; DoEvents();
            Ok(Names(p).SequenceEqual(new[] { "clip.mp4" }), "typing filters by name on top of the other filters");
            p.FilterBox.Text = ""; w.ShowBin(t => t.BinFilter.Clear());
            p.SetSort("size", true);
            Ok(Names(p).First() == "clip.mp4" && Names(p).Last() == "notes.txt", "sort by size, biggest first");
            p.SetSort("folder", false);
            var folders = p.Active.Model.View.Items.Select(e => e.RelFolder).ToList();
            Ok(folders.SequenceEqual(folders.OrderBy(x => x, Comparer<string>.Create(Natural.Compare))), "sort by original location: " + string.Join(" < ", folders.Take(3)) + " ...");
            p.SetSort("date", false);
            Ok(Names(p).First() == "node_modules" && Names(p).Last() == "today.jpg", "sort by date deleted, oldest first");
            p.SetSort("date", true);
            w.ShowBin(t => { t.BinFilter.Kind = "folders"; t.BinFilter.When = "today"; });
            Ok(Names(p).Count == 0 && p.Active.Model.View.Count == 0, "nothing matching: an empty list (and a message saying it's the filters)");
            w.ShowBin(t => t.BinFilter.Clear());
            Ok(Names(p).Count == 7, "Clear filters shows everything again");
            Close(w);
        }

        // ---------------- preview / quick look read the fake $R file, read only, never restoring
        static void BinPreview14()
        {
            var root = W14(@"bin\$Recycle.Bin\S-1-5-21-test"); var bin = new FakeRecycleBin { Root = root };
            var now = DateTime.UtcNow;
            var text = "Deleted but not forgotten.\nLine two.";
            var t1 = bin.Add("letter.txt", Encoding.UTF8.GetBytes(text), null, now.AddMinutes(-3), W14("orig"));
            var pngBytes = Png(Snaps.Picture(2, 120, 80));
            var t2 = bin.Add("photo.png", pngBytes, null, now.AddMinutes(-2), W14("orig"));
            var t3 = bin.Add("Old project", null, new Dictionary<string, byte[]> { { "a.txt", new byte[] { 65 } }, { "b.txt", new byte[] { 66, 66 } } }, now.AddMinutes(-1), W14("orig"));
            var rPath = (string)t1.Tag; var before = File.GetLastWriteTimeUtc(rPath);
            Ok(Path.GetFileName(rPath).StartsWith("$R") && File.Exists(Path.Combine(root, "$I" + Path.GetFileName(rPath).Substring(2))), "the fake bin has a $R file and a $I record per item");
            var c = new Controller(false, new FakeFileOps()) { Bin = bin };
            var w = BinWindow(c, true); var p = w.Panes[0];
            var e1 = p.Active.Model.View.Items.First(x => x.Name == "letter.txt");
            Ok(bin.DataPath(e1) == rPath, "the item's content is its $R file (the shell item's parsing path)");
            w.Preview.Show(e1);
            Ok(WaitFor(() => w.Preview.Body is TextBox && ((TextBox)w.Preview.Body).Text.Contains("Deleted but not forgotten."), 8000), "the preview pane shows a deleted text file's content");
            var e2 = p.Active.Model.View.Items.First(x => x.Name == "photo.png");
            w.Preview.Show(e2);
            Ok(WaitFor(() => w.Preview.Body is Image, 8000), "a deleted picture is previewed as a picture");
            var e3 = p.Active.Model.View.Items.First(x => x.Name == "Old project");
            w.Preview.Show(e3);
            Ok(WaitFor(() => w.Preview.Body is TextBox && ((TextBox)w.Preview.Body).Text.Contains("a.txt") && ((TextBox)w.Preview.Body).Text.Contains("b.txt"), 8000), "a deleted folder shows what's inside it");
            p.List.SelectedItems.Clear(); p.List.SelectedItem = e1;
            Ok(w.QuickLookToggle() && w.Quick.IsOpen, "Space opens quick look on a deleted item");
            Ok(WaitFor(() => w.Quick.Body is TextBox && ((TextBox)w.Quick.Body).Text.Contains("Line two."), 8000), "quick look shows its content too");
            w.Quick.Close();
            Ok(bin.Restored.Count == 0 && bin.RestoredTo.Count == 0 && bin.Items.Count == 3 && File.Exists(rPath) && File.ReadAllText(rPath) == text && File.GetLastWriteTimeUtc(rPath) == before && !File.Exists(Path.Combine(W14("orig"), "letter.txt")), "previewing restored nothing and changed nothing ($R file the same, nothing at the original place)");
            bool shared = false; using (var f = new FileStream(rPath, FileMode.Open, FileAccess.Read, FileShare.None)) shared = f.CanRead;
            Ok(shared, "no handle is left open on the $R file after previewing");
            Close(w);
        }

        // ---------------- Restore to... on the fake bin
        static void RestoreTo14()
        {
            var root = W14(@"bin2\$Recycle.Bin\S-1-5-21-test"); var bin = new FakeRecycleBin { Root = root };
            var now = DateTime.UtcNow; var orig = W14("orig2"); var dest = W14("restored here");
            var a = bin.Add("a.txt", Encoding.UTF8.GetBytes("AAA"), null, now.AddMinutes(-5), orig);
            var b = bin.Add("b.bin", new byte[5000], null, now.AddMinutes(-4), orig);
            var d = bin.Add("Folder", null, new Dictionary<string, byte[]> { { "in.txt", Encoding.UTF8.GetBytes("inside") } }, now.AddMinutes(-3), orig);
            File.WriteAllText(Path.Combine(dest, "a.txt"), "already here");
            var ops = new FakeFileOps(); var c = new Controller(false, ops) { Bin = bin };
            var w = BinWindow(c, false); var p = w.Panes[0];
            foreach (var x in p.Active.Model.View.Items.Where(x => x.Name != "b.bin").ToList()) p.List.SelectedItems.Add(x);
            string asked = null; w.PickFolderHook = () => { asked = "yes"; return dest; };
            var aR = (string)a.Tag; var aI = Path.Combine(root, "$I" + Path.GetFileName(aR).Substring(2));
            w.RestoreSelectedTo(p, null);
            WaitFor(() => !p.Active.Model.Loading && p.Active.Model.View.Count == 1, 5000);
            Ok(asked == "yes", "Restore to... asks for a folder");
            Ok(File.ReadAllText(Path.Combine(dest, "a (2).txt")) == "AAA" && File.ReadAllText(Path.Combine(dest, "a.txt")) == "already here" && File.ReadAllText(Path.Combine(dest, "Folder", "in.txt")) == "inside", "the items are in the chosen folder under their own names (a clash keeps both: \"a (2).txt\")");
            Ok(!File.Exists(aR) && !File.Exists(aI) && !Directory.Exists((string)d.Tag), "their $R data and $I records are gone from the bin (consistent)");
            Ok(Names(p).SequenceEqual(new[] { "b.bin" }) && bin.RestoredTo.Count == 2 && bin.Restored.Count == 0 && !File.Exists(Path.Combine(orig, "a.txt")), "only the selected items moved; nothing went to the original folder; b.bin stays in the bin");
            Ok(ops.Requests.Count == 0, "no Hallow file operation was involved (the bin's own restore did it)");
            p.List.SelectedItems.Clear(); p.List.SelectedItems.Add(p.Active.Model.View.Items[0]);
            w.RestoreSelectedTo(p, @"mtp:\Pixel 8\DCIM");
            Ok(bin.Items.Count == 1 && File.Exists((string)b.Tag), "a phone (or anything not a folder on a drive) is refused as the destination");
            w.PickFolderHook = () => null; w.RestoreSelectedTo(p, null);
            Ok(bin.Items.Count == 1, "cancelling the folder picker restores nothing");
            Close(w);
        }

        // ---------------- Undo last delete on the fake bin
        static void UndoLastDelete14()
        {
            var t0 = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
            Func<string, double, FileEntry> e = (n, secs) => new FileEntry(ShellRecycleBin.Folder, n, Native.AttrArchive, 10, t0.AddSeconds(secs).ToFileTimeUtc()) { Tag = "fake:" + n };
            var list = new List<FileEntry> { e("a", 0), e("b", -3), e("c", -7), e("d", -60), e("e", 5), new FileEntry(ShellRecycleBin.Folder, "nodate", 0, 1, 0) { Tag = "x" } };
            var batch = UndoDelete.LastBatch(list, 5);
            Ok(batch.Select(x => x.Name).SequenceEqual(new[] { "e", "a", "b", "c" }), "the last delete: the newest item and every one deleted within 5 s of the one before (a long delete stays one batch) - " + string.Join(",", batch.Select(x => x.Name)));
            Ok(UndoDelete.LastBatch(new List<FileEntry>(), 5).Count == 0 && !UndoDelete.LastBatch(list, 5).Any(x => x.Name == "nodate"), "an empty bin gives nothing; items with no date deleted are never picked");

            var root = W14(@"bin3\$Recycle.Bin\S-1-5-21-test"); var bin = new FakeRecycleBin { Root = root };
            var now = DateTime.UtcNow; var docs = W14("docs"); var pics = W14("pics");
            bin.Add("older.txt", Encoding.UTF8.GetBytes("older"), null, now.AddMinutes(-10), docs);
            var x1 = bin.Add("one.txt", Encoding.UTF8.GetBytes("one"), null, now.AddSeconds(-4), docs);
            var x2 = bin.Add("two.jpg", Encoding.UTF8.GetBytes("two"), null, now.AddSeconds(-2), pics);   // e.g. deleted in Explorer together
            var c = new Controller(false, new FakeFileOps()) { Bin = bin };
            var w = TestWindow(c, Dir, false);
            string heading = null; w.ConfirmHook = h => { heading = h; return false; };
            w.UndoLastDelete(); WaitFor(() => w.UndoRuns == 1, 5000);
            Ok(heading != null && heading.Contains("2 items") && bin.Restored.Count == 0 && bin.Items.Count == 3, "Undo last delete shows what would come back first (\"" + heading + "\") - saying no restores nothing");
            w.ConfirmHook = h => { heading = h; return true; };
            w.UndoLastDelete(); WaitFor(() => w.UndoRuns == 2, 5000);
            Ok(bin.Restored.OrderBy(x => x).SequenceEqual(new[] { (string)x1.Tag, (string)x2.Tag }.OrderBy(x => x)) && bin.Items.Count == 1 && bin.Items[0].Name == "older.txt", "yes: exactly the newest batch comes back (both items, not the older one)");
            Ok(File.ReadAllText(Path.Combine(docs, "one.txt")) == "one" && File.ReadAllText(Path.Combine(pics, "two.jpg")) == "two", "each went back to the folder it was deleted from");
            bin.Items.Clear(); heading = null;
            w.UndoLastDelete(); WaitFor(() => w.UndoRuns == 3, 5000);
            Ok(heading == null, "an empty bin: nothing to ask, nothing done");
            Close(w);
        }

        // ---------------- the big-delete warning
        static void BigDelete14()
        {
            var big = W14("big delete"); var inner = Path.Combine(big, "inner"); Directory.CreateDirectory(inner);
            for (int i = 0; i < 30; i++) File.WriteAllBytes(Path.Combine(big, "f" + i + ".bin"), new byte[1000]);
            for (int i = 0; i < 20; i++) File.WriteAllBytes(Path.Combine(inner, "g" + i + ".bin"), new byte[500]);
            var small = Touch(W14("small delete"), "one.txt", 10);
            var m = BigDelete.Measure(new[] { big }, 5000);
            Ok(m.Items == 52 && m.Bytes == 30 * 1000 + 20 * 500 && !m.Partial, "measuring a delete: the folder and everything in it (" + m.Items + " items, " + m.Bytes + " bytes)");
            Ok(BigDelete.IsBig(m, 51, 10) && !BigDelete.IsBig(m, 52, 10), "more than N items is big (exactly N isn't)");
            Ok(BigDelete.IsBig(m, 1000, 39999.0 / (1024 * 1024 * 1024)) && !BigDelete.IsBig(m, 1000, 40000.0 / (1024 * 1024 * 1024)), "more than M GB is big (exactly M isn't)");
            Ok(!BigDelete.IsBig(BigDelete.Measure(new[] { small }, 5000), 1000, 10), "one small file is never big");
            Ok(BigDelete.Measure(new[] { big }, -1).Partial, "a measure that runs out of time says \"at least\"");

            var ops = new FakeFileOps(); var c = new Controller(false, ops); c.S.BigDeleteItems = 10;
            var w = TestWindow(c, W14(""), false); var p = w.Panes[0];
            int asked = 0; w.ConfirmHook = h => { asked++; return false; };
            p.List.SelectedItems.Add(p.Active.Model.View.Items.First(x => x.Name == "big delete"));
            w.Delete(false); DoEvents();
            Ok(asked == 1 && ops.Requests.Count == 0 && w.LastConfirm.Contains("52 items"), "a big delete asks first with counts and size (\"" + w.LastConfirm + "\"); No = nothing deleted");
            w.ConfirmHook = h => { asked++; return true; };
            w.Delete(false); WaitFor(() => ops.Requests.Count == 1, 5000);
            Ok(asked == 2 && ops.Requests.Count == 1 && ops.Requests[0].Kind == OpKind.Recycle, "Yes = it goes to the Recycle Bin (here: the fake engine)");
            p.List.SelectedItems.Clear(); p.List.SelectedItems.Add(p.Active.Model.View.Items.First(x => x.Name == "small delete"));
            w.Delete(false); WaitFor(() => ops.Requests.Count == 2, 5000);
            Ok(asked == 2 && ops.Requests.Count == 2, "a small delete never asks");
            c.S.BigDeleteWarn = false; p.List.SelectedItems.Clear(); p.List.SelectedItems.Add(p.Active.Model.View.Items.First(x => x.Name == "big delete"));
            w.Delete(false); WaitFor(() => ops.Requests.Count == 3, 5000);
            Ok(asked == 2 && ops.Requests.Count == 3, "with the warning turned off it doesn't ask");
            c.S.BigDeleteWarn = true; w.Delete(true); WaitFor(() => ops.Requests.Count == 4, 5000);
            Ok(asked == 2 && ops.Requests[3].Kind == OpKind.DeletePermanently, "Shift+Delete isn't Hallow's to ask about (Windows asks)");
            Close(w);
        }

        // ---------------- auto-clean: what it picks, when it runs
        static void AutoClean14()
        {
            var now = new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);
            Func<string, double, FileEntry> e = (n, days) => new FileEntry(ShellRecycleBin.Folder, n, Native.AttrArchive, 1000, now.AddDays(-days).ToFileTimeUtc()) { Tag = "fake:" + n };
            var items = new List<FileEntry> { e("d31", 31), e("d30plus", 30.01), e("d30", 30), e("d29", 29), e("d1", 1), new FileEntry(ShellRecycleBin.Folder, "nodate", 0, 5, 0) { Tag = "fake:nodate" } };
            Ok(AutoClean.Pick(items, now, 30).Select(x => x.Name).SequenceEqual(new[] { "d31", "d30plus" }), "auto-clean picks only items deleted MORE than 30 days ago (exactly 30, newer and undated never)");
            Ok(AutoClean.Pick(items, now, 7).Count == 4 && !AutoClean.Pick(items, now, 7).Any(x => x.Name == "d1" || x.Name == "nodate"), "the days are configurable (7: everything but yesterday's and the undated)");
            Ok(!AutoClean.Due(false, null, now), "off: never due");
            Ok(AutoClean.Due(true, null, now) && AutoClean.Due(true, "garbage", now), "on and never run: due");
            Ok(!AutoClean.Due(true, AutoClean.Stamp(now.AddHours(-23)), now) && AutoClean.Due(true, AutoClean.Stamp(now.AddHours(-24)), now), "at most once a day (23 h after the last run: no; 24 h: yes)");
            Ok(AutoClean.Due(true, AutoClean.Stamp(now.AddDays(3)), now), "a last run in the future (the clock went back) doesn't block it forever");

            var bin = new FakeRecycleBin(); foreach (var x in items) bin.Items.Add(x);
            var r = AutoClean.Run(bin, 30, now, () => true);
            Ok(r.SkippedForGame && !r.Ran && bin.Deleted.Count == 0 && bin.Items.Count == 6, "during a game: skipped, nothing touched");
            int calls = 0; r = AutoClean.Run(bin, 30, now, () => ++calls > 1);
            Ok(r.SkippedForGame && bin.Deleted.Count == 0, "a game that starts while it's listing: still skipped (checked again right before deleting)");

            var c = new Controller(false, new FakeFileOps()) { Bin = bin }; c.GameBusy = () => false;
            Ok(c.AutoCleanCheck(now) == null && bin.Deleted.Count == 0, "auto-clean is off by default: nothing runs");
            c.S.AutoClean = true;
            r = c.AutoCleanCheck(now);
            Ok(r != null && r.Ran && r.Count == 2 && bin.Deleted.SequenceEqual(new[] { "fake:d31", "fake:d30plus" }) && bin.Items.Count == 4 && bin.Items.All(x => x.Name != "d31"), "on: it deletes exactly those bin items (by the shell's own delete of each) and nothing newer");
            Ok(r.Note.Contains("2 items") && r.Note.Contains("30 days") && c.S.AutoCleanNote == r.Note && c.S.AutoCleanLast == AutoClean.Stamp(now), "a one-line note of what it removed (\"" + r.Note + "\"), and when it ran");
            bin.Items.Add(e("d40", 40));
            Ok(c.AutoCleanCheck(now.AddHours(5)) == null && bin.Items.Any(x => x.Name == "d40"), "not again the same day");
            c.GameBusy = () => true;
            Ok(c.AutoCleanCheck(now.AddHours(25)).SkippedForGame && bin.Items.Any(x => x.Name == "d40") && c.S.AutoCleanLast == AutoClean.Stamp(now), "the next day during a game: skipped (and it'll try again - the last run isn't moved)");
            c.GameBusy = () => false;
            r = c.AutoCleanCheck(now.AddHours(26));
            Ok(r.Ran && r.Count == 3 && !bin.Items.Any(x => x.Name == "d40" || x.Name == "d29" || x.Name == "d30") && bin.Items.Any(x => x.Name == "d1"), "after the game it runs: d40, plus d30 and d29 now that they're past 30 days; d1 stays (" + string.Join(",", bin.Items.Select(x => x.Name)) + ")");
            r = c.AutoCleanCheck(now.AddDays(3));
            Ok(r.Ran && r.Count == 0 && bin.Items.Any(x => x.Name == "d1"), "days later: nothing else has passed 30 days, so nothing goes");
            c.S.AutoCleanDays = 365; r = c.AutoCleanCheck(now.AddDays(5));
            Ok(r.Ran && r.Count == 0 && r.Note.Contains("nothing"), "nothing old enough: it says so and removes nothing");
        }

        // ---------------- per-drive sums
        static void PerDrive14()
        {
            Func<string, long, string, FileEntry> e = (n, size, from) => new FileEntry(ShellRecycleBin.Folder, n, Native.AttrArchive, size, DateTime.UtcNow.ToFileTimeUtc()) { Tag = "fake:" + n, RelFolder = from };
            var items = new List<FileEntry> { e("a", 100, @"C:\Users\you"), e("b", 250, @"C:\"), e("c", 1L << 30, @"D:\Games"), e("d", 5, @"\\nas\media\x"), e("e", 7, @"\\NAS\media"), e("f", 1, "") };
            var max = new Dictionary<string, long> { { @"C:\", 50L << 30 }, { @"D:\", -2 } };
            var d = BinStats.PerDrive(items, k => max.ContainsKey(k) ? max[k] : -1);
            Ok(d.Count == 4 && d[0].Drive == @"C:\" && d[0].Count == 2 && d[0].Bytes == 350 && d[0].Max == 50L << 30, "per drive: C: 2 items, 350 bytes, Windows' max 50 GB");
            Ok(d[1].Drive == @"D:\" && d[1].Count == 1 && d[1].Bytes == 1L << 30 && d[1].Max == -2 && BinStats.Text(d[1]).Contains("bin off"), "D: 1 GB, its bin turned off in Windows (" + BinStats.Text(d[1]) + ")");
            Ok(d[2].Drive == @"\\NAS\MEDIA" && d[2].Count == 2 && d[2].Bytes == 12 && d[3].Drive == "" && d[3].Count == 1, "a share counts once whatever its case; unknown locations last");
            Ok(d.Sum(x => x.Count) == items.Count && d.Sum(x => x.Bytes) == items.Sum(x => x.Size), "the drives add up to the whole bin");
            var bin = new FakeRecycleBin(); foreach (var x in items) bin.Items.Add(x); bin.Max[@"C:\"] = 50L << 30;
            var c = new Controller(false, new FakeFileOps()) { Bin = bin };
            var w = BinWindow(c, false); var p = w.Panes[0];
            WaitFor(() => p.BinBar.Drives.Count == 4, 3000);
            Ok(p.BinBar.Drives.Count == 4 && p.BinBar.Drives[0].Max == 50L << 30 && p.BinBar.Drives[0].Bytes == 350, "the bar at the top shows the same per-drive sums with the max");
            Close(w);
        }

        // ---------------- the palette
        static void Palette14()
        {
            var bin = MixedBin(BinFilter.Now()); var c = new Controller(false, new FakeFileOps()) { Bin = bin };
            var w = TestWindow(c, Dir, false); var p = w.Panes[0];
            var cmds = w.PaletteCommands();
            Func<string, PaletteCommand> find = t => cmds.FirstOrDefault(x => x.Title == t);
            Ok(find("Undo last delete") != null && find("Undo last delete").Shortcut == "Ctrl+Shift+Z" && find("Restore Recycle Bin items to...") != null && find("Open the Recycle Bin") != null, "the palette has Undo last delete (Ctrl+Shift+Z), Restore to... and Open the Recycle Bin");
            Ok(cmds.Count(x => x.Title.StartsWith("Recycle Bin: ")) >= 12 && cmds.Any(x => x.Title.StartsWith("Recycle Bin auto-clean")) && cmds.Any(x => x.Title.StartsWith("Ask before big deletes")), "and the bin's filters, sorts, auto-clean and the big-delete warning");
            find("Recycle Bin: only pictures").Run();
            WaitFor(() => p.Active.Model != null && !p.Active.Model.Loading && p.Kind == "recycle", 5000);
            Ok(p.Kind == "recycle" && Names(p).SequenceEqual(new[] { "today.jpg" }), "\"Recycle Bin: only pictures\" opens the bin filtered");
            cmds = w.PaletteCommands(); cmds.First(x => x.Title == "Recycle Bin: sort biggest first").Run();
            cmds.First(x => x.Title == "Recycle Bin: clear filters").Run();
            Ok(Names(p).First() == "clip.mp4" && Names(p).Count == 7 && p.Active.Sort == "size", "sorting and clearing from the palette");
            var s = cmds.First(x => x.Title.StartsWith("Recycle Bin auto-clean")); bool was = c.S.AutoClean;
            Ok(!was && s.Hint.StartsWith("off"), "auto-clean shows as off in the palette");
            Close(w);
        }

        // "--probe-bin": ONE read-only listing of the real Recycle Bin - counts only (no names, no paths); nothing is restored,
        // emptied or deleted, no file in it is opened
        static int ProbeBin()
        {
            Environment.SetEnvironmentVariable("HALLOW_FILES_TESTDIR", null);
            try
            {
                var real = new ShellRecycleBin(); var sw = Stopwatch.StartNew();
                var l = real.List();
                var drives = BinStats.PerDrive(l, real.MaxBytes);
                Console.WriteLine("read-only Recycle Bin probe: " + l.Count.ToString("N0") + " items (" + l.Count(e => e.IsDir) + " folders), " + Fmt.Size(l.Sum(e => Math.Max(0, e.Size))) + ", on " + drives.Count + " drive(s); Windows' max readable for " + drives.Count(d => d.Max > 0 || d.Max == -2) + "; listed in " + sw.ElapsedMilliseconds + " ms");
                foreach (var d in drives) Console.WriteLine("  drive " + (drives.IndexOf(d) + 1) + ": " + d.Count.ToString("N0") + " items, " + Fmt.Size(d.Bytes) + (d.Max > 0 ? " of " + Fmt.Size(d.Max) + " max" : d.Max == -2 ? " (bin off)" : ""));
                return 0;
            }
            catch (Exception e) { Console.WriteLine("probe failed: " + e.Message); return 1; }
        }
    }
}
