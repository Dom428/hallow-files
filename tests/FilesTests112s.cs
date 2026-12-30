// Hallow Files 1.12 tests, part 2: two-way sync, on real files in the generated test folder with a FAKE Recycle Bin (and, for "a NAS",
// a side the fake bin refuses). Drives that go away, are swapped, can't be read or fill up are made up through SyncDisk's test hooks.
using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        class Sy
        {
            static int next; public string L, R, Id; public FakeRecycleBin Bin; public FakeTrash Trash; public SyncResult Res;
            public static readonly DateTime T0 = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);
            public Sy()
            {
                var b = Sub("v112 sync " + (++next)); L = Path.Combine(b, "left"); R = Path.Combine(b, "right"); Directory.CreateDirectory(L); Directory.CreateDirectory(R);
                Bin = new FakeRecycleBin { Root = Path.Combine(b, "bin") }; Trash = new FakeTrash(Bin); Id = next.ToString("x12");
            }
            public string P(char s, string rel) { return Path.Combine(s == 'L' ? L : R, rel); }
            public Sy Put(char s, string rel, string text, double hours) { var p = P(s, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)); if (File.Exists(p)) File.SetAttributes(p, FileAttributes.Normal); File.WriteAllText(p, text); File.SetLastWriteTimeUtc(p, T0.AddHours(hours)); return this; }
            public Sy Both(string rel, string text) { return Put('L', rel, text, 0).Put('R', rel, text, 0); }
            public string Get(char s, string rel) { var p = P(s, rel); return File.Exists(p) ? File.ReadAllText(p) : null; }
            public SyncState State { get { return SyncState.Load(Id); } }
            public SyncPlan Plan() { return SyncPlanner.Make(L, R, State, CancellationToken.None, null); }
            public SyncPlan Unsaved() { return SyncPlanner.Make(L, R, null, CancellationToken.None, null); }
            public SyncResult Go(SyncPlan p) { return Res = SyncRun.Go(p, Trash, Bin, CancellationToken.None, null); }
            public SyncResult Go() { return Go(Plan()); }
            public TidyUndoResult Undo() { return SyncRun.Undo(Res.Log, Bin, null, Trash); }
            // both sides hold exactly the same names and texts
            public bool Same() { return Tree(L) == Tree(R); }
            public static string Tree(string root) { return string.Join("\n", Directory.GetFiles(root, "*", SearchOption.AllDirectories).Where(f => !f.Contains(SyncDisk.AsideName)).Select(f => f.Substring(root.Length) + "=" + File.ReadAllText(f)).OrderBy(x => x, StringComparer.Ordinal)); }
            public static bool Temps(string root) { return Directory.GetFiles(root, "*.hallow-tmp", SearchOption.AllDirectories).Length > 0; }
        }
        static SyncItem It(SyncPlan p, string rel) { return p.Items.FirstOrDefault(i => string.Equals(i.Rel, rel, StringComparison.OrdinalIgnoreCase)); }
        static string Said(SyncPlan p) { return p.Blocked != null ? "BLOCKED " + p.Blocked : string.Join(", ", p.Items.Select(i => i.Rel + ":" + i.Kind + ":" + i.Go)); }

        static void Sync112()
        {
            try
            {
                SyncFirst112(); SyncAgain112(); SyncClash112(); SyncSafety112(); SyncOdd112(); SyncCut112(); SyncUndo112(); SyncNas112(); SyncState112(); SyncWindow112(); SyncOld113(); Box113();
            }
            finally { SyncDisk.FakeError = null; SyncDisk.FakeVolume = null; SyncDisk.CopyHook = null; }
        }

        // ---------------- the first run: nothing is known
        static void SyncFirst112()
        {
            var y = new Sy(); y.Put('L', "a.txt", "from left", 0).Put('R', @"sub\b.txt", "from right", 0).Both("same.txt", "same").Put('L', "diff.txt", "left one", 5).Put('R', "diff.txt", "right", 1); Directory.CreateDirectory(y.P('L', "empty"));
            var p = y.Plan();
            Ok(p.First && p.Items.Count == 4 && It(p, "a.txt").Kind == "copy" && It(p, "a.txt").Go == 1 && It(p, @"sub\b.txt").Go == -1 && It(p, "empty").Kind == "mkdir" && It(p, "diff.txt").Kind == "clash" && It(p, "diff.txt").Go == 0, "1.12 sync first run: missing files are copied, a different file is a clash nobody decided: " + Said(p));
            Ok(p.Deletes.Count == 0 && y.Get('R', "a.txt") == null, "1.12 sync: looking changes nothing, and a first run never deletes");
            y.Go(p);
            Ok(y.Res.Error == null && y.Res.Copied == 2 && y.Get('R', "a.txt") == "from left" && y.Get('L', @"sub\b.txt") == "from right" && Directory.Exists(y.P('R', "empty")) && y.Get('L', "diff.txt") == "left one" && y.Get('R', "diff.txt") == "right", "1.12 sync first run: copied both ways, the undecided clash stays as it is on both sides");
            Ok(File.GetLastWriteTimeUtc(y.P('R', "a.txt")) == Sy.T0 && !Sy.Temps(y.R) && !Sy.Temps(y.L), "1.12 sync: copies keep their date, no temporary files stay");
            p = y.Plan(); Ok(p.Items.Count == 1 && It(p, "diff.txt").Kind == "clash", "1.12 sync: next time only the clash is left: " + Said(p));
            Ok(SyncPlanner.UseNewest(p, DateTime.UtcNow) == 1 && It(p, "diff.txt").Go == 1, "1.12 sync: \"newest\" takes the newer date, only when asked");
            y.Go(p); Ok(y.Same() && y.Get('R', "diff.txt") == "left one" && y.Bin.Items.Count == 1 && y.Bin.Items[0].Name == "diff.txt", "1.12 sync: the replaced copy is in the Recycle Bin");
            Ok(y.Plan().Items.Count == 0, "1.12 sync: then both sides match");
            // the same bytes under another date (a NAS that sets its own dates) isn't a clash
            y = new Sy(); y.Put('L', "x.txt", "hello", 0).Put('R', "x.txt", "hello", 9).Put('L', "y.txt", "hello", 0).Put('R', "y.txt", "hallo", 9);
            p = y.Plan(); Ok(p.Items.Count == 1 && p.Items[0].Rel == "y.txt", "1.12 sync: same contents, other date = the same file; same size, other contents = a clash");
        }

        // ---------------- later runs: what changed since
        static void SyncAgain112()
        {
            var y = new Sy(); foreach (var n in new[] { "l.txt", "r.txt", "dl.txt", "dr.txt", "k1", "k2", "k3", "k4", "k5", "k6" }) y.Both(n, "v1"); y.Both(@"old\one.txt", "1"); y.Go();
            y.Put('L', "l.txt", "newer left", 1).Put('R', "r.txt", "older date, still the change", -50); File.Delete(y.P('L', "dl.txt")); File.Delete(y.P('R', "dr.txt")); File.Delete(y.P('R', @"old\one.txt")); Directory.Delete(y.P('R', "old"));
            var p = y.Plan();
            Ok(It(p, "l.txt").Go == 1 && It(p, "r.txt").Go == -1 && It(p, "r.txt").Kind == "update", "1.12 sync: the side that changed wins, whatever its clock says: " + Said(p));
            Ok(It(p, "dl.txt").Kind == "delete" && It(p, "dl.txt").Go == 1 && It(p, "dr.txt").Go == -1 && p.Deletes.Count == 3 && It(p, "old").Kind == "rmdir" && string.Join("|", p.Lines()).Contains("Delete 1 file on the right"), "1.12 sync: deletions are listed first: " + string.Join(" | ", p.Lines()));
            It(p, "dr.txt").Go = 0;   // the person unticks one
            y.Go(p);
            Ok(y.Get('R', "l.txt") == "newer left" && y.Get('L', "r.txt") == "older date, still the change" && y.Get('R', "dl.txt") == null && y.Get('L', "dr.txt") == "v1" && !Directory.Exists(y.P('L', "old")), "1.12 sync: done as chosen; the unticked deletion didn't happen");
            Ok(y.Bin.Items.Select(b => b.Name).OrderBy(x => x).SequenceEqual(new[] { "dl.txt", "l.txt", "one.txt", "r.txt" }), "1.12 sync: deleted and replaced files are all in the Recycle Bin");
            p = y.Plan(); Ok(p.Items.Count == 1 && It(p, "dr.txt").Kind == "delete", "1.12 sync: what was skipped is offered again: " + Said(p));
            // a pair that isn't saved knows nothing: a missing file is copied back
            p = y.Unsaved(); Ok(p.Items.Count == 1 && p.Items[0].Kind == "copy", "1.12 sync: without a saved pair a missing file is copied, never deleted");
            // a new file in a folder the other side deleted: the folder stays, the file is copied
            y = new Sy(); y.Both(@"d\1.txt", "1").Both("k1", "k").Both("k2", "k").Both("k3", "k").Both("k4", "k"); y.Go(); File.Delete(y.P('R', @"d\1.txt")); Directory.Delete(y.P('R', "d")); y.Put('L', @"d\new.txt", "new", 1); y.Go();
            Ok(y.Get('R', @"d\new.txt") == "new" && y.Get('L', @"d\1.txt") == null && y.Same(), "1.12 sync: a new file in a folder deleted on the other side is kept and copied");
        }

        static void SyncClash112()
        {
            var y = new Sy(); foreach (var n in new[] { "a", "b", "c", "d", "same", "f" }) y.Both(n, "v1"); y.Go();
            y.Put('L', "a", "left!", 2).Put('R', "a", "right", 3).Put('L', "b", "left!", 2).Put('R', "b", "rightx", 2.0001).Put('L', "c", "changed", 2); File.Delete(y.P('R', "c"));
            y.Put('L', "d", "x1", 2).Put('R', "d", "x22", 24 * 365 * 40); y.Put('L', "same", "both", 2).Put('R', "same", "both", 2);
            var p = y.Plan();
            Ok(new[] { "a", "b", "c", "d" }.All(n => It(p, n).Kind == "clash" && It(p, n).Go == 0) && It(p, "same") == null, "1.12 sync clash: changed on both sides, or changed here and deleted there; the same change twice isn't one: " + Said(p));
            SyncPlanner.UseNewest(p, DateTime.UtcNow);
            Ok(It(p, "a").Go == -1 && It(p, "b").Go == 0 && It(p, "c").Go == 1 && It(p, "d").Go == 0, "1.12 sync newest: no guess when the dates are the same or one is in the future; a changed file beats a deletion: " + Said(p));
            It(p, "c").Go = -1; Ok(It(p, "c").Deletes && p.Deletes.Count == 1, "1.12 sync clash: choosing the deleted side counts as a deletion");
            It(p, "c").Go = 1; y.Go(p); Ok(y.Get('L', "a") == "right" && y.Get('R', "c") == "changed" && y.Get('L', "b") == "left!" && y.Get('R', "b") == "rightx", "1.12 sync clash: done as chosen");
            p = y.Plan(); Ok(p.Items.Count == 2 && p.Items.All(i => i.Kind == "clash"), "1.12 sync clash: the open ones come back: " + Said(p));
        }

        // ---------------- nothing that only looks deleted is deleted
        static void SyncSafety112()
        {
            Func<Sy> made = () => { var s = new Sy(); for (int i = 0; i < 8; i++) s.Both(@"d\" + i + ".txt", "t" + i); s.Go(); return s; };
            Func<Sy, bool> whole = s => Directory.GetFiles(Path.Combine(s.L, "d")).Length == 8 && s.Trash.Recycled.Count == 0;
            var y = made(); Directory.Move(y.R, y.R + " gone"); var p = y.Plan();
            Ok(p.Blocked != null && p.Blocked.Contains("right") && p.Blocked.Contains("isn't there") && p.Items.Count == 0, "1.12 sync safety: a folder that isn't there blocks the sync: " + p.Blocked); y.Go(p); Ok(whole(y) && y.Res.Error != null, "1.12 sync safety: and running it anyway does nothing");
            Directory.CreateDirectory(y.R); p = y.Plan(); Ok(p.Blocked != null && p.Blocked.Contains("empty") && p.CanStartOver, "1.12 sync safety: an empty folder where files used to be blocks it");
            SyncPairs.Forget(new SyncPair { Id = y.Id }); p = y.Plan(); Ok(p.Blocked == null && p.Items.Count > 0 && p.Items.All(i => i.Kind == "copy" && i.Go == 1), "1.12 sync safety: start over = everything is copied back");
            // another drive under the same letter
            y = made(); SyncDisk.FakeVolume = x => Tidy.Under(x, y.R) ? "OTHER NTFS" : "ONE NTFS"; p = y.Plan(); SyncDisk.FakeVolume = null;
            Ok(p.Blocked != null && p.Blocked.Contains("another drive") && p.CanStartOver, "1.12 sync safety: another drive or share in its place blocks it");
            SyncDisk.FakeVolume = x => Tidy.Under(x, y.R) ? null : SyncDiskReal(x); p = y.Plan(); SyncDisk.FakeVolume = null; Ok(p.Blocked != null, "1.12 sync safety: so does a drive Windows can't name");
            // the network goes away: an error is not "not there"
            SyncDisk.FakeError = x => Tidy.Under(x, y.R) ? 53 : 0; p = y.Plan(); SyncDisk.FakeError = null; Ok(p.Blocked != null && p.Blocked.Contains("can't be reached"), "1.12 sync safety: a network error blocks it");
            y.Both(@"e\1.txt", "e"); y.Go(); File.Delete(y.P('L', @"e\1.txt"));
            SyncDisk.FakeError = x => x.EndsWith(@"right\d") ? 5 : 0; p = y.Plan(); SyncDisk.FakeError = null;
            Ok(p.Blocked == null && p.Items.All(i => !i.Rel.StartsWith("d")) && p.Off.Any(o => o.StartsWith("d - couldn't be read")) && It(p, @"e\1.txt").Kind == "delete", "1.12 sync safety: a folder that couldn't be read is left out whole, the rest goes on: " + string.Join("; ", p.Off));
            y.Go(p); Ok(y.State.Items.ContainsKey(@"d\3.txt"), "1.12 sync safety: and what's remembered about it stays");
            // goes away in the middle of the run
            y = made(); y.Put('L', "n1", "1", 1).Put('L', "n2", "2", 1).Put('L', "n3", "3", 1); File.Delete(y.P('R', @"d\1.txt")); p = y.Plan(); int n = 0; SyncDisk.CopyHook = t => { if (++n == 2) SyncDisk.FakeError = x => Tidy.Under(x, y.R) ? 53 : 0; };
            y.Go(p); SyncDisk.CopyHook = null; SyncDisk.FakeError = null;
            Ok(y.Res.Error != null && y.Res.Error.Contains("can't be reached") && y.Get('L', @"d\1.txt") == "t1" && y.Trash.Recycled.Count == 0, "1.12 sync safety: a side that goes away while syncing stops it; nothing is deleted: " + y.Res.Error);
            p = y.Plan(); Ok(p.Blocked == null && It(p, "n1") == null && It(p, "n3").Kind == "copy" && It(p, @"d\1.txt").Kind == "delete", "1.12 sync safety: back again, it goes on where it was: " + Said(p));
            // swapped for another drive in the middle, just before the deletions
            var z = made(); File.Delete(z.P('R', @"d\1.txt")); z.Put('L', "n", "n", 1); p = z.Plan(); SyncDisk.CopyHook = t => SyncDisk.FakeVolume = x => Tidy.Under(x, z.R) ? "OTHER NTFS" : SyncDiskReal(x); z.Go(p); SyncDisk.CopyHook = null; SyncDisk.FakeVolume = null;
            Ok(z.Res.Error != null && z.Get('L', @"d\1.txt") == "t1" && z.Trash.Recycled.Count == 0, "1.12 sync safety: a drive swapped while syncing stops it before anything is deleted: " + z.Res.Error);
            // a lot of deletions
            for (int i = 1; i < 5; i++) File.Delete(y.P('R', @"d\" + i + ".txt")); File.Delete(y.P('R', @"d\5.txt")); p = y.Plan();
            Ok(p.Big && p.Deletes.Count == 0 && p.Items.Count(i => i.Kind == "delete") == 5 && p.Notes.Any(t => t.Contains("That's a lot")), "1.12 sync safety: many deletions at once: none is ticked, and it says so");
            // came back / changed between the list and the run
            y = made(); File.Delete(y.P('R', @"d\1.txt")); File.Delete(y.P('R', @"d\2.txt")); y.Put('L', @"d\3.txt", "v2", 1).Put('L', @"d\4.txt", "v2", 1); p = y.Plan();
            y.Put('R', @"d\1.txt", "t1", 0).Put('L', @"d\2.txt", "changed meanwhile", 3).Put('R', @"d\3.txt", "changed meanwhile", 3); y.Go(p);
            Ok(y.Get('L', @"d\1.txt") == "t1" && y.Get('L', @"d\2.txt") == "changed meanwhile" && y.Get('R', @"d\3.txt") == "changed meanwhile" && y.Get('R', @"d\4.txt") == "v2" && y.Res.Log.Skipped.Count == 3, "1.12 sync safety: what changed after the list was made is left alone: " + string.Join("; ", y.Res.Log.Skipped));
            p = y.Plan(); Ok(It(p, @"d\2.txt").Kind == "clash" && It(p, @"d\3.txt").Kind == "clash", "1.12 sync safety: and is a clash next time");
            // the folders themselves
            Ok(SyncPlanner.Check(y.L, y.L + "\\") != null && SyncPlanner.Check(y.L, y.P('L', "d")).Contains("inside the other") && SyncPlanner.Check(y.P('R', "d"), y.R).Contains("inside the other") && SyncPlanner.Check(y.L, y.R) == null, "1.12 sync: the same folder twice, or one inside the other, is refused");
            Ok(SyncPlanner.Check(Path.GetPathRoot(Environment.SystemDirectory), @"Q:\x") != null && SyncPlanner.Check(@"mtp:\Phone\x", y.R) != null && SyncPlanner.Check(null, y.R) != null, "1.12 sync: Windows' own drive root, phones and nothing at all are refused");
            var j = y.L + " link"; if (Junction112(j, y.P('L', "d"))) { Ok(SyncPlanner.Check(j, y.L) != null, "1.12 sync: also when the way in is a junction"); Directory.Delete(j); }
            // no room
            y = made(); p = y.Plan(); y.Put('L', "big", "x", 1); p = y.Plan(); It(p, "big").L.Size = long.MaxValue / 2; y.Go(p); Ok(y.Res.Error != null && y.Res.Error.Contains("room") && y.Get('R', "big") == null, "1.12 sync: not enough room is said before anything starts");
        }
        static string SyncDiskReal(string p) { var f = SyncDisk.FakeVolume; SyncDisk.FakeVolume = null; try { return SyncDisk.Volume(p); } finally { SyncDisk.FakeVolume = f; } }
        static bool Junction112(string link, string target)
        {
            var psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(); return p.ExitCode == 0; }
        }

        // ---------------- FAT times, long paths, read-only, file / folder clashes, capital letters, junctions
        static void SyncOdd112()
        {
            var y = new Sy(); y.Both("fat.txt", "x").Both("f2.txt", "x"); y.Go(); File.SetLastWriteTimeUtc(y.P('R', "fat.txt"), Sy.T0.AddSeconds(1.9)); Ok(y.Plan().Items.Count == 0, "1.12 sync: dates 2 seconds apart (FAT) are the same");
            var sf = new SyncFile { Size = 1, Time = 36000000000L * 5 }; Ok(!SyncPlanner.Changed(sf, 1, 36000000000L * 4, true) && SyncPlanner.Changed(sf, 1, 36000000000L * 4, false) && SyncPlanner.Changed(sf, 2, 36000000000L * 4, true) && SyncDisk.IsFat("12AB34CD FAT32") && !SyncDisk.IsFat("12AB34CD exFAT") && !SyncDisk.IsFat("12AB34CD NTFS"), "1.12 sync: summer time moves every date on a FAT drive by an hour - that's no change there");
            // long paths
            y = new Sy(); var deep = string.Join("\\", Enumerable.Repeat("a folder with a rather long name", 9)); var rel = deep + "\\file.txt"; List<string> mk = new List<string>();
            Ok(SyncDisk.MakeDir(SyncDisk.Join(y.L, deep), mk) == null, "(a path of " + (y.L.Length + rel.Length) + " characters)"); var src = Path.Combine(y.L, SyncDisk.TempName()); File.WriteAllText(src, "deep"); SyncDisk.Move(src, SyncDisk.Join(y.L, rel));
            y.Go(); var far = SyncDisk.Stat(SyncDisk.Join(y.R, rel)); Ok(y.Res.Copied == 1 && y.Res.Log.Skipped.Count == 0 && far != null && far.Size == 4 && y.Plan().Items.Count == 0, "1.12 sync: paths longer than 260 characters are copied: " + string.Join("; ", y.Res.Log.Skipped));
            foreach (var side in new[] { y.L, y.R }) { var t = SyncDisk.TempName(); SyncDisk.Move(SyncDisk.Join(side, rel), Path.Combine(side, t)); File.Delete(Path.Combine(side, t)); for (var d = deep; d.Length > 0; d = SyncDisk.Parent(d)) SyncDisk.RemoveEmptyDir(SyncDisk.Join(side, d)); }
            // read-only files
            y = new Sy(); y.Both("ro.txt", "v1").Both("k", "k"); y.Go(); y.Put('L', "ro.txt", "v2!", 1); File.SetAttributes(y.P('L', "ro.txt"), FileAttributes.ReadOnly); y.Go();
            Ok(y.Get('R', "ro.txt") == "v2!" && (File.GetAttributes(y.P('R', "ro.txt")) & FileAttributes.ReadOnly) != 0 && !Sy.Temps(y.R), "1.12 sync: a read-only file is copied and stays read-only");
            foreach (var s in "LR") File.SetAttributes(y.P(s, "ro.txt"), FileAttributes.Normal);
            // in use: left alone, the old one stays whole
            y.Put('L', "k", "k2", 1); using (new FileStream(y.P('R', "k"), FileMode.Open, FileAccess.Read, FileShare.None)) y.Go(); Ok(y.Res.Log.Skipped.Count == 1 && y.Get('R', "k") == "k" && !Sy.Temps(y.R) && It(y.Plan(), "k").Kind == "update", "1.12 sync: a file in use is left alone and offered again: " + string.Join("; ", y.Res.Log.Skipped));
            // a file here, a folder there
            y = new Sy(); y.Both("t", "file").Both("k", "k").Put('R', @"n\in.txt", "x", 0); y.Go(); File.Delete(y.P('R', "t")); y.Put('R', @"t\inside.txt", "x", 0); var p = y.Plan();
            Ok(p.Items.Count == 1 && It(p, "t").Fixed && It(p, "t").Go == 0 && SyncPlanner.UseNewest(p, DateTime.UtcNow) == 0, "1.12 sync: a file on one side and a folder on the other can't be decided here, and what's in the folder waits: " + Said(p));
            y.Go(p); Ok(y.Get('L', "t") == "file" && y.Get('R', @"t\inside.txt") == "x", "1.12 sync: both stay");
            // capital letters
            y = new Sy(); y.Both("Readme.txt", "r").Both(@"Dir\a.txt", "a").Both("k1", "k"); y.Go(); SyncDisk.Move(y.P('L', "Readme.txt"), y.P('L', "README.txt")); SyncDisk.Move(y.P('R', "Dir"), y.P('R', "dir")); p = y.Plan();
            Ok(p.Items.Count == 2 && p.Items.All(i => i.Kind == "recase") && p.Deletes.Count == 0, "1.12 sync: only capital letters changed = a rename, never delete and copy: " + Said(p));
            y.Go(p); Ok(Directory.GetFiles(y.R).Any(f => f.EndsWith("\\README.txt")) && Directory.GetDirectories(y.L).Any(f => f.EndsWith("\\dir")) && y.Plan().Items.Count == 0, "1.12 sync: and the other side follows");
            y.Undo(); Ok(Directory.GetFiles(y.R).Any(f => f.EndsWith("\\Readme.txt")) && y.Plan().Items.Count == 2, "1.12 sync: undone, the names are back and it's offered again");
            // junctions: not followed, and what used to be there isn't "deleted"
            y = new Sy(); y.Both(@"j\1.txt", "1").Both("k", "k").Both("k2", "k"); y.Go(); var outside = Sub("v112 outside"); File.WriteAllText(Path.Combine(outside, "private.txt"), "p"); File.Delete(y.P('L', @"j\1.txt")); Directory.Delete(y.P('L', "j"));
            if (Junction112(y.P('L', "j"), outside)) { p = y.Plan(); Ok(p.Items.Count == 0 && p.Off.Any(o => o.Contains("not followed")), "1.12 sync: a junction isn't followed and doesn't count as a deletion: " + string.Join("; ", p.Off)); y.Go(p); Ok(!File.Exists(y.P('R', @"j\private.txt")) && y.Get('R', @"j\1.txt") == "1", "1.12 sync: nothing comes through it"); Directory.Delete(y.P('L', "j")); }
            // Windows' own hidden system files, and a side where one became hidden
            y = new Sy(); y.Both("desktop.ini", "d").Both("k", "k"); y.Go(); File.SetAttributes(y.P('L', "desktop.ini"), FileAttributes.Hidden | FileAttributes.System); p = y.Plan(); Ok(p.Items.Count == 0 && p.Off.Count == 0, "1.12 sync: hidden system files are left out quietly, never deleted"); File.SetAttributes(y.P('L', "desktop.ini"), FileAttributes.Normal);
            Ok(SyncDisk.BadName("aux") && SyncDisk.BadName("NUL.txt") && SyncDisk.BadName("dot.") && !SyncDisk.BadName("console.txt") && SyncDisk.IsTemp(SyncDisk.TempName()) && !SyncDisk.IsTemp("~hs-mine.hallow-tmp"), "1.12 sync: names Windows can't hold; Hallow only ever cleans up its own temporary names");
        }

        // ---------------- cut off in the middle, anywhere: both sides usable, what's remembered true
        class Cut : Exception { }
        static void SyncCut112()
        {
            // Stop while copying
            var y = new Sy(); y.Both("a", "v1").Both("k", "k"); y.Go(); y.Put('L', "a", "v2", 1).Put('L', "b", "new", 1).Put('L', "c", "new", 1); File.Delete(y.P('R', "k")); var cts = new CancellationTokenSource(); int n = 0;
            SyncDisk.CopyHook = t => { if (++n == 2) cts.Cancel(); }; y.Res = SyncRun.Go(y.Plan(), y.Trash, y.Bin, cts.Token, null); SyncDisk.CopyHook = null;
            Ok(y.Res.Stopped && !Sy.Temps(y.R) && y.Get('L', "k") == "k" && y.Get('R', "a") == "v2", "1.12 sync stop: the file at hand is finished, the rest waits, deletions come last");
            y.Go(); Ok(y.Same() && y.Get('R', "c") == "new", "1.12 sync stop: the next run finishes it");
            // the PC stops: after the old copy went to the bin, before the new one has its name
            y = new Sy(); y.Both("a", "v1").Both("k", "k"); y.Go(); y.Put('L', "a", "v2", 1); var st = y.State; st.Open(y.L, y.R, st.LeftVolume, st.RightVolume); st.Begin("a"); st.Abandon(); File.Delete(y.P('R', "a")); File.WriteAllText(y.P('R', SyncDisk.TempName()), "v2");
            var p = y.Plan(); Ok(p.Deletes.Count == 0 && It(p, "a").Kind == "copy" && It(p, "a").Go == 1, "1.12 sync cut off between old and new: the file that's left is copied, not deleted: " + Said(p));
            Ok(p.R.Leftovers.Count == 1 && p.Items.Count == 1, "1.12 sync cut off: the leftover temporary copy isn't synced"); File.SetCreationTimeUtc(SyncDisk.Join(y.R, p.R.Leftovers[0].Rel), DateTime.UtcNow.AddDays(-3)); y.Go(); Ok(y.Same() && !Sy.Temps(y.R), "1.12 sync cut off: the next run repairs it and clears the old leftover away");
            // copied, but not written down yet
            y = new Sy(); y.Both("a", "v1").Both("k", "k"); y.Go(); y.Put('L', "a", "v2", 1).Put('R', "a", "v2", 1); st = y.State; st.Open(y.L, y.R, st.LeftVolume, st.RightVolume); st.Begin("a"); st.Abandon();
            Ok(y.Plan().Items.Count == 0, "1.12 sync cut off after the copy: both sides are seen as the same");
            // deleted, but not written down
            y = new Sy(); y.Both("a", "v1").Both("k", "k"); y.Go(); File.Delete(y.P('L', "a")); File.Delete(y.P('R', "a")); p = y.Plan(); Ok(p.Items.Count == 0 && p.Gone.Count == 1, "1.12 sync cut off after a deletion: gone on both sides, nothing to do");
            // the rename into place fails: the old copy comes back
            y = new Sy(); y.Both("a", "v1").Both("k", "k"); y.Go(); y.Put('L', "a", "v2", 1); p = y.Plan(); string hold = null; SyncDisk.CopyHook = t => hold = t; var real = y.Trash; var ft = new RenameBreaker { In = real, After = () => { File.Delete(hold); } };
            y.Res = SyncRun.Go(p, ft, y.Bin, CancellationToken.None, null); SyncDisk.CopyHook = null; Ok(y.Get('R', "a") == "v1" && y.Res.Copied == 0 && y.Res.Log.Skipped.Count == 1 && y.Res.Log.Recycled.Count == 0, "1.12 sync: when the new copy can't be put in place the old one comes back: " + string.Join("; ", y.Res.Log.Skipped));
            Ok(It(y.Plan(), "a").Kind == "update", "1.12 sync: and it's offered again");
            // at the one moment the file is on neither name, the state on disk already says "unknown"
            y = new Sy(); y.Both("a", "v1").Both("k", "k"); y.Go(); y.Put('L', "a", "v2", 1); bool known = true, others = false; var peek = new RenameBreaker { In = y.Trash, After = () => { var s = y.State; known = s.Items.ContainsKey("a"); others = s.Items.ContainsKey("k"); } };
            y.Res = SyncRun.Go(y.Plan(), peek, y.Bin, CancellationToken.None, null); Ok(!known && others && y.State.Items.ContainsKey("a") && y.Get('R', "a") == "v2", "1.12 sync: while a file is being replaced the state on disk doesn't vouch for it; afterwards it does");
            // the bin refuses: not replaced, not deleted
            y = new Sy(); y.Both("a", "v1").Both("k", "k").Both("z", "z"); y.Go(); y.Put('L', "a", "v2", 1); File.Delete(y.P('L', "k")); y.Trash.Refuse = f => f.EndsWith("\\a") || f.EndsWith("\\k") ? "too big for the Recycle Bin" : null; y.Go();
            Ok(y.Get('R', "a") == "v1" && y.Get('R', "k") == "k" && y.Res.Log.Skipped.Count == 2 && !Sy.Temps(y.R) && y.Trash.PermanentDeletes == 0, "1.12 sync: what can't go to the Recycle Bin is neither replaced nor deleted: " + string.Join("; ", y.Res.Log.Skipped));
            y.Trash.Refuse = null; p = y.Plan(); Ok(It(p, "a").Kind == "update" && It(p, "k").Kind == "delete", "1.12 sync: and is still known as before: " + Said(p));
        }
        class RenameBreaker : ITidyTrash { public ITidyTrash In; public Action After; public string WhyNot(string p, bool d, long s) { return In.WhyNot(p, d, s); } public string Recycle(string p, bool d) { var r = In.Recycle(p, d); After(); return r; } }

        static void SyncUndo112()
        {
            var y = new Sy(); foreach (var k in new[] { "up", "del", "k1", "k2", "k3", "k4" }) y.Both(k, "v1"); y.Both(@"gone\x", "x"); y.Go();
            y.Put('L', "up", "v2!", 1).Put('R', @"new\n", "n", 1); File.Delete(y.P('L', "del")); File.Delete(y.P('L', @"gone\x")); Directory.Delete(y.P('L', "gone")); var l0 = Sy.Tree(y.L); var r0 = Sy.Tree(y.R); var before = Said(y.Plan());
            y.Go(); Ok(y.Same() && y.Res.Log.SyncLeft == y.L && !y.Res.Log.Empty, "1.12 sync: done (" + y.Res.Log.Summary + ")");
            var u = y.Undo(); Ok(Sy.Tree(y.L) == l0 && Sy.Tree(y.R) == r0 && !Directory.Exists(y.P('L', "new")) && u.Problems.Count == 0, "1.12 sync undo: both sides are as they were: " + u.Text() + " " + string.Join("; ", u.Problems));
            Ok(Said(y.Plan()) == before, "1.12 sync undo: and so is what's remembered - the same list again");
            y.Go(); y.Put('R', "up", "edited after the sync", 5); u = y.Undo(); Ok(y.Get('R', "up") == "edited after the sync" && u.Problems.Any(x => x.Contains("changed since")), "1.12 sync undo: a copy that was edited since stays");
            // an undo of an older run: the files count as unknown, never as deleted
            y = new Sy(); y.Both("a", "v1").Both("k", "k"); y.Go(); y.Put('L', "a", "v2", 1); var first = y.Go(); y.Put('L', "b", "b", 1); y.Go(); y.Res = first; y.Undo(); Ok(y.Get('R', "a") == "v1" && It(y.Plan(), "a").Kind == "clash", "1.12 sync undo of an older run: the file is a clash then, not a guess");
            // the log survives being saved, an old log still loads, Tidy up's Undo takes the sync's way
            y = new Sy(); y.Both("a", "v1").Both("k", "k"); y.Go(); y.Put('L', "a", "v2", 1); y.Go(); var c = new Controller(false, null) { Bin = y.Bin }; c.Trash = y.Trash; var h = new TidyHistory(); h.Add(y.Res.Log); var f = Path.Combine(Dir, "v112-history.json"); JsonFile.Write(f, h); h = JsonFile.Read<TidyHistory>(f);
            Ok(h.Items[0].SyncRight == y.R && h.Items[0].Copied[0].Size == 2, "1.12 sync: the log keeps what undo needs"); c.TidyLogs = h; c.UndoLastTidy(null); Ok(y.Get('R', "a") == "v1" && h.Items[0].Undone, "1.12 sync: Undo last tidy undoes it too");
            File.WriteAllText(f, "{\"Items\":[{\"Id\":\"x\",\"Title\":\"old\",\"Copied\":[{\"Path\":\"C:\\\\x\",\"IsDir\":false}]}]}"); h = JsonFile.Read<TidyHistory>(f); Ok(h != null && h.Items[0].SyncLeft == null && !h.Items[0].Empty, "1.12: a history from an older version still loads");
        }

        // ---------------- a side without a Recycle Bin
        static void SyncNas112()
        {
            var y = new Sy(); foreach (var k in new[] { "up", "del", "k1", "k2", "k3" }) y.Both(k, "v1"); y.Trash.Refuse = f => Tidy.Under(f, y.R) ? "on a network folder (no Recycle Bin there)" : null; y.Go(); y.Put('L', "up", "v2", 1); File.Delete(y.P('L', "del")); y.Go();
            var aside = Path.Combine(y.R, SyncDisk.AsideName); var kept = Directory.Exists(aside) ? Directory.GetFiles(aside, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f) + "=" + File.ReadAllText(f)).OrderBy(x => x).ToList() : new List<string>();
            Ok(y.Same() && kept.SequenceEqual(new[] { "del=v1", "up=v1" }) && y.Trash.Refused.Count == 0, "1.12 sync NAS: replaced and deleted files are moved aside there, not deleted: " + string.Join(", ", kept));
            Ok(y.Plan().Items.Count == 0 && y.Plan().Off.Count == 0, "1.12 sync NAS: that folder isn't synced");
            var u = y.Undo(); Ok(y.Get('R', "up") == "v1" && y.Get('R', "del") == "v1" && u.Problems.Count == 0, "1.12 sync NAS: Undo brings them back: " + u.Text());
        }

        // ---------------- 1.13: deleting the old copies
        static void SyncOld113()
        {
            var y = new Sy(); foreach (var k in new[] { "up", "del", @"sub\deep", "k1", "k2", "k3" }) y.Both(k, "v1"); y.Trash.Refuse = f => Tidy.Under(f, y.R) ? "no Recycle Bin" : null; y.Go(); y.Put('L', "up", "v2", 1); File.Delete(y.P('L', "del")); File.Delete(y.P('L', @"sub\deep")); y.Go();
            var aside = Path.Combine(y.R, SyncDisk.AsideName); var roots = new[] { y.L, y.R }; var none = CancellationToken.None; var runs = SyncOld.Look(roots, none);
            Ok(runs.Count == 1 && runs[0].Files == 3 && runs[0].Size == 6 && Math.Abs((DateTime.Now - runs[0].When).TotalMinutes) < 5, "1.13 old copies: the run is found, with its files and size");
            var old = Path.Combine(aside, "2026-01-02 030405 abcd"); Directory.CreateDirectory(Path.Combine(old, "in")); File.WriteAllText(Path.Combine(old, @"in\ro.txt"), "read only"); File.SetAttributes(Path.Combine(old, @"in\ro.txt"), FileAttributes.ReadOnly);
            var mine = Path.Combine(aside, "my own notes"); Directory.CreateDirectory(mine); File.WriteAllText(Path.Combine(mine, "n.txt"), "mine");
            var outside = Sub("v113 outside"); File.WriteAllText(Path.Combine(outside, "private.txt"), "p"); var j = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + Path.Combine(old, "link") + "\" \"" + outside + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }); j.WaitForExit();
            runs = SyncOld.Look(roots, none); var now = DateTime.Now;
            Ok(runs.Count == 2 && runs[0].Files == 1 && SyncOld.Older(runs, 30, now).Count == 1 && SyncOld.Older(runs, 0, now).Count == 2, "1.13 old copies: by age; a folder that isn't a run and a junction aren't counted");
            var said = SyncOld.Delete(SyncOld.Older(runs, 30, now), none);
            Ok(!File.Exists(Path.Combine(old, @"in\ro.txt")) && File.Exists(Path.Combine(outside, "private.txt")) && File.Exists(Path.Combine(mine, "n.txt")) && SyncOld.Look(roots, none).Any(r => r.Files == 3) && said.StartsWith("Deleted 1 old copy"), "1.13 old copies: only the old run goes, also read-only files; never through a junction: " + said);
            Directory.Delete(Path.Combine(old, "link")); Directory.Delete(old);
            Ok(SyncDisk.DeleteOld(y.P('R', "up")) != null && SyncDisk.DeleteOld(Path.Combine(mine, "n.txt")) != null && SyncDisk.DeleteOld(Path.Combine(aside, "x.txt")) != null && y.Get('R', "up") == "v2", "1.13 old copies: nothing else can be deleted that way");
            var c = new Controller(false, null) { Bin = y.Bin }; c.Trash = y.Trash; var keep = Ask.Answer; Ask seen = null; bool yes = false; var w = new SyncWindow(c, y.L, y.R, null, null) { Sync = true };
            try
            {
                Ask.Answer = a => { seen = a; return yes; }; w.Start(); Ok(w.Old.Count == 1, "1.13 sync window: it knows the old copies"); w.OldAsk(); Ok(seen != null && seen.Danger && ((ComboBox)seen.Field).Items.Count == 1 && SyncOld.Look(roots, none).Count == 1, "1.13 sync window: asks first, only choices that would delete something; Cancel keeps them");
                yes = true; w.OldAsk(); Ok(w.Old.Count == 0 && SyncOld.Look(roots, none).Count == 0 && File.Exists(Path.Combine(mine, "n.txt")) && y.Get('R', "up") == "v2" && y.Get('L', "up") == "v2", "1.13 sync window: yes = gone, the synced files stay");
            }
            finally { Ask.Answer = keep; w.Close(); }
            var u = y.Undo(); Ok(y.Get('R', "up") == "v2" && u.Problems.Any(p => p.Contains("old copy was deleted")), "1.13 undo without the old copies: the new file stays: " + string.Join("; ", u.Problems));
        }

        static void SyncState112()
        {
            var id = "00000000abcd"; var s = new SyncState(SyncState.PathOf(id)); s.Open(@"C:\l", @"D:\r", "1 NTFS", ""); s.Put(new SyncEntry { Rel = "a\\Gr\u00fc\u00df.txt", RName = "Gr\u00fc\u00df.txt", LSize = 1, LTime = 2, RSize = 3, RTime = 4 }); s.Put(new SyncEntry { Rel = "b", RName = "B", LSize = 1, RSize = 1 }); s.Put(new SyncEntry { Rel = "c", RName = "c" }); s.Begin("b"); s.Drop("c"); s.Abandon();
            var t = SyncState.Load(id); Ok(t.Items.Count == 1 && t.Items["A\\gr\u00fc\u00df.TXT"].RTime == 4 && t.LeftRoot == @"C:\l" && t.LeftVolume == "1 NTFS", "1.12 sync state: every step is on disk at once; a file that was begun and not finished is unknown");
            var f = SyncState.PathOf(id); var whole = File.ReadAllText(f); File.WriteAllText(f, whole + "F\tc\tc\t1\t1\t1"); Ok(!SyncState.Load(id).Items.ContainsKey("c"), "1.12 sync state: a line cut short doesn't count");
            File.WriteAllText(f, whole + "F\ta\\\\Gr\u00fc\u00df.txt\tx\tnonsense\n"); Ok(SyncState.Load(id).Items.Count == 0, "1.12 sync state: a line that makes no sense makes that file unknown, not trusted");
            File.WriteAllText(f, "something else"); t = SyncState.Load(id); Ok(t.Damaged && t.Items.Count == 0, "1.12 sync state: a damaged file is known as such");
            var y = new Sy(); y.Both("a", "a").Both("b", "b"); y.Go(); File.Delete(y.P('L', "a")); File.WriteAllText(SyncState.PathOf(y.Id), "garbage"); var p = y.Plan(); Ok(p.Blocked == null && p.Deletes.Count == 0 && It(p, "a").Kind == "copy" && p.Notes.Count == 1, "1.12 sync: then nothing is deleted, and it says why");
            y.Go(p); Ok(!y.State.Damaged && y.Same(), "1.12 sync: and the next run remembers again");
            var other = new Sy(); other.Both("a", "a"); Ok(SyncPlanner.Make(other.L, other.R, y.State, CancellationToken.None, null).Blocked != null, "1.12 sync: what's remembered is never used for other folders");
            File.WriteAllText(Path.Combine(Dir, "sync-pairs.json"), "{\"Items\":[{\"Id\":\"..\\\\..\\\\x\",\"Left\":\"a\",\"Right\":\"b\"},null,{\"Name\":\"no folders\"}]}"); Ok(SyncPairs.Load().Items.Count == 0, "1.12 sync pairs: entries that make no sense are dropped"); File.Delete(Path.Combine(Dir, "sync-pairs.json"));
            int max = SyncPlanner.MaxItems; SyncPlanner.MaxItems = 1; try { Ok(other.Plan().Blocked == null, "(one file is fine)"); other.Both("b", "b"); Ok(other.Plan().Blocked != null, "1.12 sync: a list that's cut off at the limit is never used"); } finally { SyncPlanner.MaxItems = max; }
        }

        // ---------------- the window
        static void SyncWindow112()
        {
            var y = new Sy(); y.Put('L', "a.txt", "a", 0).Put('L', "c.txt", "left", 2).Put('R', "c.txt", "right", 1); var c = new Controller(false, null) { Bin = y.Bin }; c.Trash = y.Trash; var keep = Ask.Answer; string asked = null; bool yes = true;
            var w = new SyncWindow(c, y.L, y.R, null, null) { Sync = true };
            try
            {
                Ask.Answer = a => { asked = a.Heading; return yes; }; TidyConfirm seen = null; w.Confirm = d => { seen = d; return yes; };
                w.Start(); Ok(w.Pair == null && w.Plan.Items.Count == 2 && w.Plan.Undecided == 1, "1.12 sync window: an unsaved pair shows what would happen");
                yes = false; w.Ask2(); Ok(seen != null && y.Get('R', "a.txt") == null && seen.Lines.Any(l => l.StartsWith("Copy 1 file")) && seen.Lines.Any(l => l.Contains("1 clash")), "1.12 sync window: the summary comes first; Cancel changes nothing"); yes = true;
                w.SavePair("My pair"); Ok(w.Pair != null && SyncPairs.Load().Items.Single().Name == "My pair", "1.12 sync window: saved by name"); w.Ask2();
                Ok(y.Get('R', "a.txt") == "a" && w.Last.Copied == 1 && w.Plan.Items.Count == 1 && SyncPairs.Load().Items[0].LastRun != null, "1.12 sync window: synced, and looked again");
                It(w.Plan, "c.txt").Go = -1; w.Ask2(); Ok(y.Get('L', "c.txt") == "right" && w.Plan.Items.Count == 0, "1.12 sync window: the clash as chosen");
                w.UndoSync(); Ok(y.Get('L', "c.txt") == "left" && w.LastUndo != null && c.TidyLogs.Items.Count >= 2, "1.12 sync window: Undo, and it's in the history");
                // opened from Ctrl+K the pair comes from another list: the run is still written down
                var sp = SyncPairs.Load(); sp.Items[0].LastRun = null; sp.Save(); var w2 = new SyncWindow(c, null, null, SyncPairs.Load().Items[0], null) { Sync = true, Confirm = d => true }; y.Put('L', "w2.txt", "w2", 1); w2.Start(); w2.Ask2(); w2.Close();
                Ok(y.Get('R', "w2.txt") == "w2" && w2.Pairs.Items.Contains(w2.Pair) && SyncPairs.Load().Items[0].LastRun != null, "1.12 sync window: a saved pair opened by name keeps its last run");
                // a lot of deletions asks once more
                for (int i = 0; i < 6; i++) y.Both("m" + i, "m"); w.Start(); w.Start(); if (w.Plan.Items.Any(i => i.Kind == "clash")) { It(w.Plan, "c.txt").Go = 1; w.Ask2(); } for (int i = 0; i < 6; i++) File.Delete(y.P('L', "m" + i)); w.Start();
                Ok(w.Plan.Big && !w.Plan.Chosen.Any(), "1.12 sync window: many deletions start unticked: " + Said(w.Plan)); w.SetFilter("delete"); w.TickAll(true); Ok(w.Plan.Deletes.Count == 6 && w.Plan.Deletes.All(i => i.Go == 1), "1.12 sync window: Tick all in the list of deletions"); w.TickAll(false); Ok(!w.Plan.Chosen.Any(), "1.12 sync window: and Untick all"); w.TickAll(true); w.SetFilter("all"); asked = null; seen = null; w.Confirm = d => { seen = d; return true; }; yes = false; w.Ask2();
                Ok(asked == "Delete 6 files?" && y.Get('R', "m1") == "m" && seen.Lines.Any(l => l.Contains("m1")), "1.12 sync window: ticked anyway: the names are listed and it asks again; no = nothing"); yes = true; w.Ask2(); Ok(y.Get('R', "m1") == null && y.Trash.Recycled.Count >= 6, "1.12 sync window: yes = to the Recycle Bin");
                // ticks and buttons work the same through accessibility tools
                y.Put('L', "tick.txt", "t", 1); w.Start(); var box = Find112<SwitchBox>(w.Content as DependencyObject).First(); var peer = (System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(box).GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle); peer.Toggle(); Ok(It(w.Plan, "tick.txt").Go == 0, "1.12 sync window: a screen reader's toggle unticks it"); peer.Toggle(); Ok(It(w.Plan, "tick.txt").Go == 1, "1.12 sync window: and ticks it the right way round again");
                Directory.Move(y.R, y.R + " x"); w.Start(); Ok(w.Plan.Blocked != null && !Find112<SwitchBox>(w.Content as DependencyObject).Any(), "1.12 sync window: a missing side shows why, with nothing to tick"); Directory.Move(y.R + " x", y.R);
                var mw = TestWindow(c, y.L, false); Ok(mw.PaletteCommands().Any(x => x.Title == "Sync: My pair"), "1.12: Ctrl+K has the saved pair"); Close(mw);
            }
            finally { Ask.Answer = keep; w.Close(); }
        }
        static IEnumerable<T> Find112<T>(DependencyObject o) where T : DependencyObject { if (o == null) yield break; foreach (var x in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) { if (x is T) yield return (T)x; foreach (var y in Find112<T>(x)) yield return y; } }
    }
}
