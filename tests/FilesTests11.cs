// Hallow Files 1.1 tests (same strict rules as FilesTests.cs): zips are made, browsed and extracted inside the generated test folder
// only; extraction / compression go through the real IFileOperation, which in test mode refuses anything outside that folder; the
// Recycle Bin is a FAKE (the real one is never listed, restored or emptied by a test); the clipboard is never touched (copy out of
// a zip is not exercised - it would set the clipboard); no shell verb is invoked.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static Dictionary<string, string> Snapshot(string root, string skip)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                if (skip != null && f.EndsWith(skip, StringComparison.OrdinalIgnoreCase)) continue;
                var fi = new FileInfo(f);
                using (var sha = System.Security.Cryptography.SHA256.Create()) d[f] = fi.Length + "|" + fi.LastWriteTimeUtc.Ticks + "|" + Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(f)));
            }
            return d;
        }
        static MainWindow TestWindow(Controller c, string path, bool show)
        {
            var ws = new WindowState { Left = -32000, Top = -32000, Width = 1280, Height = 800 };
            ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = path } } });
            var w = new MainWindow(c, ws) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000 };
            if (show) { w.Show(); WaitFor(() => w.IsLoaded, 5000); }
            var p = w.Panes[0]; if (p.Active.Model != null) WaitFor(() => !p.Active.Model.Loading, 10000);
            return w;
        }
        static void Close(MainWindow w) { w.ClosingForQuit = true; w.Close(); DoEvents(); }

        // ---------------- zip as a folder (read only), extract through IFileOperation, compress
        static void ZipFolders()
        {
            var src = Sub("zip src");
            File.WriteAllText(Path.Combine(src, "a.txt"), "hello zip");
            var sub = Path.Combine(src, "sub"); Directory.CreateDirectory(Path.Combine(sub, "deeper"));
            var bytes = new byte[300000]; new Random(7).NextBytes(bytes); File.WriteAllBytes(Path.Combine(sub, "b.bin"), bytes);
            File.WriteAllText(Path.Combine(sub, "deeper", "c.txt"), "deep");
            Directory.CreateDirectory(Path.Combine(src, "empty"));
            var before = Snapshot(src, null);

            var c = new Controller(false, null);   // the real IFileOperation engine (test mode: test folder only, no dialogs)
            OpResult res = null; var t = Stopwatch.StartNew();
            c.Compress(new List<string> { Path.Combine(src, "a.txt"), sub, Path.Combine(src, "empty") }, src, IntPtr.Zero, r => res = r);
            WaitFor(() => res != null, 30000);
            var zip = Path.Combine(src, "zip src.zip");
            Ok(res != null && res.Ok && File.Exists(zip), "Compress to .zip: built in staging, copied in through IFileOperation (" + t.ElapsedMilliseconds + " ms)");
            var after = Snapshot(src, ".zip");
            Ok(before.Count == after.Count && before.All(kv => after.ContainsKey(kv.Key) && after[kv.Key] == kv.Value), "compressing never changes the source files (" + before.Count + " files: same bytes, same dates)");
            var stage = Path.Combine(TempArea.Root, "stage");
            Ok(WaitFor(() => !Directory.Exists(stage) || Directory.GetDirectories(stage).Length == 0, 5000), "the staging folder is cleaned up afterwards");

            string z, inner;
            Ok(ZipPath.Split(zip + "\\sub\\deeper", out z, out inner) && z == zip && inner == "sub/deeper" && ZipPath.IsZip(zip) && !ZipPath.IsZip(src) && !ZipPath.IsZip(Path.Combine(src, "a.txt")), "zip paths: <zip>\\sub\\deeper is \"sub/deeper\" inside the zip");
            var m = new FolderModel(zip, Dispatcher.CurrentDispatcher); m.Load(); WaitFor(() => !m.Loading, 10000);
            var names = m.View.Items.Select(e => e.Name).ToList();
            Ok(m.Kind == "zip" && names.SequenceEqual(new[] { "empty", "sub", "a.txt" }) && m.View.Items.All(e => e.Virtual), "a zip lists like a folder: " + string.Join(", ", names));
            var m2 = new FolderModel(zip + "\\sub", Dispatcher.CurrentDispatcher); m2.Load(); WaitFor(() => !m2.Loading, 10000);
            Ok(m2.View.Items.Select(e => e.Name).SequenceEqual(new[] { "deeper", "b.bin" }) && m2.Find("b.bin").Size == 300000, "and a folder inside it (sizes from the zip)");
            var tmp = ZipBrowse.ToTemp(m2.Find("b.bin"));
            Ok(tmp != null && TempArea.Inside(tmp) && File.ReadAllBytes(tmp).SequenceEqual(bytes), "opening a file in a zip: a temp copy in Hallow's own temp folder, byte for byte");

            var outDir = Sub("zip out"); res = null;
            c.ExtractZip(zip, null, outDir, "zip src", IntPtr.Zero, r => res = r); WaitFor(() => res != null, 30000);
            var root = Path.Combine(outDir, "zip src");
            Ok(res != null && res.Ok && File.ReadAllText(Path.Combine(root, "a.txt")) == "hello zip" && File.ReadAllBytes(Path.Combine(root, "sub", "b.bin")).SequenceEqual(bytes)
                && File.ReadAllText(Path.Combine(root, "sub", "deeper", "c.txt")) == "deep" && Directory.Exists(Path.Combine(root, "empty")), "Extract all: everything, into a new folder, through IFileOperation");
            var out2 = Sub("zip out2"); res = null;
            c.ExtractZip(zip, new List<string> { "sub/deeper/" }, out2, null, IntPtr.Zero, r => res = r); WaitFor(() => res != null, 30000);
            Ok(res != null && res.Ok && File.Exists(Path.Combine(out2, "deeper", "c.txt")) && Directory.GetFileSystemEntries(out2).Length == 1, "extracting one folder from inside the zip");
            Ok(WaitFor(() => !Directory.Exists(stage) || Directory.GetDirectories(stage).Length == 0, 5000), "no staging left behind after extracting");

            // "zip slip": names that would land outside the target are never listed or written
            var evilDir = Sub("zip evil"); var evil = Path.Combine(evilDir, "evil.zip");
            using (var fs = File.Create(evil)) using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
                foreach (var n in new[] { "../escaped.txt", "ok.txt", "..\\escaped2.txt", "/rooted.txt", "C:/drive.txt", "a/../../up.txt" }) { var e = za.CreateEntry(n); using (var s = new StreamWriter(e.Open())) s.Write("x"); }
            var me = new FolderModel(evil, Dispatcher.CurrentDispatcher); me.Load(); WaitFor(() => !me.Loading, 10000);
            var evilOut = Sub("zip evil out"); res = null;
            c.ExtractZip(evil, null, evilOut, null, IntPtr.Zero, r => res = r); WaitFor(() => res != null, 30000);
            Ok(me.View.Count == 1 && me.View.Items[0].Name == "ok.txt" && File.Exists(Path.Combine(evilOut, "ok.txt")) && Directory.GetFileSystemEntries(evilOut).Length == 1
                && !File.Exists(Path.Combine(Dir, "escaped.txt")) && !File.Exists(Path.Combine(evilDir, "escaped.txt")) && !File.Exists(Path.Combine(Dir, "up.txt")), "zip slip: \"..\", rooted and drive names are skipped (only ok.txt listed and extracted)");

            // in the window: Enter on a .zip browses it; it's read only (delete / rename / new folder ask nothing of Windows)
            var fake = new FakeFileOps(); var c2 = new Controller(false, fake);
            var w = TestWindow(c2, src, false); var p = w.Panes[0];
            var ze = p.Active.Model.Find("zip src.zip");
            w.Open(p, new List<FileEntry> { ze }, false); WaitFor(() => p.Active.Model != null && !p.Active.Model.Loading, 10000);
            Ok(p.Kind == "zip" && p.Active.Loc.Path == zip && p.List.Items.Count == 3, "opening a .zip in Hallow Files browses it (read only)");
            p.List.SelectedItems.Add(p.Active.Model.Find("a.txt"));
            // 1.11: zips can be changed (FilesTests111.cs) - here Delete is asked and declined, Rename isn't committed, Cut is refused
            var keepAnswer11 = Ask.Answer; int asked11 = 0; Ask.Answer = a => { asked11++; return false; };
            w.Delete(false); w.Delete(true); w.RenameSelected(); var ed = p.EditingEntry(); if (ed != null) ed.IsEditing = false; w.CutCopy(true); DoEvents();
            Ask.Answer = keepAnswer11;
            Ok(fake.Requests.Count == 0 && asked11 == 2 && c2.ZipEditsDone == 0 && p.Active.Model.Find("a.txt") != null, "inside a zip, Delete / Shift+Delete ask first (declined: nothing changes), Rename uncommitted and Cut change nothing");
            Ok(p.VisibleColumnKeys.Contains("name") && p.Active.Title == "zip src.zip", "the tab is titled after the zip");
            p.GoUp(); WaitFor(() => p.Active.Model != null && !p.Active.Model.Loading, 5000);
            Ok(p.Kind == "fs" && string.Equals(p.CurrentFolder, src, StringComparison.OrdinalIgnoreCase), "Up leaves the zip");
            Close(w);

            // speed: a zip with 20,000 entries in 50 folders
            var bigZip = Path.Combine(Sub("zip big"), "big.zip");
            using (var fs = File.Create(bigZip)) using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
                for (int i = 0; i < 20000; i++) { var e = za.CreateEntry((i % 4 == 0 ? "" : "d" + (i % 50) + "/") + "f" + i + ".txt", CompressionLevel.NoCompression); using (var s = e.Open()) s.WriteByte(65); }
            var times = new List<double>(); int rootCount = 0;
            for (int run = 0; run < 5; run++) { var mb = new FolderModel(bigZip, Dispatcher.CurrentDispatcher); mb.Load(); WaitFor(() => !mb.Loading, 30000); times.Add(mb.FullMs); rootCount = mb.View.Count; }
            Ok(rootCount == 5000 + 50, "a 20,000-entry zip lists its root (" + rootCount + " items)");
            report.Add("Zip browse, 20,000 entries (5 runs): root listed, sorted and shown median " + Ms(Median(times)) + " / p95 " + Ms(P95(times)));
        }

        // ---------------- cloud status from attributes
        static void CloudStatusMapping()
        {
            Ok(CloudStatus.Of(Native.AttrRecallOnDataAccess | Native.AttrArchive, false) == CloudState.OnlineOnly && CloudStatus.Of(Native.AttrRecallOnOpen | Native.AttrDirectory, true) == CloudState.OnlineOnly
                && CloudStatus.Of(Native.AttrOffline, false) == CloudState.OnlineOnly, "RECALL_ON_DATA_ACCESS / RECALL_ON_OPEN / OFFLINE = online only");
            Ok(CloudStatus.Of(Native.AttrPinned | Native.AttrArchive, true) == CloudState.Pinned && CloudStatus.Of(Native.AttrUnpinned, true) == CloudState.FreeingUp
                && CloudStatus.Of(Native.AttrUnpinned | Native.AttrRecallOnDataAccess, true) == CloudState.OnlineOnly, "PINNED = always keep, UNPINNED = free up space asked (online-only wins)");
            Ok(CloudStatus.Of(Native.AttrArchive, true) == CloudState.Local && CloudStatus.Of(Native.AttrArchive, false) == CloudState.None, "plain files: \"available\" in a OneDrive folder, nothing elsewhere");
            Ok(CloudStatus.Icon(CloudState.OnlineOnly) != null && CloudStatus.Icon(CloudState.Pinned) != null && CloudStatus.Icon(CloudState.None) == null && CloudStatus.Text(CloudState.None) == null, "each state has its small icon (none for ordinary files)");
            Ok(CloudStatus.IsCloudVerb("Always &keep on this device") && CloudStatus.IsCloudVerb("Free up space") && !CloudStatus.IsCloudVerb("Open") && !CloudStatus.IsCloudVerb(null), "the provider's own menu entries are recognised by their text (to put them on top)");
            var cloudy = Sub("cloudy"); Touch(cloudy, "x.txt", 1);
            CloudStatus.FakeRoots = new List<string> { cloudy + "\\" };
            try
            {
                var e = DirLister.Stat(Path.Combine(cloudy, "x.txt"));
                Ok(e.Cloud == CloudState.Local && e.StatusGeo != null && e.StatusText == "Available on this device", "a file in a (test) OneDrive folder: available on this device");
                var c = new Controller(false, new FakeFileOps());
                var w = TestWindow(c, cloudy, false); var p = w.Panes[0];
                Ok(p.VisibleColumnKeys.Contains("status"), "a OneDrive folder gets the Status column by itself: " + string.Join(",", p.VisibleColumnKeys));
                p.Navigate(Sub("not cloudy")); WaitFor(() => !p.Active.Model.Loading, 5000);
                Ok(!p.VisibleColumnKeys.Contains("status"), "other folders don't");
                Close(w);
            }
            finally { CloudStatus.FakeRoots = null; }
        }

        // ---------------- Date created, Dimensions, Duration (property system, lazily for rows on screen)
        static void Wav(string path, double seconds)
        {
            int rate = 8000, n = (int)(rate * seconds);
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write("RIFF".ToCharArray()); w.Write(36 + n * 2); w.Write("WAVE".ToCharArray()); w.Write("fmt ".ToCharArray()); w.Write(16);
                w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write("data".ToCharArray()); w.Write(n * 2); for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(i * 0.05) * 6000));
            }
        }
        static void PropertyColumns()
        {
            var d = Sub("props"); var png = Path.Combine(d, "shape.png");
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(Snaps.Picture(3, 321, 123)));
            using (var fs = File.Create(png)) enc.Save(fs);
            var wav = Path.Combine(d, "tone.wav"); Wav(wav, 2.5);
            string dims, dur; long px, ticks;
            PropCache.ReadProps(png, out dims, out px, out dur, out ticks);
            Ok(dims == "321 x 123" && px == 321 * 123, "Dimensions of a generated picture from the property system: " + dims);
            PropCache.ReadProps(wav, out dims, out px, out dur, out ticks);
            Ok(Math.Abs(TimeSpan.FromTicks(ticks).TotalSeconds - 2.5) < 0.1 && dur == "0:02", "Duration of a generated 2.5 s WAV: " + dur + " (" + TimeSpan.FromTicks(ticks).TotalSeconds.ToString("0.00") + " s)");
            var st = DirLister.Stat(png);
            Ok(st.Created > 0 && Math.Abs((DateTime.FromFileTimeUtc(st.Created) - File.GetCreationTimeUtc(png)).TotalSeconds) < 2, "Date created comes with the listing (no extra call)");

            // only the rows on screen ask, off the UI thread
            var many = Sub("props many"); var pngBytes = File.ReadAllBytes(png);
            for (int i = 0; i < 1500; i++) File.WriteAllBytes(Path.Combine(many, "img " + i + ".png"), pngBytes);
            var c = new Controller(false, new FakeFileOps());
            var w = TestWindow(c, many, true); var p = w.Panes[0];
            int before = PropCache.Read;
            p.SetColumns(new List<string> { "date", "dims", "duration", "size" });
            Ok(WaitFor(() => p.Active.Model.View.Items.Take(5).All(x => x.PropsKnown), 20000) && p.Active.Model.View.Items[0].Dims == "321 x 123", "the Dimensions column fills in for the rows on screen");
            Thread.Sleep(400); DoEvents();
            int asked = PropCache.Read - before;
            Ok(asked > 0 && asked < 200, "lazily: " + asked + " of 1,500 pictures were read (only rows that were drawn)");
            report.Add("Property columns: " + asked + " of 1,500 rows read for the first screen");
            p.SetSort("dims", true); Ok(p.Active.Model.View.Count == 1500, "sorting by Dimensions works");
            Close(w);
        }

        // ---------------- per-folder view memory and the column chooser
        static void ViewMemory()
        {
            var c = new Controller(false, new FakeFileOps());
            var a = Sub("view a"); var b = Sub("view b"); Touch(a, "1.txt", 1); Touch(b, "2.txt", 1);
            var w = TestWindow(c, a, false); var p = w.Panes[0];
            p.SetSort("date", true); p.SetView("icons"); p.SetColumns(new List<string> { "created", "size" });
            p.Navigate(b); WaitFor(() => !p.Active.Model.Loading, 5000);
            Ok(p.WantedColumns(p.Active).SequenceEqual(Cols.Default), "a folder with nothing remembered gets the default columns");
            p.SetView("details"); p.SetSort("name", false);
            p.Navigate(a); WaitFor(() => !p.Active.Model.Loading, 5000);
            Ok(p.Active.View == "icons" && p.Active.Sort == "date" && p.Active.Desc && p.WantedColumns(p.Active).SequenceEqual(new[] { "created", "size" }), "back in the first folder: its own view, sort and columns");
            p.GoBack(); WaitFor(() => !p.Active.Model.Loading, 5000);
            Ok(p.Active.View == "details" && p.Active.Sort == "name", "and the second folder its own");
            p.ToggleColumn("dims"); var with = p.WantedColumns(p.Active).ToList(); p.ToggleColumn("dims");
            Ok(with.Contains("dims") && !p.WantedColumns(p.Active).Contains("dims"), "the column chooser adds and removes a column");
            c.S.Save(); var s2 = FilesSettings.Load(); var fv = s2.ViewFor(a);
            Ok(fv != null && fv.Sort == "date" && fv.View == "icons" && fv.Columns.SequenceEqual(new[] { "created", "size" }), "remembered in settings.json (this PC only)");
            var s3 = new FilesSettings(); s3.Fix(); for (int i = 0; i < 520; i++) s3.RememberView(@"C:\made-up\" + i, "details", "name", false, null);
            Ok(s3.FolderViews.Count == 500 && s3.ViewFor(@"C:\made-up\519") != null && s3.ViewFor(@"C:\made-up\0") == null, "at most 500 folders are remembered (the oldest go)");
            Close(w);
        }

        // ---------------- quick look: Space, arrows, Esc
        static void QuickLookNavigation()
        {
            Ok(QuickLook.Step(0, -1, 3) == 0 && QuickLook.Step(2, 1, 3) == 2 && QuickLook.Step(-1, 1, 3) == 0 && QuickLook.Step(1, 1, 3) == 2 && QuickLook.Step(0, 1, 0) == -1, "quick look steps stop at the ends");
            var d = Sub("ql"); foreach (var n in new[] { "one.txt", "two.txt", "three.txt" }) File.WriteAllText(Path.Combine(d, n), "this is " + n);
            var c = new Controller(false, new FakeFileOps());
            var w = TestWindow(c, d, true); var p = w.Panes[0];
            var items = p.Active.Model.View.Items.ToList();
            p.List.SelectedItem = items[0];
            Ok(w.QuickLookToggle() && w.Quick.IsOpen && w.Quick.Current == items[0], "Space opens quick look on the selected file");
            Ok(WaitFor(() => w.Quick.Body is TextBox && ((TextBox)w.Quick.Body).Text.Contains("this is " + items[0].Name), 8000), "a text file is shown as text");
            w.Quick.Key(System.Windows.Input.Key.Right);
            Ok(w.Quick.Current == items[1] && p.List.SelectedItem == items[1], "Right: the next file (the list's selection follows)");
            w.Quick.Key(System.Windows.Input.Key.Right); w.Quick.Key(System.Windows.Input.Key.Right);
            Ok(w.Quick.Current == items[2], "stops at the last file");
            w.Quick.Key(System.Windows.Input.Key.Left); w.Quick.Key(System.Windows.Input.Key.Up);
            Ok(w.Quick.Current == items[0] && p.List.SelectedItem == items[0], "Left / Up go back");
            w.Quick.Key(System.Windows.Input.Key.Escape);
            Ok(!w.Quick.IsOpen && w.Quick.Current == null, "Esc closes it");
            Close(w);
        }

        // ---------------- the Recycle Bin view, on a FAKE bin
        static void RecycleBinView()
        {
            Ok(RecycleBin.Default is FakeRecycleBin, "in test mode the Recycle Bin is always a fake (the real one is never touched)");
            var bin = new FakeRecycleBin();
            Func<string, double, FileEntry> it = (n, days) => new FileEntry(ShellRecycleBin.Folder, n, Native.AttrArchive, 1000, DateTime.UtcNow.AddDays(-days).ToFileTimeUtc()) { Tag = "fake:" + n, RelFolder = @"C:\Users\you\Documents" };
            bin.Items.Add(it("old.txt", 10)); bin.Items.Add(it("newest.docx", 0.1)); bin.Items.Add(it("middle.png", 3));
            var ops = new FakeFileOps(); var c = new Controller(false, ops) { Bin = bin };
            var w = TestWindow(c, Dir, false); var p = w.Panes[0];
            p.Navigate(RecycleBin.Key); WaitFor(() => p.Active.Model != null && !p.Active.Model.Loading, 5000);
            var names = p.Active.Model.View.Items.Select(e => e.Name).ToList();
            Ok(p.Kind == "recycle" && p.Active.Title == "Recycle Bin" && names.SequenceEqual(new[] { "newest.docx", "middle.png", "old.txt" }), "the Recycle Bin view lists the items, newest deleted first: " + string.Join(", ", names));
            Ok(p.VisibleColumnKeys.Contains("folder") && p.VisibleColumnKeys.Contains("date"), "with Original location and Date deleted columns");
            p.List.SelectedItems.Add(p.Active.Model.View.Items.First(e => e.Name == "middle.png"));
            w.Delete(false); w.RenameSelected(); DoEvents();
            Ok(ops.Requests.Count == 0, "Delete / Rename do nothing there (no file operation)");
            w.RestoreSelected(p); WaitFor(() => !p.Active.Model.Loading && p.Active.Model.View.Count == 2, 5000);
            Ok(bin.Restored.SequenceEqual(new[] { "fake:middle.png" }) && p.Active.Model.View.Count == 2, "Restore asks the bin to restore exactly the selected item");
            w.EmptyRecycleBin(p); WaitFor(() => !p.Active.Model.Loading && p.Active.Model.View.Count == 0, 5000);
            Ok(bin.Emptied == 1 && p.Active.Model.View.Count == 0, "Empty Recycle Bin (asks first outside tests) empties it");
            var st = w.State();
            Ok(st.Panes[0].Tabs.Any(t => t.Path == RecycleBin.Key), "a Recycle Bin tab is kept in the session like any other");
            Close(w);
        }

        // ---------------- polish: Hallow Find --in, recent files, middle-click
        static void Polish()
        {
            Ok(Controller.FindArgs(@"C:\Users\x\Docs") == "--in \"C:\\Users\\x\\Docs\"" && Controller.FindArgs(@"D:\") == "--in \"D:\\\\\"", "Open in Hallow Find passes --in \"<folder>\" (a drive root keeps its quote): " + Controller.FindArgs(@"D:\"));
            Ok(!Controller.FindSupportsIn(Path.Combine(Dir, "no-such-HallowFind.exe")), "no Hallow Find: no --in (it just says how to search here)");
            var own = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(Run).Assembly.Location), "..", "HallowFiles.exe"));
            if (File.Exists(own)) Ok(Controller.FindSupportsIn(own), "the version check: a 1.1 file version counts as supporting --in");
            var oldFind = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(Run).Assembly.Location), "..", "..", "HallowFind", "HallowFind.exe"));
            if (File.Exists(oldFind)) report.Add("Sibling Hallow Find build: version " + FileVersionInfo.GetVersionInfo(oldFind).FileVersion + ", --in " + (Controller.FindSupportsIn(oldFind) ? "used" : "not used (older than 1.1)"));
            var s = new FilesSettings(); s.Fix();
            for (int i = 0; i < 25; i++) s.AddRecentFile(@"C:\x\f" + i + ".txt");
            s.AddRecentFile(@"C:\x\f10.txt");
            Ok(s.RecentFiles.Count == 20 && s.RecentFiles[0] == @"C:\x\f10.txt" && s.RecentFiles[1] == @"C:\x\f24.txt", "recent files on Home: newest first, at most 20, opening again moves it up");
            var c = new Controller(false, new FakeFileOps()); c.S.RecentFiles = new List<string> { Path.Combine(Dir, "zip src", "a.txt") };
            var w = TestWindow(c, null, false);
            Ok(w.Panes[0].Kind == "home", "Home builds with its recent files");
            var tabs = w.Panes[0].Tabs.Count; w.Panes[0].NewTab(Dir, false);
            Ok(w.Panes[0].Tabs.Count == tabs + 1, "a folder opens in a new tab (what middle-click and Ctrl+click on a breadcrumb do)");
            Close(w);
        }
    }
}
