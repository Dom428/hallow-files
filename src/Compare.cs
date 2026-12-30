// Hallow Files 1.2 - compare the folders in the two panes: by name, size and date (and, if asked, the contents: SHA-256 of files whose
// sizes match), optionally with every subfolder. One-way "copy newer to the other side" copies what's missing or newer there through
// the same IFileOperation copy as everything else (Windows' own "Replace or skip" when something would be replaced) and never deletes.
// 1.7 - filters (only left / only right / changed / same) and "mirror": make one side match the other. A summary first, then the
// extra items on that side - and the old copies of files about to be replaced - go to the Recycle Bin only (ITidyTrash, the same layer
// as Tidy up: anything that can't go there is skipped and listed, never deleted for good; a replacement whose old copy couldn't go is
// skipped too), then the copies go in with IFileOperation. It's logged like a tidy, so Undo sends the copies to the Recycle Bin and
// restores what was recycled.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowFiles
{
    public class CmpItem
    {
        public string Rel; public bool IsDir;
        public long LSize = -1, RSize = -1; public DateTime LTime, RTime;   // -1 = not on that side
        public string State;   // same | differ | left-newer | right-newer | left-only | right-only
        public bool TypeClash;  // 1.7: a folder on one side, a file of that name on the other (IsDir is the left side's)
        public bool InLeft { get { return LSize >= 0; } }
        public bool InRight { get { return RSize >= 0; } }
    }
    public class CmpResult { public List<CmpItem> Items = new List<CmpItem>(); public bool Cancelled, Capped; public int Unreadable; }

    public static class FolderCompare
    {
        public const int MaxItems = 200000;
        public static readonly TimeSpan Slack = TimeSpan.FromSeconds(2);   // FAT / exFAT / some NAS keep times to 2 s
        class Info { public bool Dir; public long Size; public DateTime Time; }

        static Dictionary<string, Info> Walk(string root, bool deep, CancellationToken stop, CmpResult res)
        {
            var d = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);
            var q = new Queue<string>(); q.Enqueue("");
            while (q.Count > 0 && !stop.IsCancellationRequested && d.Count < MaxItems)
            {
                var rel = q.Dequeue(); var dir = rel.Length == 0 ? root : Path.Combine(root, rel);
                FileSystemInfo[] all;
                try { all = new DirectoryInfo(dir).GetFileSystemInfos(); } catch { res.Unreadable++; continue; }
                foreach (var fi in all)
                {
                    if ((fi.Attributes & FileAttributes.Hidden) != 0 && (fi.Attributes & FileAttributes.System) != 0) continue;   // protected OS files, like the list
                    var r = rel.Length == 0 ? fi.Name : rel + "\\" + fi.Name;
                    bool isDir = (fi.Attributes & FileAttributes.Directory) != 0;
                    d[r] = new Info { Dir = isDir, Size = isDir ? 0 : ((FileInfo)fi).Length, Time = fi.LastWriteTimeUtc };
                    if (isDir && deep && (fi.Attributes & FileAttributes.ReparsePoint) == 0) q.Enqueue(r);
                }
            }
            if (d.Count >= MaxItems) res.Capped = true;
            return d;
        }
        public static CmpResult Run(string left, string right, bool deep, bool contents, CancellationToken stop, Action<string> progress)
        {
            var res = new CmpResult();
            if (progress != null) progress("Listing both folders...");
            var L = Walk(left, deep, stop, res); var R = Walk(right, deep, stop, res);
            var names = L.Keys.Concat(R.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            // a folder that's only on one side is one row (copying it copies everything in it)
            var oneSided = new List<string>();
            int hashed = 0;
            foreach (var n in names)
            {
                if (stop.IsCancellationRequested) { res.Cancelled = true; break; }
                if (oneSided.Any(o => n.StartsWith(o + "\\", StringComparison.OrdinalIgnoreCase))) continue;
                Info l, r; L.TryGetValue(n, out l); R.TryGetValue(n, out r);
                var it = new CmpItem { Rel = n, IsDir = (l ?? r).Dir };
                if (l != null) { it.LSize = l.Size; it.LTime = l.Time; }
                if (r != null) { it.RSize = r.Size; it.RTime = r.Time; }
                if (l == null || r == null) { it.State = l == null ? "right-only" : "left-only"; if (it.IsDir) oneSided.Add(n); }
                else if (l.Dir != r.Dir) { it.State = "differ"; it.TypeClash = true; }
                else if (l.Dir) it.State = "same";
                else it.State = State(l.Size, l.Time, r.Size, r.Time);
                if (contents && it.State == "same" && !it.IsDir)
                {
                    if (progress != null && ++hashed % 20 == 0) progress("Comparing contents... " + hashed);
                    var a = Hash(Path.Combine(left, n), stop); var b = Hash(Path.Combine(right, n), stop);
                    if (a == null || b == null) res.Unreadable++;
                    else if (a != b) it.State = "differ";
                }
                res.Items.Add(it);
            }
            return res;
        }
        // same size and time (within 2 s) = same; else the newer side; same time but another size = differ
        public static string State(long ls, DateTime lt, long rs, DateTime rt)
        {
            var dt = lt - rt;
            if (dt.Duration() <= Slack) return ls == rs ? "same" : "differ";
            return dt > TimeSpan.Zero ? "left-newer" : "right-newer";
        }
        public static string Hash(string path, CancellationToken stop)
        {
            try
            {
                using (var sha = SHA256.Create())
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
                {
                    var buf = new byte[1 << 16]; int n;
                    while ((n = f.Read(buf, 0, buf.Length)) > 0) { if (stop.IsCancellationRequested) return null; sha.TransformBlock(buf, 0, n, null, 0); }
                    sha.TransformFinalBlock(buf, 0, 0);
                    return BitConverter.ToString(sha.Hash);
                }
            }
            catch { return null; }
        }
        // what "copy newer to the right" (toRight) copies: missing there, or newer here. One copy per destination folder.
        public static List<CmpItem> ToCopy(IEnumerable<CmpItem> items, bool toRight)
        {
            return items.Where(i => toRight ? (i.State == "left-only" || (i.State == "left-newer" && !i.IsDir)) : (i.State == "right-only" || (i.State == "right-newer" && !i.IsDir))).ToList();
        }
        public static List<OpRequest> Plan(IEnumerable<CmpItem> items, string left, string right, bool toRight, IntPtr owner)
        {
            var from = toRight ? left : right; var to = toRight ? right : left;
            return ToCopy(items, toRight)
                .GroupBy(i => Path.GetDirectoryName(i.Rel) ?? "", StringComparer.OrdinalIgnoreCase)
                .Select(g => new OpRequest { Kind = OpKind.Copy, Sources = g.Select(i => Path.Combine(from, i.Rel)).ToList(), DestFolder = g.Key.Length == 0 ? to : Path.Combine(to, g.Key), Owner = owner,
                    Title = "Copying " + Fmt.Count(g.Count(), "newer item") + " to " + Places.Pretty(g.Key.Length == 0 ? to : Path.Combine(to, g.Key)) })
                .ToList();
        }
        public static string Text(string state)
        {
            switch (state)
            {
                case "same": return "Same"; case "differ": return "Different";
                case "left-newer": return "Newer on the left"; case "right-newer": return "Newer on the right";
                case "left-only": return "Only on the left"; case "right-only": return "Only on the right";
            }
            return state;
        }

        // ---- 1.7: filters
        public static readonly string[] Filters = { "diff", "left", "right", "changed", "same", "all" };
        public static string FilterLabel(string f)
        {
            switch (f) { case "diff": return "Differences"; case "left": return "Only left"; case "right": return "Only right"; case "changed": return "Changed"; case "same": return "Same"; default: return "Everything"; }
        }
        public static bool Shows(CmpItem i, string filter)
        {
            switch (filter)
            {
                case "diff": return i.State != "same";
                case "left": return i.State == "left-only";
                case "right": return i.State == "right-only";
                case "changed": return i.State == "differ" || i.State == "left-newer" || i.State == "right-newer";
                case "same": return i.State == "same";
                default: return true;
            }
        }

        // ---- 1.7: mirror - make the target side (right when toRight) the same as the other
        public class MirrorPlan
        {
            public bool ToRight;
            public List<CmpItem> Copy = new List<CmpItem>(), Replace = new List<CmpItem>(), Remove = new List<CmpItem>();
            public int Count { get { return Copy.Count + Replace.Count + Remove.Count; } }
            public long CopyBytes { get { return Copy.Concat(Replace).Sum(i => Math.Max(0, ToRight ? i.LSize : i.RSize)); } }
            public long RemoveBytes { get { return Remove.Sum(i => Math.Max(0, ToRight ? i.RSize : i.LSize)) + Replace.Sum(i => Math.Max(0, ToRight ? i.RSize : i.LSize)); } }
        }
        // the source side's kind of item / the target side's (they differ only for a type clash)
        public static bool SourceIsDir(CmpItem i, bool toRight) { return toRight ? i.IsDir : (i.TypeClash ? !i.IsDir : i.IsDir); }
        public static bool TargetIsDir(CmpItem i, bool toRight) { return toRight ? (i.TypeClash ? !i.IsDir : i.IsDir) : i.IsDir; }
        public static MirrorPlan Mirror(IEnumerable<CmpItem> items, bool toRight)
        {
            var p = new MirrorPlan { ToRight = toRight };
            string srcOnly = toRight ? "left-only" : "right-only", dstOnly = toRight ? "right-only" : "left-only";
            foreach (var i in items)
            {
                if (i.State == "same") continue;
                if (i.State == srcOnly) p.Copy.Add(i);
                else if (i.State == dstOnly) p.Remove.Add(i);
                else if (i.IsDir && !i.TypeClash) continue;    // a folder on both sides: what's in it has rows of its own
                else p.Replace.Add(i);                        // newer on either side, different, or a file where a folder is
            }
            // anything inside an item that's copied, replaced or removed whole goes with it (a type clash's contents, mostly)
            var whole = p.Copy.Where(i => SourceIsDir(i, toRight)).Concat(p.Remove.Where(i => TargetIsDir(i, toRight))).Concat(p.Replace.Where(i => i.TypeClash)).Select(i => i.Rel + "\\").ToList();
            Func<CmpItem, bool> inside = i => whole.Any(w => i.Rel.StartsWith(w, StringComparison.OrdinalIgnoreCase));
            p.Copy.RemoveAll(i => inside(i)); p.Replace.RemoveAll(i => inside(i)); p.Remove.RemoveAll(i => inside(i));
            return p;
        }
        // the summary shown before anything happens
        public static List<string> MirrorLines(MirrorPlan p)
        {
            var side = p.ToRight ? "right" : "left"; var l = new List<string>();
            if (p.Copy.Count > 0) l.Add("Copy " + Fmt.Count(p.Copy.Count, "new item") + " to the " + side);
            if (p.Replace.Count > 0) l.Add("Replace " + Fmt.Count(p.Replace.Count, "changed file") + " - the old copies on the " + side + " go to the Recycle Bin first" + (p.Replace.Any(i => FolderCompare.NewerOnTarget(i, p.ToRight)) ? " (" + p.Replace.Count(i => FolderCompare.NewerOnTarget(i, p.ToRight)) + " of them are newer there)" : ""));
            if (p.Remove.Count > 0) l.Add("Move " + Fmt.Count(p.Remove.Count, "item") + " that only the " + side + " has to the Recycle Bin");
            if (p.Count == 0) l.Add("Nothing to do - the " + side + " already matches.");
            return l;
        }
        public static bool NewerOnTarget(CmpItem i, bool toRight) { return toRight ? i.State == "right-newer" : i.State == "left-newer"; }

        // step 1 (worker thread, STA for the shell): the extra items and the old copies of replaced files go to the Recycle Bin - and only
        // there. Returns the log so far and what to copy next (a replacement whose old copy couldn't go is skipped, never overwritten).
        public static TidyLog MirrorRecycle(MirrorPlan p, string left, string right, ITidyTrash trash, out List<CmpItem> toCopy)
        {
            var from = p.ToRight ? left : right; var to = p.ToRight ? right : left;
            var log = new TidyLog { Id = Guid.NewGuid().ToString("N").Substring(0, 12), WhenUtc = AutoClean.Stamp(DateTime.UtcNow), Title = "Mirrored " + Places.Pretty(from) + " to " + Places.Pretty(to), Folder = to };
            toCopy = new List<CmpItem>(p.Copy);
            foreach (var i in p.Remove.Concat(p.Replace))
            {
                var path = Path.Combine(to, i.Rel); bool dir = TargetIsDir(i, p.ToRight); bool replacing = p.Replace.Contains(i);
                var why = RecycleTarget(path, dir, trash, log);
                if (why == null) { if (replacing) toCopy.Add(i); }
                else log.Skipped.Add(i.Rel + " - " + why + (replacing ? " - not replaced, nothing was deleted" : " - left where it is, nothing was deleted"));
            }
            return log;
        }
        static string RecycleTarget(string path, bool dir, ITidyTrash trash, TidyLog log)
        {
            try
            {
                if (dir ? !Directory.Exists(path) : !File.Exists(path)) return "it isn't there any more";
                long size = dir ? 0 : new FileInfo(path).Length;
                var why = trash.WhyNot(path, dir, size) ?? trash.Recycle(path, dir);
                if (why != null) return why;
                log.Recycled.Add(new TidyRecycled { Path = path, Size = size, IsDir = dir, WhenUtc = AutoClean.Stamp(DateTime.UtcNow) });
                return null;
            }
            catch (Exception e) { return e.Message; }
        }
        // step 2: the copies, one IFileOperation copy per destination folder (nothing is in the way any more)
        public static List<OpRequest> MirrorCopies(List<CmpItem> toCopy, string left, string right, bool toRight, IntPtr owner)
        {
            var from = toRight ? left : right; var to = toRight ? right : left;
            return toCopy.GroupBy(i => Path.GetDirectoryName(i.Rel) ?? "", StringComparer.OrdinalIgnoreCase)
                .Select(g => new OpRequest { Kind = OpKind.Copy, Sources = g.Select(i => Path.Combine(from, i.Rel)).ToList(), DestFolder = g.Key.Length == 0 ? to : Path.Combine(to, g.Key), Owner = owner,
                    Title = "Mirroring " + Fmt.Count(g.Count(), "item") + " to " + Places.Pretty(g.Key.Length == 0 ? to : Path.Combine(to, g.Key)) })
                .ToList();
        }
        // step 3: what landed is written down, so Undo can send exactly those to the Recycle Bin
        public static void MirrorCopied(TidyLog log, List<CmpItem> toCopy, string left, string right, bool toRight)
        {
            var to = toRight ? right : left;
            foreach (var i in toCopy)
            {
                var path = Path.Combine(to, i.Rel); bool dir = Directory.Exists(path);
                if (dir || File.Exists(path)) log.Copied.Add(new TidyCopy { Path = path, IsDir = dir });
                else log.Skipped.Add(i.Rel + " - wasn't copied");
            }
            log.Summary = log.Text();
        }
    }

    // the compare window: both folders, options, filters (1.7), the list, the two one-way copy buttons and Mirror (1.7)
    public class CompareWindow : Window
    {
        readonly Controller c; public string Left, Right;
        public CmpResult Result;
        readonly StackPanel rows = new StackPanel();
        readonly TextBlock summary = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        readonly CheckBox deep, contents;
        readonly Button toRight, toLeft, run, mirror, undo;
        readonly WrapPanel chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        CancellationTokenSource cts;
        public Action<bool> Copied;   // after a copy / mirror (true = to the right): the panes refresh
        public bool Sync;             // tests / --snap: compare (and mirror) on this thread
        public string Filter = "diff";   // 1.7: diff | left | right | changed | same | all
        public Func<TidyConfirm, bool> Confirm;   // tests: answers the mirror's summary (null = ask)
        public TidyLog LastMirror; public TidyUndoResult LastUndo;
        public bool MirrorBusy;

        public CompareWindow(Controller controller, string left, string right, Window owner)
        {
            c = controller; Left = left; Right = right;
            Title = "Hallow Files - Compare folders"; Width = 940; Height = 640; MinWidth = 640; MinHeight = 400; Owner = owner; WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var root = new DockPanel { Margin = new Thickness(18, 14, 18, 14) };
            var head = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            head.ColumnDefinitions.Add(new ColumnDefinition()); head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); head.ColumnDefinitions.Add(new ColumnDefinition());
            Func<string, string, FrameworkElement> side = (label, path) => { var sp = new StackPanel(); sp.Children.Add(Ui.Label(label)); sp.Children.Add(new TextBlock { Text = path, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = path }); return sp; };
            var l = side("LEFT", left); head.Children.Add(l);
            var ar = Icons.Make("arrow-right-arrow-left", 16, Ui.Res("Muted")); ar.Margin = new Thickness(18, 14, 18, 0); Grid.SetColumn(ar, 1); head.Children.Add(ar);
            var r = side("RIGHT", right); Grid.SetColumn(r, 2); head.Children.Add(r);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            var opts = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            deep = Ui.Switch("Include subfolders", c.S.CompareDeep, v => { c.S.CompareDeep = v; c.SaveSettingsSoon(); }); deep.Margin = new Thickness(0, 0, 18, 4); opts.Children.Add(deep);
            contents = Ui.Switch("Compare contents too (slower)", c.S.CompareContents, v => { c.S.CompareContents = v; c.SaveSettingsSoon(); }); contents.Margin = new Thickness(0, 0, 18, 4);
            contents.ToolTip = "Reads files of the same size and time and compares their SHA-256"; opts.Children.Add(contents);
            run = Ui.Ghost("arrows-rotate", "Compare again", "Compare the two folders again", () => Start()); run.Margin = new Thickness(0, -4, 0, 0); opts.Children.Add(run);
            DockPanel.SetDock(opts, Dock.Top); root.Children.Add(opts);
            // 1.7: quiet filter pills instead of the "Only differences" switch
            foreach (var f in FolderCompare.Filters)
            {
                var key = f; var b = new SwitchToggle { Style = Ui.St("Pill"), Content = FolderCompare.FilterLabel(f), Margin = new Thickness(0, 0, 6, 4), Tag = f };
                b.Click += (s, e) => SetFilter(key);
                chips.Children.Add(b);
            }
            DockPanel.SetDock(chips, Dock.Top); root.Children.Add(chips);

            // footer: the summary on its own line, then the actions (one accent: copy newer to the right)
            var foot = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            summary.Foreground = Ui.Res("Muted"); summary.FontSize = 12; foot.Children.Add(summary);
            var acts = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            undo = Ui.Ghost("rotate-left", "Undo mirror", "Send the copies to the Recycle Bin and restore what the mirror recycled", () => UndoMirror()); undo.Visibility = Visibility.Collapsed; acts.Children.Add(undo);
            mirror = Ui.Ghost("clone", "Mirror...", "Make one side the same as the other - extras and replaced files go to the Recycle Bin, with Undo", () => MirrorMenu());
            acts.Children.Add(mirror);
            acts.Children.Add(Ui.Ghost("arrows-rotate", "Sync both ways...", "Bring both sides up to date: newer files go either way, clashes are yours to decide - a list first, nothing changes yet", () => { if (MirrorBusy) return; SyncWindow.Open(c, Left, Right, null, Owner); Close(); }));   // 1.12
            toLeft = new Button { Style = Ui.St("Btn"), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(8, 0, 0, 0) }; toLeft.Click += (s, e) => CopyNewer(false);
            toRight = new Button { Style = Ui.St("Accent"), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(8, 0, 0, 0) }; toRight.Click += (s, e) => CopyNewer(true);
            acts.Children.Add(toLeft); acts.Children.Add(toRight);
            foot.Children.Add(acts);
            DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);

            var list = new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(16), Padding = new Thickness(6),
                Child = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
            root.Children.Add(list);
            Content = root;
            Closed += (s, e) => { if (cts != null) cts.Cancel(); };
            SyncChips(); SetButtons();
        }
        public void SetFilter(string f) { Filter = FolderCompare.Filters.Contains(f) ? f : "diff"; SyncChips(); Fill(); }
        void SyncChips() { foreach (ToggleButton b in chips.Children) b.IsChecked = (string)b.Tag == Filter; }
        public void Start()
        {
            if (cts != null) cts.Cancel();
            cts = new CancellationTokenSource(); var stop = cts.Token;
            bool d = deep.IsChecked == true, h = contents.IsChecked == true;
            rows.Children.Clear(); summary.Text = "Comparing..."; run.IsEnabled = false; SetButtons();
            if (Sync) { Done(FolderCompare.Run(Left, Right, d, h, stop, null)); return; }
            var t = new Thread(() =>
            {
                try { Native.SetThreadPriority(Native.GetCurrentThread(), Native.THREAD_MODE_BACKGROUND_BEGIN); } catch { }
                var res = FolderCompare.Run(Left, Right, d, h, stop, msg => Dispatcher.BeginInvoke(new Action(() => summary.Text = msg)));
                Dispatcher.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) Done(res); }));
            }) { IsBackground = true, Name = "compare" };
            t.Start();
        }
        public void Done(CmpResult res) { Result = res; run.IsEnabled = true; Fill(); }
        public void Fill()
        {
            rows.Children.Clear(); if (Result == null) return;
            var show = Result.Items.Where(i => FolderCompare.Shows(i, Filter)).ToList();
            rows.Children.Add(Row(null));
            foreach (var it in show.Take(3000)) rows.Children.Add(Row(it));
            if (show.Count > 3000) rows.Children.Add(Ui.Small("... and " + (show.Count - 3000).ToString("N0") + " more (the copy buttons include them)."));
            if (show.Count == 0) rows.Children.Add(new TextBlock { Text = Result.Items.Count == 0 ? "Both folders are empty." : Filter == "diff" ? "No differences - every name, size and date matches" + (contents.IsChecked == true ? " (and the contents)." : ".") : "Nothing here for \"" + FolderCompare.FilterLabel(Filter) + "\".", Margin = new Thickness(8, 12, 8, 12), Foreground = Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap });
            Func<string, int> n = st => Result.Items.Count(i => i.State == st);
            var text = n("same").ToString("N0") + " same  ·  " + (n("differ") + n("left-newer") + n("right-newer")).ToString("N0") + " changed  ·  " + n("left-only").ToString("N0") + " only left  ·  " + n("right-only").ToString("N0") + " only right"
                + (Result.Unreadable > 0 ? "  ·  " + Result.Unreadable + " couldn't be read" : "") + (Result.Capped ? "  ·  stopped at " + FolderCompare.MaxItems.ToString("N0") + " items" : "");
            if (LastMirror != null) text = (LastUndo != null ? LastUndo.Text() : "Mirror done: " + LastMirror.Text() + (LastMirror.Skipped.Count > 0 ? "  ·  " + Fmt.Count(LastMirror.Skipped.Count, "item") + " skipped" : "")) + "\n" + text;
            summary.Text = text;
            SetButtons();
        }
        void SetButtons()
        {
            int r = Result == null ? 0 : FolderCompare.ToCopy(Result.Items, true).Count, l = Result == null ? 0 : FolderCompare.ToCopy(Result.Items, false).Count;
            toRight.Content = Icons.WithText("arrow-right", "Copy newer to the right (" + r + ")", 13, Accent.FillTextBrush); toRight.IsEnabled = r > 0 && !MirrorBusy;
            toLeft.Content = Icons.WithText("arrow-left", "Copy newer to the left (" + l + ")", 13, Ui.Res("Text")); toLeft.IsEnabled = l > 0 && !MirrorBusy;
            toRight.ToolTip = "Copies what's missing on the right or older there - nothing is deleted, Windows asks before replacing";
            toLeft.ToolTip = "Copies what's missing on the left or older there - nothing is deleted, Windows asks before replacing";
            mirror.IsEnabled = Result != null && !MirrorBusy && (FolderCompare.Mirror(Result.Items, true).Count > 0 || FolderCompare.Mirror(Result.Items, false).Count > 0);
            undo.Visibility = LastMirror != null && !LastMirror.Undone && !LastMirror.Empty ? Visibility.Visible : Visibility.Collapsed;
        }
        static Brush StateBrush(string st)
        {
            switch (st) { case "same": return Ui.Res("Muted"); case "differ": return Pal.B("#E05A64"); case "left-only": case "left-newer": return Pal.B("#3E8BF5"); default: return Pal.B("#F08C2E"); }
        }
        FrameworkElement Row(CmpItem it)
        {
            var g = new Grid { Margin = new Thickness(4, 2, 4, 2) };
            foreach (var w in new[] { 3.0, 1.6, 1.4, 1.6 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
            Func<string, int, Brush, bool, TextBlock> cell = (text, col, fg, bold) => { var t = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = fg, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(4, 2, 4, 2), FontSize = it == null ? 11 : 12.5, ToolTip = it == null ? null : text }; Grid.SetColumn(t, col); g.Children.Add(t); return t; };
            if (it == null) { cell("NAME", 0, Ui.Res("Muted"), true); cell("LEFT", 1, Ui.Res("Muted"), true); cell("", 2, Ui.Res("Muted"), true); cell("RIGHT", 3, Ui.Res("Muted"), true); return g; }
            var name = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 2, 4, 2) };
            var ic = Icons.Make(it.IsDir ? "folder" : "file", 12, it.IsDir ? Pal.B("#E8B84A") : Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center; name.Children.Add(ic);
            name.Children.Add(new TextBlock { Text = it.Rel, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = it.Rel });
            g.Children.Add(name);
            Func<long, DateTime, bool, string> sideText = (size, time, dir) => size < 0 ? "-" : (dir ? "folder" : Fmt.Size(size)) + "   " + time.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            cell(sideText(it.LSize, it.LTime, it.IsDir), 1, it.InLeft ? Ui.Res("Text") : Ui.Res("Muted"), it.State == "left-newer");
            cell(FolderCompare.Text(it.State), 2, StateBrush(it.State), it.State != "same");
            cell(sideText(it.RSize, it.RTime, it.TypeClash ? !it.IsDir : it.IsDir), 3, it.InRight ? Ui.Res("Text") : Ui.Res("Muted"), it.State == "right-newer");
            return g;
        }
        public void CopyNewer(bool right)
        {
            if (Result == null) return;
            var items = FolderCompare.ToCopy(Result.Items, right); if (items.Count == 0) return;
            var replace = items.Count(i => right ? i.InRight : i.InLeft);
            if (!Paths.TestMode && !Ask.Confirm(this, "Copy " + Fmt.Count(items.Count, "item") + " to the " + (right ? "right" : "left") + "?", "Into " + (right ? Right : Left) + "." + (replace > 0 ? "\n\n" + replace + " of them replace an older copy there - Windows asks before replacing." : "") + "\n\nNothing is deleted on either side.", "Copy newer", "Cancel", false)) return;
            var steps = FolderCompare.Plan(Result.Items, Left, Right, right, new System.Windows.Interop.WindowInteropHelper(this).Handle);
            summary.Text = "Copying...";
            c.Ops.Start(steps, res => { if (Copied != null) Copied(right); summary.Text = res.Ok ? "Copied. Comparing again..." : res.Error ?? "Stopped."; Start(); });
        }

        // ---- 1.7: mirror
        void MirrorMenu()
        {
            if (Result == null) return;
            var m = new ContextMenu { PlacementTarget = mirror, Placement = PlacementMode.Top };
            foreach (var right in new[] { true, false })
            {
                var r = right; var p = FolderCompare.Mirror(Result.Items, r);
                var mi = new MenuItem { Header = (r ? "Make the right match the left" : "Make the left match the right") + " (" + p.Count + ")", IsEnabled = p.Count > 0, Icon = Icons.Make(r ? "arrow-right" : "arrow-left", 12, Ui.Res("Muted")) };
                mi.ToolTip = (r ? "The right" : "The left") + " ends up with exactly what the " + (r ? "left" : "right") + " has: new items copied, changed files replaced, extras moved to the Recycle Bin";
                mi.Click += (s, e) => MirrorAsk(r);
                m.Items.Add(mi);
            }
            m.IsOpen = true;
        }
        public TidyConfirm MakeMirrorConfirm(bool right)
        {
            var p = FolderCompare.Mirror(Result.Items, right);
            var to = right ? Right : Left;
            var note = "Nothing is deleted for good: extras and the old copies of replaced files go to the Recycle Bin; anything that can't go there (a network folder, too big) is skipped and listed, and so is its replacement. Undo sends the copies to the Recycle Bin and restores the rest."
                + (deep.IsChecked == true ? "" : " Subfolders weren't compared, so only the top level is mirrored.");
            return new TidyConfirm("Make the " + (right ? "right" : "left") + " match the " + (right ? "left" : "right") + "?", new List<string> { "From   " + (right ? Left : Right), "To       " + to, "" }.Concat(FolderCompare.MirrorLines(p)).ToList(), note, "Mirror", IsLoaded ? this : null, "Mirror folders - Hallow Files", "clone");
        }
        public void MirrorAsk(bool right)
        {
            if (Result == null || MirrorBusy) return;
            var p = FolderCompare.Mirror(Result.Items, right); if (p.Count == 0) return;
            var dlg = MakeMirrorConfirm(right);
            bool ok = Confirm != null ? Confirm(dlg) : dlg.ShowDialog() == true;
            if (Confirm != null) dlg.Close();
            if (!ok) return;
            RunMirror(p);
        }
        public void RunMirror(FolderCompare.MirrorPlan p)
        {
            var trash = c.TrashOf(); string left = Left, right = Right; bool toRight = p.ToRight;
            MirrorBusy = true; LastMirror = null; LastUndo = null; SetButtons(); summary.Text = "Mirroring: moving extras and old copies to the Recycle Bin...";
            var owner = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            Action<TidyLog, List<CmpItem>> copy = (log, toCopy) =>
            {
                Action finish = () =>
                {
                    FolderCompare.MirrorCopied(log, toCopy, left, right, toRight);
                    LastMirror = log; MirrorBusy = false; c.TidyDone(log);
                    if (Copied != null) Copied(toRight);
                    Start();
                };
                if (toCopy.Count == 0) { finish(); return; }
                summary.Text = "Mirroring: copying " + Fmt.Count(toCopy.Count, "item") + "...";
                c.Ops.Start(FolderCompare.MirrorCopies(toCopy, left, right, toRight, owner), res => { if (!res.Ok) log.Skipped.Add("The copy " + (res.Cancelled ? "was stopped" : "had problems" + (res.Error != null ? ": " + res.Error : ""))); finish(); });
            };
            if (Sync) { List<CmpItem> tc; var lg = FolderCompare.MirrorRecycle(p, left, right, trash, out tc); copy(lg, tc); return; }
            var th = new Thread(() =>
            {
                List<CmpItem> tc = new List<CmpItem>(); TidyLog lg;
                try { lg = FolderCompare.MirrorRecycle(p, left, right, trash, out tc); }
                catch (Exception x) { lg = new TidyLog { Title = "Mirror", WhenUtc = AutoClean.Stamp(DateTime.UtcNow) }; lg.Skipped.Add("Stopped: " + x.Message); tc = new List<CmpItem>(); }
                Dispatcher.BeginInvoke(new Action(() => copy(lg, tc)));
            }) { IsBackground = true, Name = "mirror" };
            th.SetApartmentState(ApartmentState.STA); th.Start();
        }
        public TidyUndoResult UndoMirror()
        {
            if (LastMirror == null || LastMirror.Undone) return null;
            LastUndo = c.UndoTidy(LastMirror, this);
            if (Copied != null) { Copied(true); Copied(false); }
            Start();
            return LastUndo;
        }
    }
}
