// Hallow Files 1.6 tests (same strict rules as FilesTests.cs): Tidy up runs on a made-up PC inside the test folder (its own
// Users\you\Downloads, Desktop, AppData\Local\Temp, Windows, Program Files, a SteamLibrary) and a FAKE Recycle Bin whose "$R" files
// live in the test folder - never real files, the real Recycle Bin, the real Downloads / Desktop or OneDrive. Type classification,
// project / git exclusion, the never-touch lists, clash naming, partial-download ages, empty folders, the duplicate keep choice, cloud
// placeholders (never opened), Recycle-Bin-only removal with no permanent-delete fallback, Undo of moves and recycles, the
// "keep sorting new downloads" rule's timing, the history, the suggestion bar and the window.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static int envNo;
        // a fresh made-up PC for one test: <test dir>\v16\pcN\...
        static TidyEnv Env16()
        {
            var e = TidyEnv.ForTest(Path.Combine(Dir, "v16", "pc" + (envNo++)));
            foreach (var d in new[] { e.Downloads, e.Desktop, e.LocalTemp, e.Windows, e.ProgramDirs[0], Path.Combine(e.Profile, "Documents"), Path.Combine(e.Profile, "Pictures") }) Directory.CreateDirectory(d);
            return e;
        }
        static string Put(string folder, string name, string text, double daysOld)
        {
            Directory.CreateDirectory(folder); var p = Path.Combine(folder, name); File.WriteAllText(p, text);
            if (daysOld > 0) { var t = DateTime.UtcNow.AddDays(-daysOld); File.SetCreationTimeUtc(p, t); File.SetLastWriteTimeUtc(p, t); File.SetLastAccessTimeUtc(p, t); }
            return p;
        }
        static void Age(string p, TimeSpan ago) { var t = DateTime.UtcNow - ago; File.SetCreationTimeUtc(p, t); File.SetLastWriteTimeUtc(p, t); }
        static FakeRecycleBin Bin16() { return new FakeRecycleBin { Root = Path.Combine(Dir, "v16", "bin" + (envNo++), "$Recycle.Bin", "S-1-5-21-test") }; }
        static TidyGroup G(TidyPlan p, string key) { return p.Groups.FirstOrDefault(g => g.Key == key); }

        static void New16()
        {
            var keepEnv = TidyEnv.Current;
            try
            {
                TidySafety16();
                TidyTypes16();
                TidyProjects16();
                TidyNeverTouch16();
                TidyClashes16();
                TidyPartials16();
                TidyEmpty16();
                TidyDupes16();
                TidyCloud16();
                TidyRecycleOnly16();
                TidyUndo16();
                TidyRule16();
                TidyHistory16();
                TidySuggest16();
                TidyWindow16();
            }
            finally { TidyEnv.Current = keepEnv; Tidy.InUseOverride = null; GameCheck.Override = null; }
        }

        // ---------------- the layers: fake bin, fake env, no real Recycle Bin
        static void TidySafety16()
        {
            var e = TidyEnv.Current;
            Ok(Paths.InTestDir(e.Downloads) && Paths.InTestDir(e.Desktop) && Paths.InTestDir(e.LocalTemp) && Paths.InTestDir(e.Profile), "test mode: Tidy up's Downloads, Desktop, Temp and profile are made up inside the test folder (never the real ones)");
            bool threw = false; try { new ShellTrash(new FakeRecycleBin()); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, "the real Recycle Bin (ShellTrash) can't even be made in test mode");
            var c = new Controller(false, new FakeFileOps());
            Ok(c.TrashOf() is FakeTrash, "test mode: Tidy up's removals go to a fake Recycle Bin");
            var m = typeof(ITidyTrash).GetMethods().Select(x => x.Name).OrderBy(x => x).ToList();
            Ok(m.SequenceEqual(new[] { "Recycle", "WhyNot" }), "the removal layer can only recycle (and say why not) - there is no delete-for-good: " + string.Join(", ", m));
            Ok((ShellTrash.Flags & ShellFileOps.FOFX_RECYCLEONDELETE) != 0 && (ShellTrash.Flags & ShellFileOps.FOF_ALLOWUNDO) != 0, "the real one asks Windows for the Recycle Bin (ALLOWUNDO + RECYCLEONDELETE) and refuses any item Windows would delete for good");
            var s = new FilesSettings(); s.Fix();
            Ok(!s.TidyRule && s.TidyMode == "type" && s.TidyDismissed.Count == 0, "defaults: \"keep sorting new downloads\" OFF, sort by type, no folders dismissed");
            Ok(Tidy.Protected(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), e) != null, "in test mode the real Downloads is refused outright (outside the test folder)");
        }

        // ---------------- type classification
        static void TidyTypes16()
        {
            var want = new Dictionary<string, string> {
                { "beach.JPG", "Pictures" }, { "scan.heic", "Pictures" }, { "logo.svg", "Pictures" }, { "RAW_0001.cr3", "Pictures" },
                { "clip.mp4", "Videos" }, { "movie.mkv", "Videos" }, { "song.flac", "Music" }, { "voice.m4a", "Music" },
                { "Lease.pdf", "Documents" }, { "budget.xlsx", "Documents" }, { "notes.txt", "Documents" }, { "slides.pptx", "Documents" },
                { "photos.zip", "Archives" }, { "backup.7z", "Archives" }, { "ubuntu.iso", "Archives" },
                { "setup.exe", "Installers" }, { "tool.msi", "Installers" }, { "app.msix", "Installers" },
                { "script.py", "Code" }, { "index.html", "Code" }, { "data.json", "Code" }, { "run.ps1", "Code" },
                { "font.ttf", "Other" }, { "README", "Other" }, { "model.blend", "Other" } };
            var bad = want.Where(kv => Tidy.KindOf(kv.Key) != kv.Value).Select(kv => kv.Key + "=" + Tidy.KindOf(kv.Key)).ToList();
            Ok(bad.Count == 0, "type classification: pictures, videos, music, documents, archives, installers, code, other (case-insensitive)" + (bad.Count > 0 ? " - wrong: " + string.Join(", ", bad) : ""));
            Ok(Tidy.SortFolders.SequenceEqual(new[] { "Pictures", "Videos", "Music", "Documents", "Archives", "Installers", "Code", "Other" }), "the eight sort folders, in that order");
            var e = Env16(); var dl = e.Downloads;
            foreach (var n in new[] { "a.jpg", "b.png", "c.mp4", "d.pdf", "e.zip", "f.exe", "g.cs", "h.xyz" }) Put(dl, n, n, 3);
            Directory.CreateDirectory(Path.Combine(dl, "Some folder"));
            Put(dl, "My app.lnk", "lnk", 3); Put(dl, "site.url", "url", 3);
            var hid = Put(dl, "secret.txt", "h", 3); File.SetAttributes(hid, FileAttributes.Hidden);
            var plan = Tidy.PlanSort(dl, "type", e);
            Ok(plan.Blocked == null && plan.Groups.Select(g => g.Key).SequenceEqual(new[] { "Pictures", "Videos", "Documents", "Archives", "Installers", "Code", "Other" }) && plan.All.Count() == 8, "Downloads: 8 loose files proposed into their type folders - " + string.Join(", ", plan.Groups.Select(g => g.Key + " " + g.Items.Count)));
            Ok(plan.All.All(i => i.IsMove && i.On && Path.GetDirectoryName(Path.GetDirectoryName(i.Dest)) == dl), "every move is ticked and goes into a sub-folder of the same folder");
            Ok(!plan.All.Any(i => i.Name.EndsWith(".lnk") || i.Name.EndsWith(".url") || i.Name == "secret.txt" || i.Name == "Some folder"), "never proposed: folders, shortcuts the user made, hidden files - " + plan.SkippedText());
            var month = Tidy.PlanSort(dl, "month", e);
            var key = Tidy.MonthOf(DateTime.Now.AddDays(-3));
            Ok(month.Groups.Count >= 1 && month.Groups.Any(g => g.Key == key) && month.All.All(i => Path.GetFileName(Path.GetDirectoryName(i.Dest)).Length == 7), "by month: folders like \"" + key + "\"");
            Ok(File.Exists(Path.Combine(dl, "a.jpg")) && !Directory.Exists(Path.Combine(dl, "Pictures")), "planning changed nothing on disk");
            using (new FileStream(Path.Combine(dl, "d.pdf"), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var p2 = Tidy.PlanSort(dl, "type", e);
                Ok(!p2.All.Any(i => i.Name == "d.pdf") && p2.Skipped.ContainsKey("files in use"), "a file in use (open in another program) is left alone");
            }
        }

        // ---------------- projects / git repositories are never touched
        static void TidyProjects16()
        {
            var e = Env16(); var docs = Path.Combine(e.Profile, "Documents");
            var repo = Path.Combine(docs, "site"); Directory.CreateDirectory(Path.Combine(repo, ".git")); Put(repo, "a.jpg", "x", 3); Put(repo, "b.pdf", "x", 3);
            var deep = Path.Combine(repo, "src", "img"); Put(deep, "c.png", "x", 3);
            var node = Path.Combine(docs, "app"); Put(node, "package.json", "{}", 3); Put(node, "d.png", "x", 3);
            var sln = Path.Combine(docs, "game"); Put(sln, "Game.sln", "x", 3); Put(sln, "e.png", "x", 3);
            var plain = Path.Combine(docs, "plain"); Put(plain, "f.png", "x", 3);
            Ok(Tidy.PlanSort(repo, "type", e).Blocked != null && Tidy.PlanSort(repo, "type", e).All.Count() == 0, "a folder with .git: nothing proposed (it says why)");
            Ok(Tidy.PlanSort(deep, "type", e).Blocked != null, "a folder deep inside a git repository: found up the tree, nothing proposed");
            Ok(Tidy.PlanSort(node, "type", e).Blocked != null && Tidy.PlanSort(sln, "type", e).Blocked != null, "package.json and *.sln mark a project too");
            Ok(Tidy.PlanSort(plain, "type", e).Blocked == null && Tidy.PlanSort(plain, "type", e).All.Count() == 1, "an ordinary folder next to them is fine");
            Ok(Tidy.PlanJunk(repo, e, DateTime.UtcNow, CancellationToken.None).Blocked != null, "no junk is looked for inside a project");
            Directory.CreateDirectory(Path.Combine(repo, "build", "empty"));
            Directory.CreateDirectory(Path.Combine(docs, "loose empty"));
            var j = Tidy.PlanJunk(docs, e, DateTime.UtcNow, CancellationToken.None);
            var empties = G(j, "empty").Items.Select(i => i.Path).ToList();
            Ok(empties.Any(p => p.EndsWith("loose empty")) && !empties.Any(p => Tidy.Under(p, repo) || Tidy.Under(p, node)), "empty folders inside a project are never proposed (an empty one outside is)");
            Ok(Tidy.ProjectRoot(deep) == repo && Tidy.ProjectRoot(plain) == null, "ProjectRoot finds the repository root up the tree");
        }

        // ---------------- never-touch lists
        static void TidyNeverTouch16()
        {
            var e = Env16();
            var cases = new Dictionary<string, bool> {
                { Path.Combine(e.Windows, "System32", "x.dll"), false }, { Path.Combine(e.ProgramDirs[0], "App", "a.exe"), false }, { Path.Combine(e.ProgramDirs[2], "Vendor", "c.dat"), false },
                { Path.Combine(e.UsersRoot, "someone", "Downloads", "a.jpg"), false }, { Path.Combine(e.UsersRoot, "Public", "Desktop", "a.lnk"), false },
                { Path.Combine(e.Profile, "AppData", "Roaming", "App", "x.json"), false }, { Path.Combine(e.Profile, "AppData", "Local", "Packages", "y"), false },
                { Path.Combine(e.LocalTemp, "old.tmp"), true }, { Path.Combine(e.Downloads, "a.jpg"), true }, { Path.Combine(e.Profile, "Documents", "b.pdf"), true },
                { Path.Combine(e.GameRoots[0], "steamapps", "common", "Game", "a.pak"), false }, { Path.Combine(e.Profile, "Documents", "steamapps", "x"), false },
                { Path.Combine(e.Profile, "Downloads", "Epic Games", "x.exe"), false }, { Path.Combine(e.Profile, "$Recycle.Bin", "x"), false } };
            var wrong = cases.Where(kv => (Tidy.Protected(kv.Key, e) == null) != kv.Value).Select(kv => kv.Key.Substring(Dir.Length) + " -> " + (Tidy.Protected(kv.Key, e) ?? "allowed")).ToList();
            Ok(wrong.Count == 0, "never touched: Windows, Program Files, ProgramData, other users (and Public), AppData (but the user's own Temp), game libraries (Steam / Epic ...), the Recycle Bin's folder" + (wrong.Count > 0 ? " - wrong: " + string.Join(" | ", wrong) : ""));
            var sys = Path.Combine(e.Windows, "Temp"); Put(sys, "a.jpg", "x", 3); Put(sys, "b.jpg", "x", 3);
            var steam = Path.Combine(e.GameRoots[0], "steamapps", "downloading"); Put(steam, "c.zip", "x", 3);
            Ok(Tidy.PlanSort(sys, "type", e).Blocked != null && Tidy.PlanJunk(sys, e, DateTime.UtcNow, CancellationToken.None).Blocked != null, "a Windows folder: no sort, no junk");
            Ok(Tidy.PlanSort(steam, "type", e).Blocked != null, "a game library: no sort");
            // a junk scan of the whole profile never walks into AppData (except Temp), other users or games
            Put(Path.Combine(e.Profile, "AppData", "Roaming", "App", "Empty parent"), "keep.txt", "x", 3); Directory.CreateDirectory(Path.Combine(e.Profile, "AppData", "Roaming", "App", "empty"));
            var j = Tidy.PlanJunk(e.Profile, e, DateTime.UtcNow, CancellationToken.None);
            Ok(!j.All.Any(i => Tidy.Under(i.Path, Path.Combine(e.Profile, "AppData", "Roaming"))), "a junk scan of the profile never proposes anything in AppData");
            var dlEmpty = e.Downloads; Directory.CreateDirectory(Path.Combine(e.Profile, "Pictures"));
            Ok(!G(j, "empty").Items.Any(i => e.KnownFolders.Any(k => Tidy.Same(k, i.Path))), "an empty Documents / Pictures / Downloads is never proposed as an empty folder");
            Ok(Tidy.Protected(@"C:\Windows\System32", e) != null && Tidy.Protected(@"\\server\share\x", e) != null, "in test mode anything outside the test folder is refused too");
        }

        // ---------------- clashes get " (2)" - nothing is ever overwritten
        static void TidyClashes16()
        {
            var e = Env16(); var dl = e.Downloads;
            Put(dl, "photo.jpg", "NEW", 3); Put(Path.Combine(dl, "Pictures"), "photo.jpg", "OLD", 30); Put(Path.Combine(dl, "Pictures"), "photo (2).jpg", "OLDER", 40);
            Put(dl, "Documents", "a FILE called Documents", 3);   // a file where the folder would go
            Put(dl, "letter.pdf", "PDF", 3);
            var plan = Tidy.PlanSort(dl, "type", e);
            plan.All.First(i => i.Name == "Documents").On = false;   // (that file would go to Other - untick it, like a user can)
            var ph = plan.All.First(i => i.Name == "photo.jpg"); var le = plan.All.First(i => i.Name == "letter.pdf");
            Ok(Path.GetFileName(ph.Dest) == "photo (3).jpg" && ph.Note != null, "a name already taken in the target folder gets the next free \" (n)\": " + Path.GetFileName(ph.Dest));
            Ok(Path.GetFileName(Path.GetDirectoryName(le.Dest)) == "Documents (2)", "a FILE named like the target folder: the folder becomes \"Documents (2)\" (the file isn't touched)");
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(dl, "x.txt") };
            Ok(Path.GetFileName(Tidy.FreeName(dl, "x.txt", taken)) == "x (2).txt" && Path.GetFileName(Tidy.FreeName(dl, "noext", null)) == "noext", "FreeName: names planned in the same batch count as taken; a free name stays as it is");
            // something arrives between the preview and Apply: still never overwritten
            Put(Path.Combine(dl, "Pictures"), "photo (3).jpg", "ARRIVED", 0);
            var log = Tidy.Apply(plan.Ticked, new FakeTrash(Bin16()), "t", dl, e, null);
            Ok(File.ReadAllText(Path.Combine(dl, "Pictures", "photo.jpg")) == "OLD" && File.ReadAllText(Path.Combine(dl, "Pictures", "photo (2).jpg")) == "OLDER" && File.ReadAllText(Path.Combine(dl, "Pictures", "photo (3).jpg")) == "ARRIVED" && File.ReadAllText(Path.Combine(dl, "Pictures", "photo (4).jpg")) == "NEW", "Apply looks again: the file that arrived since the preview is kept, ours becomes \" (4)\" - nothing replaced");
            Ok(File.ReadAllText(Path.Combine(dl, "Documents")) == "a FILE called Documents" && File.ReadAllText(Path.Combine(dl, "Documents (2)", "letter.pdf")) == "PDF", "the file named Documents is untouched; the letter is in Documents (2)");
            Ok(log.Moves.Count == 2 && log.Skipped.Count == 0, "the log has both moves");
        }

        // ---------------- partial downloads and old installers: the age rules (Downloads only)
        static void TidyPartials16()
        {
            var e = Env16(); var dl = e.Downloads; var now = DateTime.UtcNow;
            Put(dl, "big.iso.crdownload", "x", 2); Put(dl, "film.mkv.part", "x", 3); Put(dl, "doc.partial", "x", 1.5); Put(dl, "song.download", "x", 4); Put(dl, "a1b2.tmp", "x", 10);
            var fresh = Put(dl, "now.zip.crdownload", "x", 0); Age(fresh, TimeSpan.FromHours(5));
            Put(dl, "nearly.part", "x", 0.9);
            Put(dl, "old setup.exe", "x", 45); Put(dl, "tool.msi", "x", 31); Put(dl, "app.msix", "x", 60); Put(dl, "new setup.exe", "x", 10);
            var j = Tidy.PlanJunk(dl, e, now, CancellationToken.None);
            var pn = G(j, "partial").Items.Select(i => i.Name).OrderBy(x => x).ToList();
            Ok(pn.SequenceEqual(new[] { "a1b2.tmp", "big.iso.crdownload", "doc.partial", "film.mkv.part", "song.download" }), "partial downloads (.crdownload .part .partial .download .tmp) older than a day are proposed - " + string.Join(", ", pn));
            Ok(!pn.Contains("now.zip.crdownload") && !pn.Contains("nearly.part"), "a partial download newer than a day is left alone (it may still be running)");
            Ok(G(j, "partial").Items.All(i => i.On) && !G(j, "partial").Review, "partial downloads: ticked by default");
            var inst = G(j, "installers").Items.Select(i => i.Name).OrderBy(x => x).ToList();
            Ok(inst.SequenceEqual(new[] { "app.msix", "old setup.exe", "tool.msi" }) && G(j, "installers").Items.All(i => i.On), "installers (.exe .msi .msix) older than 30 days: proposed and ticked; a 10-day-old one isn't");
            var other = Path.Combine(e.Profile, "Documents", "work"); Put(other, "x.part", "x", 9); Put(other, "y.exe", "x", 90);
            var jo = Tidy.PlanJunk(other, e, now, CancellationToken.None);
            Ok(G(jo, "partial") == null && G(jo, "installers") == null, "outside Downloads, partial files and installers aren't proposed");
            // the sort never moves a download in progress - also Firefox's empty placeholder next to its .part file
            Put(dl, "movie.mp4", "", 2); Put(dl, "movie.mp4.part", "x", 2);
            var s = Tidy.PlanSort(dl, "type", e);
            Ok(!s.All.Any(i => i.Name.StartsWith("movie.mp4")) && !s.All.Any(i => Tidy.IsPartial(i.Name)), "the sort leaves partial files alone, and the finished-looking name next to a .part file too");
        }

        // ---------------- empty folders
        static void TidyEmpty16()
        {
            var e = Env16(); var root = Path.Combine(e.Profile, "Documents", "stuff");
            Directory.CreateDirectory(Path.Combine(root, "empty1"));
            Directory.CreateDirectory(Path.Combine(root, "nest", "a", "b"));            // only empty folders inside: one proposal (the top)
            Put(Path.Combine(root, "has ini"), "desktop.ini", "[.ShellClassInfo]", 3);  // a folder with only desktop.ini isn't empty
            Put(Path.Combine(root, "full"), "keep.txt", "x", 3); Directory.CreateDirectory(Path.Combine(root, "full", "inner empty"));
            var hid = Path.Combine(root, "hidden empty"); Directory.CreateDirectory(hid); new DirectoryInfo(hid).Attributes |= FileAttributes.Hidden;
            var g = Tidy.EmptyFolders(root, e, null, CancellationToken.None);
            var names = g.Items.Select(i => i.Path.Substring(root.Length + 1)).OrderBy(x => x).ToList();
            Ok(names.SequenceEqual(new[] { "empty1", @"full\inner empty", "nest" }), "empty folders: an empty one, the top of a tree of empty ones, an empty one inside a full folder - " + string.Join(", ", names));
            Ok(!names.Any(n => n.Contains("has ini") || n.Contains("hidden")), "a folder holding only desktop.ini isn't empty; a hidden folder is left alone");
            Ok(g.Items.All(i => i.On && i.IsDir) && !g.Review, "empty folders: ticked by default");
            Ok(!g.Items.Any(i => Tidy.Same(i.Path, root)), "the folder being tidied is never itself proposed");
        }

        // ---------------- duplicates: which copy is kept
        static void TidyDupes16()
        {
            var e = Env16(); var t = new DateTime(2026, 11, 1, 10, 0, 0);
            Func<string, double, DupFile> f = (p, days) => new DupFile { Path = p, Size = 100, Modified = t.AddDays(-days) };
            var docs = Path.Combine(e.Profile, "Documents");
            var a = f(Path.Combine(e.Downloads, "Lease.pdf"), 1); var b = f(Path.Combine(docs, "Lease.pdf"), 90);
            Ok(Tidy.Keep(new List<DupFile> { a, b }, e) == b, "keep: the copy in a better place (Documents) beats a newer one in Downloads");
            var c1 = f(Path.Combine(docs, "x.jpg"), 10); var c2 = f(Path.Combine(docs, "Edited", "x.jpg"), 2);
            Ok(Tidy.Keep(new List<DupFile> { c1, c2 }, e) == c2, "keep: same kind of place - the newest");
            var d1 = f(Path.Combine(docs, "Report (1).pdf"), 1); var d2 = f(Path.Combine(docs, "Report.pdf"), 5);
            Ok(Tidy.Keep(new List<DupFile> { d1, d2 }, e) == d2, "keep: a plain name beats a \" (1)\" copy");
            var e1 = f(Path.Combine(e.Desktop, "clip.mp4"), 1); var e2 = f(Path.Combine(e.Downloads, "clip.mp4"), 0); var e3 = f(Path.Combine(e.LocalTemp, "clip.mp4"), 0);
            Ok(Tidy.Keep(new List<DupFile> { e2, e3, e1 }, e) == e1, "keep: Desktop beats Downloads beats Temp");
            // the real finder on files in the test folder
            var dl = e.Downloads; var bytes = Encoding.UTF8.GetBytes(new string('z', 5000));
            File.WriteAllBytes(Path.Combine(dl, "song.mp3"), bytes); File.WriteAllBytes(Path.Combine(dl, "song (1).mp3"), bytes); Directory.CreateDirectory(Path.Combine(dl, "Music")); File.WriteAllBytes(Path.Combine(dl, "Music", "song.mp3"), bytes);
            File.WriteAllBytes(Path.Combine(dl, "other.mp3"), Encoding.UTF8.GetBytes(new string('y', 5000)));
            var r = Dupes.Find(new[] { dl }, 1, CancellationToken.None, null, null);
            var g = Tidy.Duplicates(r, e);
            Ok(g.Items.Count == 2 && g.Items.All(i => !i.On) && g.Review, "duplicates (the existing finder): the extra copies are suggested, none ticked");
            Ok(g.Items.All(i => i.Note.Contains("(kept)")) && g.Items.Select(i => i.Name).Contains("song (1).mp3"), "each suggestion says which copy is kept");
        }

        // ---------------- cloud placeholders are never opened (so never downloaded)
        static void TidyCloud16()
        {
            Ok(Tidy.IsCloudPlaceholder(Native.AttrRecallOnDataAccess) && Tidy.IsCloudPlaceholder(Native.AttrRecallOnOpen) && Tidy.IsCloudPlaceholder(Native.AttrOffline) && Tidy.IsCloudPlaceholder(Native.AttrUnpinned) && !Tidy.IsCloudPlaceholder(Native.AttrPinned | Native.AttrArchive), "online-only files (recall on open / data access, offline, unpinned) are cloud placeholders; \"always keep\" ones aren't");
            var e = Env16(); var dl = e.Downloads;
            var cloud = Put(dl, "Wedding video.mp4", "x", 3); File.SetAttributes(cloud, FileAttributes.Offline);
            var cpart = Put(dl, "old.crdownload", "x", 5); File.SetAttributes(cpart, FileAttributes.Offline);
            var cinst = Put(dl, "old setup.exe", "x", 50); File.SetAttributes(cinst, FileAttributes.Offline);
            Put(dl, "local.jpg", "x", 3);
            var opened = new List<string>(); Tidy.InUseOverride = p => { lock (opened) opened.Add(Path.GetFileName(p)); return false; };
            try
            {
                var s = Tidy.PlanSort(dl, "type", e); var j = Tidy.PlanJunk(dl, e, DateTime.UtcNow, CancellationToken.None);
                Ok(!s.All.Concat(j.All).Any(i => i.Path == cloud || i.Path == cpart || i.Path == cinst) && s.Skipped.ContainsKey("online-only cloud files"), "cloud placeholders are never proposed (sort or junk)");
                Ok(!opened.Contains("Wedding video.mp4") && !opened.Contains("old.crdownload") && !opened.Contains("old setup.exe") && opened.Contains("local.jpg"), "and never even opened to check if they're in use (that would download them): " + string.Join(", ", opened.Distinct()));
                var it = new TidyItem { Path = cloud, Dest = Path.Combine(dl, "Videos", "Wedding video.mp4"), IsMove = true, On = true };
                var log = Tidy.Apply(new[] { it }, new FakeTrash(Bin16()), "t", dl, e, null);
                Ok(File.Exists(cloud) && log.Moves.Count == 0 && log.Skipped.Count == 1, "Apply checks again: a file that became online-only since the preview is skipped");
            }
            finally { Tidy.InUseOverride = null; File.SetAttributes(cloud, FileAttributes.Normal); File.SetAttributes(cpart, FileAttributes.Normal); File.SetAttributes(cinst, FileAttributes.Normal); }
        }

        // ---------------- removals: the Recycle Bin or nothing
        static void TidyRecycleOnly16()
        {
            var e = Env16(); var dl = e.Downloads; var bin = Bin16();
            var a = Put(dl, "a.crdownload", "AAA", 3); var big = Put(dl, "huge.part", "BIG", 3); var c = Put(dl, "c.tmp", "CCC", 3);
            var empty = Path.Combine(dl, "Empty"); Directory.CreateDirectory(empty);
            var trash = new FakeTrash(bin) { Refuse = p => p == big ? "too big for the Recycle Bin" : null };
            var j = Tidy.PlanJunk(dl, e, DateTime.UtcNow, CancellationToken.None);
            var log = Tidy.Apply(j.Ticked, trash, "Cleared junk in Downloads", dl, e, null);
            Ok(!File.Exists(a) && !File.Exists(c) && !Directory.Exists(empty) && bin.Items.Count == 3 && bin.Items.Any(x => x.Name == "a.crdownload" && x.RelFolder == dl), "ticked junk went to the (fake) Recycle Bin - each item with where it came from");
            Ok(File.Exists(big) && File.ReadAllText(big) == "BIG" && !bin.Items.Any(x => x.Name == "huge.part"), "an item that can't go to the Recycle Bin is left exactly where it was");
            Ok(log.Skipped.Count == 1 && log.Skipped[0].Contains("huge.part") && log.Skipped[0].Contains("too big") && log.Skipped[0].Contains("nothing was deleted"), "and the result says so: " + (log.Skipped.Count > 0 ? log.Skipped[0] : "-"));
            Ok(trash.PermanentDeletes == 0 && trash.Refused.Count == 0, "no permanent-delete fallback (WhyNot stops it before Recycle is even asked)");
            // Recycle itself refusing (the shell's sink saying no): still left in place
            var d = Put(dl, "d.download", "DDD", 3); var t2 = new FakeTrash(bin) { };
            var refuseLater = new RefuseOnRecycle(t2, d);
            var log2 = Tidy.Apply(new[] { new TidyItem { Path = d, On = true, Size = 3 } }, refuseLater, "t", dl, e, null);
            Ok(File.Exists(d) && log2.Recycled.Count == 0 && log2.Skipped.Count == 1, "if the Recycle Bin refuses during the move, the file stays and is listed as skipped");
            Ok(log.Text().StartsWith("") && log.Text().Contains("to the Recycle Bin") && !log.Text().Contains("Moved"), "result text: \"" + log.Text() + "\"");
            // a file in use is skipped (never forced)
            var u = Put(dl, "u.part", "U", 3);
            using (new FileStream(u, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var log3 = Tidy.Apply(new[] { new TidyItem { Path = u, On = true, Size = 1 } }, new FakeTrash(bin), "t", dl, e, null);
                Ok(File.Exists(u) && log3.Skipped.Count == 1 && log3.Skipped[0].Contains("in use"), "a file in use at Apply time is skipped");
            }
            // a path outside the test folder never reaches the trash
            var outside = new TidyItem { Path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "win.ini"), On = true };
            var log4 = Tidy.Apply(new[] { outside }, trash, "t", dl, e, null);
            Ok(log4.Recycled.Count == 0 && log4.Skipped.Count == 1 && File.Exists(outside.Path), "a path outside the test folder is refused before anything is asked");
        }
        // stands in for the shell's sink refusing an item Windows would delete for good
        class RefuseOnRecycle : ITidyTrash
        {
            readonly FakeTrash inner; readonly string path;
            public RefuseOnRecycle(FakeTrash t, string p) { inner = t; path = p; }
            public string WhyNot(string p, bool isDir, long size) { return null; }
            public string Recycle(string p, bool isDir) { return p == path ? "it can't go to the Recycle Bin (too big, or no bin on that drive)" : inner.Recycle(p, isDir); }
        }

        // ---------------- Undo: moves back, recycled items restored through the (fake) bin
        static void TidyUndo16()
        {
            var e = Env16(); var dl = e.Downloads; var bin = Bin16(); var trash = new FakeTrash(bin);
            var files = new Dictionary<string, string> { { "a.jpg", "A" }, { "b.pdf", "B" }, { "c.mp3", "C" } };
            foreach (var kv in files) Put(dl, kv.Key, kv.Value, 3);
            Put(dl, "left.crdownload", "PARTIAL", 4); var emptyDir = Path.Combine(dl, "Nothing here"); Directory.CreateDirectory(emptyDir);
            var sort = Tidy.PlanSort(dl, "type", e);
            var log1 = Tidy.Apply(sort.Ticked, trash, "Sorted Downloads", dl, e, null);
            Ok(log1.Moves.Count == 3 && File.Exists(Path.Combine(dl, "Pictures", "a.jpg")) && log1.MadeFolders.Count == 3, "sorted: 3 files into 3 new folders");
            Ok(log1.Text() == "Moved 3 files into 3 folders", "result: \"" + log1.Text() + "\"");
            var junk = Tidy.PlanJunk(dl, e, DateTime.UtcNow, CancellationToken.None);
            var log2 = Tidy.Apply(junk.Ticked.Where(i => !Tidy.Under(i.Path, Path.Combine(dl, "Pictures"))), trash, "Cleared junk in Downloads", dl, e, null);
            Ok(log2.Recycled.Count == 2 && !File.Exists(Path.Combine(dl, "left.crdownload")) && !Directory.Exists(emptyDir), "cleared: the partial download and the empty folder are in the (fake) Recycle Bin");
            // a new file took a moved file's old name meanwhile
            Put(dl, "b.pdf", "NEWER B", 0);
            var u1 = Tidy.Undo(log1, bin, null);
            Ok(u1.MovedBack == 3 && File.ReadAllText(Path.Combine(dl, "a.jpg")) == "A" && File.ReadAllText(Path.Combine(dl, "c.mp3")) == "C", "Undo moves every file back where it was");
            Ok(File.ReadAllText(Path.Combine(dl, "b.pdf")) == "NEWER B" && File.ReadAllText(Path.Combine(dl, "b (2).pdf")) == "B", "a file that took the old name meanwhile is kept; ours comes back as \" (2)\" - nothing overwritten");
            Ok(!Directory.Exists(Path.Combine(dl, "Pictures")) && !Directory.Exists(Path.Combine(dl, "Documents")), "the folders Tidy up made (now empty) are gone again");
            var u2 = Tidy.Undo(log2, bin, null);
            Ok(u2.Restored == 2 && File.ReadAllText(Path.Combine(dl, "left.crdownload")) == "PARTIAL" && Directory.Exists(emptyDir) && bin.Items.Count == 0, "Undo restores the recycled items from the Recycle Bin (its own Restore) to where they were");
            Ok(log1.Undone && log2.Undone && Tidy.Undo(log1, bin, null).MovedBack == 0, "an undone tidy can't be undone twice");
            // an item emptied from the bin meanwhile: said, not guessed
            Put(dl, "gone.tmp", "G", 9);
            var log3 = Tidy.Apply(new[] { new TidyItem { Path = Path.Combine(dl, "gone.tmp"), On = true, Size = 1 } }, trash, "t", dl, e, null);
            bin.Empty(null);
            var u3 = Tidy.Undo(log3, bin, null);
            Ok(u3.Restored == 0 && u3.Missing == 1 && u3.Problems.Count == 1 && !File.Exists(Path.Combine(dl, "gone.tmp")), "an item no longer in the Recycle Bin is reported, nothing else is touched");
            // the bin item is found by name, original folder and time (an older item of the same name isn't taken)
            var b2 = new FakeRecycleBin(); var when = DateTime.UtcNow;
            var old = b2.Add("x.tmp", new byte[1], null, when.AddDays(-3), dl); var mine = b2.Add("x.tmp", new byte[1], null, when, dl); b2.Add("x.tmp", new byte[1], null, when, Path.Combine(dl, "other"));
            var hit = Tidy.FindInBin(b2.List(), new TidyRecycled { Path = Path.Combine(dl, "x.tmp"), WhenUtc = AutoClean.Stamp(when) }, null);
            Ok(hit != null && Equals(hit.Tag, mine.Tag), "the bin item to restore: same name, same original folder, deleted at the tidy (not an older one)");
        }

        // ---------------- "keep sorting new downloads": timing
        static void TidyRule16()
        {
            var e = Env16(); TidyEnv.Current = e; var dl = e.Downloads; var bin = Bin16();
            var c = new Controller(false, new FakeFileOps()) { Bin = bin };
            var now = DateTime.UtcNow;
            var before = Put(dl, "from before.jpg", "x", 0); Age(before, TimeSpan.FromMinutes(30));
            Ok(c.TidyRuleCheck(now) == null && File.Exists(before), "the rule is off by default: nothing is sorted");
            c.S.TidyRule = true; c.S.TidyRuleSince = AutoClean.Stamp(now.AddMinutes(-10));
            var fresh = Put(dl, "just now.pdf", "x", 0); Age(fresh, TimeSpan.FromSeconds(20));
            var ready = Put(dl, "ready.pdf", "x", 0); Age(ready, TimeSpan.FromMinutes(2));
            var partial = Put(dl, "going.zip.crdownload", "x", 0); Age(partial, TimeSpan.FromMinutes(5));
            var tmp = Put(dl, "x.tmp", "x", 0); Age(tmp, TimeSpan.FromMinutes(5));
            GameCheck.Override = () => true; c.GameBusy = () => true;
            Ok(c.TidyRuleCheck(now) == null && File.Exists(ready), "never while a game is running");
            c.GameBusy = () => false; GameCheck.Override = null;
            string logged = null; var keepLog = Notice.Log; Notice.Log = m => logged = m;
            TidyLog log;
            try { log = c.TidyRuleCheck(now); } finally { Notice.Log = keepLog; }
            Ok(log != null && log.Auto && log.Moves.Count == 1 && File.Exists(Path.Combine(dl, "Documents", "ready.pdf")), "a download finished more than a minute ago is sorted");
            Ok(File.Exists(fresh) && File.Exists(partial) && File.Exists(tmp), "one newer than a minute, and downloads still in progress, stay where they are");
            Ok(File.Exists(before), "files that were there before the rule was turned on are never sorted by it");
            Ok(logged != null && logged.Contains("Sorted 1 new download") && c.LastTidyNotice == logged && c.TidyLogs.Items[0] == log, "a notice after the batch (with Undo in the app) and the batch is in the history: " + logged);
            Age(fresh, TimeSpan.FromMinutes(3));
            var log2 = c.TidyRuleCheck(now);
            Ok(log2 != null && log2.Moves.Count == 1 && File.Exists(Path.Combine(dl, "Documents", "just now.pdf")), "a minute later it's sorted too");
            Ok(c.TidyRuleCheck(now) == null, "nothing new: nothing happens (and nothing is logged)");
            c.UndoTidy(log2, null);
            Ok(File.Exists(fresh) && log2.Undone, "Undo of a rule batch puts it back");
            c.SetTidyRule(false);
            Ok(!c.S.TidyRule && c.S.TidyRuleSince == null, "turning it off forgets when it was on");
        }

        // ---------------- history
        static void TidyHistory16()
        {
            var c = new Controller(false, new FakeFileOps());
            c.TidyLogs = new TidyHistory();
            for (int i = 0; i < 25; i++) { var l = new TidyLog { Id = "t" + i, Title = "Tidy " + i, WhenUtc = AutoClean.Stamp(DateTime.UtcNow.AddMinutes(i)) }; l.Moves.Add(new TidyMove { From = "a" + i, To = "b" + i }); c.TidyDone(l); }
            c.TidyDone(new TidyLog { Id = "empty", Title = "nothing" });
            Ok(c.TidyLogs.Items.Count == TidyHistory.Keep && c.TidyLogs.Items[0].Id == "t24" && !c.TidyLogs.Items.Any(x => x.Id == "empty"), "the history keeps the last " + TidyHistory.Keep + " tidies, newest first (a tidy that changed nothing isn't kept)");
            Ok(File.Exists(TidyHistory.FilePath) && Paths.InTestDir(TidyHistory.FilePath), "it's saved in the data folder (the test folder here)");
            var back = TidyHistory.Load();
            Ok(back.Items.Count == TidyHistory.Keep && back.Items[0].Title == "Tidy 24" && back.Items[0].Moves[0].To == "b24", "and read back with every move (Undo works after a restart)");
            c.TidyLogs.Items[0].Undone = true;
            Ok(c.TidyLogs.LastUndoable.Id == "t23", "Undo last tidy picks the newest one not undone yet");
            c.TidyLogs = new TidyHistory(); c.TidyLogs.Save();
        }

        // ---------------- the suggestion bar
        static void TidySuggest16()
        {
            var e = Env16(); TidyEnv.Current = e; var dl = e.Downloads;
            Func<string, int, List<FileEntry>> fake = (folder, n) => Enumerable.Range(0, n).Select(i => new FileEntry(folder, "file" + i + (i % 3 == 0 ? ".jpg" : i % 3 == 1 ? ".pdf" : ".zip"), Native.AttrArchive, 1000, DateTime.UtcNow.ToFileTimeUtc())).ToList();
            Ok(Tidy.Suggest(dl, fake(dl, 20), e, new List<string>()) != null, "Downloads with 20 loose files: a suggestion");
            Ok(Tidy.Suggest(dl, fake(dl, 5), e, new List<string>()) == null, "a few loose files: no suggestion");
            Ok(Tidy.Suggest(dl, fake(dl, 20), e, new List<string> { dl + "\\" }) == null, "a dismissed folder: never again");
            var other = Path.Combine(e.Profile, "Documents"); Directory.CreateDirectory(other);
            Ok(Tidy.Suggest(other, fake(other, 30), e, null) == null && Tidy.Suggest(other, fake(other, 80), e, null) != null, "other folders: only when crowded (60+ loose files of several kinds)");
            var withGit = fake(dl, 30); withGit.Add(new FileEntry(dl, ".git", Native.AttrDirectory | Native.AttrHidden, 0, 0));
            Ok(Tidy.Suggest(dl, withGit, e, null) == null, "never in a git repository / project folder");
            // in a window: the bar over Downloads, closing it is remembered
            for (int i = 0; i < 15; i++) Put(dl, "loose " + i + (i % 2 == 0 ? ".png" : ".docx"), "x", 2);
            var c = new Controller(false, new FakeFileOps());
            var ws = new WindowState { Left = -32000, Top = -32000, Width = 1280, Height = 800 }; ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = dl } } });
            var w = new MainWindow(c, ws) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000 };
            var p = w.Panes[0];
            Ok(WaitFor(() => p.TidyBar != null, 5000), "the quiet \"Tidy up?\" bar shows above Downloads with many loose files");
            var tw = w.OpenTidy(null, null);
            Ok(tw != null && Tidy.Same(tw.Folder, dl), "its button (and the More menu) opens Tidy up on that folder");
            tw.Close();
            c.DismissTidy(dl); p.RefreshTidyBar();
            Ok(p.TidyBar == null && c.S.TidyDismissed.Any(d => Tidy.Same(d, dl)), "closing it hides it and remembers the folder (settings)");
            p.Refresh(); WaitFor(() => !p.Active.Model.Loading, 3000); DoEvents();
            Ok(p.TidyBar == null, "it stays away after a refresh");
            Close(w);
        }

        // ---------------- the window: scan, untick, confirm, apply, result, undo, history
        static void TidyWindow16()
        {
            var e = Env16(); TidyEnv.Current = e; var dl = e.Downloads; var bin = Bin16();
            Put(dl, "a.jpg", "A", 3); Put(dl, "b.jpg", "B", 3); Put(dl, "c.pdf", "C", 3); Put(dl, "old.part", "P", 5); Put(dl, "setup.exe", "S", 40);
            var c = new Controller(false, new FakeFileOps()) { Bin = bin }; c.TidyLogs = new TidyHistory();
            var tw = new TidyWindow(c, null, null, null, e) { Sync = true };
            Ok(Tidy.Same(tw.Folder, dl), "opened from Home: Downloads");
            tw.Scan();
            Ok(tw.SortPlan != null && tw.SortPlan.All.Count() == 4 && tw.JunkPlan != null && G(tw.JunkPlan, "dupes") != null && !G(tw.JunkPlan, "dupes").Busy, "it lists the sort and the junk (duplicates included)");
            tw.SortPlan.All.First(i => i.Name == "b.jpg").On = false;
            Ok(tw.ToApply.Count == 3, "unticking one leaves 3 to move");
            TidyConfirm seen = null; tw.Confirm = d => { seen = d; return false; };
            tw.ApplyClicked();
            Ok(seen != null && seen.Lines.Any(l => l.StartsWith("Move 3 files into 3 folders")) && File.Exists(Path.Combine(dl, "a.jpg")), "Apply asks once more with a summary (\"" + (seen == null ? "" : seen.Lines[0]) + "\"); Cancel changes nothing");
            tw.Confirm = d => true; tw.ApplyClicked();
            Ok(tw.View == "result" && tw.LastLog != null && tw.LastLog.Moves.Count == 3 && File.Exists(Path.Combine(dl, "Pictures", "a.jpg")) && File.Exists(Path.Combine(dl, "b.jpg")), "yes: the ticked files moved, the unticked one stayed; the result shows");
            Ok(c.TidyLogs.Items.Count == 1 && c.TidyLogs.Items[0] == tw.LastLog, "the tidy is in the history");
            var u = tw.UndoLast();
            Ok(u != null && u.MovedBack == 3 && File.Exists(Path.Combine(dl, "a.jpg")) && File.Exists(Path.Combine(dl, "c.pdf")), "Undo on the result puts them back");
            tw.View = "plan"; tw.Scan(); tw.Tab = "junk"; tw.Fill();
            Ok(tw.ToApply.Select(i => i.Name).OrderBy(x => x).SequenceEqual(new[] { "old.part", "setup.exe" }), "Clear junk: the safe groups are ticked (partial download, old installer), the review groups aren't");
            tw.Confirm = d => { seen = d; return true; }; tw.ApplyClicked();
            Ok(seen.Lines.Any(l => l.Contains("to the Recycle Bin")) && !File.Exists(Path.Combine(dl, "old.part")) && bin.Items.Count == 2, "confirmed: both are in the (fake) Recycle Bin");
            tw.ShowHistory();
            Ok(tw.View == "history" && c.TidyLogs.Items.Count == 2 && c.TidyLogs.Items[1].Undone, "History lists both tidies (the first one undone)");
            c.UndoTidy(c.TidyLogs.Items[0], null);
            Ok(File.Exists(Path.Combine(dl, "old.part")) && File.Exists(Path.Combine(dl, "setup.exe")) && bin.Items.Count == 0, "Undo from the history restores from the Recycle Bin");
            tw.Close();
            var narrow = new TidyWindow(c, Path.Combine(e.Profile, "Documents"), "junk", null, e) { Sync = true };
            Ok(narrow.Tab == "junk" && Tidy.Same(narrow.Folder, Path.Combine(e.Profile, "Documents")), "opened on a folder (and a tab) it starts there");
            narrow.Close();
        }
    }
}
