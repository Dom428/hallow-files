// Hallow Files 1.7 tests (same strict rules as FilesTests.cs): zips' "Extract to..." on a zip made in the test folder; your own tag
// names, the Tags column, sorting and filtering by tag, the sidebar; folder compare filters and MIRROR - extras and replaced files to
// a FAKE Recycle Bin only (never deleted for good, refusals skipped), copies through the real IFileOperation inside the test folder,
// Undo; network locations - the path checks, settings, the sidebar and the dialog, all with made-up share names that are NEVER looked
// up (nothing touches the network, Windows' credential prompt or Map Network Drive).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        // 1.9: a file the copy engine may still be writing: its text once it can be read (null until then)
        static string ReadDone17(string f) { try { return File.Exists(f) ? File.ReadAllText(f) : null; } catch (IOException) { return null; } }
        static void New17()
        {
            var keepNet = NetLocations.IsNetworkDrive;
            try
            {
                Zips17();
                TagNames17();
                TagColumn17();
                CompareFilters17();
                Mirror17();
                MirrorRefused17();
                Network17();
                NetworkUi17();
                OldSettings17();
            }
            finally { NetLocations.IsNetworkDrive = keepNet; TagColors.Custom = new Dictionary<string, string>(); }
        }
        static bool HasText(DependencyObject root, string text)
        {
            if (root == null) return false;
            var tb = root as TextBlock; if (tb != null && tb.Text == text) return true;
            var cc = root as ContentControl; if (cc != null && cc.Content is string && (string)cc.Content == text) return true;
            foreach (var child in LogicalTreeHelper.GetChildren(root)) if (child is DependencyObject && HasText((DependencyObject)child, text)) return true;
            return false;
        }
        static string Hash17(string f) { using (var sha = System.Security.Cryptography.SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(f))); }

        // ---------------- zips: Extract to... (the selection, a whole subfolder, everything) - the zip itself never changes
        static void Zips17()
        {
            var root = Sub("v17\\zip"); var zip = Path.Combine(root, "photos.zip");
            using (var fs = File.Create(zip)) using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
                foreach (var kv in new Dictionary<string, string> { { "a.txt", "A" }, { "sub/b.txt", "B" }, { "sub/c.txt", "C" }, { "sub/deep/d.txt", "D" } }) { var e = za.CreateEntry(kv.Key); using (var s = new StreamWriter(e.Open())) s.Write(kv.Value); }
            var before = Hash17(zip); var stamp = File.GetLastWriteTimeUtc(zip);
            var c = new Controller(false, null);   // the real IFileOperation engine (test folder only, no dialogs)
            var w = TestWindow(c, zip + "\\sub", true); var p = w.Panes[0];
            Ok(p.Kind == "zip" && p.Active.Model.View.Count == 3, "a zip's subfolder opens as a read-only folder");
            p.List.SelectedItems.Add(p.Active.Model.Find("b.txt"));
            var d1 = Sub("v17\\zip out1"); string asked = null; w.PickFolderHook = () => { asked = "yes"; return d1; };
            Ok(w.ExtractTo(p, null) == d1 && asked == "yes", "Extract to... asks for a folder (the picker)");
            Ok(WaitFor(() => ReadDone17(Path.Combine(d1, "b.txt")) == "B", 30000) && Directory.GetFileSystemEntries(d1).Length == 1, "only the selection is extracted, straight into the chosen folder");
            p.List.SelectedItems.Clear();
            var d2 = Sub("v17\\zip out2"); w.PickFolderHook = () => d2; w.ExtractTo(p, null);
            Ok(WaitFor(() => File.Exists(Path.Combine(d2, "sub", "deep", "d.txt")) && ReadDone17(Path.Combine(d2, "sub", "c.txt")) == "C", 30000), "nothing selected inside a subfolder: that folder, with everything in it");
            p.Navigate(zip); WaitFor(() => !p.Active.Model.Loading && p.Active.Model.Find("a.txt") != null, 10000); DoEvents();
            p.List.SelectedItems.Clear();   // going up selects the folder we came from
            var d3 = Sub("v17\\zip out3"); w.PickFolderHook = () => d3; w.ExtractTo(p, null);
            Ok(WaitFor(() => File.Exists(Path.Combine(d3, "a.txt")) && File.Exists(Path.Combine(d3, "sub", "deep", "d.txt")), 30000), "at the zip's root with nothing selected: everything");
            var v17 = Path.Combine(Dir, "v17"); int n = Directory.GetFileSystemEntries(v17, "*", SearchOption.AllDirectories).Length;
            w.PickFolderHook = () => null; Ok(w.ExtractTo(p, null) == null, "cancelling the picker extracts nothing");
            w.PickFolderHook = () => zip + "\\sub"; Ok(w.ExtractTo(p, null) == null, "a folder inside a zip isn't a place to extract to (zips are read only)");
            w.PickFolderHook = () => Path.Combine(root, "not there"); Ok(w.ExtractTo(p, null) == null, "nor a folder that doesn't exist");
            DoEvents(); Ok(Directory.GetFileSystemEntries(v17, "*", SearchOption.AllDirectories).Length == n, "and none of those wrote anything");
            Ok(Hash17(zip) == before && File.GetLastWriteTimeUtc(zip) == stamp, "the zip itself is never changed (read only: same bytes, same date)");
            // a .zip selected in a normal folder: Extract to... takes all of it
            p.Navigate(root); WaitFor(() => !p.Active.Model.Loading && p.Active.Model.Find("photos.zip") != null, 10000);
            p.List.SelectedItems.Clear(); p.List.SelectedItems.Add(p.Active.Model.Find("photos.zip"));
            var d4 = Sub("v17\\zip out4"); w.PickFolderHook = () => d4; w.ExtractTo(p, null);
            Ok(WaitFor(() => File.Exists(Path.Combine(d4, "a.txt")), 30000), "Extract to... on a selected zip in a folder");
            var cmds = w.PaletteCommands().Select(x => x.Title).ToList();
            Ok(cmds.Contains("Extract to...") && cmds.Contains("Extract all"), "Ctrl+K has Extract to... next to Extract all");
            Close(w);
        }

        // ---------------- your own tag names (settings.json only; tags.json keeps the colours)
        static void TagNames17()
        {
            var c = new Controller(false, new FakeFileOps());
            var f = Touch(Sub("v17\\names"), "plan.txt", 5);
            c.SetTag(new List<string> { f }, "red", true);
            var tagsFile = Path.Combine(Paths.Dir, "tags.json"); var tagsBefore = File.ReadAllText(tagsFile);
            Ok(c.RenameTag("red", "Urgent") == null && TagColors.Name("red") == "Urgent" && TagColors.ColourName("red") == "Red", "a colour tag can get your own name");
            Ok(TagColors.Normalize("urgent") == "red" && TagColors.Normalize("RED") == "red" && TagStore.TagOfQuery("tag:Urgent") == "red", "the new name and the colour both work (tag:urgent, tag:red)");
            Ok(File.ReadAllText(tagsFile) == tagsBefore, "renaming a tag doesn't touch tags.json (it's keyed by colour)");
            Ok(c.RenameTag("blue", "urgent") != null && c.RenameTag("blue", "Red") != null && c.RenameTag("blue", "  ") == null && TagColors.Name("blue") == "Blue", "another tag's name or colour is refused; an empty name puts the colour back");
            Ok(c.RenameTag("green", "a very long name for a tag that goes on") == null && TagColors.Name("green").Length <= 24, "names are kept short (24 characters)");
            c.RenameTag("green", "Green");
            Ok(!c.S.TagNames.ContainsKey("green") && TagColors.Name("green") == "Green", "the colour's own name removes the custom one");
            var loaded = FilesSettings.Load();
            Ok(loaded.TagNames.ContainsKey("red") && loaded.TagNames["red"] == "Urgent", "names are saved in settings.json");
            var m = new FolderModel(Path.GetDirectoryName(f), System.Windows.Threading.Dispatcher.CurrentDispatcher); m.Load(); WaitFor(() => !m.Loading, 10000);
            Ok(m.Find("plan.txt").TagText == "Urgent", "the Tags column shows the new name");
            c.Tags.Clear(new List<string> { f }); c.RenameTag("red", "Red");
        }

        // ---------------- the Tags column, sorting by tag, filtering by tag, the sidebar and palette
        static void TagColumn17()
        {
            var c = new Controller(false, new FakeFileOps());
            var dir = Sub("v17\\tagcol");
            var a = Touch(dir, "a.txt", 1); var b = Touch(dir, "b.txt", 1); var z = Touch(dir, "z.txt", 1); Touch(dir, "untagged.txt", 1);
            c.SetTag(new List<string> { z }, "red", true); c.SetTag(new List<string> { a }, "blue", true); c.SetTag(new List<string> { b }, "red", true); c.SetTag(new List<string> { b }, "green", true);
            c.RenameTag("red", "Urgent");
            Ok(Cols.All.Contains("tags") && Cols.Label("tags") == "Tags" && Cols.Clean(new[] { "size", "tags", "date" }).SequenceEqual(new[] { "tags", "date", "size" }), "Tags is a column (in the column chooser's list, in its place)");
            var w = TestWindow(c, dir, true); var p = w.Panes[0];
            Ok(!p.VisibleColumnKeys.Contains("tags"), "it's off by default");
            p.ToggleColumn("tags"); DoEvents();
            Ok(p.VisibleColumnKeys.Contains("tags") && w.WantedTags(), "the column chooser turns it on");
            Ok(c.S.ViewFor(dir) != null && c.S.ViewFor(dir).Columns.Contains("tags"), "and the folder remembers it");
            p.SetSort("tags", false); DoEvents();
            var order = p.Active.Model.View.Items.Select(e => e.Name).ToList();
            Ok(order.SequenceEqual(new[] { "z.txt", "b.txt", "a.txt", "untagged.txt" }), "sorting by tag: in colour order (red, then red + green, then blue), untagged last: " + string.Join(", ", order));
            Ok(p.Active.Model.Find("b.txt").TagText == "Urgent, Green", "the column lists the names: " + p.Active.Model.Find("b.txt").TagText);
            w.FilterByTag(p, "red"); Ok(WaitFor(() => p.Active.Model.View.Count == 2, 3000) && p.FilterBox.Text == "tag:red", "filter this folder by a tag (tag:red): 2 of 4");
            p.FilterBox.Text = "tag:urgent"; Ok(WaitFor(() => p.Active.Model.View.Count == 2, 3000), "the tag's own name filters too (tag:urgent)");
            p.FilterBox.Text = "";
            w.Side.Rebuild();
            Ok(HasText(w.Side, "TAGS") && HasText(w.Side, "Urgent") && HasText(w.Side, "Blue") && HasText(w.Side, "Green"), "the sidebar lists each tag in use by its name");
            var cmds = w.PaletteCommands().Select(x => x.Title).ToList();
            Ok(cmds.Contains("Rename tag Urgent...") && cmds.Contains("Filter this folder: tagged Urgent") && cmds.Contains("Show everything tagged Urgent") && cmds.Contains("Tags column"), "Ctrl+K: rename a tag, filter by a tag, the Tags column");
            p.ToggleColumn("tags"); Ok(!p.VisibleColumnKeys.Contains("tags"), "and off again");
            Close(w);
            c.Tags.Clear(new List<string> { a, b, z }); c.RenameTag("red", "Red");
        }

        // ---------------- compare: the filters
        static void CompareFilters17()
        {
            var t = DateTime.UtcNow;
            Func<string, string, CmpItem> it = (rel, st) => new CmpItem { Rel = rel, State = st, LSize = st == "right-only" ? -1 : 1, RSize = st == "left-only" ? -1 : 1, LTime = t, RTime = t };
            var items = new List<CmpItem> { it("s", "same"), it("d", "differ"), it("l", "left-newer"), it("r", "right-newer"), it("lo", "left-only"), it("ro", "right-only") };
            Func<string, string> pick = f => string.Join(",", items.Where(i => FolderCompare.Shows(i, f)).Select(i => i.Rel));
            Ok(pick("diff") == "d,l,r,lo,ro" && pick("left") == "lo" && pick("right") == "ro" && pick("changed") == "d,l,r" && pick("same") == "s" && pick("all") == "s,d,l,r,lo,ro", "filters: differences / only left / only right / changed / same / everything");
            var c = new Controller(false, new FakeFileOps());
            var L = Sub("v17\\cf\\L"); var R = Sub("v17\\cf\\R"); Touch(L, "x.txt", 3); Touch(R, "y.txt", 3);
            var cw = new CompareWindow(c, L, R, null) { Sync = true }; cw.Start();
            cw.SetFilter("left"); Ok(cw.Filter == "left", "the window switches filters");
            cw.SetFilter("nonsense"); Ok(cw.Filter == "diff", "an unknown filter falls back to differences");
            cw.Close();
        }

        // a made-up pair of folders: every kind of difference, folders flat (the fake bin takes flat folders)
        static void MirrorPair(string L, string R)
        {
            var old = DateTime.UtcNow.AddDays(-3); var mid = DateTime.UtcNow.AddDays(-2); var now = DateTime.UtcNow.AddHours(-1);
            Action<string, string, DateTime> put = (p, text, when) => { Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text); File.SetLastWriteTimeUtc(p, when); };
            put(Path.Combine(L, "same.txt"), "same", old); put(Path.Combine(R, "same.txt"), "same", old);
            put(Path.Combine(L, "new.txt"), "only left", now);
            put(Path.Combine(L, "newdir", "f1.txt"), "in a new folder", now);
            put(Path.Combine(L, "changed.txt"), "left is newer", now); put(Path.Combine(R, "changed.txt"), "right is older", old);
            put(Path.Combine(L, "olderleft.txt"), "left is older", old); put(Path.Combine(R, "olderleft.txt"), "right is newer", now);
            put(Path.Combine(R, "extra.txt"), "only right", mid);
            put(Path.Combine(R, "extradir", "x.txt"), "in an extra folder", mid);
            put(Path.Combine(L, "clash", "k.txt"), "a folder on the left", now); put(Path.Combine(R, "clash"), "a file on the right", mid);
        }
        static Dictionary<string, string> Tree17(string root)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) d[f.Substring(root.Length + 1)] = File.ReadAllText(f) + "|" + File.GetLastWriteTimeUtc(f).Ticks;
            foreach (var x in Directory.GetDirectories(root, "*", SearchOption.AllDirectories)) d[x.Substring(root.Length + 1) + "\\"] = "dir";
            return d;
        }
        static bool SameTree(Dictionary<string, string> a, Dictionary<string, string> b) { return a.Count == b.Count && a.All(kv => b.ContainsKey(kv.Key) && b[kv.Key] == kv.Value); }

        // ---------------- mirror: plan, summary, Recycle Bin only, copies, Undo
        static void Mirror17()
        {
            var L = Sub("v17\\mirror\\L"); var R = Sub("v17\\mirror\\R"); MirrorPair(L, R);
            var res = FolderCompare.Run(L, R, true, false, CancellationToken.None, null);
            var plan = FolderCompare.Mirror(res.Items, true);
            Func<List<CmpItem>, string> names = l => string.Join(",", l.Select(i => i.Rel).OrderBy(x => x));
            Ok(names(plan.Copy) == "new.txt,newdir" && names(plan.Replace) == "changed.txt,clash,olderleft.txt" && names(plan.Remove) == "extra.txt,extradir", "mirror to the right: copy the new, replace the changed (newer either way, a file where a folder is), remove the extras - " + names(plan.Copy) + " / " + names(plan.Replace) + " / " + names(plan.Remove));
            Ok(!plan.Copy.Concat(plan.Replace).Concat(plan.Remove).Any(i => i.Rel.StartsWith("clash\\") || i.Rel.StartsWith("newdir\\") || i.Rel.StartsWith("extradir\\")), "what's inside a folder that's copied / replaced / removed whole isn't done twice");
            var back = FolderCompare.Mirror(res.Items, false);
            Ok(names(back.Copy) == "extra.txt,extradir" && names(back.Remove) == "new.txt,newdir" && back.Replace.Count == 3, "mirror to the left is the other way round");
            var lines = FolderCompare.MirrorLines(plan);
            Ok(lines.Any(x => x.StartsWith("Copy 2 new items")) && lines.Any(x => x.Contains("Recycle Bin first") && x.Contains("1 of them are newer there")) && lines.Any(x => x.StartsWith("Move 2 items") && x.Contains("Recycle Bin")), "the summary says what's copied, replaced (and that one is newer there) and moved to the Recycle Bin: " + string.Join(" | ", lines));

            var bin = new FakeRecycleBin { Root = Path.Combine(Dir, "v17", "bin1", "$Recycle.Bin", "S-1-5-21-test") }; var trash = new FakeTrash(bin);
            var c = new Controller(false, null) { Bin = bin, Trash = trash };   // copies: the real IFileOperation in the test folder; removals: the fake bin
            c.TidyLogs = new TidyHistory();
            var leftBefore = Tree17(L); var rightBefore = Tree17(R);
            var cw = new CompareWindow(c, L, R, null) { Sync = true }; cw.Start();
            TidyConfirm seen = null; cw.Confirm = d => { seen = d; return false; };
            cw.MirrorAsk(true);
            Ok(seen != null && seen.Lines.Any(x => x.Contains("Recycle Bin")) && SameTree(Tree17(R), rightBefore) && bin.Items.Count == 0, "Mirror shows the summary first; No changes nothing");
            cw.Confirm = d => true; cw.MirrorAsk(true);
            Ok(WaitFor(() => cw.LastMirror != null && !cw.MirrorBusy, 30000), "the mirror ran (recycle, then copy)");
            Ok(File.ReadAllText(Path.Combine(R, "new.txt")) == "only left" && File.ReadAllText(Path.Combine(R, "newdir", "f1.txt")) == "in a new folder", "new items are copied in");
            Ok(File.ReadAllText(Path.Combine(R, "changed.txt")) == "left is newer" && File.ReadAllText(Path.Combine(R, "olderleft.txt")) == "left is older" && File.ReadAllText(Path.Combine(R, "clash", "k.txt")) == "a folder on the left", "changed files are replaced (even the one that was newer on the right - you were told), the clash too");
            Ok(!File.Exists(Path.Combine(R, "extra.txt")) && !Directory.Exists(Path.Combine(R, "extradir")), "the extras are gone from the right");
            var inBin = bin.Items.Select(e => e.Name).OrderBy(x => x).ToList();
            Ok(string.Join(",", inBin) == "changed.txt,clash,extra.txt,extradir,olderleft.txt" && trash.PermanentDeletes == 0, "...into the (fake) Recycle Bin, old copies included - nothing deleted for good: " + string.Join(",", inBin));
            Ok(SameTree(Tree17(L), leftBefore), "the left side isn't touched");
            var again = FolderCompare.Run(L, R, true, false, CancellationToken.None, null);
            Ok(FolderCompare.Mirror(again.Items, true).Count == 0 && again.Items.All(i => i.State == "same"), "compared again: both sides match");
            Ok(c.TidyLogs.Items.Count == 1 && c.TidyLogs.Items[0].Copied.Count == 5 && c.TidyLogs.Items[0].Recycled.Count == 5 && c.TidyLogs.Items[0].Title.StartsWith("Mirrored"), "it's logged (with Tidy up's history): 5 copies, 5 recycled");
            Ok(c.TidyLogs.Items[0].Text().Contains("Copied 5 items") && c.TidyLogs.Items[0].Text().Contains("Recycle Bin"), "result: " + c.TidyLogs.Items[0].Text());
            // Undo: the copies go to the Recycle Bin, what was recycled comes back
            var u = cw.UndoMirror();
            Ok(u != null && u.Uncopied == 5 && u.Restored == 5 && u.Problems.Count == 0, "Undo: 5 copies to the Recycle Bin, 5 items restored - " + (u == null ? "null" : u.Text()));
            var rightAfter = Tree17(R);
            Ok(rightAfter.Keys.OrderBy(x => x).SequenceEqual(rightBefore.Keys.OrderBy(x => x)) && rightBefore.Where(kv => kv.Value != "dir").All(kv => rightAfter[kv.Key].Split('|')[0] == kv.Value.Split('|')[0]), "the right side is as it was (same names, same contents)");
            Ok(trash.PermanentDeletes == 0 && bin.Items.Count == 5 && bin.Items.All(e => new[] { "new.txt", "newdir", "changed.txt", "olderleft.txt", "clash" }.Contains(e.Name)), "the undone copies sit in the Recycle Bin - still nothing deleted for good");
            Ok(cw.LastMirror.Undone && cw.UndoMirror() == null, "a mirror can't be undone twice");
            cw.Close();
        }

        // ---------------- mirror: what can't go to the Recycle Bin is skipped (and so is its replacement) - never deleted instead
        static void MirrorRefused17()
        {
            var L = Sub("v17\\mirror2\\L"); var R = Sub("v17\\mirror2\\R"); MirrorPair(L, R);
            var bin = new FakeRecycleBin { Root = Path.Combine(Dir, "v17", "bin2", "$Recycle.Bin", "S-1-5-21-test") };
            var trash = new FakeTrash(bin) { Refuse = p => p.EndsWith("extra.txt") || p.EndsWith("changed.txt") ? "on a network folder (no Recycle Bin there)" : null };
            var c = new Controller(false, null) { Bin = bin, Trash = trash }; c.TidyLogs = new TidyHistory();
            var cw = new CompareWindow(c, L, R, null) { Sync = true, Confirm = d => true }; cw.Start();
            cw.MirrorAsk(true);
            Ok(WaitFor(() => cw.LastMirror != null && !cw.MirrorBusy, 30000), "a mirror with refusals still finishes");
            Ok(File.ReadAllText(Path.Combine(R, "extra.txt")) == "only right" && File.ReadAllText(Path.Combine(R, "changed.txt")) == "right is older", "an extra the Recycle Bin can't take stays; a file whose old copy can't go there isn't replaced");
            Ok(cw.LastMirror.Skipped.Count(s => s.Contains("nothing was deleted")) == 2 && trash.PermanentDeletes == 0, "both are listed as skipped - nothing was deleted for good: " + string.Join(" | ", cw.LastMirror.Skipped));
            Ok(File.ReadAllText(Path.Combine(R, "new.txt")) == "only left" && !File.Exists(Path.Combine(R, "extradir", "x.txt")), "the rest of the mirror happened");
            cw.Close();
            // an old history file (1.6, no "Copied") still loads; Undo without a trash layer never removes a copy
            var f = Path.Combine(Sub("v17\\hist"), "tidy-history.json");
            File.WriteAllText(f, "{\"Items\":[{\"Id\":\"a\",\"Title\":\"Sorted Downloads\",\"Moves\":[],\"Recycled\":[],\"MadeFolders\":[],\"Skipped\":[]}]}");
            var h = JsonFile.Read<TidyHistory>(f);
            Ok(h != null && h.Items.Count == 1 && h.Items[0].Copied != null && h.Items[0].Copied.Count == 0, "a 1.6 tidy history loads (no copies listed)");
            var keep = Touch(Sub("v17\\hist2"), "copy.txt", 4);
            var log = new TidyLog(); log.Copied.Add(new TidyCopy { Path = keep });
            var u = Tidy.Undo(log, bin, null);
            Ok(File.Exists(keep) && u.Uncopied == 0 && u.Problems.Count == 1, "undo without the Recycle Bin layer leaves a copy where it is (and says so)");
        }

        // ---------------- network locations: the path rules (nothing is looked up)
        static void Network17()
        {
            NetLocations.IsNetworkDrive = d => d.StartsWith("Y", StringComparison.OrdinalIgnoreCase);   // made up: Y: is "mapped"
            Ok(NetLocations.Check(@"\\nas-test\photos") == null && NetLocations.Check(@"\\nas-test\photos\2026\June") == null && NetLocations.Check(@"\\nas-test\c$") == null, "\\\\server\\share (and folders in it, admin shares) are fine");
            Ok(NetLocations.Check(@"\\nas-test").Contains("share name"), "a server without a share asks for the share (nothing is browsed for)");
            Ok(NetLocations.Check("ftp://files.example.test").Contains("FTP") && NetLocations.Check("sftp://files.example.test/home").Contains("SFTP") && NetLocations.Check("ftps://x.example.test").Contains("FTP"), "FTP / SFTP are refused with the reason");
            Ok(NetLocations.Check("https://dav.example.test").Contains("WebDAV"), "web addresses (WebDAV) too");
            Ok(NetLocations.Check(@"\\someone@nas-test\photos").Contains("user name"), "no user names in the path - Windows asks");
            Ok(NetLocations.Check(@"\\?\C:\x") != null && NetLocations.Check(@"\\.\pipe\x") != null, "device paths are refused");
            Ok(NetLocations.Check(@"C:\folder") != null && NetLocations.Check("") != null && NetLocations.Check(@"\\nas-test\pho*tos") != null && NetLocations.Check(@"\\nas-test\a\b:c") != null, "a local folder, nothing, or bad characters are refused");
            Ok(NetLocations.Check("Y:") == null && NetLocations.Check(@"y:\") == null && NetLocations.Check("X:").Contains("isn't a network drive") && NetLocations.Check("X:", false) == null, "a mapped drive is fine; a local drive isn't (only checked when you add it)");
            Ok(NetLocations.Normalize("smb://nas-test/photos/") == @"\\nas-test\photos" && NetLocations.Normalize("//nas-test/photos") == @"\\nas-test\photos" && NetLocations.Normalize(" \"\\\\nas-test\\photos\\\" ") == @"\\nas-test\photos" && NetLocations.Normalize("y:") == @"Y:\", "smb:// and // addresses, quotes and trailing slashes are tidied");
            Ok(NetLocations.DefaultName(@"\\nas-test\photos") == "photos on nas-test" && NetLocations.DefaultName(@"\\nas-test\photos\2026") == "2026 on nas-test" && NetLocations.DefaultName("Y:") == "Y:", "default names: \"photos on nas-test\", \"Y:\"");
            Ok(NetLocations.Connect(IntPtr.Zero, @"\\nas-test\photos") != null && !NetLocations.MapDriveDialog(IntPtr.Zero), "test mode: Windows' connect prompt and Map Network Drive are never opened");
            // the controller: add / rename / remove, kept in settings.json
            var c = new Controller(false, new FakeFileOps());
            c.S.NetPlaces.Clear();
            int fired = 0; c.NetPlacesChanged += () => fired++;
            Ok(c.AddNetPlace(@"\\nas-test\photos", null) == null && c.S.NetPlaces.Count == 1 && c.S.NetPlaces[0].Name == "photos on nas-test" && fired == 1, "added with a default name");
            Ok(c.AddNetPlace(@"\\NAS-TEST\photos\", "again") != null && c.S.NetPlaces.Count == 1, "the same share twice is refused");
            Ok(c.AddNetPlace("ftp://files.example.test", null) != null && c.S.NetPlaces.Count == 1, "FTP is refused here too");
            Ok(c.AddNetPlace("smb://nas-test/media", "Media") == null && c.S.NetPlaces[1].Path == @"\\nas-test\media" && c.S.NetPlaces[1].Name == "Media", "an smb:// address is kept as \\\\server\\share");
            Ok(c.RenameNetPlace(@"\\nas-test\photos", "Photos") && c.S.NetPlaces[0].Name == "Photos", "renamed");
            var loaded = FilesSettings.Load();
            Ok(loaded.NetPlaces.Count == 2 && loaded.NetPlaces.Any(n => n.Path == @"\\nas-test\media"), "saved in settings.json");
            var json = File.ReadAllText(Path.Combine(Paths.Dir, "settings.json"));
            Ok(!System.Text.RegularExpressions.Regex.IsMatch(json, "\"(User|Password|Credential)[A-Za-z]*\"\\s*:",System.Text.RegularExpressions.RegexOptions.IgnoreCase), "settings.json holds paths and names only - no user name or password field");
            var status = c.StatusJson();
            Ok(status.IndexOf("nas-test", StringComparison.OrdinalIgnoreCase) < 0, "status.json never names a network location");
            // the sidebar's list (made-up places; nothing is looked at)
            var l = new List<Place> { new Place { Name = "C:", Path = @"C:\", Group = "drives" }, new Place { Name = "media", Path = @"\\nas-test\media", Group = "network" }, new Place { Name = "Home", Group = "home" }, new Place { Name = "Z:", Path = @"Z:\", Group = "network" }, new Place { Name = "D:", Path = @"D:\", Group = "drives" } };
            Places.AddSaved(l);
            Ok(l.Count(x => x.Saved) == 1 && l.Single(x => x.Saved).Name == "Photos" && l.Count(x => x.Path == @"\\nas-test\media") == 1, "saved locations join the list; one Windows already shows isn't listed twice");
            var o = Places.Ordered(l).Select(x => x.Name).ToList();
            Ok(o.SequenceEqual(new[] { "Home", "C:", "D:", "media", "Z:", "Photos" }), "the sidebar's order keeps network places together after the drives: " + string.Join(", ", o));
            Ok(c.RemoveNetPlace(@"\\nas-test\media") && c.S.NetPlaces.Count == 1 && !c.RemoveNetPlace(@"\\nas-test\media"), "removed from the sidebar (once)");
            c.S.NetPlaces.Clear(); c.S.Save();
        }

        // ---------------- network locations: the dialog, the sidebar section and the palette
        static void NetworkUi17()
        {
            var c = new Controller(false, new FakeFileOps()); c.S.NetPlaces.Clear();
            var w = TestWindow(c, Sub("v17\\netui"), true);
            Ok(HasText(w.Side, "NETWORK"), "the sidebar always has NETWORK (with + to add one)");
            var d = w.AddNetworkLocation();
            Ok(d != null && !d.IsVisible, "Add a network location: the dialog (never shown in tests)");
            d.PathBox.Text = "sftp://files.example.test";
            Ok(!d.TryAdd() && d.Error.Contains("SFTP") && c.S.NetPlaces.Count == 0, "the dialog refuses SFTP and says why");
            d.PathBox.Text = @"\\nas-test\projects"; d.NameBox.Text = "Projects";
            Ok(d.TryAdd() && d.Added == @"\\nas-test\projects" && c.S.NetPlaces.Count == 1, "a share is added");
            DoEvents(); w.Side.Rebuild();
            Ok(HasText(w.Side, "Projects"), "and shows in the sidebar under NETWORK (its path isn't looked at)");
            var cmds = w.PaletteCommands();
            Ok(cmds.Any(x => x.Title == "Add a network location...") && cmds.Any(x => x.Title == "Map network drive (Windows)...") && cmds.Any(x => x.Title == "Projects" && x.Group == "Go to"), "Ctrl+K: add a location, map a drive, go to Projects");
            d.Close(); Close(w);
            c.S.NetPlaces.Clear(); c.S.Save();
        }

        // ---------------- settings from 1.6 load with the new defaults; broken entries are dropped
        static void OldSettings17()
        {
            var f = Path.Combine(Sub("v17\\old"), "settings.json");
            File.WriteAllText(f, "{\"ShowHidden\":true,\"TidyMode\":\"month\"}");
            var s = JsonFile.Read<FilesSettings>(f); s.Fix();
            Ok(s.ShowHidden && s.TidyMode == "month" && s.TagNames != null && s.TagNames.Count == 0 && s.NetPlaces != null && s.NetPlaces.Count == 0, "a 1.6 settings.json loads: no tag names, no network locations");
            File.WriteAllText(f, "{\"TagNames\":{\"red\":\"Urgent\",\"pink\":\"x\",\"blue\":\"  \"},\"NetPlaces\":[{\"Name\":\"ok\",\"Path\":\"\\\\\\\\nas-test\\\\share\"},{\"Name\":\"bad\",\"Path\":\"ftp://x.example.test\"},{\"Name\":\"drive\",\"Path\":\"Q:\\\\\"},null]}");
            s = JsonFile.Read<FilesSettings>(f); s.Fix();
            Ok(s.TagNames.Count == 1 && s.TagNames["red"] == "Urgent", "unknown colours and empty names are dropped");
            Ok(s.NetPlaces.Count == 2 && s.NetPlaces.Any(n => n.Name == "ok") && s.NetPlaces.Any(n => n.Name == "drive"), "an FTP entry is dropped; a mapped drive stays even when it isn't connected (drives aren't looked at when loading)");
        }
    }
}
