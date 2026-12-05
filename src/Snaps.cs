// Hallow Files - "--snap <folder>": every main view drawn to PNGs in dark and light, at 1280, 900 and 640 (1.5) px wide, from made-up
// folders and files only (no disk is listed, nothing is saved, no registry / pipe / shell call). Thumbnails are generated pictures.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowFiles
{
    public static partial class Snaps
    {
        static readonly DateTime T0 = new DateTime(2026, 11, 27, 14, 30, 0);
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            Places.FakeSource = FakePlaces;
            ZipPath.FakeFile = p => string.Equals(p, Zip, StringComparison.OrdinalIgnoreCase) || string.Equals(p, Seven, StringComparison.OrdinalIgnoreCase);
            // 1.3: a made-up phone (nothing real is opened)
            var fp = new FakePortableSource(); var pd = fp.AddDevice("fake", "Pixel 8", "phone"); fp.AddStorage(pd, "Internal shared storage");
            MtpBrowse.Source = fp; MtpBrowse.RefreshDevices();
            CloudStatus.FakeRoots = new List<string> { @"C:\Users\you\OneDrive\" };
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                foreach (var wide in new[] { 1280, 900, 640 })
                {
                    double h = wide == 1280 ? 800 : wide == 900 ? 640 : 520; var tag = look + "-" + wide;   // 1.5: 640 = the window's minimum width
                    var c = Seeded();
                    // single pane, details
                    var w = Window(c, Docs, false, false, "details");
                    Fill(w.Panes[0], Projects()); Select(w.Panes[0], "README.md");
                    Snap.Save(w, Path.Combine(dir, "details-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // icons view with thumbnails
                    w = Window(c, Pics, false, false, "icons");
                    Fill(w.Panes[0], Photos()); Select(w.Panes[0], "Sunset over the bay.jpg");
                    Snap.Save(w, Path.Combine(dir, "icons-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // dual pane
                    w = Window(c, Docs, true, false, "details");
                    Fill(w.Panes[0], Projects()); Fill(w.Panes[1], Photos().Take(14).ToList()); Select(w.Panes[0], "build.ps1", "src");
                    Snap.Save(w, Path.Combine(dir, "dual-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // preview: text, then image
                    w = Window(c, Docs, false, true, "details");
                    Fill(w.Panes[0], Projects()); var readme = Select(w.Panes[0], "README.md");
                    w.Preview.ShowFake(readme, null, "# Hallow Files\n\nA faster file manager for Windows 11.\n\n- Tabs and dual pane (F4)\n- The real shell right-click menu\n- Bulk rename with preview and undo\n\n```powershell\n.\\build.ps1 -Tests\ntests\\FilesTests.exe\n```\n");
                    Snap.Save(w, Path.Combine(dir, "preview-text-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    w = Window(c, Pics, false, true, "details");
                    var ph = Photos(); Fill(w.Panes[0], ph); var pic = Select(w.Panes[0], "Sunset over the bay.jpg");
                    w.Preview.ShowFake(pic, Picture(0, 640, 420), null);
                    Snap.Save(w, Path.Combine(dir, "preview-image-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // progress panel (a copy and a folder size running)
                    w = Window(c, Docs, false, false, "details");
                    Fill(w.Panes[0], Projects());
                    var op = new Operation { Title = "Copying 248 items to Backup", ItemsTotal = 248, ItemsDone = 97, Total = 1000, Done = 412, CurrentName = "IMG_2041.jpg" };
                    lock (c.Ops.Running) c.Ops.Running.Add(op);
                    c.Jobs.Add(new SizeJob { Name = "Games", Bytes = 412L * 1024 * 1024 * 1024 });
                    w.Progress.Refresh();
                    Snap.Save(w, Path.Combine(dir, "progress-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    lock (c.Ops.Running) c.Ops.Running.Clear(); c.Jobs.Clear();
                    // home
                    w = Window(c, null, false, false, "details");
                    Snap.Save(w, Path.Combine(dir, "home-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();

                    // ---- 1.1
                    // a zip browsed as a folder (read only) with the preview pane on a text file inside it
                    w = Window(c, Zip, false, true, "details");
                    Fill(w.Panes[0], ZipEntries()); var cl = Select(w.Panes[0], "CHANGELOG.md");
                    w.Preview.ShowFake(cl, null, "# Changelog\n\n## 1.0\n- First release\n- Tabs, dual pane, previews\n");
                    Snap.Save(w, Path.Combine(dir, "zip-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // OneDrive folder: the Status column (online only / available / always keep) + Date created
                    w = Window(c, Cloud, false, false, "details");
                    w.Panes[0].SetColumns(new List<string> { "status", "date", "created", "type", "size" });
                    Fill(w.Panes[0], CloudFiles()); Select(w.Panes[0], "Budget 2026.xlsx");
                    Snap.Save(w, Path.Combine(dir, "cloud-status-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // more columns: Dimensions and Duration from the property system
                    w = Window(c, Pics, false, false, "details");
                    w.Panes[0].SetColumns(new List<string> { "date", "dims", "duration", "size" });
                    Fill(w.Panes[0], WithProps(Photos())); Select(w.Panes[0], "Panorama.png");
                    Snap.Save(w, Path.Combine(dir, "columns-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // quick look: a picture, then a text file
                    w = Window(c, Pics, false, false, "details");
                    var ql = Photos(); Fill(w.Panes[0], ql); var sun = Select(w.Panes[0], "Sunset over the bay.jpg");
                    w.Quick.ShowFake(w.Panes[0], sun, Picture(0, 1200, 800), null);
                    Snap.Save(w, Path.Combine(dir, "quicklook-image-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    w = Window(c, Docs, false, false, "details");
                    Fill(w.Panes[0], Projects()); var bp = Select(w.Panes[0], "build.ps1");
                    w.Quick.ShowFake(w.Panes[0], bp, null, "# Builds HallowFiles.exe with the C# compiler that ships with Windows\nparam([switch]$Tests)\n$ErrorActionPreference = 'Stop'\n$fw = \"$env:WINDIR\\Microsoft.NET\\Framework64\\v4.0.30319\"\n& \"$fw\\csc.exe\" @($common + $files)\nif ($LASTEXITCODE -ne 0) { throw \"Build failed\" }\n");
                    Snap.Save(w, Path.Combine(dir, "quicklook-text-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // ---- 1.2: colour tags (dots in the list, TAGS in the sidebar)
                    foreach (var kv in new Dictionary<string, string[]> { { "README.md", new[] { "red" } }, { "build.ps1", new[] { "blue", "green" } }, { "src", new[] { "yellow" } }, { "ROADMAP.md", new[] { "purple" } } }) c.Tags.AddFake(Path.Combine(Docs, kv.Key), kv.Value);
                    foreach (var n in new[] { "Sunset over the bay.jpg", "IMG_2041.jpg" }) c.Tags.AddFake(Path.Combine(Pics, n), "red");
                    w = Window(c, Docs, false, false, "details");
                    Fill(w.Panes[0], Projects()); Select(w.Panes[0], "build.ps1");
                    Snap.Save(w, Path.Combine(dir, "tags-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    var c2 = Seeded(); c2.Tags.AddFake(Path.Combine(Pics, "Sunset over the bay.jpg"), "red", "orange"); c2.Tags.AddFake(Path.Combine(Pics, "IMG_2041.jpg"), "green");
                    w = Window(c2, Pics, false, false, "icons");
                    Fill(w.Panes[0], Photos()); Select(w.Panes[0], "IMG_2041.jpg");
                    Snap.Save(w, Path.Combine(dir, "tags-icons-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // the Recycle Bin view
                    w = Window(c, RecycleBin.Key, false, false, "details");
                    Fill(w.Panes[0], Recycled()); Select(w.Panes[0], "old draft.docx");
                    Snap.Save(w, Path.Combine(dir, "recycle-bin-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();

                    // ---- 1.3
                    var c3 = Seeded(); SeedWorkspaces(c3);
                    // a phone's camera folder (icons view with the device's thumbnails), PHONES AND CAMERAS + WORKSPACES in the sidebar
                    w = Window(c3, PhoneCam, false, false, "icons");
                    Fill(w.Panes[0], PhonePhotos()); Select(w.Panes[0], "PXL_20261122_101500.jpg");
                    Snap.Save(w, Path.Combine(dir, "phone-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // the same folder in details with the preview pane
                    w = Window(c3, PhoneCam, false, true, "details");
                    var ph1 = PhonePhotos(); Fill(w.Panes[0], ph1); var pick = Select(w.Panes[0], "PXL_20261122_101500.jpg");
                    w.Preview.ShowFake(pick, Picture(4, 640, 480), null);
                    Snap.Save(w, Path.Combine(dir, "phone-details-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // the command palette (Ctrl+K)
                    w = Window(c3, Docs, false, false, "details");
                    Fill(w.Panes[0], Projects()); Select(w.Panes[0], "README.md");
                    w.OpenPalette("new");
                    Snap.Save(w, Path.Combine(dir, "palette-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // a .7z browsed as a folder (through 7-Zip)
                    w = Window(c3, Seven, false, false, "details");
                    Fill(w.Panes[0], SevenEntries()); Select(w.Panes[0], "beach.jpg");
                    Snap.Save(w, Path.Combine(dir, "archive-7z-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // the Git column in a working tree
                    GitStatus.FakeRoot = Docs; GitStatus.FakeStatus = (root, folder) => new Dictionary<string, string> { { "README.md", "M" }, { "src", "M" }, { "tests", "??" }, { "ROADMAP.md", "M" }, { "notes 10.txt", "??" }, { "build.ps1", "A" }, { "package", "M" } };
                    w = Window(c3, Docs, false, false, "details");
                    Fill(w.Panes[0], Projects()); w.Panes[0].Active.Model.GitRefreshNow(); w.Panes[0].SetColumns(new List<string> { "git", "date", "type", "size" }); Select(w.Panes[0], "README.md");
                    Snap.Save(w, Path.Combine(dir, "git-column-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    GitStatus.FakeRoot = null; GitStatus.FakeStatus = null;
                    // ---- 1.4: the Recycle Bin - per-drive sizes, filters, the preview of a deleted picture, quick look, the palette
                    BinFilter.Now = () => T0;
                    var c4 = Seeded(); var fb = new FakeRecycleBin(); fb.Max[@"C:\"] = 46L << 30; fb.Max[@"D:\"] = 93L << 30; c4.Bin = fb; c4.S.AutoClean = true; c4.S.AutoCleanNote = "removed 14 items (2.1 GB) deleted more than 30 days ago.";
                    w = Window(c4, RecycleBin.Key, false, true, "details");
                    Fill(w.Panes[0], Recycled14()); var del = Select(w.Panes[0], "IMG_1999.jpg");
                    w.Preview.ShowFake(del, Picture(3, 640, 420), null);
                    Snap.Save(w, Path.Combine(dir, "recycle-bin-14-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    w = Window(c4, RecycleBin.Key, false, false, "details");
                    Fill(w.Panes[0], Recycled14()); w.Panes[0].Active.BinFilter.When = "week"; w.Panes[0].Active.BinFilter.Kind = "pictures"; w.Panes[0].ApplyBinFilter(); Select(w.Panes[0], "IMG_1999.jpg");
                    Snap.Save(w, Path.Combine(dir, "recycle-filtered-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    w = Window(c4, RecycleBin.Key, false, false, "details");
                    Fill(w.Panes[0], Recycled14()); var dq = Select(w.Panes[0], "IMG_1999.jpg");
                    w.Quick.ShowFake(w.Panes[0], dq, Picture(3, 1200, 800), null);
                    Snap.Save(w, Path.Combine(dir, "recycle-quicklook-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    w = Window(c4, RecycleBin.Key, false, false, "details");
                    Fill(w.Panes[0], Recycled14()); w.OpenPalette("recycle");
                    Snap.Save(w, Path.Combine(dir, "recycle-palette-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                    // a video in the preview pane (paused, muted)
                    w = Window(c3, Pics, false, true, "details");
                    Fill(w.Panes[0], Photos()); var clip = Select(w.Panes[0], "clip.mp4");
                    w.Preview.ShowFakeMedia(clip, Picture(9, 960, 540), "1:21 / 4:12");
                    Snap.Save(w, Path.Combine(dir, "media-preview-" + tag + ".png"), wide, h); w.ClosingForQuit = true; w.Close();
                }
                {
                    var c = Seeded();
                    var items = Photos().Where(e => !e.IsDir).Take(9).ToList();
                    var dlg = new BulkRenameWindow(c, items, null);
                    dlg.Preset("IMG_", "Lisbon ", true, "{name} - {n}");
                    Snap.Save(dlg, Path.Combine(dir, "bulk-rename-" + look + ".png"), 860, 640); dlg.Close();
                    // 1.2: compare folders (made-up result) and the resize / convert dialog
                    var cw = new CompareWindow(c, @"C:\Users\you\Documents\Projects\hallow-files", @"E:\Backup\hallow-files", null) { Sync = true };
                    cw.Done(FakeCompare());
                    Snap.Save(cw, Path.Combine(dir, "compare-" + look + ".png"), 940, 640); cw.Close();
                    var rd = new ResizeDialog(new ResizeOptions { Format = "jpg", LongSide = 1920, Quality = 85, Folder = "Resized" }, 9, null);
                    Snap.Save(rd, Path.Combine(dir, "resize-" + look + ".png"), 460, 0); rd.Close();
                    // 1.3: find duplicates (made-up result, the newest of each group kept)
                    var dw = new DupesWindow(c, @"C:\Users\you\Pictures", null);
                    var dr = FakeDupes(); Dupes.KeepNewest(dr.Groups); dw.Done(dr);
                    Snap.Save(dw, Path.Combine(dir, "duplicates-" + look + ".png"), 960, 680); dw.Close();
                    // 1.4: Undo last delete (what comes back) and the big-delete warning
                    var batch = Recycled14().Take(3).ToList(); foreach (var b in batch) b.Modified = DateTime.UtcNow.AddMinutes(-2).ToFileTimeUtc();
                    var ud = ConfirmList.ForUndo(batch, DateTime.UtcNow, null);
                    Snap.Save(ud, Path.Combine(dir, "undo-last-delete-" + look + ".png"), 560, 0); ud.Close();
                    var bd = ConfirmList.ForBigDelete(new DeleteSize { Items = 48211, Bytes = 23L * 1024 * 1024 * 1024 }, 3, null);
                    Snap.Save(bd, Path.Combine(dir, "big-delete-" + look + ".png"), 560, 0); bd.Close();
                    var sw = c.OpenSettings(null, "default");
                    Snap.Save(sw, Path.Combine(dir, "settings-default-fm-" + look + ".png"), 860, 760); sw.Go("general");
                    Snap.Save(sw, Path.Combine(dir, "settings-general-" + look + ".png"), 860, 760);
                    Snap.Save(sw, Path.Combine(dir, "settings-general-full-" + look + ".png"), 860, 1240);
                    sw.Go("about"); Snap.Save(sw, Path.Combine(dir, "settings-about-" + look + ".png"), 860, 900); sw.Close();   // 1.7.1: What powers Hallow Files
                }
            }
            Tidy16(app, Path.Combine(dir, "tidy"));   // 1.6
            V17(app, Path.Combine(dir, "v17"));       // 1.7
            Console.WriteLine("Snapshots in " + dir);
        }

        // ---- 1.7: the Tags column with your own tag names and a tag filter, the sidebar's TAGS / NETWORK (with +), a zip's
        // "Extract to...", the compare window's filters, the mirror summary and the result with Undo, and "Add a network location"
        // (also refusing FTP) - dark and light, normal and narrow. Made-up folders, shares and results only: nothing is listed,
        // copied, recycled or connected to.
        public static void V17(Application app, string dir)
        {
            Places.FakeSource = () => { var l = FakePlaces(); Places.AddSaved(l); return l; };
            ZipPath.FakeFile = p => string.Equals(p, Zip, StringComparison.OrdinalIgnoreCase);
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var od = Path.Combine(dir, light ? "light" : "dark");
                foreach (var wide in new[] { true, false })
                {
                    var tag = wide ? "normal" : "narrow"; double W = wide ? 1280 : 640, H = wide ? 800 : 560;
                    var c = Seeded();
                    c.S.NetPlaces.Add(new NetPlace { Name = "photos on nas", Path = @"\\nas\photos" });
                    c.S.NetPlaces.Add(new NetPlace { Name = "Studio projects", Path = @"\\office-pc\projects\2026" });
                    c.S.TagNames["red"] = "Urgent"; c.S.TagNames["blue"] = "Client"; TagColors.Custom = c.S.TagNames;
                    foreach (var kv in new Dictionary<string, string[]> { { "README.md", new[] { "red" } }, { "build.ps1", new[] { "blue", "green" } }, { "src", new[] { "yellow" } }, { "ROADMAP.md", new[] { "red", "purple" } }, { "HallowFiles.exe", new[] { "blue" } } }) c.Tags.AddFake(Path.Combine(Docs, kv.Key), kv.Value);
                    // the Tags column (sorted by tag) + TAGS and NETWORK in the sidebar
                    var w = Window(c, Docs, false, false, "details");
                    Fill(w.Panes[0], Projects()); w.Panes[0].SetColumns(new List<string> { "tags", "date", "type", "size" }); w.Panes[0].SetSort("tags", false); Select(w.Panes[0], "README.md");
                    Snap.Save(w, Path.Combine(od, "tags-column-" + tag + ".png"), W, H); w.ClosingForQuit = true; w.Close();
                    // filtered by a tag (its own name works too: tag:urgent)
                    w = Window(c, Docs, false, false, "details");
                    Fill(w.Panes[0], Projects()); w.Panes[0].SetColumns(new List<string> { "tags", "date", "size" }); w.Panes[0].FilterBox.Text = "tag:urgent";
                    Snap.Save(w, Path.Combine(od, "tag-filter-" + tag + ".png"), W, H); w.ClosingForQuit = true; w.Close();
                    // a zip: read only, with Extract to...
                    w = Window(c, Zip, false, false, "details");
                    Fill(w.Panes[0], ZipEntries()); Select(w.Panes[0], "CHANGELOG.md");
                    Snap.Save(w, Path.Combine(od, "zip-extract-to-" + tag + ".png"), W, H); w.ClosingForQuit = true; w.Close();
                    // compare: filters, then the mirror summary, then the result with Undo
                    double cwW = wide ? 940 : 640, cwH = wide ? 640 : 600;
                    var cw = new CompareWindow(c, Docs, @"E:\Backup\hallow-files", null) { Sync = true };
                    cw.Done(FakeCompare());
                    Snap.Save(cw, Path.Combine(od, "compare-" + tag + ".png"), cwW, cwH);
                    cw.SetFilter("changed");
                    Snap.Save(cw, Path.Combine(od, "compare-changed-" + tag + ".png"), cwW, cwH);
                    var mc = cw.MakeMirrorConfirm(true);
                    Snap.Save(mc, Path.Combine(od, "mirror-confirm-" + tag + ".png"), wide ? 540 : 440, 0); mc.Close();
                    cw.LastMirror = FakeMirrorLog(); cw.SetFilter("diff");
                    Snap.Save(cw, Path.Combine(od, "compare-mirrored-" + tag + ".png"), cwW, cwH); cw.Close();
                    // add a network location
                    var nd = new NetPlaceDialog(c, null); nd.PathBox.Text = @"\\nas\photos\2026"; nd.NameBox.Text = "Photos 2026";
                    Snap.Save(nd, Path.Combine(od, "add-network-" + tag + ".png"), wide ? 540 : 440, 0);
                    nd.PathBox.Text = "sftp://files.example.com/home"; nd.Validate(true);
                    Snap.Save(nd, Path.Combine(od, "add-network-ftp-" + tag + ".png"), wide ? 540 : 440, 0); nd.Close();
                }
            }
            TagColors.Custom = new Dictionary<string, string>();
            Console.WriteLine("1.7 snapshots in " + dir);
        }

        // ---- 1.8: sorting by date like Explorer (folders and files mixed, date groups, "Keep folders on top"), the View menu, and
        // Hallow Torrents' badges and column - a made-up Downloads folder and made-up torrents only (no pipe is opened, nothing is listed).
        public static void V18(Application app, string dir)
        {
            Places.FakeSource = FakePlaces;
            DateGroups.Now = () => T0;
            TorrentLink.FakeReply = () => FakeTorrents();
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var od = Path.Combine(dir, light ? "light" : "dark");
                foreach (var wide in new[] { true, false })
                {
                    var tag = wide ? "normal" : "narrow"; double W = wide ? 1280 : 640, H = wide ? 800 : 560;
                    var c = Seeded();
                    Func<string, MainWindow> shot = mode =>
                    {
                        c.S.FoldersOnTop = mode; c.S.GroupByDate = true;
                        var w = Window(c, Dl, false, false, "details"); w.Panes[0].SetView("details");
                        Fill(w.Panes[0], Downloads18()); w.Panes[0].SetColumns(new List<string> { "torrent", "date", "type", "size" }); w.Panes[0].SetSort("date", true);
                        c.Torrents.Use(TorrentLink.Parse(TorrentLink.Query()));
                        return w;
                    };
                    // sorted by date (Automatic: folders and files mixed by date), with the date groups and the torrent badges / column
                    var w1 = shot(FolderOrder.Auto); Select(w1.Panes[0], "Night.Sky.S01E04.1080p.mkv");
                    Snap.Save(w1, Path.Combine(od, "by-date-groups-" + tag + ".png"), W, H); w1.ClosingForQuit = true; w1.Close();
                    // Keep folders on top: Never (the same as Automatic for a date) and Always (folders first inside each group)
                    var w2 = shot(FolderOrder.Never);
                    Snap.Save(w2, Path.Combine(od, "folders-never-" + tag + ".png"), W, H); w2.ClosingForQuit = true; w2.Close();
                    var w3 = shot(FolderOrder.Always);
                    Snap.Save(w3, Path.Combine(od, "folders-always-" + tag + ".png"), W, H); w3.ClosingForQuit = true; w3.Close();
                    // a folded group, then ascending (oldest first: the groups turn round)
                    var w4 = shot(FolderOrder.Auto); var m4 = w4.Panes[0].Active.Model; m4.Groups.Key(DateGroups.Yesterday).Expanded = false;
                    Snap.Save(w4, Path.Combine(od, "folded-yesterday-" + tag + ".png"), W, H);
                    w4.Panes[0].SetSort("date", false);
                    Snap.Save(w4, Path.Combine(od, "oldest-first-" + tag + ".png"), W, H); w4.ClosingForQuit = true; w4.Close();
                    // Group by date off: still mixed by date, no headers; then by name: folders on top again (Automatic)
                    c.S.GroupByDate = false; c.S.FoldersOnTop = FolderOrder.Auto;
                    var w5 = Window(c, Dl, false, false, "details"); Fill(w5.Panes[0], Downloads18()); w5.Panes[0].SetColumns(new List<string> { "torrent", "date", "size" }); w5.Panes[0].SetSort("date", true);
                    c.Torrents.Use(TorrentLink.Parse(TorrentLink.Query()));
                    Snap.Save(w5, Path.Combine(od, "no-groups-" + tag + ".png"), W, H);
                    w5.Panes[0].SetSort("name", false);
                    Snap.Save(w5, Path.Combine(od, "by-name-folders-first-" + tag + ".png"), W, H); w5.ClosingForQuit = true; w5.Close();
                    c.S.GroupByDate = true;
                    // dual pane: both panes grouped by date
                    var w6 = Window(c, Dl, true, false, "details");
                    Fill(w6.Panes[0], Downloads18()); w6.Panes[0].SetSort("date", true);
                    Fill(w6.Panes[1], Photos()); w6.Panes[1].SetSort("date", true);
                    c.Torrents.Use(TorrentLink.Parse(TorrentLink.Query()));
                    Snap.Save(w6, Path.Combine(od, "dual-pane-groups-" + tag + ".png"), W, H); w6.ClosingForQuit = true; w6.Close();
                    // icons view: the same date order, no headers (the badges on the tiles)
                    var w7 = Window(c, Dl, false, false, "icons"); Fill(w7.Panes[0], Downloads18()); w7.Panes[0].SetView("icons"); w7.Panes[0].SetSort("date", true);
                    c.Torrents.Use(TorrentLink.Parse(TorrentLink.Query()));
                    Snap.Save(w7, Path.Combine(od, "icons-by-date-" + tag + ".png"), W, H); w7.ClosingForQuit = true; w7.Close();
                    // the View menu with "Group by date" and "Keep folders on top" (its choices drawn next to it)
                    var w8 = shot(FolderOrder.Auto); w8.Panes[0].SetView("details");
                    var menu = w8.MakeViewMenu(null);
                    var items = menu.Items.Cast<object>().ToList(); menu.Items.Clear();
                    var ic = new System.Windows.Controls.ItemsControl(); foreach (var it in items) ic.Items.Add(it);
                    var frame = (System.Windows.Controls.Border)menu.Template.LoadContent(); frame.Child = ic; frame.Width = 360; frame.HorizontalAlignment = HorizontalAlignment.Left; frame.Margin = new Thickness(16);
                    var mw = new Window { Content = frame, Background = Ui.Res("Bg"), Foreground = Ui.Res("Text"), FontFamily = new FontFamily("Segoe UI"), FontSize = 12.5 };
                    Snap.Save(mw, Path.Combine(od, "view-menu-" + tag + ".png"), wide ? 420 : 400, 0); mw.Close();
                    w8.ClosingForQuit = true; w8.Close();
                }
            }
            DateGroups.Now = () => DateTime.Now; TorrentLink.FakeReply = null;
            Console.WriteLine("1.8 snapshots in " + dir);
        }
        // ---- 1.8.1: Hallow's own dialog instead of Windows' MessageBox - the dialogs that replaced it, over the window they belong to,
        // dark and light, normal and narrow. Made-up folders and a fake Recycle Bin only: nothing is deleted, copied or installed.
        public static void V181(Application app, string dir)
        {
            Places.FakeSource = FakePlaces;
            BinFilter.Now = () => T0;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var od = Path.Combine(dir, light ? "light" : "dark");
                foreach (var wide in new[] { true, false })
                {
                    var tag = wide ? "normal" : "narrow"; double W = wide ? 1280 : 640, H = wide ? 800 : 560;
                    var c = Seeded(); c.Bin = new FakeRecycleBin();
                    // Empty the Recycle Bin (red: it can't be undone)
                    var w = Window(c, RecycleBin.Key, false, false, "details"); Fill(w.Panes[0], Recycled14());
                    Dialog(w, new Ask("Permanently delete " + Fmt.Count(Recycled14().Count, "item") + " in the Recycle Bin?", "This can't be undone.", "Delete for good", "Cancel", true), Path.Combine(od, "dialog-empty-bin-" + tag + ".png"), W, H);
                    w.ClosingForQuit = true; w.Close();
                    // F5 to the other pane (Settings: ask before copying to the other pane)
                    w = Window(c, Pics, true, false, "details"); Fill(w.Panes[0], Photos()); Select(w.Panes[0], "Sunset over the bay.jpg");
                    Dialog(w, new Ask("Copy 3 items to the other pane?", @"Into C:\Users\you\Documents", "Copy", "Cancel", false), Path.Combine(od, "dialog-copy-pane-" + tag + ".png"), W, H);
                    // the update question, and "a copy is still running" (one button)
                    Dialog(w, new Ask("Install Hallow Files v1.9 now?", "It downloads from GitHub, checks the file, and reopens by itself with your tabs.", "Install update", "Not now", false), Path.Combine(od, "dialog-update-" + tag + ".png"), W, H);
                    Dialog(w, new Ask("Update Hallow Files", "A copy or move is still running - update when it's done.", "Close", null, false), Path.Combine(od, "dialog-busy-" + tag + ".png"), W, H);
                    w.ClosingForQuit = true; w.Close();
                    // find duplicates: Move to the Recycle Bin (red), over its own window
                    var dw = new DupesWindow(c, @"C:\Users\you\Pictures", null);
                    var dr = FakeDupes(); Dupes.KeepNewest(dr.Groups); dw.Done(dr);
                    var parts = Dupes.ConfirmText(Dupes.ToDelete(dr.Groups)).Split(new[] { "\n\n" }, 2, StringSplitOptions.None);
                    Dialog(dw, new Ask(parts[0], parts[1], "Move to the Recycle Bin", "Cancel", true), Path.Combine(od, "dialog-duplicates-" + tag + ".png"), wide ? 960 : 640, wide ? 680 : 560);
                    dw.Close();
                    // compare folders: Copy newer
                    var cw = new CompareWindow(c, @"C:\Users\you\Documents\Projects\hallow-files", @"E:\Backup\hallow-files", null) { Sync = true };
                    cw.Done(FakeCompare());
                    Dialog(cw, new Ask("Copy 4 items to the right?", @"Into E:\Backup\hallow-files." + "\n\n1 of them replace an older copy there - Windows asks before replacing.\n\nNothing is deleted on either side.", "Copy newer", "Cancel", false), Path.Combine(od, "dialog-copy-newer-" + tag + ".png"), wide ? 940 : 640, wide ? 640 : 560);
                    cw.Close();
                    // resize / convert: a folder name Windows doesn't allow (one button, over the small dialog)
                    var rd = new ResizeDialog(new ResizeOptions { Format = "jpg", LongSide = 1920, Quality = 85, Folder = "Resized" }, 9, null);
                    Dialog(rd, new Ask("Pick another folder name", "That isn't a folder name Windows allows.", "Close", null, false), Path.Combine(od, "dialog-folder-name-" + tag + ".png"), wide ? 460 : 400, 0);
                    rd.Close();
                }
            }
            BinFilter.Now = () => DateTime.Now;
            Console.WriteLine("1.8.1 snapshots in " + dir);
        }
        // 1.8.1: a dialog card on its dimmed backdrop over a window's page, as it shows over that window
        static void Dialog(Window under, Ask a, string path, double width, double height)
        {
            var page = under.Content as UIElement; under.Content = null;
            a.MarkSafe(); var card = a.Card; ((System.Windows.Controls.Grid)a.Content).Children.Remove(card); a.Close();
            var g = new System.Windows.Controls.Grid(); g.Children.Add(page); g.Children.Add(new System.Windows.Controls.Border { Background = Ask.DimBrush() }); g.Children.Add(card);
            var w = new Window { Content = g, Background = under.Background, Foreground = under.Foreground, FontFamily = under.FontFamily, FontSize = under.FontSize };
            Snap.Save(w, path, width, height);
            g.Children.Clear(); w.Content = null; under.Content = page;
        }
        static List<FileEntry> Downloads18()
        {
            var f = Dl;
            return new List<FileEntry> {
                F(f, "Night.Sky.S01E05.1080p.mkv", 1610000000, 0.08), F(f, "Night.Sky.S01E04.1080p.mkv", 1580000000, 0.15), D(f, "Made.Up.Show.S01", 0.2, -1), F(f, "concert-2026.mkv", 3900000000, 0.3),
                F(f, "invoice-1182.pdf", 48211, 1.0), D(f, "Lisbon photos", 1.2, -1), F(f, "Made.Up.Film.2024.1080p.mkv", 2100000000, 1.4),
                F(f, "setup-tool.exe", 18400000, 2.2), F(f, "notes.txt", 920, 3.5), D(f, "broken-release", 3.6, -1),
                D(f, "Old project", 6, -1), F(f, "report.docx", 31200, 9),
                F(f, "Budget 2026.xlsx", 31200, 13), F(f, "theme.json", 1290, 20),
                F(f, "trip.zip", 210000000, 35), D(f, "Fonts", 50, -1),
                F(f, "song.flac", 38000000, 120), F(f, "clip.mp4", 48211000, 250),
                F(f, "photos-2025.zip", 410000000, 400), D(f, "2025 taxes", 600, -1),
                F(f, "manual-2021.pdf", 2100000, 1800), F(f, "old-game.iso", 4200000000, 5500) };
        }
        // made-up torrents in the made-up Downloads (the names match case-insensitively, like the real thing)
        static string FakeTorrents()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Func<string, string, string, double, long, long, string, bool, string> t = (name, state, status, p, down, up, eta, done) =>
                "{\"hash\":\"" + Math.Abs(name.GetHashCode()).ToString("x8") + "00000000000000000000000000000000\",\"name\":" + Family.Json(name) + ",\"savePath\":" + Family.Json(Dl) + ",\"state\":\"" + state + "\",\"status\":\"" + status +
                "\",\"progress\":" + p.ToString(inv) + ",\"downBps\":" + down + ",\"upBps\":" + up + ",\"eta\":" + eta + ",\"paused\":" + (status == "paused" ? "true" : "false") + ",\"complete\":" + (done ? "true" : "false") + "}";
            var items = new[] {
                t("Made.Up.Show.S01", "Downloading", "downloading", 0.4513, 3355443, 41943, "1260", false),
                t("night.sky.s01e05.1080p.mkv", "Seeding", "seeding", 1, 0, 524288, "null", true),
                t("concert-2026.mkv", "Done", "done", 1, 0, 0, "null", true),
                t("Made.Up.Film.2024.1080p.mkv", "Paused", "paused", 0.62, 0, 0, "null", false),
                t("broken-release", "Error", "error", 0.03, 0, 0, "null", false),
                t("Somewhere.Else.2026", "Downloading", "downloading", 0.1, 1000, 0, "99", false) };
            return "ok {\"count\":" + items.Length + ",\"torrents\":[" + string.Join(",", items) + "]}";
        }

        static TidyLog FakeMirrorLog()
        {
            var l = new TidyLog { Title = "Mirrored hallow-files to hallow-files", WhenUtc = AutoClean.Stamp(T0.ToUniversalTime()) };
            foreach (var n in new[] { "src\\Compare.cs", "src\\Tags.cs", "tests\\FilesTests12.cs", "README.md", "src\\App.cs", "src\\Theme.xaml", "icon.png" }) l.Copied.Add(new TidyCopy { Path = @"E:\Backup\hallow-files\" + n });
            foreach (var n in new[] { "README.md", "src\\App.cs", "src\\Theme.xaml", "icon.png", "notes.txt" }) l.Recycled.Add(new TidyRecycled { Path = @"E:\Backup\hallow-files\" + n, Size = 9000 });
            return l;
        }

        // ---- 1.6: Tidy up - the suggestion bar, the preview (sort + junk), the confirmation, the result with Undo, the history and the
        // Home card, dark and light, normal and narrow. Made-up folders and a made-up history only: nothing is listed, moved or recycled.
        public static void Tidy16(Application app, string dir)
        {
            Places.FakeSource = FakePlaces;
            TidyEnv.Current = TidyEnv.Made(); TidyWindow.Now = () => T0.ToUniversalTime();
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var od = Path.Combine(dir, light ? "light" : "dark");
                foreach (var wide in new[] { false, true })
                {
                    var tag = wide ? "normal" : "narrow";
                    // the suggestion bar over Downloads (the window's minimum width when narrow)
                    var c = Seeded(); c.TidyLogs = FakeTidyHistory();
                    var w = Window(c, Dl, false, false, "details");
                    Fill(w.Panes[0], DownloadsMess()); Select(w.Panes[0], "IMG_4410.jpg");
                    Snap.Save(w, Path.Combine(od, "suggestion-bar-" + tag + ".png"), wide ? 1280 : 640, wide ? 800 : 520); w.ClosingForQuit = true; w.Close();
                    // Home, with the Tidy up card
                    w = Window(c, null, false, false, "details");
                    Snap.Save(w, Path.Combine(od, "home-card-" + tag + ".png"), wide ? 1280 : 640, wide ? 800 : 980); w.ClosingForQuit = true; w.Close();
                    double tw = wide ? 920 : 560, th = wide ? 700 : 640;
                    // the preview: sort
                    var t = TidySnapWindow(c, !wide);
                    Snap.Save(t, Path.Combine(od, "tidy-sort-" + tag + ".png"), tw, th);
                    // the preview: junk
                    t.Tab = "junk"; t.Fill();
                    Snap.Save(t, Path.Combine(od, "tidy-junk-" + tag + ".png"), tw, th);
                    Snap.Save(t, Path.Combine(od, "tidy-junk-full-" + tag + ".png"), tw, 1500);   // every group, the review ones too
                    // the confirmation
                    var cf = t.MakeConfirm();
                    Snap.Save(cf, Path.Combine(od, "confirm-" + tag + ".png"), wide ? 540 : 420, 0); cf.Close();
                    // the result with Undo
                    t.ShowResult(FakeTidyResult());
                    Snap.Save(t, Path.Combine(od, "result-" + tag + ".png"), tw, wide ? 520 : 560);
                    // history
                    t.ShowHistory();
                    Snap.Save(t, Path.Combine(od, "history-" + tag + ".png"), tw, wide ? 560 : 600);
                    t.Close();
                }
            }
            Console.WriteLine("Tidy up snapshots in " + dir);
        }
        const string Dl = @"C:\Users\you\Downloads";
        static TidyWindow TidySnapWindow(Controller c, bool narrow)
        {
            var t = new TidyWindow(c, null, "sort", null, TidyEnv.Current) { Sync = true };
            t.SetNarrow(narrow);
            t.Plans(FakeSortPlan(), FakeJunkPlan());
            return t;
        }
        static DateTime L(double daysAgo) { return T0.AddDays(-daysAgo); }
        static List<FileEntry> DownloadsMess()
        {
            var f = Dl; var l = new List<FileEntry> { D(f, "Lisbon photos", 30, -1) };
            string[] n = { "IMG_4410.jpg", "IMG_4411.jpg", "IMG_4412.jpg", "Screenshot 2026-11-20.png", "invoice-1182.pdf", "Lease.pdf", "Budget 2026.xlsx", "notes.txt", "photos-2025.zip", "fonts.7z", "HallowSetup-2.4.exe", "vlc-3.0.21-win64.exe", "clip.mp4", "song.flac", "theme.json", "build.ps1", "old.crdownload", "My app.lnk" };
            long[] s = { 3100000, 2900000, 3300000, 812331, 48211, 812331, 31200, 920, 210000000, 4100000, 18400000, 42000000, 48211000, 38000000, 1290, 2210, 1200000, 900 };
            for (int i = 0; i < n.Length; i++) l.Add(F(f, n[i], s[i], 1 + i * 2.5));
            return l;
        }
        static TidyItem Mv(string name, string folder, long size, double days, string note)
        {
            var dest = Path.Combine(Dl, folder, note != null ? note : name);
            return new TidyItem { Path = Path.Combine(Dl, name), Dest = dest, IsMove = true, On = true, Size = size, Modified = L(days), Note = note != null ? "renamed " + note + " (a file with that name is already there)" : null };
        }
        static TidyPlan FakeSortPlan()
        {
            var p = new TidyPlan { Folder = Dl, Mode = "type" };
            Func<string, string, bool, TidyGroup> g = (key, icon, exists) => new TidyGroup { Key = key, Title = key, Icon = icon, Hint = "into " + key + "\\" + (exists ? " (already there)" : " (new folder)") };
            var pics = g("Pictures", "image", true);
            foreach (var x in new[] { "IMG_4410.jpg", "IMG_4411.jpg", "IMG_4412.jpg", "IMG_4413.jpg", "IMG_4415.jpg", "Screenshot 2026-11-20.png", "Screenshot 2026-11-21.png", "wallpaper.webp", "scan.heic", "meme.gif", "logo.svg", "avatar.png" }.Select((x, i) => Mv(x, "Pictures", 1200000 + i * 431071, 2 + i, null))) pics.Items.Add(x);
            pics.Items[2] = Mv("IMG_4412.jpg", "Pictures", 3300000, 4, "IMG_4412 (2).jpg");
            var docs = g("Documents", "file-lines", false);
            foreach (var x in new[] { "invoice-1182.pdf", "Lease.pdf", "Budget 2026.xlsx", "notes.txt", "Trip plan.docx", "boarding-pass.pdf" }.Select((x, i) => Mv(x, "Documents", 48211 + i * 91000, 3 + i * 4, null))) docs.Items.Add(x);
            var arc = g("Archives", "file-zipper", false); arc.Items.Add(Mv("photos-2025.zip", "Archives", 210000000, 40, null)); arc.Items.Add(Mv("fonts.7z", "Archives", 4100000, 22, null)); arc.Items.Add(Mv("drivers.zip", "Archives", 61000000, 70, null));
            var inst = g("Installers", "box-open", false); inst.Items.Add(Mv("HallowSetup-2.4.exe", "Installers", 18400000, 12, null)); inst.Items.Add(Mv("vlc-3.0.21-win64.exe", "Installers", 42000000, 50, null));
            var vid = g("Videos", "film", false); vid.Items.Add(Mv("clip.mp4", "Videos", 48211000, 6, null)); vid.Items[0].On = false;
            var other = g("Other", "file", false); other.Items.Add(Mv("font.ttf", "Other", 412000, 90, null));
            p.Groups.AddRange(new[] { pics, vid, docs, arc, inst, other });
            p.Skip("shortcuts"); p.Skip("shortcuts"); p.Skip("downloads still in progress"); p.Skip("files in use");
            return p;
        }
        static TidyItem Jk(string path, long size, double days, bool on, string note, bool dir)
        {
            return new TidyItem { Path = path, Size = size, Modified = L(days), On = on, Note = note, IsDir = dir };
        }
        static TidyPlan FakeJunkPlan()
        {
            var p = new TidyPlan { Folder = Dl, Mode = "junk" };
            var part = new TidyGroup { Key = "partial", Title = "Leftover partial downloads", Icon = "file-arrow-down", Hint = "Unfinished downloads older than a day" };
            part.Items.Add(Jk(Dl + @"\ubuntu-24.04.iso.crdownload", 1840000000, 9, true, "9 days ago", false)); part.Items.Add(Jk(Dl + @"\movie.mkv.part", 412000000, 21, true, "21 days ago", false)); part.Items.Add(Jk(Dl + @"\a7f3.tmp", 81000, 4, true, "4 days ago", false));
            var inst = new TidyGroup { Key = "installers", Title = "Old installers", Icon = "box-open", Hint = "Setup files downloaded more than 30 days ago" };
            inst.Items.Add(Jk(Dl + @"\vlc-3.0.21-win64.exe", 42000000, 50, true, "1 month ago", false)); inst.Items.Add(Jk(Dl + @"\ChromeSetup.exe", 1400000, 120, true, "4 months ago", false)); inst.Items.Add(Jk(Dl + @"\python-3.13.0-amd64.msi", 27000000, 75, true, "2 months ago", false));
            var empty = new TidyGroup { Key = "empty", Title = "Empty folders", Icon = "folder-open", Hint = "Folders with nothing in them" };
            empty.Items.Add(Jk(Dl + @"\New folder", 0, 30, true, null, true)); empty.Items.Add(Jk(Dl + @"\Lisbon photos\export", 0, 60, true, null, true));
            var dup = new TidyGroup { Key = "dupes", Title = "Duplicates", Icon = "clone", Review = true, Hint = "Identical files - the copy in the better place (else the newest) is kept" };
            dup.Items.Add(Jk(Dl + @"\Lease (1).pdf", 812331, 60, false, @"same as ~\Documents\Lease.pdf (kept)", false)); dup.Items.Add(Jk(Dl + @"\wedding-full.mp4", 1480000000, 3, false, @"same as ~\Pictures\Wedding\wedding-full.mp4 (kept)", false));
            var big = new TidyGroup { Key = "big", Title = "Big files not opened in 6 months", Icon = "hard-drive", Review = true, Hint = "Over 500 MB - for you to look at; nothing is ticked" };
            big.Items.Add(Jk(Dl + @"\Lisbon photos\raw-backup.zip", 6100000000, 300, false, "last used 10 months ago", false)); big.Items.Add(Jk(Dl + @"\Win11_24H2.iso", 5400000000, 400, false, "last used 1 year ago", false));
            var temp = new TidyGroup { Key = "temp", Title = "Old temporary files", Icon = "clock-rotate-left", Review = true, Hint = "Your own temp folder, older than 7 days and not in use" };
            foreach (var x in new[] { "setup-log.txt", "chrome_drag1234.png", "msedge_installer.log", "tmp9A2F.tmp", "vscode-crash.dmp", "install_7z.exe" }.Select((n, i) => Jk(@"C:\Users\you\AppData\Local\Temp\" + n, 81000 + i * 2400000, 10 + i * 5, false, (10 + i * 5) + " days ago", false))) temp.Items.Add(x);
            p.Groups.AddRange(new[] { part, inst, empty, dup, big, temp });
            p.Skip("downloads newer than a day");
            return p;
        }
        static TidyLog FakeTidyResult()
        {
            var log = new TidyLog { Id = "snap", Title = "Sorted Downloads", Folder = Dl, WhenUtc = AutoClean.Stamp(T0.ToUniversalTime()) };
            var folders = new[] { "Pictures", "Documents", "Archives", "Installers", "Videos" };
            for (int i = 0; i < 42; i++) log.Moves.Add(new TidyMove { From = Dl + @"\f" + i, To = Dl + "\\" + folders[i % 5] + @"\f" + i });
            log.Recycled.Add(new TidyRecycled { Path = Dl + @"\movie.mkv.part", Size = 1400000000, WhenUtc = log.WhenUtc }); log.Recycled.Add(new TidyRecycled { Path = Dl + @"\vlc.exe", Size = 532000000, WhenUtc = log.WhenUtc });
            log.Skipped.Add("ubuntu-24.04.iso.crdownload - too big for the Recycle Bin - skipped, nothing was deleted");
            log.Summary = log.Text();
            return log;
        }
        static TidyHistory FakeTidyHistory()
        {
            var h = new TidyHistory(); var t = T0.ToUniversalTime();
            Func<string, double, int, long, bool, bool, TidyLog> lg = (title, daysAgo, moves, bytes, auto, undone) =>
            {
                var l = new TidyLog { Id = title, Title = title, Auto = auto, Undone = undone, Folder = Dl, WhenUtc = AutoClean.Stamp(t.AddDays(-daysAgo)) };
                for (int i = 0; i < moves; i++) l.Moves.Add(new TidyMove { From = Dl + @"\x" + i, To = Dl + @"\" + (i % 3 == 0 ? "Pictures" : i % 3 == 1 ? "Documents" : "Archives") + @"\x" + i });
                if (bytes > 0) l.Recycled.Add(new TidyRecycled { Path = Dl + @"\y", Size = bytes, WhenUtc = l.WhenUtc });
                l.Summary = l.Text(); return l;
            };
            h.Items.Add(lg("Sorted new downloads", 0.02, 2, 0, true, false));
            h.Items.Add(lg("Cleared junk in Downloads", 2, 0, 1932735283, false, false));
            h.Items.Add(lg("Sorted Desktop", 9, 27, 0, false, true));
            h.Items.Add(lg("Sorted Downloads", 30, 112, 0, false, false));
            return h;
        }

        // ---- 1.3 made-up content
        const string PhoneCam = @"mtp:\Pixel 8\Internal shared storage\DCIM\Camera", Seven = @"C:\Users\you\Downloads\photos-2025.7z";
        static void SeedWorkspaces(Controller c)
        {
            Func<string, bool, string[], string[], Workspace> ws = (name, dual, a, b) => { var w = new Workspace { Name = name, Dual = dual }; w.Panes.Add(new PaneState { Tabs = a.Select(p => new TabState { Path = p }).ToList() }); if (b != null) w.Panes.Add(new PaneState { Tabs = b.Select(p => new TabState { Path = p }).ToList() }); return w; };
            c.S.Workspaces = new List<Workspace> { ws("Hallow dev", true, new[] { Docs, Docs + @"\src", Docs + @"\tests" }, new[] { @"E:\Backup\hallow-files" }), ws("Photos sorting", false, new[] { Pics, @"C:\Users\you\Pictures" }, null), ws("Taxes 2026", false, new[] { @"C:\Users\you\Documents\Taxes" }, null) };
        }
        static List<FileEntry> PhonePhotos()
        {
            var f = PhoneCam; var l = new List<FileEntry>();
            string[] names = { "PXL_20261122_101500.jpg", "PXL_20261122_101512.jpg", "PXL_20261122_101530.jpg", "PXL_20261123_183011.jpg", "PXL_20261123_183044.jpg", "PXL_20261124_091200.jpg", "PXL_20261124_091233.mp4", "PXL_20261125_120000.jpg", "PXL_20261125_120015.jpg", "PXL_20261126_201900.jpg", "PXL_20261126_201945.jpg", "PXL_20261127_074500.jpg", "PXL_20261127_074512.jpg", "PXL_20261127_190000.mp4" };
            for (int i = 0; i < names.Length; i++)
            {
                var e = F(f, names[i], names[i].EndsWith(".mp4") ? 182000000 + i * 1000 : 3100000 + i * 91071, 6 - i * 0.4); e.Virtual = true; e.DevObject = "o" + i;
                e.Thumb = names[i].EndsWith(".mp4") ? (ImageSource)Picture(20 + i, 160, 90) : Picture(10 + i, 160, 120);
                l.Add(e);
            }
            return l;
        }
        static List<FileEntry> SevenEntries()
        {
            var f = Seven; var l = new List<FileEntry> { D(f, "2025-06 Lisbon", 120, -1), D(f, "2025-08 Alps", 90, -1) };
            foreach (var x in new[] { F(f, "beach.jpg", 4100000, 150), F(f, "sunset.jpg", 3800000, 150), F(f, "family.png", 7200000, 140), F(f, "notes.txt", 1200, 130), F(f, "video.mp4", 98000000, 125) }) l.Add(x);
            foreach (var e in l) { e.Virtual = true; e.ZipEntry = e.Name + (e.IsDir ? "/" : ""); if (!e.IsDir) e.Attr |= Native.AttrReadOnly; }
            return l;
        }
        static DupResult FakeDupes()
        {
            var t = new DateTime(2026, 11, 20, 10, 0, 0);
            Func<long, string[], double[], DupGroup> g = (size, paths, days) => { var x = new DupGroup { Size = size, Hash = "x" }; for (int i = 0; i < paths.Length; i++) x.Files.Add(new DupFile { Path = paths[i], Size = size, Modified = t.AddDays(-days[i]) }); return x; };
            return new DupResult { Scanned = 48211, Hashed = 1932, Groups = new List<DupGroup> {
                g(1480000000, new[] { @"C:\Users\you\Pictures\Wedding\wedding-full.mp4", @"C:\Users\you\Downloads\wedding-full.mp4" }, new[] { 200.0, 3 }),
                g(412000000, new[] { @"C:\Users\you\Pictures\Phone backup\PXL_20260611_090000.mp4", @"C:\Users\you\Pictures\Lisbon 2026\clip.mp4", @"C:\Users\you\Desktop\clip (1).mp4" }, new[] { 160.0, 150, 12 }),
                g(8400000, new[] { @"C:\Users\you\Pictures\Lisbon 2026\Sunset over the bay.jpg", @"C:\Users\you\Pictures\Edited\Sunset over the bay.jpg" }, new[] { 4.0, 2 }),
                g(3100000, new[] { @"C:\Users\you\Pictures\Phone backup\PXL_20261122_101500.jpg", @"C:\Users\you\Pictures\Lisbon 2026\IMG_2041.jpg" }, new[] { 6.0, 4 }),
                g(812331, new[] { @"C:\Users\you\Documents\Lease.pdf", @"C:\Users\you\Downloads\Lease (1).pdf", @"C:\Users\you\Downloads\Lease (2).pdf" }, new[] { 90.0, 60, 30 }) } };
        }
        static CmpResult FakeCompare()
        {
            var t = new DateTime(2026, 11, 27, 10, 0, 0, DateTimeKind.Utc);
            Func<string, bool, long, double, long, double, string, CmpItem> it = (rel, dir, ls, ld, rs, rdays, st) => new CmpItem { Rel = rel, IsDir = dir, LSize = ls, LTime = t.AddDays(-ld), RSize = rs, RTime = t.AddDays(-rdays), State = st };
            return new CmpResult { Items = new List<CmpItem> {
                it("README.md", false, 4120, 0.1, 3980, 6, "left-newer"), it("ROADMAP.md", false, 2210, 2, 2210, 2, "same"), it("build.ps1", false, 1840, 1, 1840, 1, "same"),
                it("src", true, 0, 1, 0, 6, "same"), it("src\\App.cs", false, 35246, 0.2, 33120, 6, "left-newer"), it("src\\Compare.cs", false, 18100, 0.1, -1, 0, "left-only"),
                it("src\\Tags.cs", false, 14200, 0.1, -1, 0, "left-only"), it("src\\Theme.xaml", false, 31748, 9, 31748, 3, "right-newer"), it("tests\\FilesTests12.cs", false, 16400, 0.1, -1, 0, "left-only"),
                it("notes.txt", false, -1, 0, 920, 30, "right-only"), it("icon.png", false, 8250, 40, 8312, 40, "differ") } };
        }
        const string Docs = @"C:\Users\you\Documents\Projects\hallow-files", Pics = @"C:\Users\you\Pictures\Lisbon 2026";
        const string Zip = @"C:\Users\you\Documents\Projects\hallow-files\release-1.0.zip", Cloud = @"C:\Users\you\OneDrive\Documents";
        static List<FileEntry> ZipEntries()
        {
            var f = Zip; var l = new List<FileEntry> { D(f, "docs", 3, -1), D(f, "icons", 3, -1) };
            foreach (var x in new[] { F(f, "HallowFiles.exe", 512 * 1024 + 4231, 0.05), F(f, "README.txt", 2270, 0.05), F(f, "CHANGELOG.md", 1840, 0.05), F(f, "INSTALL.bat", 90, 0.05), F(f, "Install.ps1", 2609, 0.05), F(f, "FontAwesome-LICENSE.txt", 7427, 40) }) l.Add(x);
            foreach (var e in l) { e.Virtual = true; e.ZipEntry = e.Name + (e.IsDir ? "/" : ""); if (!e.IsDir) e.Attr |= Native.AttrReadOnly; }
            return l;
        }
        static List<FileEntry> CloudFiles()
        {
            var f = Cloud;
            var l = new List<FileEntry> { D(f, "Receipts", 3, -1), D(f, "Taxes", 40, -1) };
            l[1].Attr |= Native.AttrRecallOnOpen;
            Func<string, long, double, uint, FileEntry> x = (n, size, days, attr) => { var e = F(f, n, size, days); e.Attr |= attr; e.Created = Ft(days + 120); return e; };
            l.Add(x("Budget 2026.xlsx", 48211, 1, 0)); l.Add(x("Lease.pdf", 812331, 90, Native.AttrRecallOnDataAccess)); l.Add(x("Passport scan.png", 2100000, 300, Native.AttrPinned));
            l.Add(x("Notes.txt", 920, 0.2, 0)); l.Add(x("Trip plan.docx", 31200, 12, Native.AttrRecallOnDataAccess)); l.Add(x("Wedding video.mp4", 1480000000, 200, Native.AttrRecallOnDataAccess));
            l.Add(x("Recipes.md", 4120, 7, Native.AttrPinned)); l.Add(x("Old photos.zip", 210000000, 500, Native.AttrUnpinned));
            foreach (var e in l) if (e.Created == 0) e.Created = Ft(400);
            return l;
        }
        static List<FileEntry> WithProps(List<FileEntry> l)
        {
            int i = 0;
            foreach (var e in l)
            {
                e.Created = e.Modified;
                if (e.Ext == ".jpg") { var w = 4032 - (i % 3) * 1000; e.PropsArrived(w + " x " + (w * 3 / 4), (long)w * (w * 3 / 4), null, 0); }
                else if (e.Ext == ".png") e.PropsArrived("12000 x 3000", 12000L * 3000, null, 0);
                else if (e.Ext == ".mp4") e.PropsArrived("3840 x 2160", 3840L * 2160, PropCache.FormatDuration(TimeSpan.FromSeconds(97).Ticks), TimeSpan.FromSeconds(97).Ticks);
                i++;
            }
            return l;
        }
        static List<FileEntry> Recycled()
        {
            var f = ShellRecycleBin.Folder; var l = new List<FileEntry>();
            Action<string, long, double, string, bool> x = (n, size, days, from, dir) => { var e = dir ? D(f, n, days, -1) : F(f, n, size, days); e.Virtual = true; e.RelFolder = from; e.Tag = "fake:" + n; e.Created = e.Modified; l.Add(e); };
            x("old draft.docx", 31200, 0.1, @"C:\Users\you\Documents", false); x("IMG_1999.jpg", 2400000, 2, @"C:\Users\you\Pictures\Lisbon 2026", false);
            x("node_modules", 0, 5, @"C:\Users\you\Documents\Projects\site", true); x("setup (1).exe", 81000000, 9, @"C:\Users\you\Downloads", false);
            x("notes copy.txt", 1200, 14, @"C:\Users\you\Desktop", false); x("Screenshot 2026-11-02.png", 812331, 25, @"C:\Users\you\Hallow Captures\2026-11", false);
            return l;
        }
        // 1.4: more deleted items, from two drives and a share
        static List<FileEntry> Recycled14()
        {
            var l = Recycled(); var f = ShellRecycleBin.Folder;
            Action<string, long, double, string> x = (n, size, days, from) => { var e = F(f, n, size, days); e.Virtual = true; e.RelFolder = from; e.Tag = "fake:" + n; e.Created = e.Modified; l.Add(e); };
            x("Elden Ring backup.zip", 4200000000, 41, @"D:\Backups"); x("gameplay 2026-10-30.mp4", 1900000000, 29, @"D:\Videos\Hallow Captures");
            x("Lease (2).pdf", 812331, 0.3, @"C:\Users\you\Downloads"); x("beach.jpg", 4100000, 0.05, @"C:\Users\you\Pictures\Lisbon 2026"); x("mix.flac", 38000000, 60, @"\\nas\media\Music");
            return l;
        }
        static Controller Seeded()
        {
            var c = new Controller(true, null);
            c.S.RecentFiles = new List<string> { Docs + @"\README.md", Pics + @"\Sunset over the bay.jpg", @"C:\Users\you\Downloads\invoice-1182.pdf", @"C:\Users\you\Documents\Budget 2026.xlsx" };
            c.S.Pins = new List<string> { @"C:\Users\you\Desktop", @"C:\Users\you\Downloads", @"C:\Users\you\Documents\Projects", @"C:\Users\you\Pictures\Lisbon 2026", @"D:\Games" };
            c.S.Recent = new List<string> { Docs, Pics, @"C:\Users\you\Downloads", @"D:\Games\Steam\steamapps", @"C:\Users\you\Hallow Captures\2026-11", @"\\nas\media\Films" };
            return c;
        }
        static MainWindow Window(Controller c, string path, bool dual, bool preview, string view)
        {
            var ws = new WindowState { Dual = dual, Preview = preview };
            ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = path, View = view }, new TabState { Path = @"C:\Users\you\Downloads" }, new TabState { Path = null } } });
            if (dual) ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = Pics, View = "details" } } });
            var w = new MainWindow(c, ws);
            return w;
        }
        static void Fill(Pane p, List<FileEntry> entries) { if (p.Active.Model != null) { p.Active.Model.LoadFake(entries); p.UpdateStatus(); } }
        static FileEntry Select(Pane p, params string[] names)
        {
            FileEntry first = null;
            foreach (var e in p.Active.Model.View.Items) if (names.Contains(e.Name)) { p.List.SelectedItems.Add(e); if (first == null) first = e; }
            return first;
        }

        static List<Place> FakePlaces()
        {
            return new List<Place> {
                new Place { Name = "Home", Icon = "house", Group = "home" },
                new Place { Name = "Desktop", Path = @"C:\Users\you\Desktop", Icon = "desktop", Group = "folders" },
                new Place { Name = "Downloads", Path = @"C:\Users\you\Downloads", Icon = "download", Group = "folders" },
                new Place { Name = "Documents", Path = @"C:\Users\you\Documents", Icon = "file-lines", Group = "folders" },
                new Place { Name = "Pictures", Path = @"C:\Users\you\Pictures", Icon = "image", Group = "folders" },
                new Place { Name = "Music", Path = @"C:\Users\you\Music", Icon = "music", Group = "folders" },
                new Place { Name = "Videos", Path = @"C:\Users\you\Videos", Icon = "film", Group = "folders" },
                new Place { Name = "Hallow Captures", Path = @"C:\Users\you\Hallow Captures", Icon = "image", Group = "folders" },
                new Place { Name = "OneDrive", Path = @"C:\Users\you\OneDrive", Icon = "cloud", Group = "folders" },
                new Place { Name = "Recycle Bin", Path = RecycleBin.Key, Icon = "trash-can", Group = "folders" },
                new Place { Name = "C:", Path = @"C:\", Icon = "hard-drive", Group = "drives", Free = 412L << 30, Total = 931L << 30 },
                new Place { Name = "D:", Path = @"D:\", Icon = "hard-drive", Group = "drives", Free = 96L << 30, Total = 1863L << 30 },
                new Place { Name = "Pixel 8", Path = @"mtp:\Pixel 8", Icon = "mobile-screen", Group = "devices" },
                new Place { Name = "media", Path = @"\\nas\media", Icon = "network-wired", Group = "network" } };
        }

        // ---- made-up folders
        static long Ft(double daysAgo) { return T0.AddDays(-daysAgo).ToUniversalTime().ToFileTimeUtc(); }
        static FileEntry F(string folder, string name, long size, double days) { var e = new FileEntry(folder, name, Native.AttrArchive, size, Ft(days)); e.Icon = TypeIcon(e, 16); return e; }
        static FileEntry D(string folder, string name, double days, long folderSize) { var e = new FileEntry(folder, name, Native.AttrDirectory, 0, Ft(days)); e.Icon = TypeIcon(e, 16); e.Thumb = TypeIcon(e, 76); if (folderSize >= 0) e.FolderSize = folderSize; return e; }
        static List<FileEntry> Projects()
        {
            var f = Docs;
            var l = new List<FileEntry> { D(f, "src", 0.2, -1), D(f, "tests", 0.3, -1), D(f, "package", 1.5, -1), D(f, "tools", 6, -1), D(f, "docs", 12, -1), D(f, ".git", 0.1, -1) };
            l[5].Attr |= Native.AttrHidden;
            l.Add(F(f, "README.md", 14822, 0.1)); l.Add(F(f, "ROADMAP.md", 3120, 0.4)); l.Add(F(f, "build.ps1", 2210, 0.5)); l.Add(F(f, "HallowFiles.exe", 512 * 1024 + 4231, 0.05));
            l.Add(F(f, "FontAwesome-LICENSE.txt", 7427, 40)); l.Add(F(f, ".gitignore", 96, 3)); l.Add(F(f, "notes 2.txt", 920, 9)); l.Add(F(f, "notes 10.txt", 1820, 8)); l.Add(F(f, "notes 1.txt", 410, 10));
            l.Add(F(f, "design.pdf", 2100000 / 1, 21)); l.Add(F(f, "screenshot.png", 812331, 2)); l.Add(F(f, "release-1.0.zip", 1240000, 0.04)); l.Add(F(f, "settings.json", 1290, 1));
            l.Add(F(f, "demo.mp4", 48211000, 5));
            return l;
        }
        static List<FileEntry> Photos()
        {
            var f = Pics; var l = new List<FileEntry> { D(f, "Edited", 2, -1), D(f, "Videos", 3, -1) };
            string[] names = { "Sunset over the bay.jpg", "IMG_2041.jpg", "IMG_2042.jpg", "IMG_2043.jpg", "IMG_2050.jpg", "IMG_2051.jpg", "IMG_2060.jpg", "IMG_2061.jpg", "IMG_2075.jpg", "IMG_2102.jpg", "Tram 28.jpg", "Alfama at night.jpg", "Pasteis.jpg", "Panorama.png", "IMG_2110.jpg", "IMG_2111.jpg", "map.pdf", "clip.mp4" };
            for (int i = 0; i < names.Length; i++)
            {
                var e = F(f, names[i], 2400000 + i * 131071, 4 - i * 0.1);
                if (e.Ext == ".jpg" || e.Ext == ".png") e.Thumb = Picture(i, 160, 120); else e.Thumb = TypeIcon(e, 76);
                l.Add(e);
            }
            return l;
        }
        // a generated "photo": sky gradient, a sun, hills (different per seed)
        public static BitmapSource Picture(int seed, int w, int h)
        {
            var rnd = new Random(seed * 7919 + 3);
            Func<byte> b = () => (byte)rnd.Next(40, 230);
            var top = Color.FromRgb(b(), b(), (byte)rnd.Next(150, 255)); var bottom = Color.FromRgb((byte)rnd.Next(200, 255), b(), b());
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(top, bottom, 90), null, new Rect(0, 0, w, h));
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(230, 255, 236, 170)), null, new Point(w * (0.25 + rnd.NextDouble() * 0.5), h * (0.25 + rnd.NextDouble() * 0.2)), h * 0.1, h * 0.1);
                for (int k = 0; k < 3; k++)
                {
                    var g = new StreamGeometry();
                    using (var gc = g.Open())
                    {
                        double y0 = h * (0.55 + k * 0.12); gc.BeginFigure(new Point(0, h), true, true); gc.LineTo(new Point(0, y0), true, false);
                        for (int x = 1; x <= 8; x++) gc.LineTo(new Point(w * x / 8.0, y0 + (rnd.NextDouble() - 0.5) * h * 0.18), true, false);
                        gc.LineTo(new Point(w, h), true, false);
                    }
                    var shade = (byte)(60 - k * 18);
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(220, (byte)(shade + 20), (byte)(shade + 40 + k * 10), (byte)(shade + 30))), null, g);
                }
            }
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); bmp.Render(dv); bmp.Freeze(); return bmp;
        }
        // the type icons drawn for --snap (the real app shows Windows' own icons)
        static ImageSource TypeIcon(FileEntry e, int size)
        {
            string icon = "file", col = "#9A93AB";
            if (e.IsDir) { icon = "folder"; col = "#E8B84A"; }
            else switch (e.Ext)
                {
                    case ".jpg": case ".png": icon = "image"; col = "#5BB8F0"; break;
                    case ".mp4": case ".mkv": icon = "film"; col = "#B07CF0"; break;
                    case ".zip": icon = "file-zipper"; col = "#E8B84A"; break;
                    case ".md": case ".txt": case ".json": case ".pdf": icon = "file-lines"; col = e.Ext == ".pdf" ? "#E0565F" : "#9AA7C0"; break;
                    case ".ps1": case ".cs": icon = "code"; col = "#5BC8A0"; break;
                    case ".exe": icon = "window-maximize"; col = "#F590B8"; break;
                }
            var br = new SolidColorBrush((Color)ColorConverter.ConvertFromString(col)); br.Freeze();
            var di = new DrawingImage(new GeometryDrawing(br, null, Icons.Get(icon))); di.Freeze(); return di;
        }
    }
}
