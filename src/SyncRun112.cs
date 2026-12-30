// Hallow Files 1.12 - two-way sync: doing what the plan says, one file at a time, so stopping (or a power cut) anywhere leaves both
// sides usable. A file is copied to a temporary name next to where it goes, checked, and only then renamed into place; what it replaces
// goes to the Recycle Bin first. Everything is looked at once more just before it's touched: changed since the list was shown = left alone.
// Deletions go to the Recycle Bin, and only while the other side is still there and really hasn't got the file. A side without a
// Recycle Bin (a NAS, a USB stick) keeps old copies in its ".hallow-sync-old" folder instead - nothing is ever deleted for good.
// Undo (like Mirror's, also in Tidy up's history): the copies go to the bin, the old ones come back, and what's remembered goes back too.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace HallowFiles
{
    // the Recycle Bin, or - for a side that has none - its own ".hallow-sync-old" folder
    public class SyncTrash : ITidyTrash
    {
        readonly ITidyTrash bin; readonly Dictionary<string, string> aside = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // root -> its folder for this run
        public string LastMovedTo;   // where the last item went when it didn't go to the bin
        public SyncTrash(ITidyTrash bin, string left, string right)
        {
            this.bin = bin; var stamp = DateTime.Now.ToString("yyyy-MM-dd HHmmss") + " " + Guid.NewGuid().ToString("N").Substring(0, 4);
            foreach (var r in new[] { left, right }) if (NoBin(bin, r) != null) aside[r.TrimEnd('\\')] = SyncDisk.Join(r, SyncDisk.AsideName + "\\" + stamp);
        }
        // null = that side has a Recycle Bin, else why not
        public static string NoBin(ITidyTrash bin, string root) { return bin.WhyNot(root.TrimEnd('\\') + "\\x", false, 0); }
        string RootOf(string path) { return aside.Keys.FirstOrDefault(r => Tidy.Under(path, r)); }
        public string WhyNot(string path, bool isDir, long size) { return RootOf(path) != null ? null : bin.WhyNot(path, isDir, size); }
        public string Recycle(string path, bool isDir)
        {
            LastMovedTo = null; var root = RootOf(path); if (root == null) return bin.Recycle(path, isDir);
            var to = aside[root] + "\\" + path.Substring(root.Length + 1); var why = SyncDisk.MakeDir(to.Substring(0, to.LastIndexOf('\\')), null) ?? SyncDisk.Move(path, to);
            if (why == null) LastMovedTo = to; return why;
        }
    }

    public class SyncResult { public TidyLog Log; public bool Stopped; public string Error; public int Copied, Deleted, Other, Left; public long Bytes; }

    public static class SyncRun
    {
        class LostSide : Exception { public LostSide(string m) : base(m) { } }
        const string Lost = " can't be reached any more. The sync stopped there; what was done so far is fine, and nothing is taken for deleted.";

        // trash = the app's Recycle Bin layer. progress(done, bytes, name). state = null for a pair that isn't saved
        public static SyncResult Go(SyncPlan plan, ITidyTrash realTrash, IRecycleBin bin, CancellationToken stop, Action<int, long, string> progress)
        {
            var res = new SyncResult(); var st = plan.State; string left = plan.Left, right = plan.Right;
            var log = res.Log = new TidyLog { Id = Guid.NewGuid().ToString("N").Substring(0, 12), WhenUtc = AutoClean.Stamp(DateTime.UtcNow), Title = "Synced " + Places.Pretty(left) + " and " + Places.Pretty(right), Folder = left, SyncLeft = left, SyncRight = right, Removed = new List<string>(), Recased = new List<TidyMove>() };
            if (plan.Blocked != null || plan.Cancelled) { res.Error = plan.Blocked ?? "The folders weren't compared to the end."; return res; }
            var work = plan.Chosen.ToList(); long all = 0; StreamWriter undo = null; bool opened = false;
            try
            {
                foreach (var toRight in new[] { true, false })
                {
                    long need = plan.Bytes(toRight), free = need == 0 ? -1 : SyncDisk.Free(toRight ? right : left);
                    if (free >= 0 && need > free) { res.Error = "Not enough room on the " + (toRight ? "right" : "left") + ": " + Fmt.Size(need) + " needed, " + Fmt.Size(free) + " free. Nothing was changed."; return res; }
                }
                Alive(plan);
                var trash = new SyncTrash(realTrash, left, right);
                foreach (var s in new[] { plan.L, plan.R }) foreach (var t in s.Leftovers) if (DateTime.UtcNow.ToFileTimeUtc() - t.Created > 864000000000L) SyncDisk.DeleteTemp(SyncDisk.Join(s.Root, t.Rel));   // a day old: another PC may be busy with a new one
                if (st != null)
                {
                    log.SyncState = st.File; Note(plan); st.Open(left, right, plan.L.Volume ?? "", plan.R.Volume ?? ""); opened = true;
                    undo = new StreamWriter(st.File + ".undo", false, new UTF8Encoding(false)) { AutoFlush = true }; undo.Write(log.Id + "\n");
                }
                int n = 0;
                // copies first, then deletions, then folders (deepest first) and names: whatever is stopped in between, a file is never on neither side
                foreach (var i in work.OrderBy(x => x.Copies ? 0 : x.Kind == "mkdir" ? 1 : x.Deletes ? 2 : x.Kind == "rmdir" ? 3 : 4).ThenBy(x => x.Kind == "rmdir" || x.Kind == "recase" ? -x.Rel.Length : 0).ToList())
                {
                    if (stop.IsCancellationRequested) { res.Stopped = true; break; }
                    if (progress != null) progress(n, all, i.Rel);
                    SyncEntry old = null; if (st != null) { st.Items.TryGetValue(i.Rel, out old); undo.Write((old == null ? "X\t" + SyncState.Esc(i.Rel) + "\t." : SyncState.Line(old)) + "\n"); }
                    string why; long before = all;
                    try { why = i.Copies ? CopyOne(plan, i, st, trash, bin, log, stop, b => { all = before + b; if (progress != null) progress(n, all, i.Rel); }) : i.Deletes ? DeleteOne(plan, i, st, trash, log) : FolderOne(plan, i, st, log); }
                    catch (LostSide) { throw; }
                    catch (Exception e) { why = e.Message; }
                    if (why == "stopped") { res.Stopped = true; all = before; break; }
                    if (why != null) { all = before; res.Left++; log.Skipped.Add(i.Rel + " - " + why); Alive(plan); }
                    else if (i.Copies) { all = before + i.From.Size; res.Copied++; } else if (i.Deletes) res.Deleted++; else if (why == null) res.Other++;
                    n++;
                }
            }
            catch (LostSide e) { res.Error = e.Message; }
            catch (Exception e) { res.Error = "The sync stopped: " + e.Message; }
            finally
            {
                if (undo != null) undo.Dispose();
                if (opened) try { st.Close(res.Error == null && !res.Stopped, DateTime.UtcNow); } catch (Exception e) { log.Skipped.Add("What to remember couldn't be written: " + e.Message + " - the next sync asks instead of deleting"); }
            }
            res.Bytes = all; log.Summary = Text(res); return res;
        }
        static void Note(SyncPlan p) { foreach (var g in p.Gone) p.State.Items.Remove(g); foreach (var e in p.Same) { p.State.Items.Remove(e.Rel); p.State.Items[e.Rel] = e; } }
        // both sides already match: that's worth remembering too (no file is touched). null = done
        public static string Remember(SyncPlan p)
        {
            if (p.State == null || p.Blocked != null || p.Cancelled || p.Items.Count > 0) return "nothing to remember";
            try { Note(p); p.State.LeftRoot = p.Left; p.State.RightRoot = p.Right; p.State.LeftVolume = p.L.Volume ?? ""; p.State.RightVolume = p.R.Volume ?? ""; p.State.Close(true, DateTime.UtcNow); return null; }
            catch (Exception e) { return e.Message; }
        }
        public static string Text(SyncResult r)
        {
            var p = new List<string>(); if (r.Copied > 0) p.Add("Copied " + Fmt.Count(r.Copied, "file") + " (" + Fmt.Size(r.Bytes) + ")"); if (r.Deleted > 0) p.Add("deleted " + Fmt.Count(r.Deleted, "file"));
            if (r.Other > 0) p.Add("followed " + Fmt.Count(r.Other, "folder or name change", "folder and name changes")); if (p.Count == 0) p.Add("Nothing was changed"); return string.Join("  \u00b7  ", p);
        }

        // both sides there, and still the same drives?
        static void Alive(SyncPlan p)
        {
            foreach (var s in new[] { p.L, p.R }) { var f = SyncDisk.Stat(s.Root); if (f == null || !f.Dir || SyncDisk.Volume(s.Root) != s.Volume) throw new LostSide("The " + (s == p.L ? "left" : "right") + " folder" + Lost); }
        }
        // still what the list showed? (null shown = nothing was there)
        static bool AsShown(string path, SyncFile shown)
        {
            bool gone; var now = SyncDisk.Stat(path, out gone); if (shown == null) return now == null && gone;
            return now != null && now.Dir == shown.Dir && (now.Dir || (now.Size == shown.Size && now.Time == shown.Time));
        }
        // retires a file: to the Recycle Bin, or aside where there is none. null = done
        static string Retire(string path, long size, SyncTrash trash, TidyLog log)
        {
            var why = trash.WhyNot(path, false, size) ?? trash.Recycle(path, false); if (why != null) return why;
            if (trash.LastMovedTo != null) log.Moves.Add(new TidyMove { From = path, To = trash.LastMovedTo });
            else log.Recycled.Add(new TidyRecycled { Path = path, Size = size, WhenUtc = AutoClean.Stamp(DateTime.UtcNow) });
            return null;
        }

        static string CopyOne(SyncPlan p, SyncItem i, SyncState st, SyncTrash trash, IRecycleBin bin, TidyLog log, CancellationToken stop, Action<long> bytes)
        {
            bool right = i.Go > 0; var from = SyncDisk.Join(right ? p.Left : p.Right, i.From.Rel); var root = right ? p.Right : p.Left;
            var to = SyncDisk.Join(root, i.To != null ? i.To.Rel : i.From.Rel); var dir = to.Substring(0, to.LastIndexOf('\\'));
            if (!AsShown(from, i.From) || !AsShown(to, i.To)) return "it changed since the list was made - not copied";
            var made = new List<string>(); var why = SyncDisk.MakeDir(dir, made); log.MadeFolders.AddRange(made); if (why != null) return why;
            var tmp = dir + "\\" + SyncDisk.TempName(); bool kept = false; SyncEntry old = null; if (st != null) st.Items.TryGetValue(i.Rel, out old);
            try
            {
                why = SyncDisk.Copy(from, tmp, stop, bytes); if (why != null) return why;
                var t = SyncDisk.Stat(tmp); if (t == null || t.Size != i.From.Size) return "the copy didn't come out whole";
                if (!AsShown(from, i.From)) return "it changed while it was being copied - not copied";
                if (!AsShown(to, i.To)) return "the other side changed in the meantime - not replaced";
                if (st != null && i.To != null) st.Begin(i.Rel);   // from here until it's done this file counts as unknown
                if (i.To != null)
                {
                    why = Retire(to, i.To.Size, trash, log);
                    if (why != null) { if (st != null && AsShown(to, i.To)) PutBack(st, old); return "the older copy can't go away (" + why + ") - not replaced"; }
                }
                why = SyncDisk.Move(tmp, to);
                if (why != null)
                {
                    // the old copy comes back; if even that fails the new one stays under its temporary name - nothing is lost
                    if (i.To != null && !Back(to, trash, bin, log)) { kept = true; return why + " - the old copy is in the " + (trash.LastMovedTo != null ? SyncDisk.AsideName + " folder" : "Recycle Bin") + ", the new one is " + tmp; }
                    if (st != null && i.To != null && AsShown(to, i.To)) PutBack(st, old);
                    return why;
                }
                var now = SyncDisk.Stat(to); log.Copied.Add(new TidyCopy { Path = to, Size = now == null ? -1 : now.Size, Time = now == null ? 0 : now.Time });
                if (now == null || now.Size != i.From.Size) return "it isn't there after copying";
                if (st != null) st.Put(right ? SyncPlanner.Entry(i.From, Named(now, (i.To ?? i.From).Rel)) : SyncPlanner.Entry(Named(now, (i.To ?? i.From).Rel), i.From));
                return null;
            }
            finally { if (!kept) SyncDisk.DeleteTemp(tmp); }
        }
        static SyncFile Named(SyncFile f, string rel) { f.Rel = rel; return f; }
        // the item wasn't touched after all: what was remembered about it before is still true
        static void PutBack(SyncState st, SyncEntry old) { if (old != null) st.Put(old); }
        static bool Back(string to, SyncTrash trash, IRecycleBin bin, TidyLog log)
        {
            if (trash.LastMovedTo != null) { if (SyncDisk.Move(trash.LastMovedTo, to) != null) return false; log.Moves.RemoveAt(log.Moves.Count - 1); return true; }
            var rec = log.Recycled[log.Recycled.Count - 1];
            try { var hit = Tidy.FindInBin(bin.List(), rec, null); if (hit == null || bin.Restore(new List<FileEntry> { hit }, null) != null) return false; } catch { return false; }
            log.Recycled.RemoveAt(log.Recycled.Count - 1); return true;
        }

        static string DeleteOne(SyncPlan p, SyncItem i, SyncState st, SyncTrash trash, TidyLog log)
        {
            bool right = i.Go > 0; var here = right ? p.Right : p.Left; var other = right ? p.Left : p.Right; var path = SyncDisk.Join(here, i.To.Rel);
            Alive(p);   // the other side has to be there to say the file isn't
            if (!AsShown(path, i.To)) return "it changed since the list was made - not deleted";
            bool gone; if (SyncDisk.Stat(SyncDisk.Join(other, i.To.Rel), out gone) != null) return "it's back on the other side - not deleted";
            if (!gone) return "the other side couldn't be checked - not deleted";
            var why = Retire(path, i.To.Size, trash, log); if (why != null) return why + " - not deleted";
            if (st != null) st.Drop(i.Rel); return null;
        }

        static string FolderOne(SyncPlan p, SyncItem i, SyncState st, TidyLog log)
        {
            bool right = i.Go > 0; var here = right ? p.Right : p.Left; var other = right ? p.Left : p.Right; string why;
            if (i.Kind == "mkdir")
            {
                var made = new List<string>(); why = SyncDisk.MakeDir(SyncDisk.Join(here, i.From.Rel), made); log.MadeFolders.AddRange(made);
                if (why == null && st != null) st.Put(SyncPlanner.Entry(i.From, i.From)); return why;
            }
            if (i.Kind == "rmdir")
            {
                Alive(p); bool gone; if (SyncDisk.Stat(SyncDisk.Join(other, i.To.Rel), out gone) != null || !gone) return "it's back on the other side - not removed";
                var path = SyncDisk.Join(here, i.To.Rel); why = SyncDisk.RemoveEmptyDir(path); if (why != null) return "it isn't empty - not removed";   // only ever an empty folder
                log.Removed.Add(path); if (st != null) st.Drop(i.Rel); return null;
            }
            // capital letters in a name
            var a = SyncDisk.Join(here, i.To.Rel); var par = SyncDisk.Parent(i.To.Rel); var newRel = (par.Length == 0 ? "" : par + "\\") + i.From.Name; var b = SyncDisk.Join(here, newRel);
            if (!AsShown(a, i.To)) return "it changed since the list was made - not renamed";
            why = SyncDisk.Move(a, b); if (why != null) return why;
            log.Recased.Add(new TidyMove { From = a, To = b });
            var there = Named(SyncDisk.Stat(b) ?? i.To, newRel); if (st != null) st.Put(right ? SyncPlanner.Entry(i.From, there) : SyncPlanner.Entry(there, i.From));
            return null;
        }

        // ---------------------------------------------------------------- Undo
        public static TidyUndoResult Undo(TidyLog log, IRecycleBin bin, System.Windows.Window owner, ITidyTrash realTrash)
        {
            var early = new TidyUndoResult(); if (log == null || log.Undone) return early;
            foreach (var r in new[] { log.SyncLeft, log.SyncRight }) if (SyncDisk.Stat(r) == null) { early.Problems.Add(r + " can't be reached - connect it and undo again"); return early; }
            foreach (var m in Enumerable.Reverse(log.Recased ?? new List<TidyMove>())) { var why = SyncDisk.Stat(m.To) == null ? "it isn't there any more" : SyncDisk.Move(m.To, m.From); if (why != null) early.Problems.Add(Path.GetFileName(m.To) + " - " + why); }
            foreach (var d in Enumerable.Reverse(log.Removed ?? new List<string>())) { var why = SyncDisk.MakeDir(d, null); if (why != null) early.Problems.Add(d + " - " + why); }
            // a copy that was changed since stays, and so does what it replaced
            var stays = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in log.Copied) { var f = SyncDisk.Stat(c.Path); if (f != null && (f.Size != c.Size || !SyncPlanner.Alike(f.Size, f.Time, c.Size, c.Time))) { stays.Add(c.Path); early.Problems.Add(Path.GetFileName(c.Path) + " - changed since the sync, left as it is"); } }
            // 1.13: and so does one whose old copy was cleaned up: taking it away would leave nothing in its place
            foreach (var m in log.Moves) if (!stays.Contains(m.From) && SyncDisk.Stat(m.To) == null && SyncDisk.Stat(m.From) != null) { stays.Add(m.From); early.Problems.Add(Path.GetFileName(m.From) + " - its old copy was deleted, left as it is"); }
            var sub = new TidyLog { Id = log.Id, WhenUtc = log.WhenUtc, Folder = log.Folder, MadeFolders = log.MadeFolders, Copied = log.Copied.Where(c => !stays.Contains(c.Path)).ToList(), Recycled = log.Recycled.Where(c => !stays.Contains(c.Path)).ToList(), Moves = log.Moves.Where(m => !stays.Contains(m.From)).ToList() };
            var res = Tidy.Undo(sub, bin, owner, new SyncTrash(realTrash, log.SyncLeft, log.SyncRight));
            res.Problems.InsertRange(0, early.Problems); log.Undone = true;
            foreach (var d in log.Moves.Select(m => m.To.Substring(0, m.To.LastIndexOf('\\'))).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Length))
                for (var x = d; x.IndexOf(SyncDisk.AsideName, StringComparison.OrdinalIgnoreCase) >= 0 && SyncDisk.RemoveEmptyDir(x) == null; x = x.Substring(0, x.LastIndexOf('\\'))) { }
            try { Remembered(log); } catch (Exception e) { res.Problems.Add("what was remembered: " + e.Message); }
            return res;
        }
        // what was remembered goes back too - for the files that really look like they did then; the others count as unknown (never deleted)
        static void Remembered(TidyLog log)
        {
            if (log.SyncState == null || !File.Exists(log.SyncState)) return;
            var st = SyncState.Load(Path.GetFileNameWithoutExtension(log.SyncState)); if (st.Damaged || st.Missing) return;
            var before = new Dictionary<string, SyncEntry>(StringComparer.OrdinalIgnoreCase); var uf = log.SyncState + ".undo";
            var lines = File.Exists(uf) ? File.ReadAllText(uf, Encoding.UTF8).Split('\n') : new string[0];
            if (lines.Length > 0 && lines[0] == log.Id) foreach (var l in lines.Skip(1)) { var e = SyncState.Read(l.Split('\t')); if (e != null) before[e.Rel] = e; }
            Func<string, string> rel = path => Tidy.Under(path, log.SyncLeft) ? path.Substring(log.SyncLeft.TrimEnd('\\').Length + 1) : Tidy.Under(path, log.SyncRight) ? path.Substring(log.SyncRight.TrimEnd('\\').Length + 1) : null;
            var touched = log.Copied.Select(c => c.Path).Concat(log.Recycled.Select(c => c.Path)).Concat(log.Moves.Select(m => m.From)).Concat(log.MadeFolders).Concat(log.Removed ?? new List<string>()).Concat((log.Recased ?? new List<TidyMove>()).Select(m => m.From));
            foreach (var path in touched.Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            {
                var r = rel(path); if (r == null) continue; bool onLeft = Tidy.Under(path, log.SyncLeft); SyncEntry e; var f = SyncDisk.Stat(path);
                st.Items.Remove(r);
                if (before.TryGetValue(r, out e) && f != null && f.Dir == e.Dir && (f.Dir || SyncPlanner.Alike(f.Size, f.Time, onLeft ? e.LSize : e.RSize, onLeft ? e.LTime : e.RTime))) st.Items[e.Rel] = e;
            }
            st.Save(); try { File.Delete(uf); } catch { }
        }
    }
}
