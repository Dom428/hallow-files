// Hallow Files 1.2 - compare the folders in the two panes: by name, size and date (and, if asked, the contents: SHA-256 of files whose
// sizes match), optionally with every subfolder. One-way "copy newer to the other side" copies what's missing or newer there through
// the same IFileOperation copy as everything else (Windows' own "Replace or skip" when something would be replaced). Nothing is
// ever deleted on either side.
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
                else if (l.Dir != r.Dir) it.State = "differ";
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
    }

    // the compare window: both folders, options, the list, and the two one-way copy buttons
    public class CompareWindow : Window
    {
        readonly Controller c; public string Left, Right;
        public CmpResult Result;
        readonly StackPanel rows = new StackPanel();
        readonly TextBlock summary = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        readonly CheckBox deep, contents, onlyDiff;
        readonly Button toRight, toLeft, run;
        CancellationTokenSource cts;
        public Action<bool> Copied;   // after a copy (true = to the right): the panes refresh
        public bool Sync;             // tests / --snap: compare on this thread

        public CompareWindow(Controller controller, string left, string right, Window owner)
        {
            c = controller; Left = left; Right = right;
            Title = "Hallow Files - Compare folders"; Width = 940; Height = 640; MinWidth = 700; MinHeight = 400; Owner = owner; WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var root = new DockPanel { Margin = new Thickness(18, 14, 18, 14) };
            var head = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            head.ColumnDefinitions.Add(new ColumnDefinition()); head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); head.ColumnDefinitions.Add(new ColumnDefinition());
            Func<string, string, FrameworkElement> side = (label, path) => { var sp = new StackPanel(); sp.Children.Add(Ui.Label(label)); sp.Children.Add(new TextBlock { Text = path, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = path }); return sp; };
            var l = side("LEFT", left); head.Children.Add(l);
            var ar = Icons.Make("arrow-right-arrow-left", 16, Accent.Brush); ar.Margin = new Thickness(18, 14, 18, 0); Grid.SetColumn(ar, 1); head.Children.Add(ar);
            var r = side("RIGHT", right); Grid.SetColumn(r, 2); head.Children.Add(r);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            var opts = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            deep = Ui.Switch("Include subfolders", c.S.CompareDeep, v => { c.S.CompareDeep = v; c.SaveSettingsSoon(); }); deep.Margin = new Thickness(0, 0, 18, 0); opts.Children.Add(deep);
            contents = Ui.Switch("Compare contents too (slower: reads files of the same size and time)", c.S.CompareContents, v => { c.S.CompareContents = v; c.SaveSettingsSoon(); }); contents.Margin = new Thickness(0, 0, 18, 0); opts.Children.Add(contents);
            onlyDiff = Ui.Switch("Only differences", true, v => Fill()); opts.Children.Add(onlyDiff);
            run = Ui.Btn("Compare", "Compare the two folders again", () => Start()); run.Margin = new Thickness(18, 0, 0, 0); opts.Children.Add(run);
            DockPanel.SetDock(opts, Dock.Top); root.Children.Add(opts);

            var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            toLeft = new Button { Style = Ui.St("Btn"), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(8, 0, 0, 0) }; toLeft.Click += (s, e) => CopyNewer(false);
            toRight = new Button { Style = Ui.St("Accent"), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(8, 0, 0, 0) }; toRight.Click += (s, e) => CopyNewer(true);
            DockPanel.SetDock(toRight, Dock.Right); DockPanel.SetDock(toLeft, Dock.Right); foot.Children.Add(toRight); foot.Children.Add(toLeft);
            summary.Foreground = Ui.Res("Muted"); foot.Children.Add(summary);
            DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);

            var list = new Border { Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(6),
                Child = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
            root.Children.Add(list);
            Content = root;
            Closed += (s, e) => { if (cts != null) cts.Cancel(); };
            SetButtons();
        }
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
            var show = Result.Items.Where(i => onlyDiff.IsChecked != true || i.State != "same").ToList();
            rows.Children.Add(Row(null));
            foreach (var it in show.Take(3000)) rows.Children.Add(Row(it));
            if (show.Count > 3000) rows.Children.Add(Ui.Small("... and " + (show.Count - 3000).ToString("N0") + " more (the copy buttons include them)."));
            if (show.Count == 0) rows.Children.Add(new TextBlock { Text = Result.Items.Count == 0 ? "Both folders are empty." : "No differences - every name, size and date matches" + (contents.IsChecked == true ? " (and the contents)." : "."), Margin = new Thickness(8, 12, 8, 12), Foreground = Ui.Res("Muted") });
            Func<string, int> n = st => Result.Items.Count(i => i.State == st);
            summary.Text = n("same").ToString("N0") + " same  ·  " + n("differ").ToString("N0") + " different  ·  " + (n("left-newer") + n("right-newer")).ToString("N0") + " newer on one side  ·  " + n("left-only").ToString("N0") + " only left  ·  " + n("right-only").ToString("N0") + " only right"
                + (Result.Unreadable > 0 ? "  ·  " + Result.Unreadable + " couldn't be read" : "") + (Result.Capped ? "  ·  stopped at " + FolderCompare.MaxItems.ToString("N0") + " items" : "");
            SetButtons();
        }
        void SetButtons()
        {
            int r = Result == null ? 0 : FolderCompare.ToCopy(Result.Items, true).Count, l = Result == null ? 0 : FolderCompare.ToCopy(Result.Items, false).Count;
            toRight.Content = Icons.WithText("arrow-right", "Copy newer to the right (" + r + ")", 13, Ui.Res("Text")); toRight.IsEnabled = r > 0;
            toLeft.Content = Icons.WithText("arrow-left", "Copy newer to the left (" + l + ")", 13, Ui.Res("Text")); toLeft.IsEnabled = l > 0;
            toRight.ToolTip = "Copies what's missing on the right or older there - nothing is deleted, Windows asks before replacing";
            toLeft.ToolTip = "Copies what's missing on the left or older there - nothing is deleted, Windows asks before replacing";
        }
        static Brush StateBrush(string st)
        {
            switch (st) { case "same": return Ui.Res("Muted"); case "differ": return Pal.B("#E05A64"); case "left-only": case "left-newer": return Pal.B("#3E8BF5"); default: return Pal.B("#F08C2E"); }
        }
        FrameworkElement Row(CmpItem it)
        {
            var g = new Grid { Margin = new Thickness(4, 2, 4, 2) };
            foreach (var w in new[] { 3.0, 1.6, 1.4, 1.6 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
            Func<string, int, Brush, bool, TextBlock> cell = (text, col, fg, bold) => { var t = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = fg, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(4, 2, 4, 2), FontSize = it == null ? 11 : 12.5 }; Grid.SetColumn(t, col); g.Children.Add(t); return t; };
            if (it == null) { cell("NAME", 0, Ui.Res("Muted"), true); cell("LEFT", 1, Ui.Res("Muted"), true); cell("", 2, Ui.Res("Muted"), true); cell("RIGHT", 3, Ui.Res("Muted"), true); return g; }
            var name = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 2, 4, 2) };
            var ic = Icons.Make(it.IsDir ? "folder" : "file", 12, it.IsDir ? Pal.B("#E8B84A") : Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center; name.Children.Add(ic);
            name.Children.Add(new TextBlock { Text = it.Rel, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = it.Rel });
            g.Children.Add(name);
            Func<long, DateTime, bool, string> sideText = (size, time, dir) => size < 0 ? "-" : (dir ? "folder" : Fmt.Size(size)) + "   " + time.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            cell(sideText(it.LSize, it.LTime, it.IsDir), 1, it.InLeft ? Ui.Res("Text") : Ui.Res("Muted"), it.State == "left-newer");
            cell(FolderCompare.Text(it.State), 2, StateBrush(it.State), it.State != "same");
            cell(sideText(it.RSize, it.RTime, it.IsDir), 3, it.InRight ? Ui.Res("Text") : Ui.Res("Muted"), it.State == "right-newer");
            return g;
        }
        public void CopyNewer(bool right)
        {
            if (Result == null) return;
            var items = FolderCompare.ToCopy(Result.Items, right); if (items.Count == 0) return;
            var replace = items.Count(i => right ? i.InRight : i.InLeft);
            if (!Paths.TestMode && MessageBox.Show(this, "Copy " + Fmt.Count(items.Count, "item") + " to the " + (right ? "right" : "left") + " (" + (right ? Right : Left) + ")?" + (replace > 0 ? "\n\n" + replace + " of them replace an older copy there - Windows asks before replacing." : "") + "\n\nNothing is deleted on either side.", "Copy newer", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            var steps = FolderCompare.Plan(Result.Items, Left, Right, right, new System.Windows.Interop.WindowInteropHelper(this).Handle);
            summary.Text = "Copying...";
            c.Ops.Start(steps, res => { if (Copied != null) Copied(right); summary.Text = res.Ok ? "Copied. Comparing again..." : res.Error ?? "Stopped."; Start(); });
        }
    }
}
