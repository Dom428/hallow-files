// Hallow Files 1.3 tests (same strict rules as FilesTests.cs): phones through a FAKE device layer (browse, thumbnails, copy off with
// name clashes - nothing real is ever opened), the command palette's ranking and running, the 7-Zip listing parser (and a real
// 7z.exe run only when 7-Zip is installed, on an archive made here), duplicates (grouping, quick + full hashing, hard links, keep
// rules, pausing, and deleting through a FAKE Recycle Bin), the media preview (muted, never playing by itself), workspaces (save,
// settings.json, restore), the git porcelain parser and a real repository made inside the test folder (git status only reads).
//   tests\FilesTests.exe --probe-mtp    one READ-ONLY look at the real connected devices: counts and kinds only, no names
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static string W13(string rel) { var p = Path.Combine(Dir, "v13", rel); Directory.CreateDirectory(p); return p; }
        static void New13()
        {
            try { Phones(); } finally { MtpBrowse.Source = new FakePortableSource(); }
            Palette13();
            SevenZipParts();
            Duplicates();
            MediaPreviewState();
            Workspaces13();
            GitColumn();
        }

        // ---------------- phones and cameras (a fake device tree)
        static FakePortableSource FakePhone(out byte[] photo, out byte[] video, out byte[] thumb)
        {
            var f = new FakePortableSource();
            var t0 = new DateTime(2026, 11, 20, 9, 30, 0, DateTimeKind.Utc);
            var phone = f.AddDevice("usb#vid_18d1&pid_4ee1#fake", "Pixel 8", "phone");
            var st = f.AddStorage(phone, "Internal shared storage");
            var dcim = f.Add(st, "DCIM", true, null, t0); var cam = f.Add(dcim, "Camera", true, null, t0);
            photo = new byte[150000]; new Random(5).NextBytes(photo); video = new byte[400000]; new Random(6).NextBytes(video);
            var p1 = f.Add(cam, "IMG_0001.jpg", false, photo, t0.AddDays(1));
            thumb = Png(Snaps.Picture(1, 96, 72)); p1.Thumb = thumb;
            f.Add(cam, "VID_0002.mp4", false, video, t0.AddDays(2));
            f.Add(cam, "notes:2026?.txt", false, Encoding.UTF8.GetBytes("odd name"), t0.AddDays(3));   // characters Windows names can't have
            var trip = f.Add(st, "Trip", true, null, t0);
            f.Add(trip, "a.txt", false, Encoding.UTF8.GetBytes("A"), t0); var inner = f.Add(trip, "inner", true, null, t0); f.Add(inner, "b.txt", false, Encoding.UTF8.GetBytes("BB"), t0);
            f.Add(phone, "Not a storage (a file at the device level)", false, new byte[3], t0);
            var cam2 = f.AddDevice("usb#vid_04a9#fake", "Pixel 8", "camera");   // the same name twice
            f.AddStorage(cam2, "SD card");
            return f;
        }
        static byte[] Png(System.Windows.Media.Imaging.BitmapSource b) { var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b)); using (var m = new MemoryStream()) { enc.Save(m); return m.ToArray(); } }
        static void Phones()
        {
            byte[] photo, video, thumb; var fake = FakePhone(out photo, out video, out thumb);
            var before = photo.ToArray();
            Ok(typeof(IPortableSource).GetMethods().Select(mi => mi.Name).OrderBy(x => x).SequenceEqual(new[] { "Children", "Devices", "OpenRead", "Thumbnail" }), "the device layer can only list, read and fetch thumbnails - it has no way to write or delete");
            MtpBrowse.Source = fake;
            var devs = MtpBrowse.RefreshDevices();
            Ok(devs.Count == 2 && devs[0].Name == "Pixel 8" && devs[1].Name == "Pixel 8 (2)" && devs[1].Kind == "camera", "two devices; the same name twice gets \"(2)\"");
            Ok(Places.All().Count(pl => pl.Group == "devices") == 2 && Places.All().Any(pl => pl.Path == @"mtp:\Pixel 8" && pl.Icon == "mobile-screen"), "they're in the sidebar under PHONES AND CAMERAS");
            string dev; List<string> parts;
            Ok(MtpPath.Split(@"mtp:\Pixel 8\Internal shared storage\DCIM", out dev, out parts) && dev == "Pixel 8" && parts.SequenceEqual(new[] { "Internal shared storage", "DCIM" }) && MtpPath.Parent(@"mtp:\Pixel 8\Internal shared storage") == @"mtp:\Pixel 8" && Pane.ParentOf(@"mtp:\Pixel 8") == null, "phone paths: device, parts, parent (a device's root goes Home)");
            var m = new FolderModel(@"mtp:\Pixel 8", Dispatcher.CurrentDispatcher); m.Load(); WaitFor(() => !m.Loading, 5000);
            Ok(m.Kind == "mtp" && m.View.Items.Select(e => e.Name).SequenceEqual(new[] { "Internal shared storage" }) && m.View.Items[0].IsDir && m.View.Items[0].RelFolder.Contains("free of"), "a device lists its storages (with free space), nothing else");
            m.Dispose();
            var camPath = @"mtp:\Pixel 8\Internal shared storage\DCIM\Camera";
            m = new FolderModel(camPath, Dispatcher.CurrentDispatcher); var t = Stopwatch.StartNew(); m.Load(); WaitFor(() => !m.Loading, 5000);
            var names = m.View.Items.Select(e => e.Name).ToList();
            Ok(names.SequenceEqual(new[] { "IMG_0001.jpg", "notes_2026_.txt", "VID_0002.mp4" }) && m.View.Items.All(e => e.Virtual && e.DevObject != null) && m.Find("VID_0002.mp4").Size == video.Length, "browsing a folder on the phone: names (unsafe characters replaced), sizes (" + t.ElapsedMilliseconds + " ms)");
            var img = m.Find("IMG_0001.jpg");
            Ok(Fmt.Date(img.Modified).Length > 0 && DateTime.FromFileTimeUtc(img.Modified) == new DateTime(2026, 11, 21, 9, 30, 0, DateTimeKind.Utc), "dates from the device");
            Ok(MtpBrowse.Thumbnail(img) != null && MtpBrowse.Thumbnail(img).SequenceEqual(thumb) && MtpBrowse.Thumbnail(m.Find("VID_0002.mp4")) == null && MtpBrowse.Thumbnail(camPath + @"\IMG_0001.jpg") != null, "thumbnails: the device's own when it has one (else none)");
            var tmp = ZipBrowse.ToTemp(img);
            Ok(tmp != null && TempArea.Inside(tmp) && File.ReadAllBytes(tmp).SequenceEqual(photo), "opening / previewing a file from the phone: a temp copy, byte for byte");
            var none = new FolderModel(@"mtp:\Galaxy S30\Phone", Dispatcher.CurrentDispatcher); none.Load(); WaitFor(() => !none.Loading, 5000);
            Ok(none.Error != null && none.Error.Contains("isn't connected") && none.View.Count == 0, "a device that isn't plugged in: a clear message (" + none.Error + ")");
            none.Dispose();

            // copy off: the real IFileOperation copy (test mode: test folder only, no dialogs), clashes asked by Hallow
            var c = new Controller(false, null);
            var dest = W13("from phone");
            OpResult res = null;
            c.CopyFromDevice(m.View.Items.ToList(), dest, null, r => res = r); WaitFor(() => res != null, 30000);
            Ok(res != null && res.Ok && File.ReadAllBytes(Path.Combine(dest, "IMG_0001.jpg")).SequenceEqual(photo) && File.ReadAllBytes(Path.Combine(dest, "VID_0002.mp4")).SequenceEqual(video) && File.ReadAllText(Path.Combine(dest, "notes_2026_.txt")) == "odd name", "Copy to PC: every file arrives byte for byte (staging, then IFileOperation)");
            Ok(File.GetLastWriteTimeUtc(Path.Combine(dest, "IMG_0001.jpg")) == new DateTime(2026, 11, 21, 9, 30, 0, DateTimeKind.Utc), "and keeps the date it has on the phone");
            var stage = Path.Combine(TempArea.Root, "stage");
            Ok(WaitFor(() => !Directory.Exists(stage) || Directory.GetDirectories(stage).Length == 0, 5000), "no staging left behind");
            // a folder with everything inside it
            var root = new FolderModel(@"mtp:\Pixel 8\Internal shared storage", Dispatcher.CurrentDispatcher); root.Load(); WaitFor(() => !root.Loading, 5000);
            res = null; c.CopyFromDevice(new List<FileEntry> { root.Find("Trip") }, dest, null, r => res = r); WaitFor(() => res != null, 30000);
            Ok(res != null && res.Ok && File.ReadAllText(Path.Combine(dest, "Trip", "a.txt")) == "A" && File.ReadAllText(Path.Combine(dest, "Trip", "inner", "b.txt")) == "BB", "copying a folder off the phone copies everything inside it");
            // clashes: Skip / Keep both / Replace, chosen by Hallow's own question (answered here)
            File.WriteAllText(Path.Combine(dest, "IMG_0001.jpg"), "mine");
            var asked = new List<string>(); c.AskClash = e => { asked.Add(e.Name); return MtpBrowse.Clash.Skip; };
            res = null; c.CopyFromDevice(new List<FileEntry> { img }, dest, null, r => res = r); WaitFor(() => res != null, 10000);
            Ok(asked.SequenceEqual(new[] { "IMG_0001.jpg" }) && File.ReadAllText(Path.Combine(dest, "IMG_0001.jpg")) == "mine" && res.Error == "nothing", "a name that's already there: Hallow asks; Skip leaves the PC's file alone");
            c.AskClash = e => MtpBrowse.Clash.KeepBoth;
            res = null; c.CopyFromDevice(new List<FileEntry> { img }, dest, null, r => res = r); WaitFor(() => res != null, 30000);
            Ok(res.Ok && File.ReadAllText(Path.Combine(dest, "IMG_0001.jpg")) == "mine" && File.ReadAllBytes(Path.Combine(dest, "IMG_0001 (2).jpg")).SequenceEqual(photo), "Keep both: the copy from the phone becomes \"IMG_0001 (2).jpg\"");
            c.AskClash = e => MtpBrowse.Clash.Replace;
            res = null; c.CopyFromDevice(new List<FileEntry> { img }, dest, null, r => res = r); WaitFor(() => res != null, 30000);
            Ok(res.Ok && File.ReadAllBytes(Path.Combine(dest, "IMG_0001.jpg")).SequenceEqual(photo) && !File.Exists(Path.Combine(dest, "IMG_0001 (3).jpg")), "Replace: the PC's file is replaced (Windows isn't asked again)");
            Ok(ShellFileOps.Flags(new OpRequest { Kind = OpKind.Copy, DestFolder = dest, Sources = new List<string> { @"C:\x\a" }, Replace = true }) == (ShellFileOps.FOF_ALLOWUNDO | ShellFileOps.FOFX_ADDUNDORECORD | ShellFileOps.FOFX_SHOWELEVATIONPROMPT | ShellFileOps.FOF_NOCONFIRMMKDIR | ShellFileOps.FOF_NOCONFIRMATION), "\"Replace\" chosen in Hallow = no second question from Windows; still undoable");
            // cancel
            var job = new List<KeyValuePair<FileEntry, string>> { new KeyValuePair<FileEntry, string>(m.Find("VID_0002.mp4"), "v.mp4") };
            var stopped = new CancellationTokenSource(); stopped.Cancel();
            var cdir = W13("cancelled"); var tops = MtpBrowse.CopyOut(job, cdir, stopped.Token, null);
            Ok(tops.Count == 0 && Directory.GetFiles(cdir).Length == 0, "stopping a copy leaves no half-written file");
            Ok(photo.SequenceEqual(before) && fake.Roots.Count == 2, "the (fake) phone is unchanged - only ever read (" + fake.Reads + " reads)");
            m.Dispose(); root.Dispose();

            // the window: banner, read-only actions, the tab icon, copy to the other pane
            var fops = new FakeFileOps(); var c2 = new Controller(false, fops);
            var w = TestWindow(c2, camPath, true);
            var p = w.Panes[0];
            Ok(p.Kind == "mtp" && !p.InRealFolder && p.Active.Model.View.Count == 3, "a phone folder in a tab");
            p.List.SelectedItems.Add(p.Active.Model.Find("IMG_0001.jpg"));
            w.Delete(false); w.RenameSelected(); w.NewFolder(); w.Paste();
            Ok(fops.Requests.Count == 0, "Delete / Rename / New folder / Paste do nothing on a phone (read only)");
            Ok(c2.Ops.RunningCount == 0 && w.PaletteCommands().Any(x => x.Title.StartsWith("Copy from the device")), "and the palette offers copying off the device");
            w.ToggleDual(); var other = w.Panes[1]; other.Navigate(W13("dual dest")); WaitFor(() => !other.Active.Model.Loading, 5000);
            c2.AskClash = e => MtpBrowse.Clash.KeepBoth;
            w.Activate(p); w.ToOtherPane(false);
            WaitFor(() => fops.Requests.Count > 0, 10000);
            Ok(fops.Requests.Count == 1 && fops.Requests[0].Kind == OpKind.Copy && fops.Requests[0].DestFolder == other.CurrentFolder && fops.Requests[0].Sources.All(TempArea.Inside), "F5 in dual pane copies off the phone to the other side (from staging)");
            Close(w);
            MtpBrowse.Source = new FakePortableSource(); MtpBrowse.RefreshDevices();
        }

        // ---------------- the command palette
        static void Palette13()
        {
            var cmds = new List<PaletteCommand>();
            foreach (var t in new[] { "New folder", "New tab", "New window", "Find duplicate files", "Dual pane", "Preview pane", "Downloads", "Documents", "Desktop", "Show hidden files", "Delete permanently", "Details view", "Open workspace Daily", "Folder sizes in the Size column" })
                cmds.Add(new PaletteCommand { Title = t, Group = t == "Downloads" || t == "Documents" || t == "Desktop" ? "Go to" : t == "Show hidden files" ? "Setting" : t.StartsWith("Open workspace") ? "Workspace" : "Action", Order = cmds.Count });
            Func<string, string> top = q => { var r = Fuzzy.Rank(cmds, q); return r.Count == 0 ? null : r[0].Title; };
            Ok(top("nf") == "New folder" && top("new fol") == "New folder" && top("newf") == "New folder" && top("new") == "New folder" && top("nw") == "New window", "\"nf\" / \"new fol\" / \"new\" -> New folder, \"nw\" -> New window");
            Ok(top("dual") == "Dual pane" && top("prev") == "Preview pane", "\"dual\" -> Dual pane, \"prev\" -> Preview pane");
            Ok(top("downl") == "Downloads" && top("down") == "Downloads" && top("docs") == "Documents" && top("dsk") == "Desktop", "\"down\" -> Downloads, \"docs\" -> Documents, \"dsk\" -> Desktop");
            Ok(top("hidden") == "Show hidden files" && top("dup") == "Find duplicate files" && top("daily") == "Open workspace Daily", "words anywhere: hidden, dup, daily");
            Ok(Fuzzy.Rank(cmds, "zzzq").Count == 0 && Fuzzy.Score("abc", "a") < 0 && Fuzzy.Score("", "x") == 0, "no match = nothing listed");
            Ok(Fuzzy.Score("nf", "New folder") > Fuzzy.Score("nf", "Find duplicate files") && Fuzzy.Score("pre", "Preview pane") > Fuzzy.Score("pre", "Delete permanently"), "word starts and prefixes rank higher");
            Ok(Fuzzy.Rank(cmds, "").Count == cmds.Count, "an empty box lists everything");
            // the real list, from a window
            var c = new Controller(false, new FakeFileOps());
            c.S.Pins = new List<string> { W13("pinned place") }; c.S.Workspaces.Add(new Workspace { Name = "Taxes", Panes = new List<PaneState> { new PaneState { Tabs = new List<TabState> { new TabState { Path = W13("tax") } } } } });
            var w = TestWindow(c, W13("palette"), true);
            var all = w.PaletteCommands();
            var nf = all.FirstOrDefault(x => x.Title == "New folder");
            Ok(nf != null && nf.Shortcut == "Ctrl+Shift+N" && all.First(x => x.Title == "Dual pane").Shortcut == "F4" && all.First(x => x.Title == "Quick look").Shortcut == "Space", "commands show their shortcuts (New folder: Ctrl+Shift+N, Dual pane: F4)");
            Ok(all.Any(x => x.Group == "Setting" && x.Title == "Show hidden files") && all.Count(x => x.Group == "Tag") >= 14 && all.Any(x => x.Group == "Go to" && x.Title == "pinned place") && all.Any(x => x.Title == "Open workspace Taxes") && all.Any(x => x.Title == "Find duplicate files"), "actions, settings, tags, pins and workspaces are all in it (" + all.Count + " commands)");
            Ok(all.Select(x => x.Title + "|" + x.Group).Distinct().Count() == all.Count, "no command is listed twice");
            bool was = w.PreviewOn;
            w.OpenPalette("prev pane");
            Ok(w.Commands.IsOpen && w.Commands.Shown.Count > 0 && w.Commands.Shown[0].Title == "Preview pane", "typing \"prev pane\" puts Preview pane first");
            w.Commands.RunSelected(); DoEvents(); DoEvents();
            Ok(!w.Commands.IsOpen && w.PreviewOn != was, "Enter runs it (the preview pane toggled) and the palette closes");
            w.OpenPalette("hidden"); var hid = c.S.ShowHidden; w.Commands.RunSelected(); DoEvents(); DoEvents();
            Ok(c.S.ShowHidden != hid, "settings flip from the palette"); c.S.ShowHidden = hid;
            w.OpenPalette("taxes"); w.Commands.RunSelected(); DoEvents(); DoEvents();
            Ok(w.Panes[0].CurrentFolder == W13("tax"), "a workspace opens from the palette");
            Close(w);
        }

        // ---------------- 7z / rar / tar / gz through 7-Zip
        const string SltSample = "\r\n7-Zip 24.08 (x64) : Copyright (c) 1999-2024 Igor Pavlov : 2024-08-11\r\n\r\nScanning the drive for archives:\r\n1 file, 1824 bytes (2 KiB)\r\n\r\nListing archive: C:\\x\\photos.7z\r\n\r\n--\r\nPath = C:\\x\\photos.7z\r\nType = 7z\r\nPhysical Size = 1824\r\nHeaders Size = 290\r\nMethod = LZMA2:12\r\nSolid = +\r\nBlocks = 1\r\n\r\n----------\r\n" +
            "Path = 2026\\june\\beach.jpg\r\nSize = 120034\r\nPacked Size = 1534\r\nModified = 2026-06-14 18:02:11.1234567\r\nAttributes = A -rw-r--r--\r\nCRC = 1A2B3C4D\r\nEncrypted = -\r\nMethod = LZMA2:12\r\nBlock = 0\r\n\r\n" +
            "Path = 2026\\june\r\nSize = 0\r\nPacked Size = 0\r\nModified = 2026-06-15 08:00:00\r\nAttributes = D drwxr-xr-x\r\nCRC = \r\nEncrypted = -\r\nMethod = \r\nBlock = \r\n\r\n" +
            "Path = 2026\r\nFolder = +\r\nSize = 0\r\nModified = 2026-06-15 08:00:00\r\n\r\n" +
            "Path = Résumé ünïcode.txt\r\nSize = 42\r\nModified = 2025-01-02 03:04:05\r\nAttributes = A\r\n\r\n" +
            "Path = ..\\evil.txt\r\nSize = 1\r\nAttributes = A\r\n";
        static void SevenZipParts()
        {
            string err; var l = SevenZip.Parse(SltSample, out err);
            Ok(err == null && l.Count == 5 && l[0].Path == "2026/june/beach.jpg" && l[0].Size == 120034 && !l[0].IsDir && l[1].Path == "2026/june/" && l[1].IsDir && l[2].Path == "2026/" && l[2].IsDir, "7z -slt listing: paths with /, sizes, folders (Attributes D or Folder +)");
            Ok(l[3].Path == "Résumé ünïcode.txt" && l[3].Size == 42, "Unicode names (7-Zip's UTF-8 output)");
            Ok(DateTime.FromFileTimeUtc(l[0].Modified).ToLocalTime() == new DateTime(2026, 6, 14, 18, 2, 11) && SevenZip.Time("garbage") == 0, "dates (7-Zip prints local time; fractions ignored)");
            Ok(!ZipPath.SafeName(l[4].Path) && ZipPath.SafeName(l[0].Path), "\"..\\evil.txt\" is recognised as unsafe (it's dropped from listings)");
            var bad = SevenZip.Parse("\r\n7-Zip 24.08\r\n\r\nERROR: C:\\x\\broken.rar\r\nCan not open the file as archive\r\n\r\nErrors: 1\r\n", out err);
            Ok(bad.Count == 0 && err != null && err.StartsWith("ERROR"), "a damaged archive: 7-Zip's error, no entries (" + err + ")");
            var gz = SevenZip.Parse("----------\nPath = backup.tar\nSize = 10240\nPacked Size = 300\nModified = 2026-11-01 10:00:00\n", out err);
            Ok(gz.Count == 1 && gz[0].Path == "backup.tar" && !gz[0].IsDir, "a .gz lists the one file inside (a .tar opens like a folder in turn)");
            // without 7-Zip: zips still work, the others open with their own app and the preview pane says how to browse them
            Environment.SetEnvironmentVariable("HALLOW_FILES_7Z", "none");
            try
            {
                var d = W13("arch"); var seven = Path.Combine(d, "photos.7z"); File.WriteAllBytes(seven, new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C, 0, 4 });
                string a, i;
                Ok(!SevenZip.Available && !ZipPath.IsArchiveName("x.7z") && ZipPath.IsArchiveName("x.zip") && !ZipPath.Split(seven + "\\2026", out a, out i), "7-Zip not installed: .7z isn't treated as a folder (zips are)");
                var c = new Controller(false, new FakeFileOps()); var pv = new PreviewPane(c);
                pv.Show(DirLister.Stat(seven)); DoEvents();
                var note = pv.Body as TextBlock;
                Ok(note != null && note.Text.Contains("Install 7-Zip"), "the preview pane says 7-Zip makes them browsable");
            }
            finally { Environment.SetEnvironmentVariable("HALLOW_FILES_7Z", null); }
            // a real 7z.exe run - only when 7-Zip is installed (on an archive made here, in the test folder)
            var x = SevenZip.Exe;
            if (x == null) { report.Add("7-Zip isn't installed on this PC: the real 7z.exe run was skipped (the parser is tested above)."); return; }
            var src = W13("7z src"); File.WriteAllText(Path.Combine(src, "hello.txt"), "hi from 7z"); Directory.CreateDirectory(Path.Combine(src, "sub")); File.WriteAllText(Path.Combine(src, "sub", "deep.txt"), "deep");
            var arc = Path.Combine(W13("7z"), "made.7z"); string e2;
            SevenZip.RunTool(x, new[] { "a", "-y", "-bd", "--", arc, Path.Combine(src, "hello.txt"), Path.Combine(src, "sub") }, 60000, CancellationToken.None, out e2);
            var m = new FolderModel(arc, Dispatcher.CurrentDispatcher); m.Load(); WaitFor(() => !m.Loading, 30000);
            Ok(m.Kind == "zip" && m.View.Items.Select(z => z.Name).OrderBy(z => z).SequenceEqual(new[] { "hello.txt", "sub" }), "a real .7z lists like a folder (7z.exe l -slt)");
            var tmp = ZipBrowse.ToTemp(m.Find("hello.txt"));
            Ok(tmp != null && File.ReadAllText(tmp) == "hi from 7z", "and one file comes out to a temp copy");
            var c2 = new Controller(false, null); var outDir = W13("7z out"); OpResult res = null;
            c2.ExtractZip(arc, null, outDir, "made", IntPtr.Zero, r => res = r); WaitFor(() => res != null, 60000);
            Ok(res != null && res.Ok && File.ReadAllText(Path.Combine(outDir, "made", "sub", "deep.txt")) == "deep", "Extract all through staging + IFileOperation");
            m.Dispose();
        }

        // ---------------- find duplicates
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string link, string existing, IntPtr sa);
        static void Duplicates()
        {
            var root = W13("dupes");
            var rnd = new Random(42); var big = new byte[200000]; rnd.NextBytes(big);
            Func<string, byte[], DateTime, string> put = (rel, data, when) => { var p = Path.Combine(root, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllBytes(p, data); File.SetLastWriteTime(p, when); return p; };
            var t0 = new DateTime(2026, 1, 1, 12, 0, 0);
            var a = put(@"a\photo.jpg", big, t0); var b = put(@"b\photo copy.jpg", big, t0.AddDays(10)); var c3 = put(@"c\deep\photo (2).jpg", big, t0.AddDays(5));
            var tail = (byte[])big.Clone(); tail[tail.Length - 1] ^= 0xFF; put(@"a\tail differs.jpg", tail, t0);            // same size, different end: the quick hash tells
            var mid = (byte[])big.Clone(); mid[100000] ^= 0xFF; put(@"b\middle differs.jpg", mid, t0);                      // same start and end: only the full hash tells
            put(@"a\small1.txt", Encoding.UTF8.GetBytes("same small text"), t0); put(@"c\small2.txt", Encoding.UTF8.GetBytes("same small text"), t0.AddDays(1));
            put(@"a\empty1.txt", new byte[0], t0); put(@"b\empty2.txt", new byte[0], t0);
            bool linked = CreateHardLink(Path.Combine(root, @"c\hardlink to photo.jpg"), a, IntPtr.Zero);
            var res = Dupes.Find(new[] { root }, 1, CancellationToken.None, null, null);
            var g1 = res.Groups.FirstOrDefault(g => g.Size == big.Length);
            Ok(res.Groups.Count == 2 && g1 != null && g1.Files.Count == 3 && g1.Files.Any(f => f.Path == a) && g1.Files.Any(f => f.Path == b) && g1.Files.Any(f => f.Path == c3), "3 identical photos found in different folders; near-misses (other end / other middle) are not duplicates");
            Ok(res.Groups.Any(g => g.Files.Count == 2 && g.Files.All(f => f.Path.EndsWith(".txt") && f.Path.Contains("small"))), "small identical files too; empty files are left out");
            Ok(!linked || !g1.Files.Any(f => f.Path.Contains("hardlink")), linked ? "a hard link to the same file counts once (it frees no space)" : "(hard links not supported here)");
            Ok(res.Hashed < res.Scanned && g1.Wasted == 2L * big.Length, "only same-size candidates are hashed (" + res.Hashed + " of " + res.Scanned + " files); extra copies: " + Fmt.Size(g1.Wasted));
            Ok(Dupes.Quick(a, big.Length) == Dupes.Quick(Path.Combine(root, @"b\middle differs.jpg"), big.Length) && Dupes.Full(a, CancellationToken.None) != Dupes.Full(Path.Combine(root, @"b\middle differs.jpg"), CancellationToken.None), "the quick hash (first + last 64 KB) can't see a change in the middle - the full SHA-256 does");
            // keep rules
            Dupes.KeepNewest(res.Groups);
            Ok(g1.Files.Single(f => !f.Delete).Path == b && g1.Files.Count(f => f.Delete) == 2, "keep newest: the newest copy stays, the others are marked");
            Dupes.KeepOldest(res.Groups);
            Ok(g1.Files.Single(f => !f.Delete).Path == a, "keep oldest");
            Dupes.KeepIn(res.Groups, Path.Combine(root, "c"));
            var small = res.Groups.First(g => g != g1);
            Ok(g1.Files.Single(f => !f.Delete).Path == c3 && small.Files.Single(f => !f.Delete).Path.EndsWith("small2.txt"), "keep the ones in a folder (subfolders count)");
            Dupes.KeepIn(res.Groups, Path.Combine(root, "nowhere"));
            Ok(res.Groups.All(g => g.Files.All(f => !f.Delete)), "a folder with no copy marks nothing in that group");
            foreach (var f in g1.Files) f.Delete = true;
            Ok(Dupes.ToDelete(res.Groups).Count == 2 && !Dupes.ToDelete(res.Groups).Any(f => f.Path == b), "even with every copy marked, one (the newest) is always kept");
            // stop / pause
            var stopped = new CancellationTokenSource(); stopped.Cancel();
            Ok(Dupes.Find(new[] { root }, 1, stopped.Token, null, null).Cancelled, "it can be stopped");
            var until = DateTime.UtcNow.AddMilliseconds(1600); var msgs = new List<string>();
            var sw = Stopwatch.StartNew(); var paused = Dupes.Find(new[] { root }, 1, CancellationToken.None, msgs.Add, () => DateTime.UtcNow < until);
            Ok(sw.ElapsedMilliseconds >= 1400 && paused.Groups.Count == 2 && msgs.Any(x => x.Contains("game")), "while a game runs it waits, then finishes (" + sw.ElapsedMilliseconds + " ms)");
            GameCheck.Override = () => true; Ok(GameCheck.Busy(), "the game check can be faked for tests"); GameCheck.Override = null;
            // the window: delete only to the (FAKE) Recycle Bin, only after a confirmation with counts and size
            var fops = new FakeFileOps(); var c = new Controller(false, fops);
            var w = new DupesWindow(c, root, null) { Sync = true };
            w.Start();
            Ok(w.Result != null && w.Result.Groups.Count == 2 && w.Scope == root, "the window finds them in this folder's tree");
            Dupes.KeepNewest(w.Result.Groups); w.Fill();
            string asked = null; w.Confirm = msg => { asked = msg; return false; };
            w.DeleteMarked(); DoEvents();
            Ok(asked != null && asked.Contains("3 duplicate files") && asked.Contains(Fmt.Size(2L * big.Length + 15)) && asked.Contains("Recycle Bin") && fops.Requests.Count == 0, "it asks first, with how many files and how much space - No = nothing happens (" + asked.Split('\n')[0] + ")");
            w.Confirm = msg => true; w.DeleteMarked(); WaitFor(() => fops.Requests.Count > 0, 5000); DoEvents();
            Ok(fops.Requests.Count == 1 && fops.Requests[0].Kind == OpKind.Recycle && fops.Requests[0].Sources.Count == 3 && !fops.Requests[0].Sources.Contains(b), "Yes = one Recycle Bin request (never a permanent delete) for the marked copies only");
            Ok(File.Exists(a) && File.Exists(b) && File.Exists(c3), "(the fake Recycle Bin touched nothing on disk)");
            w.Close();
        }

        // ---------------- the media preview: muted, never playing by itself
        static void MediaPreviewState()
        {
            var d = W13("media"); var wav = Path.Combine(d, "tone.wav"); Wav(wav, 1.5);
            var c = new Controller(false, new FakeFileOps());
            MediaPreview.SessionMuted = true;
            var mp = new MediaPreview(c, wav, false, null);
            Ok(mp.IsMuted && !mp.IsPlaying && mp.Player.LoadedBehavior == System.Windows.Controls.MediaState.Manual, "audio opens muted and paused (it never plays by itself)");
            mp.ToggleMute();
            Ok(!mp.IsMuted && !mp.IsPlaying && !MediaPreview.SessionMuted, "unmuting doesn't start it either");
            var mp2 = new MediaPreview(c, wav, false, null);
            Ok(!mp2.IsMuted, "the next preview keeps your choice for this session");
            mp.Stop(); mp2.Stop(); MediaPreview.SessionMuted = true;
            Ok(new MediaPreview(c, wav, true, null).IsMuted, "and every start of Hallow Files begins muted again");
            var pv = new PreviewPane(c); pv.Show(DirLister.Stat(wav)); DoEvents();
            var shown = pv.Body as MediaPreview;
            Ok(shown != null && shown.IsMuted && !shown.IsPlaying, "the preview pane shows a player for a .wav: muted, not playing");
            pv.Clear(); Ok(pv.Body == null, "moving on stops it and lets go of the file");
            Ok(MediaPreview.IsMedia(".mp4") && MediaPreview.IsMedia(".flac") && !MediaPreview.IsMedia(".txt"), "video and audio types");
        }

        // ---------------- workspaces
        static void Workspaces13()
        {
            var c = new Controller(false, new FakeFileOps());
            string a = W13(@"ws\alpha"), b = W13(@"ws\beta"), g = W13(@"ws\gamma"), z = W13(@"ws\zeta");
            var w = TestWindow(c, a, true);
            w.Panes[0].NewTab(b, true); w.ToggleDual(); w.Panes[1].Navigate(g); DoEvents();
            var ws = c.SaveWorkspace("Daily work", w);
            Ok(ws != null && ws.Dual && ws.Panes[0].Tabs.Select(t => t.Path).SequenceEqual(new[] { a, b }) && ws.Panes[1].Tabs[0].Path == g && ws.TabCount == 3, "save: both panes' tabs, by name");
            c.S.Save();
            var back = FilesSettings.Load();
            Ok(back.Workspaces.Count == 1 && back.Workspaces[0].Name == "Daily work" && back.Workspaces[0].Panes[1].Tabs[0].Path == g && File.ReadAllText(Path.Combine(Paths.Dir, "settings.json")).Contains("Daily work"), "stored in settings.json");
            c.SaveWorkspace("DAILY WORK", w);
            Ok(c.S.Workspaces.Count == 1 && c.S.Workspaces[0].Name == "DAILY WORK", "saving the same name again replaces it");
            // change everything, then open it
            w.ToggleDual(); w.Panes[0].ReplaceTabs(new PaneState { Tabs = new List<TabState> { new TabState { Path = z } } });
            Ok(w.Panes[0].Tabs.Count == 1 && !w.Dual, "(tabs changed: one tab, single pane)");
            Ok(w.OpenWorkspace("daily work"), "open the workspace");
            Ok(w.Panes[0].Tabs.Select(t => t.Loc.Path).SequenceEqual(new[] { a, b }) && w.Dual && w.Panes[1].Tabs.Select(t => t.Loc.Path).SequenceEqual(new[] { g }), "its tabs come back in both panes");
            Ok(c.ClosedTabs.Any(t => t.Path == z), "the tabs it replaced can be reopened (Ctrl+Shift+T)");
            Ok(!w.OpenWorkspace("nope"), "an unknown name does nothing");
            Ok(w.PaletteCommands().Any(x => x.Title == "Open workspace DAILY WORK"), "it's in the palette");
            c.DeleteWorkspace("Daily Work");
            Ok(c.S.Workspaces.Count == 0, "and can be deleted");
            Close(w);
        }

        // ---------------- the Git column
        static void GitColumn()
        {
            var z = " M a.txt\0?? new file.txt\0R  b2.txt\0b.txt\0A  sub/c.txt\0 D gone.txt\0UU conflict.txt\0?? untracked dir/\0M  sub/deeper/d.txt\0!! ignored.log\0";
            var map = GitStatus.Parse(z);
            Ok(map.Count == 9 && map["a.txt"] == " M" && map["new file.txt"] == "??" && map["b2.txt"] == "R " && !map.ContainsKey("b.txt") && map["untracked dir/"] == "??", "porcelain v1 -z: codes, names with spaces, renames (the old name skipped)");
            Ok(GitStatus.Badge(" M") == "M" && GitStatus.Badge("A ") == "A" && GitStatus.Badge(" D") == "D" && GitStatus.Badge("R ") == "R" && GitStatus.Badge("??") == "??" && GitStatus.Badge("UU") == "U" && GitStatus.Badge("AA") == "U" && GitStatus.Badge("!!") == null && GitStatus.Badge("MM") == "M", "badges: M A D R ?? U (ignored files: none)");
            var top = GitStatus.ForFolder(map, "");
            Ok(top["a.txt"] == "M" && top["new file.txt"] == "??" && top["sub"] == "M" && top["untracked dir"] == "??" && top["conflict.txt"] == "U" && !top.ContainsKey("ignored.log"), "a folder's badge sums up what changed inside it");
            var sub = GitStatus.ForFolder(map, "sub");
            Ok(sub.Count == 2 && sub["c.txt"] == "A" && sub["deeper"] == "M", "inside a subfolder: its own items");
            // without git: never a column
            Environment.SetEnvironmentVariable("HALLOW_FILES_GIT", "none");
            try { Ok(!GitStatus.Available, "git not installed (faked): no Git column anywhere"); } finally { Environment.SetEnvironmentVariable("HALLOW_FILES_GIT", null); }
            var git = GitStatus.Exe;
            if (git == null) { report.Add("git isn't on PATH here: the real repository test was skipped."); return; }
            // a real repository made inside the test folder
            var repo = W13("repo"); Directory.CreateDirectory(Path.Combine(repo, "src"));
            File.WriteAllText(Path.Combine(repo, "a.txt"), "one"); File.WriteAllText(Path.Combine(repo, "src", "keep.cs"), "class A {}");
            Func<string, bool> g = args => RunGitInTest(git, repo, args);
            Ok(g("init -q") && g("add -A") && g("-c user.name=Test -c user.email=test@example.invalid -c commit.gpgsign=false commit -q -m first"), "a test repository in the test folder (git init / add / commit there only)");
            File.WriteAllText(Path.Combine(repo, "a.txt"), "two"); File.WriteAllText(Path.Combine(repo, "fresh.txt"), "new"); Directory.CreateDirectory(Path.Combine(repo, "newdir")); File.WriteAllText(Path.Combine(repo, "newdir", "x.txt"), "x");
            File.WriteAllText(Path.Combine(repo, "src", "keep.cs"), "class B {}");
            var index = Path.Combine(repo, ".git", "index"); var indexTime = File.GetLastWriteTimeUtc(index); var indexBytes = File.ReadAllBytes(index);
            Ok(GitStatus.RepoRoot(Path.Combine(repo, "src")) == repo && GitStatus.RepoRoot(W13("not a repo")) == null && GitStatus.RepoRoot(@"\\server\share\x") == null, "finding .git upward (local folders only)");
            var m = new FolderModel(repo, Dispatcher.CurrentDispatcher); m.Load();
            Ok(m.GitRoot == repo, "the folder knows it's in a working tree");
            Ok(WaitFor(() => m.GitRuns > 0, 15000) && m.GitError == null, "git status ran off the UI thread" + (m.GitError != null ? " (" + m.GitError + ")" : ""));
            Func<string, string> badge = n => { var e = m.Find(n); return e == null ? "(missing)" : e.Git; };
            Ok(badge("a.txt") == "M" && badge("fresh.txt") == "??" && badge("newdir") == "??" && badge("src") == "M" && badge(".git") == null, "badges: a.txt M, fresh.txt ??, newdir ??, src M (" + string.Join(" ", m.All.Select(e => e.Name + "=" + (e.Git ?? "-"))) + ")");
            Ok(File.GetLastWriteTimeUtc(index) == indexTime && File.ReadAllBytes(index).SequenceEqual(indexBytes), "git status only read (--no-optional-locks: not even its index file changed)");
            var runs = m.GitRuns; File.WriteAllText(Path.Combine(repo, "later.txt"), "later");
            Ok(WaitFor(() => m.Find("later.txt") != null && m.Find("later.txt").Git == "??", 15000), "a file made afterwards gets its badge (watcher -> debounced git status, " + (m.GitRuns - runs) + " more run)");
            m.Dispose();
            // the column: there in the repository, gone outside it
            var c = new Controller(false, new FakeFileOps());
            var w = TestWindow(c, repo, true); DoEvents();
            Ok(w.Panes[0].VisibleColumnKeys.Contains("git"), "the Git column shows by itself in a working tree");
            w.Panes[0].Navigate(W13("not a repo")); WaitFor(() => !w.Panes[0].Active.Model.Loading, 5000); DoEvents();
            Ok(!w.Panes[0].VisibleColumnKeys.Contains("git"), "and isn't there outside one");
            Close(w);
        }
        // git, only ever inside the test folder's own repository
        static bool RunGitInTest(string git, string repo, string args)
        {
            if (!Paths.InTestDir(repo)) return false;
            var psi = new ProcessStartInfo(git, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = repo, RedirectStandardOutput = true, RedirectStandardError = true };
            psi.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
            using (var p = Process.Start(psi)) { p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } return false; } return p.ExitCode == 0; }
        }

        // "--probe-mtp": one READ-ONLY look at the real connected devices (opened with GENERIC_READ); prints counts and kinds only
        static int ProbeMtp()
        {
            Environment.SetEnvironmentVariable("HALLOW_FILES_TESTDIR", null);
            try
            {
                var src = new WpdSource(); var t = Stopwatch.StartNew();
                var devs = src.Devices();
                Console.WriteLine("read-only device probe: " + devs.Count + " portable device(s) (+ " + src.SkippedDrives + " removable drive(s) Windows also lists, left out) in " + t.ElapsedMilliseconds + " ms; kinds: " + (devs.Count == 0 ? "-" : string.Join(", ", devs.GroupBy(d => d.Kind).Select(gr => gr.Count() + " " + gr.Key))));
                int i = 0;
                foreach (var d in devs)
                {
                    i++; var items = new List<PortableItem>(); t.Restart();
                    var err = src.Children(d.Id, "DEVICE", CancellationToken.None, items.AddRange);
                    var storages = items.Where(x => x.IsStorage).ToList();
                    var line = "  device " + i + " (" + d.Kind + "): " + storages.Count + " storage(s)" + (err != null ? ", error: " + Crash.NoPaths(err) : "");
                    if (storages.Count > 0)
                    {
                        var top = new List<PortableItem>(); src.Children(d.Id, storages[0].Id, CancellationToken.None, top.AddRange);
                        line += "; first storage's top level: " + top.Count(x => x.IsFolder) + " folder(s), " + top.Count(x => !x.IsFolder && !x.IsStorage) + " file(s)" + (storages[0].Capacity > 0 ? ", " + Fmt.Size(storages[0].Capacity) + " capacity" : "") + " (" + t.ElapsedMilliseconds + " ms)";
                    }
                    Console.WriteLine(line);
                }
                return 0;
            }
            catch (Exception e) { Console.WriteLine("read-only device probe failed: " + e.GetType().Name + ": " + Crash.NoPaths(e.Message)); return 1; }
        }
    }
}
