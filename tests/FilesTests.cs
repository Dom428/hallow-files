// Hallow Files tests. Strict rules: every file created, copied, moved, renamed or deleted lives in a generated temp folder
// (%TEMP%\HallowFilesTest<pid>); HALLOW_FILES_TESTDIR = that folder, so the app's file operations refuse anything outside it, never
// use the Recycle Bin and never show a Windows dialog. The registry is a FAKE one. No verb of the shell menu is ever invoked. The
// user's clipboard is never touched. The test folder is removed file by file at the end (never a recursive delete).
//   tests\FilesTests.exe [--quick]     (--quick: 20,000 files instead of 100,000)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

#if FIND_WRITER
namespace HallowFind
{
    // what Hallow Find's FileIndex.cs needs from its own Native class
    public static class Native { public const uint AttrDirectory = 0x10, AttrHidden = 0x2, AttrSystem = 0x4, AttrReparse = 0x400; }
}
#endif

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static int pass, fail;
        static void Ok(bool c, string name) { if (c) { pass++; Console.WriteLine("ok   " + name); } else { fail++; Console.WriteLine("FAIL " + name); } }
        static string Dir;
        static readonly List<string> report = new List<string>();
        static int BigCount = 100000;

        [STAThread]
        public static int Main(string[] args)
        {
            if (Environment.GetEnvironmentVariable("HALLOW_FAKE_7Z_LOG") != null) return Fake7z(args);   // 1.12: started by the tests as a stand-in 7z.exe
            if (args.Contains("--quick")) BigCount = 20000;
            if (args.Length == 2 && args[0] == "--bench") return Bench(args[1]);
            if (args.Contains("--probe-mtp")) return ProbeMtp();
            if (args.Contains("--probe-bin")) return ProbeBin();
            Dir = Path.Combine(Path.GetTempPath(), "HallowFilesTest" + Process.GetCurrentProcess().Id);
            Environment.SetEnvironmentVariable("HALLOW_FILES_TESTDIR", Dir);
            Environment.SetEnvironmentVariable("HALLOW_SYSTEM_LIGHT", "0");
            Directory.CreateDirectory(Dir);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Program.LoadTheme(app);
            // "--only v112": just the 1.12 tests
            if (args.Contains("--only") && args.Contains("v112"))
            {
                try { Ok(Paths.TestMode && Paths.Dir == Dir, "test mode is on (data in the temp folder)"); New112(); }
                catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
                Family.Stopping = true; Cleanup(); foreach (var r in report) Console.WriteLine(r); Console.WriteLine(pass + " passed, " + fail + " failed"); return fail == 0 ? 0 : 1;
            }
            // "--only v114": just the 1.14 look
            if (args.Contains("--only") && args.Contains("v114"))
            {
                try { New114(); } catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
                Family.Stopping = true; Cleanup(); Console.WriteLine(pass + " passed, " + fail + " failed"); return fail == 0 ? 0 : 1;
            }
            // "--only v111": just the 1.11 tests
            if (args.Contains("--only") && args.Contains("v111"))
            {
                try { Ok(Paths.TestMode && Paths.Dir == Dir, "test mode is on (data in the temp folder)"); New111(); }
                catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
                Family.Stopping = true; Cleanup(); Console.WriteLine(pass + " passed, " + fail + " failed"); return fail == 0 ? 0 : 1;
            }
            // "--only v19": just the 1.9 tests (Gloam), for a quick run while working on them
            if (args.Contains("--only") && args.Contains("v19"))
            {
                try { Ok(Paths.TestMode && Paths.Dir == Dir, "test mode is on (data in the temp folder)"); New19(); }
                catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
                Family.Stopping = true; Cleanup(); Console.WriteLine(pass + " passed, " + fail + " failed"); return fail == 0 ? 0 : 1;
            }
            try
            {
                Ok(Paths.TestMode && Paths.Dir == Dir, "test mode is on (data in the temp folder)");
                Safety();
                NaturalSort();
                Listing();
                Watcher();
                TabsAndSession();
                FileOperations();
                DualPane();
                BulkRenames();
                FolderSizes();
                FindIndexReader();
                ContextMenu();
                DefaultFm();
                DragRules();
                PreviewBits();
                // 1.1
                ZipFolders();
                CloudStatusMapping();
                PropertyColumns();
                ViewMemory();
                QuickLookNavigation();
                RecycleBinView();
                Polish();
                New12();   // tests\FilesTests12.cs (1.2)
                New13();   // tests\FilesTests13.cs (1.3)
                New14();   // tests\FilesTests14.cs (1.4: the Recycle Bin, on a fake bin)
                New16();   // tests\FilesTests16.cs (1.6: Tidy up, on a made-up PC and a fake bin)
                New17();   // tests\FilesTests17.cs (1.7: Extract to, tag names / Tags column, mirror on a fake bin, network locations)
                New18();   // tests\FilesTests18.cs (1.8: date sorting like Explorer, date groups, Hallow Torrents badges on a FAKE Torrents pipe)
                New181();  // tests\FilesTests181.cs (1.8.1: Hallow's own dialog instead of Windows' MessageBox)
                New19();   // tests\FilesTests19.cs (1.9: release names and "On Gloam" badges against a FAKE Jellyfin on 127.0.0.1 - never the real Gloam)
                New111();  // tests\FilesTests111.cs (1.11: search inside files, writable zips on a FAKE Recycle Bin, the compact right-click menu)
                New112();  // tests\FilesTests112.cs, FilesTests112s.cs (1.12: password-protected archives on a FAKE 7z.exe, two-way sync in temp folders on a FAKE Recycle Bin)
                New114();  // tests\FilesTests114.cs (1.14: the new look - neutral greys, readable text, the smallest window)
                PipeAndStatus();
            }
            catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
            Family.Stopping = true;
            Cleanup();
            Console.WriteLine();
            foreach (var r in report) Console.WriteLine(r);
            Ok(Updater.Ver(new Version(1, 4)) == "1.4" && Updater.Ver(new Version(1, 4, 1)) == "1.4.1" && Updater.Ver(new Version(1, 4, 0)) == "1.4", "1.7.2: update prompts show the full version number (1.4 -> 1.4, 1.4.1 -> 1.4.1, 1.4.0 -> 1.4)");
            Console.WriteLine(pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        // "--bench <folder>": READ-ONLY timing of a real folder (lists it, never changes it); prints counts and times, no names
        static int Bench(string folder)
        {
            Environment.SetEnvironmentVariable("HALLOW_FILES_TESTDIR", null);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var first = new List<double>(); var full = new List<double>(); int count = 0;
            for (int run = 0; run < 9; run++)
            {
                double f = -1; int n = 0; var t = Stopwatch.StartNew();
                DirLister.List(folder, CancellationToken.None, b => { if (f < 0) f = t.Elapsed.TotalMilliseconds; n += b.Count; }, 250, 15);
                if (run >= 2) { first.Add(f); full.Add(t.Elapsed.TotalMilliseconds); } count = n;
            }
            var mf = new List<double>(); var ml = new List<double>();
            for (int run = 0; run < 7; run++)
            {
                var m = new FolderModel(folder, Dispatcher.CurrentDispatcher); m.Load(); WaitFor(() => !m.Loading, 60000);
                mf.Add(m.FirstBatchMs); ml.Add(m.FullMs); m.Dispose();
            }
            Console.WriteLine("read-only bench: " + count.ToString("N0") + " entries; walker first batch median " + Ms(Median(first)) + " / p95 " + Ms(P95(first)) + ", all median " + Ms(Median(full)) + " / p95 " + Ms(P95(full)) +
                "; model first rows median " + Ms(Median(mf)) + " / p95 " + Ms(P95(mf)) + ", sorted + shown median " + Ms(Median(ml)) + " / p95 " + Ms(P95(ml)));
            return 0;
        }

        // ---------------- helpers
        static void DoEvents() { var f = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => f.Continue = false)); Dispatcher.PushFrame(f); }
        static bool WaitFor(Func<bool> cond, int ms) { var sw = Stopwatch.StartNew(); while (!cond()) { if (sw.ElapsedMilliseconds > ms) return false; DoEvents(); Thread.Sleep(1); } return true; }
        static string Sub(string name) { var d = Path.Combine(Dir, name); Directory.CreateDirectory(d); return d; }
        static string Touch(string folder, string name, int bytes) { var p = Path.Combine(folder, name); File.WriteAllBytes(p, new byte[bytes]); return p; }
        static double Median(List<double> v) { var s = v.OrderBy(x => x).ToList(); return s.Count == 0 ? 0 : s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2; }
        static double P95(List<double> v) { var s = v.OrderBy(x => x).ToList(); return s.Count == 0 ? 0 : s[Math.Min(s.Count - 1, (int)Math.Ceiling(s.Count * 0.95) - 1)]; }
        static string Ms(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture) + " ms"; }
        static OpResult RunOp(Operations ops, List<OpRequest> steps)
        {
            OpResult res = null; ops.Start(steps, r => res = r);
            WaitFor(() => res != null, 30000); return res;
        }

        // ---------------- the test-mode guard: nothing outside the test folder, no Recycle Bin, no real registry
        static void Safety()
        {
            var outside = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "win.ini");
            var r = new ShellFileOps().Run(new OpRequest { Kind = OpKind.Copy, Sources = new List<string> { outside }, DestFolder = Sub("guard"), NoUi = true }, null);
            Ok(r.Error != null && r.Error.Contains("outside") && !File.Exists(Path.Combine(Dir, "guard", "win.ini")), "a source outside the test folder is refused before Windows sees it");
            var f = Touch(Sub("guard"), "keep.txt", 3);
            r = new ShellFileOps().Run(new OpRequest { Kind = OpKind.Recycle, Sources = new List<string> { f }, NoUi = true }, null);
            Ok(r.Error != null && File.Exists(f), "the Recycle Bin is never used by tests (refused, file still there)");
            r = new ShellFileOps().Run(new OpRequest { Kind = OpKind.Copy, Sources = new List<string> { f }, DestFolder = Path.GetTempPath(), NoUi = true }, null);
            Ok(r.Error != null, "a destination outside the test folder is refused");
            var scrubbed = Crash.NoPaths("Could not find file 'C:\\Users\\someone\\secret plans.txt'. Also \\\\server\\share\\x.");
            Ok(!scrubbed.Contains("someone") && !scrubbed.Contains("secret") && !scrubbed.Contains("server") && scrubbed.Contains("<path>"), "crash reports drop paths from error messages: " + scrubbed);
            bool threw = false; try { new RealRegistry(); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, "the real registry can't even be opened in test mode");
            Ok(ShellFileOps.Flags(new OpRequest { Kind = OpKind.Recycle }) == (ShellFileOps.FOF_ALLOWUNDO | ShellFileOps.FOFX_ADDUNDORECORD | ShellFileOps.FOFX_SHOWELEVATIONPROMPT | ShellFileOps.FOFX_RECYCLEONDELETE), "Delete = Recycle Bin flags (ALLOWUNDO + RECYCLEONDELETE + undo record + elevation prompt)");
            Ok((ShellFileOps.Flags(new OpRequest { Kind = OpKind.DeletePermanently }) & (ShellFileOps.FOF_ALLOWUNDO | ShellFileOps.FOF_NOCONFIRMATION)) == 0, "Shift+Delete: no ALLOWUNDO and no NOCONFIRMATION - Windows asks first");
        }

        // ---------------- natural sort
        static void NaturalSort()
        {
            var names = new List<string> { "file10.txt", "file2.txt", "File1.txt", "file1a.txt", "a", "B", "img 9", "img 10", "img 100", "z", "Chapter 2 part 10", "Chapter 2 part 9", "x1y2", "x1y10" };
            names.Sort(Natural.Compare);
            var want = new[] { "a", "B", "Chapter 2 part 9", "Chapter 2 part 10", "File1.txt", "file1a.txt", "file2.txt", "file10.txt", "img 9", "img 10", "img 100", "x1y2", "x1y10", "z" };
            Ok(names.SequenceEqual(want), "natural order: " + string.Join(" | ", names));
            // against Windows' own StrCmpLogicalW (Explorer's sort) on random letter/digit/space names
            var rnd = new Random(42); int agree = 0, n = 4000; string alpha = "abcABC xyz0123456789";
            for (int i = 0; i < n; i++)
            {
                Func<string> mk = () => { var len = rnd.Next(1, 10); var cs = new char[len]; for (int k = 0; k < len; k++) cs[k] = alpha[rnd.Next(alpha.Length)]; cs[0] = 'a'; return new string(cs).Replace("0", "1"); };
                string a = mk(), b = mk();
                if (Math.Sign(Natural.Compare(a, b)) == Math.Sign(Native.StrCmpLogicalW(a, b)) || string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) agree++;
            }
            Ok(agree == n, "matches Explorer's StrCmpLogicalW on " + agree + " / " + n + " random letter / digit / space names");
            var list = Enumerable.Range(0, 100000).Select(i => "IMG_" + (i * 7919 % 100000) + ".jpg").ToList();
            var sw = Stopwatch.StartNew(); list.Sort(Natural.Compare); sw.Stop();
            Ok(list[0] == "IMG_0.jpg" && list[1] == "IMG_1.jpg" && list[99999] == "IMG_99999.jpg", "100,000 names sort naturally in " + Ms(sw.Elapsed.TotalMilliseconds));
            report.Add("Natural sort of 100,000 names: " + Ms(sw.Elapsed.TotalMilliseconds));
        }

        // ---------------- listing speed on a generated folder
        static string big;
        static void Listing()
        {
            big = Sub("big");
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < BigCount; i++) using (new FileStream(Path.Combine(big, "file " + i + (i % 3 == 0 ? ".txt" : i % 3 == 1 ? ".jpg" : ".log")), FileMode.CreateNew)) { }
            for (int i = 0; i < 50; i++) Directory.CreateDirectory(Path.Combine(big, "folder " + i));
            report.Add("Generated " + BigCount.ToString("N0") + " empty files + 50 folders in " + (sw.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s");

            // 1) the raw walker: first batch and everything
            var first = new List<double>(); var full = new List<double>();
            for (int run = 0; run < 9; run++)
            {
                double f = -1; int count = 0; var t = Stopwatch.StartNew();
                DirLister.List(big, CancellationToken.None, b => { if (f < 0) f = t.Elapsed.TotalMilliseconds; count += b.Count; }, 250, 15);
                t.Stop(); if (run >= 2) { first.Add(f); full.Add(t.Elapsed.TotalMilliseconds); }   // the first two warm the cache
                if (run == 0) Ok(count == BigCount + 50, "the walker lists every entry (" + count + ")");
            }
            report.Add("FindFirstFileEx walker, " + BigCount.ToString("N0") + " files (7 warm runs): first batch median " + Ms(Median(first)) + " / p95 " + Ms(P95(first)) + "; all entries median " + Ms(Median(full)) + " / p95 " + Ms(P95(full)));

            // 2) the model (walker thread + dispatcher + natural sort, folders first)
            var mFirst = new List<double>(); var mFull = new List<double>();
            for (int run = 0; run < 7; run++)
            {
                var m = new FolderModel(big, Dispatcher.CurrentDispatcher);
                m.Load(); WaitFor(() => !m.Loading, 60000);
                mFirst.Add(m.FirstBatchMs); mFull.Add(m.FullMs);
                if (run == 0) Ok(m.View.Count == BigCount + 50 && m.View.Items[0].IsDir && m.View.Items[0].Name == "folder 0" && m.View.Items[50].Name == "file 0.txt" && m.View.Items[51].Name == "file 1.jpg", "the model: everything, folders first, natural order");
                if (run == 0)
                {
                    var t = Stopwatch.StartNew(); m.SetSort("date", true); var dateMs = t.Elapsed.TotalMilliseconds;
                    t.Restart(); m.SetSort("size", false); var sizeMs = t.Elapsed.TotalMilliseconds;
                    t.Restart(); m.SetSort("name", false); var nameMs = t.Elapsed.TotalMilliseconds;
                    t.Restart(); m.Filter = "file 99"; var filtMs = t.Elapsed.TotalMilliseconds; int filtered = m.View.Count; m.Filter = "";
                    Ok(filtered > 0 && filtered < BigCount, "type-to-filter narrows the list (" + filtered + " match \"file 99\")");
                    report.Add("Re-sort " + BigCount.ToString("N0") + ": by date " + Ms(dateMs) + ", by size " + Ms(sizeMs) + ", by name " + Ms(nameMs) + "; filter " + Ms(filtMs));
                }
                m.Dispose();
            }
            report.Add("Folder model (list + sort, on the UI dispatcher): first rows median " + Ms(Median(mFirst)) + " / p95 " + Ms(P95(mFirst)) + "; full load median " + Ms(Median(mFull)) + " / p95 " + Ms(P95(mFull)));
            Ok(Median(mFirst) < 300, "first rows in under 300 ms (median " + Ms(Median(mFirst)) + ")");

            // 3) the real window (off screen): time to first painted rows, full load, and how long the UI thread is ever blocked
            var c = new Controller(false, new FakeFileOps());
            var ws = new WindowState { Left = -32000, Top = -32000, Width = 1280, Height = 800 };
            ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = null } } });
            var w = new MainWindow(c, ws) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000 };
            w.Show(); WaitFor(() => w.IsLoaded, 5000);
            var pane = w.Panes[0];
            var paint = new List<double>(); var loaded = new List<double>(); var stall = new List<double>();
            for (int run = 0; run < 7; run++)
            {
                pane.Navigate(null); WaitFor(() => pane.Active.Model == null, 2000); DoEvents();
                double maxGap = 0; var last = Stopwatch.StartNew();
                var tick = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(5) };
                tick.Tick += (s, e) => { maxGap = Math.Max(maxGap, last.Elapsed.TotalMilliseconds); last.Restart(); };
                var t = Stopwatch.StartNew(); tick.Start(); last.Restart();
                pane.Navigate(big);
                double painted = -1;
                WaitFor(() => { if (painted < 0 && pane.List.ItemContainerGenerator.ContainerFromIndex(0) != null) painted = t.Elapsed.TotalMilliseconds; return painted >= 0; }, 10000);
                WaitFor(() => pane.Active.Model != null && !pane.Active.Model.Loading && pane.List.Items.Count == BigCount + 50, 60000);
                var all = t.Elapsed.TotalMilliseconds;
                tick.Stop();
                if (run >= 1) { paint.Add(painted); loaded.Add(all); stall.Add(maxGap); }
            }
            Ok(pane.List.Items.Count == BigCount + 50, "the window shows all " + (BigCount + 50).ToString("N0") + " entries");
            // scrolling to the end only builds the rows on screen
            var t2 = Stopwatch.StartNew(); pane.List.ScrollIntoView(pane.List.Items[pane.List.Items.Count - 1]); WaitFor(() => pane.List.ItemContainerGenerator.ContainerFromIndex(pane.List.Items.Count - 1) != null, 5000); var endMs = t2.Elapsed.TotalMilliseconds;
            int realized = 0; for (int i = 0; i < pane.List.Items.Count; i += 1) if (pane.List.ItemContainerGenerator.ContainerFromIndex(i) != null) realized++;
            Ok(realized < 200, "virtualized: only " + realized + " rows exist for " + pane.List.Items.Count.ToString("N0") + " entries");
            report.Add("Window, " + BigCount.ToString("N0") + "-file folder (6 runs): first painted rows median " + Ms(Median(paint)) + " / p95 " + Ms(P95(paint)) + "; fully loaded median " + Ms(Median(loaded)) + " / p95 " + Ms(P95(loaded)) + "; longest UI-thread stall median " + Ms(Median(stall)) + " / p95 " + Ms(P95(stall)) + "; jump to the last row " + Ms(endMs));
            Ok(Median(paint) < 500, "first rows painted in under 500 ms (median " + Ms(Median(paint)) + ")");
            // icons view on the same folder (thumbnail requests only for tiles on screen)
            pane.SetView("icons"); WaitFor(() => pane.List.ItemContainerGenerator.ContainerFromIndex(0) != null, 5000);
            int tiles = 0; for (int i = 0; i < 400; i++) if (pane.List.ItemContainerGenerator.ContainerFromIndex(i) != null) tiles++;
            Ok(tiles > 0 && tiles < 300, "icons view is virtualized too (" + tiles + " tiles exist)");
            pane.SetView("details");
            // real icons (SHGetFileInfo) and real thumbnails (IShellItemImageFactory) for generated pictures, off the UI thread
            var pics = Sub("pics");
            for (int i = 0; i < 6; i++)
            {
                var bmp = Snaps.Picture(i, 320, 240); var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using (var fs = File.Create(Path.Combine(pics, "picture " + (i + 1) + ".png"))) enc.Save(fs);
            }
            Touch(pics, "notes.txt", 10); Directory.CreateDirectory(Path.Combine(pics, "a folder"));
            pane.Navigate(pics); WaitFor(() => pane.Active.Model != null && !pane.Active.Model.Loading, 5000);
            var iconsT = Stopwatch.StartNew();
            Ok(WaitFor(() => pane.Active.Model.View.Items.All(x => x.HasIcon), 10000), "real Windows icons for every row (" + iconsT.ElapsedMilliseconds + " ms)");
            pane.SetView("icons"); var thumbsT = Stopwatch.StartNew();
            Ok(WaitFor(() => pane.Active.Model.View.Items.Where(x => x.Ext == ".png").All(x => x.HasThumb), 20000), "real thumbnails for the 6 pictures through IShellItemImageFactory (" + thumbsT.ElapsedMilliseconds + " ms)");
            var shot = Environment.GetEnvironmentVariable("HALLOW_FILES_SHOT");
            if (!string.IsNullOrEmpty(shot))
            {
                foreach (var v in new[] { "icons", "details" })
                {
                    pane.SetView(v); DoEvents(); Thread.Sleep(300); DoEvents();
                    var root = (FrameworkElement)w.Content;
                    var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); rtb.Render(root);
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                    Directory.CreateDirectory(shot); using (var fs = File.Create(Path.Combine(shot, "real-shell-" + v + ".png"))) enc.Save(fs);
                }
            }
            pane.SetView("details");
            pane.Navigate(null); DoEvents();
            w.ClosingForQuit = true; w.Close(); DoEvents();
        }

        // ---------------- live updates
        static void Watcher()
        {
            var d = Sub("watch");
            for (int i = 0; i < 5; i++) Touch(d, "w" + i + ".txt", 10);
            var m = new FolderModel(d, Dispatcher.CurrentDispatcher); m.Load(); WaitFor(() => !m.Loading, 5000);
            Ok(m.View.Count == 5, "watch folder lists 5");
            Touch(d, "new 2.txt", 1);
            Ok(WaitFor(() => m.Find("new 2.txt") != null && m.View.Items.Any(e => e.Name == "new 2.txt"), 3000), "a new file shows up (watcher)");
            var idx = m.View.Items.FindIndex(e => e.Name == "new 2.txt");
            Ok(idx >= 0 && m.View.Items.Select(e => e.Name).SequenceEqual(m.View.Items.Select(e => e.Name).OrderBy(x => x, Comparer<string>.Create(Natural.Compare))), "inserted in sorted place");
            File.Delete(Path.Combine(d, "w0.txt"));
            Ok(WaitFor(() => m.Find("w0.txt") == null && m.View.Count == 5, 3000), "a deleted file goes away");
            File.Move(Path.Combine(d, "w1.txt"), Path.Combine(d, "renamed.txt"));
            Ok(WaitFor(() => m.Find("w1.txt") == null && m.Find("renamed.txt") != null, 3000), "a rename shows the new name");
            File.WriteAllBytes(Path.Combine(d, "w2.txt"), new byte[12345]);
            Ok(WaitFor(() => m.Find("w2.txt") != null && m.Find("w2.txt").Size == 12345, 3000), "a size change updates the row");
            var burst = Stopwatch.StartNew();
            for (int i = 0; i < 1000; i++) Touch(d, "burst " + i + ".tmp", 0);
            Ok(WaitFor(() => m.View.Count == 1005, 10000), "1,000 new files in a burst all arrive (" + m.View.Count + " rows, " + burst.ElapsedMilliseconds + " ms)");
            m.Dispose();
        }

        // ---------------- tabs and the session
        static void TabsAndSession()
        {
            var c = new Controller(false, new FakeFileOps());
            var a = Sub("tabs a"); var b = Sub("tabs b"); var cc = Sub("tabs c");
            var ws = new WindowState { Left = -32000, Top = -32000 }; ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = a } } });
            var w = new MainWindow(c, ws) { ShowActivated = false, ShowInTaskbar = false };
            var p = w.Panes[0];
            p.NewTab(b, true); p.NewTab(cc, true);
            Ok(p.Tabs.Count == 3 && p.Active.Loc.Path == cc, "Ctrl+T: three tabs, the new one active");
            p.MoveTab(p.Tabs[2], 0);
            Ok(p.Tabs[0].Loc.Path == cc && p.Tabs[1].Loc.Path == a, "drag to reorder: the last tab moved to the front");
            p.CloseTab(p.Tabs[1]);
            Ok(p.Tabs.Count == 2 && !p.Tabs.Any(t => t.Loc.Path == a), "Ctrl+W closes a tab");
            c.ReopenTab(p);
            Ok(p.Tabs.Count == 3 && p.Tabs.Any(t => t.Loc.Path == a), "Ctrl+Shift+T reopens it");
            p.Tabs[0].View = "icons"; p.Tabs[0].Sort = "date"; p.Tabs[0].Desc = true;
            w.ToggleDual();
            Ok(w.Dual && w.Panes.Count == 2, "F4: dual pane on");
            w.Panes[1].Navigate(b);
            var st = new SessionData { Windows = new List<WindowState> { w.State() } };
            Ok(st.Save() && File.Exists(Paths.Session), "session.json written");
            var back = SessionData.Load();
            var w2 = new MainWindow(c, back.Windows[0]) { ShowActivated = false, ShowInTaskbar = false };
            var paths = w2.Panes[0].Tabs.Select(t => t.Loc.Path).ToList();
            Ok(paths.SequenceEqual(p.Tabs.Select(t => t.Loc.Path)) && w2.Dual && w2.Panes[1].Active.Loc.Path == b, "restore last session: same tabs, same order, dual pane and its folder");
            Ok(w2.Panes[0].Tabs[0].View == "icons" && w2.Panes[0].Tabs[0].Sort == "date" && w2.Panes[0].Tabs[0].Desc, "each tab keeps its view and sort");
            var json = File.ReadAllText(Paths.Session);
            Ok(!json.Contains("\"Query\""), "searches aren't saved in the session");
            foreach (var x in new[] { w, w2 }) { x.ClosingForQuit = true; x.Close(); }
        }

        // ---------------- IFileOperation inside the test folder (FOF_NO_UI)
        static void FileOperations()
        {
            var ops = new Operations(new ShellFileOps(), Dispatcher.CurrentDispatcher);
            var src = Sub("ops src"); var dst = Sub("ops dst");
            var f1 = Touch(src, "one.txt", 100); var f2 = Touch(src, "two.bin", 2000); var sub = Path.Combine(src, "folder"); Directory.CreateDirectory(sub); Touch(sub, "inner.txt", 5);
            var r = RunOp(ops, new List<OpRequest> { new OpRequest { Kind = OpKind.Copy, Sources = new List<string> { f1, f2, sub }, DestFolder = dst } });
            Ok(r != null && r.Ok && File.Exists(Path.Combine(dst, "one.txt")) && File.Exists(Path.Combine(dst, "two.bin")) && File.Exists(Path.Combine(dst, "folder", "inner.txt")) && File.Exists(f1), "copy through IFileOperation (files and a folder)");
            Ok(r != null && r.Done.Count == 3, "the progress sink reports the 3 top-level items (not the files inside the folder): " + (r == null ? 0 : r.Done.Count));
            r = RunOp(ops, new List<OpRequest> { new OpRequest { Kind = OpKind.Copy, Sources = new List<string> { f1 }, DestFolder = src } });
            Ok(r != null && r.Ok && Directory.GetFiles(src).Length == 3, "copying into the same folder makes a copy next to it (rename on collision)");
            var copyName = Directory.GetFiles(src).Select(Path.GetFileName).First(n => n != "one.txt" && n != "two.bin");
            r = RunOp(ops, new List<OpRequest> { new OpRequest { Kind = OpKind.Rename, Sources = new List<string> { Path.Combine(src, copyName) }, NewNames = new List<string> { "three.txt" } } });
            Ok(r != null && r.Ok && File.Exists(Path.Combine(src, "three.txt")), "rename through IFileOperation");
            r = RunOp(ops, new List<OpRequest> { new OpRequest { Kind = OpKind.NewFolder, DestFolder = src, NewNames = new List<string> { "New folder" } } });
            Ok(r != null && r.Ok && Directory.Exists(Path.Combine(src, "New folder")), "new folder through IFileOperation");
            r = RunOp(ops, new List<OpRequest> { new OpRequest { Kind = OpKind.DeletePermanently, Sources = new List<string> { Path.Combine(src, "three.txt") } } });
            Ok(r != null && r.Ok && !File.Exists(Path.Combine(src, "three.txt")), "permanent delete (test folder only, no Recycle Bin)");
            int undoBefore = ops.Undo.Count;
            Ok(undoBefore >= 1 && ops.UndoLabel.StartsWith("Undo rename"), "the rename is on the undo stack (" + ops.UndoLabel + ")");
            var progress = new Operation();
            var big = Touch(src, "big.bin", 8 * 1024 * 1024);
            var res = new ShellFileOps().Run(new OpRequest { Kind = OpKind.Copy, Sources = new List<string> { big }, DestFolder = dst, NoUi = true }, progress);
            Ok(res.Ok && progress.Total > 0 && progress.Done == progress.Total && progress.ItemsDone == 1, "progress for the Hallow panel (" + progress.Done + " / " + progress.Total + ")");
            // the Delete key and Shift+Delete, through a fake engine (the real Recycle Bin is never used by tests)
            var fake = new FakeFileOps(); var c = new Controller(false, fake);
            var ws = new WindowState(); ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = src } } });
            var w = new MainWindow(c, ws) { ShowActivated = false, ShowInTaskbar = false };
            var m = w.Panes[0].Active.Model; WaitFor(() => !m.Loading, 5000);
            w.Panes[0].List.SelectedItems.Add(m.View.Items.First(e => e.Name == "one.txt"));
            w.Delete(false); WaitFor(() => fake.Requests.Count == 1, 3000);
            w.Delete(true); WaitFor(() => fake.Requests.Count == 2, 3000);
            Ok(fake.Requests.Count == 2 && fake.Requests[0].Kind == OpKind.Recycle && fake.Requests[1].Kind == OpKind.DeletePermanently, "Delete = Recycle Bin, Shift+Delete = permanently (asked of Windows)");
            w.ClosingForQuit = true; w.Close();
        }

        // ---------------- dual pane: F5 copies, F6 moves to the other pane, Ctrl+Z puts a move back
        static void DualPane()
        {
            var left = Sub("dual left"); var right = Sub("dual right");
            Touch(left, "alpha.txt", 10); Touch(left, "beta.txt", 20); Touch(left, "gamma.txt", 30);
            var c = new Controller(false, null);
            var ws = new WindowState { Dual = true }; ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = left } } }); ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = right } } });
            var w = new MainWindow(c, ws) { ShowActivated = false, ShowInTaskbar = false };
            var lp = w.Panes[0]; WaitFor(() => !lp.Active.Model.Loading, 5000);
            w.Activate(lp);
            lp.List.SelectedItems.Add(lp.Active.Model.View.Items.First(e => e.Name == "alpha.txt"));
            lp.List.SelectedItems.Add(lp.Active.Model.View.Items.First(e => e.Name == "beta.txt"));
            w.ToOtherPane(false);
            Ok(WaitFor(() => c.Ops.RunningCount == 0 && File.Exists(Path.Combine(right, "alpha.txt")) && File.Exists(Path.Combine(right, "beta.txt")), 15000) && File.Exists(Path.Combine(left, "alpha.txt")), "F5 copies the selection to the other pane");
            Ok(WaitFor(() => w.Panes[1].Active.Model.Find("beta.txt") != null, 3000), "the other pane shows the copies (watcher)");
            lp.List.SelectedItems.Clear(); WaitFor(() => lp.Active.Model.Find("gamma.txt") != null, 2000);
            lp.List.SelectedItems.Add(lp.Active.Model.View.Items.First(e => e.Name == "gamma.txt"));
            w.ToOtherPane(true);
            Ok(WaitFor(() => c.Ops.RunningCount == 0 && File.Exists(Path.Combine(right, "gamma.txt")) && !File.Exists(Path.Combine(left, "gamma.txt")), 15000), "F6 moves it");
            Ok(c.Ops.UndoLabel != null && c.Ops.UndoLabel.StartsWith("Undo move"), "the move can be undone (" + c.Ops.UndoLabel + ")");
            w.Undo();
            Ok(WaitFor(() => c.Ops.RunningCount == 0 && File.Exists(Path.Combine(left, "gamma.txt")) && !File.Exists(Path.Combine(right, "gamma.txt")), 15000), "Ctrl+Z moves it back");
            w.ClosingForQuit = true; w.Close();
        }

        // ---------------- bulk rename: preview, apply (with a swap), undo
        static void BulkRenames()
        {
            Func<string, bool, FileEntry> e = (n, dir) => new FileEntry(@"C:\x", n, dir ? Native.AttrDirectory : 0, 1, 1);
            var items = new List<FileEntry> { e("IMG_001.jpg", false), e("IMG_002.jpg", false), e("notes.TXT", false), e("Folder.v2", true) };
            var rows = BulkRename.Preview(items, new RenameRule { Find = "IMG_", Replace = "Trip " }, null);
            Ok(rows[0].New == "Trip 001.jpg" && rows[2].New == "notes.TXT" && !rows[2].Changes && rows[0].Status == "OK", "find / replace (extension kept, unchanged rows say so)");
            rows = BulkRename.Preview(items, new RenameRule { Find = @"IMG_(\d+)", Replace = "photo-$1", Regex = true }, null);
            Ok(rows[1].New == "photo-002.jpg", "regex with a group");
            rows = BulkRename.Preview(items, new RenameRule { Find = "(", Regex = true }, null);
            Ok(rows.All(r => r.Bad && r.Status.StartsWith("Find:")), "a broken regex marks every row and blocks Apply");
            rows = BulkRename.Preview(items, new RenameRule { Number = true, Template = "Lisbon {n}", Start = 1, Step = 1, Digits = 3 }, null);
            Ok(rows[0].New == "Lisbon 001.jpg" && rows[1].New == "Lisbon 002.jpg" && rows[3].New == "Lisbon 004", "numbering with padding (folders keep no extension)");
            rows = BulkRename.Preview(items, new RenameRule { Case = 1 }, null);
            Ok(rows[2].New == "notes.txt" && rows[0].New == "img_001.jpg", "lower case (the extension too)");
            rows = BulkRename.Preview(items, new RenameRule { Case = 3 }, null);
            Ok(rows[2].New == "Notes.TXT", "Title Case keeps the extension");
            rows = BulkRename.Preview(items, new RenameRule { Find = "IMG_00", Replace = "x" }, (f, n) => n == "x1.jpg");
            Ok(rows[0].Bad && rows[0].Status.Contains("already there") && !rows[1].Bad, "a name that's taken on disk is flagged");
            rows = BulkRename.Preview(items, new RenameRule { Find = @"\d", Replace = "", Regex = true }, null);
            Ok(rows[0].Bad && rows[1].Bad && rows[0].Status.StartsWith("Same new name"), "two rows ending up with the same name are flagged");
            rows = BulkRename.Preview(items, new RenameRule { Find = "IMG", Replace = "a:b" }, null);
            Ok(rows[0].Bad && rows[0].Status.Contains("character"), "invalid characters are flagged");
            Ok(BulkRename.Invalid("CON.txt") != null && BulkRename.Invalid("name.") != null && BulkRename.Invalid("ok name.txt") == null, "reserved names and trailing dots are refused");

            // for real in the test folder: a swap (a <-> b) and a shift, then undo
            var d = Sub("bulk");
            Touch(d, "a.txt", 1); Touch(d, "b.txt", 2); Touch(d, "c.txt", 3);
            var ops = new Operations(new ShellFileOps(), Dispatcher.CurrentDispatcher);
            var plan = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(Path.Combine(d, "a.txt"), "b.txt"), new KeyValuePair<string, string>(Path.Combine(d, "b.txt"), "a.txt"), new KeyValuePair<string, string>(Path.Combine(d, "c.txt"), "C renamed.txt") };
            var steps = BulkRename.Steps(plan, IntPtr.Zero, true);
            Ok(steps.Count == 2, "a swap goes through temporary names (two steps)");
            var res = RunOp(ops, steps);
            Ok(res != null && res.Ok && new FileInfo(Path.Combine(d, "b.txt")).Length == 1 && new FileInfo(Path.Combine(d, "a.txt")).Length == 2 && File.Exists(Path.Combine(d, "C renamed.txt")), "applied with IFileOperation: a and b swapped, c renamed");
            Ok(Directory.GetFiles(d).Length == 3 && !Directory.GetFiles(d).Any(f => Path.GetFileName(f).StartsWith("~hallow")), "no temporary names left behind");
            Ok(ops.UndoLabel == "Undo rename of 3 items", "undo step: " + ops.UndoLabel);
            OpResult u = null; ops.UndoLast(x => u = x); WaitFor(() => u != null, 15000);
            Ok(u != null && u.Ok && new FileInfo(Path.Combine(d, "a.txt")).Length == 1 && new FileInfo(Path.Combine(d, "b.txt")).Length == 2 && File.Exists(Path.Combine(d, "c.txt")), "undo puts every name back");
            // the dialog builds its preview from the same rules
            var c = new Controller(false, new FakeFileOps());
            var dlg = new BulkRenameWindow(c, items, null); dlg.Preset("IMG_", "Trip ", false, "{name} {n}");
            Ok(dlg.Rows.Count == 4 && dlg.Rows[0].New == "Trip 001.jpg", "the dialog's preview"); dlg.Close();
        }

        // ---------------- folder sizes + cancel
        static void FolderSizes()
        {
            var d = Sub("sizes"); Touch(d, "a", 1000); var s1 = Path.Combine(d, "s1"); Directory.CreateDirectory(s1); Touch(s1, "b", 2000); var s2 = Path.Combine(s1, "s2"); Directory.CreateDirectory(s2); Touch(s2, "c", 3000);
            var r = FolderSizer.Compute(d, CancellationToken.None, null);
            Ok(r.Bytes == 6000 && r.Files == 3 && r.Folders == 2 && !r.Cancelled, "folder size: 6,000 bytes in 3 files, 2 folders");
            var cts = new CancellationTokenSource(); cts.Cancel();
            var t = Stopwatch.StartNew(); r = FolderSizer.Compute(Dir, cts.Token, null);
            Ok(r.Cancelled && t.ElapsedMilliseconds < 200, "cancel stops at once (" + t.ElapsedMilliseconds + " ms)");
            cts = new CancellationTokenSource(); var bytesSeen = 0L;
            // 1.3: a fast walk can finish before the cancel - that isn't a failure; a walk still running when cancelled must stop
            var th = new Thread(() => { r = FolderSizer.Compute(Dir, cts.Token, b => bytesSeen = b); }); th.Start(); Thread.Sleep(5);
            bool runningAtCancel = th.IsAlive; cts.Cancel(); th.Join(5000);
            Ok(!th.IsAlive && (r.Cancelled || !runningAtCancel), "cancel in the middle of a walk (" + (runningAtCancel ? "was running, stopped" : "had already finished") + ")");
            // the Size column job on a model
            var m = new FolderModel(Dir, Dispatcher.CurrentDispatcher); m.Load(); WaitFor(() => !m.Loading, 5000);
            var job = new SizeColumnJob(); bool done = false; job.Finished += () => done = true; job.Start(m, Dispatcher.CurrentDispatcher);
            Ok(WaitFor(() => done, 60000) && m.Find("sizes").FolderSize == 6000, "the Size column fills in folder sizes (sizes = 6,000 bytes)");
            var job2 = new SizeColumnJob(); bool done2 = false; job2.Finished += () => done2 = true;
            foreach (var e in m.All) if (e.IsDir) e.FolderSize = -1;
            job2.Start(m, Dispatcher.CurrentDispatcher); job2.Cancel();
            Ok(WaitFor(() => done2, 10000) && m.All.Where(e => e.IsDir).Any(e => e.FolderSize == -1), "the Size column can be cancelled (unfinished folders go back to blank)");
            // the space view's shares
            var tab = new Tab { Model = m }; m.SpaceMode = true; m.SetSort("size", true); Pane.ComputeShares(tab);
            Ok(Math.Abs(m.View.Items.Sum(e => e.Share) - 1.0) < 0.001 && m.View.Items[0].SortSize >= m.View.Items[m.View.Count - 1].SortSize, "\"What's using space\": shares add up to 100%, biggest first");
            m.Dispose();
        }

        // ---------------- Hallow Find's index, read only
        static void FindIndexReader()
        {
            var proj = Sub("proj"); var docs = Path.Combine(proj, "docs"); Directory.CreateDirectory(docs);
            Touch(proj, "report final.txt", 10); Touch(docs, "Report 2026.pdf", 20); Touch(docs, "notes.md", 5); Touch(proj, "other.txt", 1);
            var ixPath = Paths.FindIndex; Directory.CreateDirectory(Path.GetDirectoryName(ixPath));
            var how = WriteIndex(ixPath, proj, docs);
            var ix = FindIndex.Load(ixPath);
            Ok(ix != null && ix.Count == 7, "index.bin (" + how + ") read back: " + (ix == null ? -1 : ix.Count) + " entries");
            Ok(ix != null && ix.Find(docs) >= 0 && ix.Find(Path.Combine(Dir, "nope")) < 0, "folders are found in the index; missing ones aren't");
            var m = new FolderModel(proj, Dispatcher.CurrentDispatcher) { IsSearch = true };
            Searcher.Start(m, proj, "report", Dispatcher.CurrentDispatcher, true);
            WaitFor(() => !m.Loading, 10000);
            var names = m.View.Items.Select(e => e.Name).OrderBy(x => x).ToList();
            Ok(m.SearchVia == "index" && names.SequenceEqual(new[] { "Report 2026.pdf", "report final.txt" }), "search uses the index: " + string.Join(", ", names) + " (via " + m.SearchVia + ")");
            Ok(!names.Contains("stale report.txt"), "an index entry that's no longer on disk is dropped");
            Ok(m.View.Items.First(e => e.Name == "Report 2026.pdf").RelFolder == "docs", "results say which folder they're in");
            var m2 = new FolderModel(proj, Dispatcher.CurrentDispatcher) { IsSearch = true };
            Searcher.Start(m2, proj, "report", Dispatcher.CurrentDispatcher, false);
            WaitFor(() => !m2.Loading, 10000);
            Ok(m2.SearchVia == "walk" && m2.View.Count == 2, "without the index the folders are walked (same 2 results)");
            var m3 = new FolderModel(proj, Dispatcher.CurrentDispatcher) { IsSearch = true };
            Searcher.Start(m3, proj, "*.md", Dispatcher.CurrentDispatcher, true); WaitFor(() => !m3.Loading, 10000);
            Ok(m3.View.Count == 1 && m3.View.Items[0].Name == "notes.md", "wildcards work");
            File.Delete(ixPath);
        }
        // proj, docs inside it; entries: root(proj) docs, report final.txt, other.txt, stale report.txt(not on disk), Report 2026.pdf, notes.md
        static string WriteIndex(string path, string proj, string docs)
        {
#if FIND_WRITER
            var ix = new HallowFind.FileIndex();
            int root = ix.AddRoot(proj);
            int d = ix.Add(root, "docs", 0x10, 0, 100);
            ix.Add(root, "report final.txt", 0x20, 10, 100); ix.Add(root, "other.txt", 0x20, 1, 100); ix.Add(root, "stale report.txt", 0x20, 1, 100);
            ix.Add(d, "Report 2026.pdf", 0x20, 20, 100); ix.Add(d, "notes.md", 0x20, 5, 100);
            ix.BuiltUtc = DateTime.UtcNow; ix.Save(path);
            return "written by Hallow Find's own FileIndex.Save";
#else
            var names = new[] { proj.TrimEnd('\\'), "docs", "report final.txt", "other.txt", "stale report.txt", "Report 2026.pdf", "notes.md" };
            var parent = new[] { -1, 0, 0, 0, 0, 1, 1 }; var flags = new byte[] { 1 | 32, 1, 0, 0, 0, 0, 0 };
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(0x58494648); w.Write(1); w.Write(DateTime.UtcNow.Ticks); w.Write(0.1); w.Write(1); w.Write(proj.TrimEnd('\\')); w.Write(names.Length);
                foreach (var p in parent) w.Write(p); foreach (var f in flags) w.Write(f); foreach (var n in names) w.Write(10L); foreach (var n in names) w.Write(100);
                foreach (var n in names) w.Write((ushort)n.Length); w.Write((long)names.Sum(n => n.Length)); foreach (var n in names) foreach (var ch in n) w.Write((ushort)ch); w.Write(0x58494648);
            }
            return "format written by the test (HallowFind src not found)";
#endif
        }

        // ---------------- the real shell context menu (built, never invoked)
        static void ContextMenu()
        {
            var d = Sub("menu"); var f = Touch(d, "menu test.txt", 10);
            int n = ShellMenu.CountItems(d, new List<string> { f });
            Ok(n > 3, "the shell builds its context menu for a test file (" + n + " entries, none invoked)");
            int n2 = ShellMenu.CountItems(d, new List<string> { f, Touch(d, "second.txt", 1) });
            Ok(n2 > 3, "and for two files (" + n2 + " entries)");
            int nb = ShellMenu.CountItems(d, null);
            report.Add("Shell menu entries: one file " + n + ", two files " + n2 + ", folder background " + nb);
            Ok(nb != 0, "the folder background menu builds (" + nb + " entries; -1 = not offered here)");
        }

        // ---------------- "Open folders with Hallow Files" on a FAKE registry
        static void DefaultFm()
        {
            var reg = new FakeRegistry(null);
            const string C = DefaultFileManager.Classes;
            reg.Set(C + @"\Directory\shell", "", "none");                       // what Windows-like data might hold
            reg.Set(C + @"\Drive\shell\open\command", "", "someother.exe \"%1\"");
            var backup = new Dictionary<string, string>(); var created = new List<string>();
            var exe = @"C:\Users\you\AppData\Local\Programs\Hallow Files\HallowFiles.exe";
            var fm = new DefaultFileManager(reg, exe, backup, created);
            Ok(!fm.IsOn, "off at first");
            fm.TurnOn(true);
            Ok(fm.IsOn && fm.WinEOn, "on: folders and Win+E point at Hallow Files");
            Ok(reg.Get(C + @"\Directory\shell\open\command", "") == "\"" + exe + "\" \"%1\"" && reg.Get(C + @"\Directory\shell\open\command", "DelegateExecute") == "" && reg.Get(C + @"\Directory\shell", "") == "open", "Directory: open verb with our command, DelegateExecute blanked");
            Ok(reg.Get(C + @"\Drive\shell\open\command", "") == "\"" + exe + "\" \"%1\"", "Drive roots too");
            Ok(!reg.Keys.Keys.Any(k => k.StartsWith(C + @"\Folder", StringComparison.OrdinalIgnoreCase)), "Folder\\shell is never touched (virtual folders stay with Explorer)");
            Ok(reg.Keys.Keys.All(k => k.StartsWith(@"Software\Classes", StringComparison.OrdinalIgnoreCase) || @"Software\Classes".StartsWith(k, StringComparison.OrdinalIgnoreCase)), "only keys under HKCU\\Software\\Classes");
            fm.TurnOn(true);
            Ok(backup[C + @"\Directory\shell|"] == "none", "pressing it twice keeps the original backup");
            fm.TurnOff();
            Ok(!fm.IsOn && !fm.WinEOn, "Undo: Explorer again");
            Ok(reg.Get(C + @"\Directory\shell", "") == "none" && reg.Get(C + @"\Drive\shell\open\command", "") == "someother.exe \"%1\"", "Undo restores exactly what was there");
            Ok(reg.Get(C + @"\Directory\shell\open\command", "DelegateExecute") == null && !reg.KeyExists(DefaultFileManager.WinE) && !reg.KeyExists(C + @"\CLSID"), "values and keys Hallow Files created are gone");
            Ok(backup.Count == 0 && created.Count == 0, "nothing left in the backup");
            // the settings page in test mode uses the fake registry file in the test folder
            var c = new Controller(false, new FakeFileOps());
            Ok(c.SetDefaultFm(true, false) == null && c.Fm().IsOn && File.Exists(Path.Combine(Dir, "fake-registry.json")), "Settings button in test mode writes the fake registry file only");
            Ok(c.SetDefaultFm(false, false) == null && !c.Fm().IsOn, "and its Undo");
            // what the uninstaller runs (HallowFiles.exe --undo-default-fm), here on the fake registry of the test folder
            var exePath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(Run).Assembly.Location), "..", "HallowFiles.exe"));
            if (File.Exists(exePath))
            {
                c.SetDefaultFm(true, true);
                var pr = Process.Start(new ProcessStartInfo(exePath, "--undo-default-fm") { UseShellExecute = false, CreateNoWindow = true }); pr.WaitForExit(15000);
                var after = new FakeRegistry(Path.Combine(Dir, "fake-registry.json"));
                Ok(pr.ExitCode == 0 && after.Get(DefaultFileManager.Classes + @"\Directory\shell\open\command", "") == null && after.Get(DefaultFileManager.WinE, "") == null, "the uninstaller's --undo-default-fm restores Explorer (fake registry)");
            }
        }

        static void DragRules()
        {
            var files = new[] { @"C:\a\x.txt", @"C:\a\y.txt" };
            Ok(Drag.Decide(files, @"C:\b", false, false) == DragDropEffects.Move, "same drive: move");
            Ok(Drag.Decide(files, @"D:\b", false, false) == DragDropEffects.Copy, "another drive: copy");
            Ok(Drag.Decide(files, @"C:\b", true, false) == DragDropEffects.Copy && Drag.Decide(files, @"D:\b", false, true) == DragDropEffects.Move, "Ctrl copies, Shift moves");
            Ok(Drag.Decide(files, @"C:\a", false, false) == DragDropEffects.None, "into the folder it's already in: nothing");
            Ok(Drag.Decide(new[] { @"C:\a" }, @"C:\a\sub", false, false) == DragDropEffects.None, "a folder into itself: refused");
        }

        static void PreviewBits()
        {
            Ok(!PreviewPane.LooksBinary(System.Text.Encoding.UTF8.GetBytes("hello\r\nworld\t!"), 14), "text is text");
            Ok(PreviewPane.LooksBinary(new byte[] { 0x4D, 0x5A, 0x90, 0, 3, 0 }, 6), "an exe is binary");
            Ok(PreviewHandlerHost.HandlerFor(".nonexistent-ext") == Guid.Empty, "no preview handler for an unknown type");
            report.Add("Preview handlers registered here: .pdf " + (PreviewHandlerHost.HandlerFor(".pdf") != Guid.Empty) + ", .docx " + (PreviewHandlerHost.HandlerFor(".docx") != Guid.Empty) + ", .txt " + (PreviewHandlerHost.HandlerFor(".txt") != Guid.Empty));
        }

        // ---------------- the family pipe and status.json: counts only
        static void PipeAndStatus()
        {
            var c = new Controller(false, new FakeFileOps());
            Family.Stopping = false;
            Family.Serve("Files", c.Command);
            Ok(Family.PipeName("Files").Contains(".test"), "test mode has its own pipe name");
            string ping = null, status = null, menu = null, bad = null;
            var t = new Thread(() => { Thread.Sleep(200); ping = Family.Send("Files", "ping", 5000); status = Family.Send("Files", "status", 5000); menu = Family.Send("Files", "menu", 5000); bad = Family.Send("Files", "nonsense", 5000); });
            t.Start(); WaitFor(() => !t.IsAlive, 20000);
            Ok(ping != null && ping.StartsWith("ok ") && ping.Contains("\"app\":\"Files\""), "ping: " + ping);
            Ok(status != null && status.Contains("\"windows\":") && status.Contains("\"operationsRunning\":") && status.Contains("\"defaultFileManager\":"), "status answers counts");
            Ok(menu != null && menu.Contains("\"new-window\""), "menu for Hallow Hub");
            Ok(bad == "error unknown command", "unknown commands are refused");
            c.WriteStatusNow();
            var f = Path.Combine(Dir, "status.json"); var json = File.Exists(f) ? File.ReadAllText(f) : "";
            Ok(json.Length > 0 && !json.Contains(":\\\\") && !json.Contains(":\\") && !json.Contains(Path.GetFileName(Dir)) && !json.Contains("\\\\"), "status.json has no path or file name: " + json);
            Ok(status != null && !status.Contains(":\\\\") && !status.Contains(Path.GetFileName(Dir)), "neither does the pipe's status");
            Family.Stopping = true;
        }

        // ---------------- clean up: file by file, then the folders deepest first (never a recursive delete)
        static void Cleanup()
        {
            try
            {
                var root = Path.GetFullPath(Dir);
                if (!root.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(root).StartsWith("HallowFilesTest")) { Console.WriteLine("cleanup skipped: unexpected folder"); return; }
                var dirs = new List<string>(); var stack = new Stack<string>(); stack.Push(root);
                while (stack.Count > 0) { var d = stack.Pop(); dirs.Add(d); foreach (var s in Directory.GetDirectories(d)) stack.Push(s); }
                int files = 0;
                foreach (var d in dirs) foreach (var f in Directory.GetFiles(d)) { try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); files++; } catch { } }
                foreach (var d in dirs.OrderByDescending(x => x.Length)) { try { Directory.Delete(d, false); } catch { } }
                Console.WriteLine("cleanup: " + files + " test files deleted one by one, " + dirs.Count + " test folders removed" + (Directory.Exists(root) ? " (some left - in use)" : ""));
            }
            catch (Exception e) { Console.WriteLine("cleanup: " + e.Message); }
        }
    }
}
