// Hallow Files 1.13 - the old copies a sync keeps on a side without a Recycle Bin (".hallow-sync-old", one folder per run): how much
// they take, and deleting the ones the person picks. That is for good, so only from the sync window, after a question, never by itself.
// Only folders named like a run are ever looked at, links in them are never followed, and anything that can't be deleted is said.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace HallowFiles
{
    public class SyncOldRun { public string Path; public DateTime When; public int Files; public long Size; public bool Unread; }

    public static class SyncOld
    {
        static readonly Regex Run = new Regex(@"^(\d{4}-\d\d-\d\d \d{6}) [0-9a-f]{4}$");
        const uint Link = 0x400;   // a junction or link
        public static bool IsRunName(string n) { DateTime d; return When(n, out d); }
        static bool When(string n, out DateTime d) { d = DateTime.MinValue; var m = Run.Match(n); return m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d); }

        // both sides' runs, oldest first
        public static List<SyncOldRun> Look(IEnumerable<string> roots, CancellationToken stop)
        {
            var all = new List<SyncOldRun>();
            foreach (var root in roots.Where(r => r != null).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var top = SyncDisk.Join(root, SyncDisk.AsideName); var s = SyncDisk.Stat(top); if (s == null || !s.Dir || (s.Attr & Link) != 0) continue;
                var here = new List<SyncOldRun>();
                SyncDisk.List(top, d => { DateTime w; if ((d.Attributes & Native.AttrDirectory) != 0 && (d.Attributes & Link) == 0 && When(d.Name, out w)) here.Add(new SyncOldRun { Path = top + "\\" + d.Name, When = w }); });
                foreach (var r in here) { if (stop.IsCancellationRequested) return all; Walk(r.Path, stop, (p, size) => { r.Files++; r.Size += size; }, null, p => r.Unread = true); }
                all.AddRange(here);
            }
            return all.OrderBy(r => r.When).ToList();
        }
        // files first, then (deepest first) the folders they were in. Links are left where they are, and not looked into
        static void Walk(string dir, CancellationToken stop, Action<string, long> file, Action<string> after, Action<string> bad)
        {
            if (stop.IsCancellationRequested) return; var dirs = new List<string>(); var files = new List<KeyValuePair<string, long>>();
            if (SyncDisk.List(dir, d => { if ((d.Attributes & Link) != 0) return; var p = dir + "\\" + d.Name; if ((d.Attributes & Native.AttrDirectory) != 0) dirs.Add(p); else files.Add(new KeyValuePair<string, long>(p, ((long)d.SizeHigh << 32) | d.SizeLow)); }) != null) bad(dir);
            foreach (var f in files) { if (stop.IsCancellationRequested) return; file(f.Key, f.Value); }
            foreach (var d in dirs) Walk(d, stop, file, after, bad);
            if (after != null && !stop.IsCancellationRequested) after(dir);
        }
        // days: only runs older than that; 0 = all of them
        public static List<SyncOldRun> Older(List<SyncOldRun> runs, int days, DateTime now) { return days == 0 ? runs.ToList() : runs.Where(r => r.When < now.AddDays(-days)).ToList(); }
        public static string Text(List<SyncOldRun> runs) { return Fmt.Count(runs.Sum(r => r.Files), "file") + ", " + Fmt.Size(runs.Sum(r => r.Size)); }

        // for good. Returns what happened, in words
        public static string Delete(List<SyncOldRun> runs, CancellationToken stop)
        {
            int n = 0, left = 0; long size = 0; string first = null;
            foreach (var r in runs)
            {
                var s = SyncDisk.Stat(r.Path); if (s == null) continue; if (!s.Dir || (s.Attr & Link) != 0) { left++; continue; }
                var top = SyncDisk.Stat(SyncDisk.Parent(r.Path)); if (top == null || (top.Attr & Link) != 0) { left++; continue; }
                Walk(r.Path, stop, (p, b) => { var why = SyncDisk.DeleteOld(p); if (why == null) { n++; size += b; } else { left++; first = first ?? SyncDisk.LastName(p) + " - " + why; } }, d => SyncDisk.RemoveEmptyDir(d), d => { left++; });
                SyncDisk.RemoveEmptyDir(SyncDisk.Parent(r.Path));   // only goes when it's empty
            }
            return (stop.IsCancellationRequested ? "Stopped. " : "") + "Deleted " + Fmt.Count(n, "old copy", "old copies") + ", " + Fmt.Size(size) + " freed." + (left > 0 ? " " + left.ToString("N0") + " couldn't be deleted" + (first != null ? " (" + first + ")" : "") + "." : "");
        }
    }

    public partial class SyncWindow
    {
        public List<SyncOldRun> Old = new List<SyncOldRun>(); string oldText; Button oldBtn;
        Button MakeOld() { return oldBtn = Ui.Ghost("trash-can", "Old copies...", "The old copies syncs kept in " + SyncDisk.AsideName + ", on a side without a Recycle Bin", OldAsk); }
        void FootOld() { oldBtn.Visibility = !Busy && Old.Count > 0 ? Visibility.Visible : Visibility.Collapsed; oldBtn.Content = "Old copies (" + Fmt.Size(Old.Sum(r => r.Size)) + ")..."; }

        public void LookOld(CancellationToken stop)
        {
            var roots = new[] { Left, Right }; Action<List<SyncOldRun>> set = l => { if (stop.IsCancellationRequested) return; Old = l; Foot(); };
            if (Snap.On) return; if (Sync) { set(SyncOld.Look(roots, stop)); return; }
            new Thread(() => { List<SyncOldRun> l; try { l = SyncOld.Look(roots, stop); } catch { return; } Dispatcher.BeginInvoke(new Action(() => set(l))); }) { IsBackground = true, Name = "sync old copies" }.Start();
        }
        // the question, with a choice of how old. pick = the days behind each line
        public Ask MakeOldAsk(DateTime now, out ComboBox box)
        {
            box = new ComboBox { Style = Ui.St("Combo"), Margin = new Thickness(0, 12, 0, 0) }; AutomationProperties.SetName(box, "Which old copies");
            foreach (var d in new[] { 90, 30, 0 }) { var l = SyncOld.Older(Old, d, now); if (l.Count > 0) box.Items.Add(new ComboBoxItem { Content = (d == 0 ? "All of them" : "Older than " + d + " days") + "  \u00b7  " + SyncOld.Text(l), Tag = d }); }
            box.SelectedIndex = 0;
            var where = Old.Select(r => SyncDisk.Parent(SyncDisk.Parent(r.Path))).Distinct(StringComparer.OrdinalIgnoreCase);
            var a = new Ask("Delete old copies?", "Files that syncs replaced or deleted on " + string.Join(" and ", where) + " are kept in " + SyncDisk.AsideName + ", because there's no Recycle Bin there. Deleting them is for good, and those syncs can't be undone completely any more. Your files themselves aren't touched.", "Delete for good", "Cancel", true, box);
            if (Old.Any(r => r.Unread)) a.AddNote("Some folders couldn't be read, so there may be more.");
            return a;
        }
        public void OldAsk()
        {
            if (Busy || Old.Count == 0) return; var now = DateTime.Now; ComboBox box; if (!HallowFiles.Ask.Show(MakeOldAsk(now, out box), this)) return;
            var runs = SyncOld.Older(Old, (int)((ComboBoxItem)box.SelectedItem).Tag, now);
            if (cts != null) cts.Cancel(); Busy = true; cts = new CancellationTokenSource(); var stop = cts.Token; Fill(); summary.Text = "Deleting old copies...";
            Action<string> done = t => { Busy = false; Last = null; LastUndo = null; Start(); oldText = t; Foot(); };
            Func<string> work = () => { try { return SyncOld.Delete(runs, stop); } catch (Exception e) { return "The old copies couldn't be deleted: " + e.Message; } };
            if (Sync) { done(work()); return; }
            new Thread(() => { var t = work(); Dispatcher.BeginInvoke(new Action(() => done(t))); }) { IsBackground = false, Name = "sync old copies" }.Start();
        }
    }
}
