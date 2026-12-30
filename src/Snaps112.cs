// Hallow Files 1.12 - "--snap <folder> --only v112": the password dialog (first time, and after a wrong one), a locked archive, the
// preview's note, the two-way sync window (a normal list, a lot of deletions, a missing side) and its summary - dark and light, normal
// and narrow. Made-up folders only: nothing is read from disk, nothing is changed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace HallowFiles
{
    public static partial class Snaps
    {
        public static void V112(Application app, string dir)
        {
            const string locked = @"C:\Users\you\Downloads\tax-papers.7z";
            Places.FakeSource = FakePlaces;
            ZipPath.FakeFile = p => string.Equals(p, locked, StringComparison.OrdinalIgnoreCase);
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app); var od = Path.Combine(dir, light ? "light" : "dark");
                foreach (var wide in new[] { true, false })
                {
                    var tag = wide ? "normal" : "narrow"; double W = wide ? 1280 : 640, H = wide ? 800 : 560; var c = Seeded();
                    var w = Window(c, locked, false, false, "details"); Fill(w.Panes[0], new List<FileEntry>()); w.Panes[0].Active.Model.NeedsPassword = true; w.Panes[0].ShowBanner(w.Panes[0].Active); w.Panes[0].UpdateStatus();
                    Snap.Save(w, Path.Combine(od, "archive-locked-" + tag + ".png"), W, H);
                    foreach (var wrong in new[] { false, true }) { var a = ArchivePassword.Dialog(locked, wrong); if (wrong) ((PasswordBox)a.Field).Password = "made up"; Dialog(w, a, Path.Combine(od, (wrong ? "password-wrong-" : "password-") + tag + ".png"), W, H); }
                    w.ClosingForQuit = true; w.Close();
                    if (wide)
                    {
                        w = Window(c, Docs, false, true, "details"); Fill(w.Panes[0], Projects()); var e = Select(w.Panes[0], "README.md"); w.Preview.Show(e); w.Preview.ShowLocked(e, new PasswordNeededException(locked, false));
                        Snap.Save(w, Path.Combine(od, "preview-locked.png"), W, H); w.ClosingForQuit = true; w.Close();
                    }
                    double sw = wide ? 940 : 640, sh = wide ? 680 : 600; var pair = new SyncPair { Id = "0", Name = "Projects and NAS", Left = Docs, Right = @"\\nas\home\hallow-files", LastRun = "2026-12-20T18:30:00.0000000Z" };
                    c.Trash = new FakeTrash(new FakeRecycleBin()) { Refuse = p => p.StartsWith(@"\\nas") ? "no Recycle Bin there" : null };
                    foreach (var kind in new[] { "list", "clashes", "many", "missing" })
                    {
                        var s = new SyncWindow(c, null, null, pair, null) { Sync = true }; if (kind == "list") s.Old = new List<SyncOldRun> { new SyncOldRun { Path = @"\\nas\home\hallow-files\.hallow-sync-old\a", When = new DateTime(2026, 8, 1), Files = 214, Size = 1610612736 }, new SyncOldRun { Path = @"\\nas\home\hallow-files\.hallow-sync-old\b", When = new DateTime(2026, 12, 20), Files = 12, Size = 48234496 } };   // 1.13
                        s.Done(FakeSync(kind, pair)); if (kind == "clashes") s.SetFilter("clash");
                        Snap.Save(s, Path.Combine(od, "sync-" + kind + "-" + tag + ".png"), sw, sh);
                        if (kind == "list") { ComboBox cb; Dialog(w, s.MakeOldAsk(new DateTime(2026, 12, 29), out cb), Path.Combine(od, "sync-old-" + tag + ".png"), W, H); var d = s.MakeConfirm(); Snap.Save(d, Path.Combine(od, "sync-summary-" + tag + ".png"), 540, 0); d.Close(); }
                        s.Close();
                    }
                    var u = new SyncWindow(c, Docs, @"E:\Backup\hallow-files", null, null) { Sync = true }; u.Done(FakeSync("first", pair)); Snap.Save(u, Path.Combine(od, "sync-unsaved-" + tag + ".png"), sw, sh); u.Close();
                    var cw = new CompareWindow(c, Docs, @"E:\Backup\hallow-files", null) { Sync = true }; cw.Done(FakeCompare()); Snap.Save(cw, Path.Combine(od, "compare-" + tag + ".png"), sw, wide ? 640 : 560); cw.Close();
                }
            }
            ZipPath.FakeFile = null;
            Console.WriteLine("1.12 snapshots in " + dir);
        }
        static SyncPlan FakeSync(string kind, SyncPair pair)
        {
            var p = new SyncPlan { Left = pair.Left, Right = pair.Right };
            if (kind == "missing") { p.Blocked = @"The right folder (\\nas\home\hallow-files) is empty, but it had 1,204 files last time. That looks like a missing drive or share, not like deleted files, so nothing was changed. If you did empty it, start over: the files are copied back from the other side."; p.CanStartOver = true; return p; }
            var t = new DateTime(2026, 12, 21, 14, 5, 0, DateTimeKind.Utc); Func<string, long, double, SyncFile> f = (rel, size, hours) => size < 0 ? null : new SyncFile { Rel = rel, Size = size, Time = t.AddHours(hours).ToFileTimeUtc() };
            Action<string, string, long, double, long, double, int, string> x = (rel, k, ls, lh, rs, rh, go, why) => p.Items.Add(new SyncItem { Rel = rel, Kind = k, L = f(rel, ls, lh), R = f(rel, rs, rh), Go = go, Default = go, Why = why });
            if (kind == "many")
            {
                for (int i = 1; i < 60; i++) x("photos\\IMG_" + (4400 + i) + ".jpg", "delete", -1, 0, 3100000 + i * 41000, -200 - i, 0, "deleted on the left");
                p.Big = true; p.Notes.Add("59 files of 212 would be deleted. That's a lot, so none of them is ticked. Look through them first."); return p;
            }
            x("budget-2027.xlsx", "clash", 48211, 30, 47102, 26, 0, "changed on both sides since the last sync"); x(@"docs\plan.md", "clash", 9120, 12, -1, 0, 1, "changed on the left, deleted on the right");
            p.Items.Add(new SyncItem { Rel = "assets", Kind = "clash", Fixed = true, L = f("assets", 812, 3), R = new SyncFile { Rel = "assets", Dir = true }, Why = "a file on the left, a folder on the right - rename one of them" });
            if (kind != "first") { x(@"old\notes-2024.txt", "delete", -1, 0, 2210, -900, 1, "deleted on the left"); x("draft.docx", "delete", 88120, -400, -1, 0, 0, "deleted on the right"); }
            x("README.md", "update", 6120, 28, 5980, -40, 1, "changed on the left"); x(@"src\Main.cs", "update", 14200, -60, 14822, 20, -1, "changed on the right"); x(@"docs\new-idea.md", "copy", 1240, 5, -1, 0, 1, "only on the left"); x(@"photos\cat.jpg", "copy", -1, 0, 2411000, 8, -1, "only on the right");
            p.Off.Add(@"node_modules - a link to another folder (not followed)"); return p;
        }
    }
}
