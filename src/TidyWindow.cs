// Hallow Files 1.6 - the Tidy up window: where (this folder / Downloads / Desktop), two tabs (Sort loose files, Clear junk), every
// proposal with a checkbox and its size, one Apply (the only accent button) that asks once more with a summary, then the result with
// Undo, and a small history of past tidies. Also: the quiet suggestion bar above a folder that would benefit, and the notice (with
// Undo) after the "keep sorting new downloads" rule sorted a batch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public class TidyWindow : Window
    {
        readonly Controller c; readonly MainWindow main; readonly TidyEnv env;
        public string Folder;                 // what's being tidied
        readonly string here;                 // the folder the window was opened from (null = Home)
        public string Tab = "sort";           // sort | junk
        public string Mode;                   // type | month
        public TidyPlan SortPlan, JunkPlan;
        public TidyLog LastLog; public TidyUndoResult LastUndo;
        public bool Sync;                     // tests / --snap: scans on this thread
        public Func<TidyConfirm, bool> Confirm;   // tests: answers the confirmation (null = ask)
        public string View = "plan";          // plan | result | history
        readonly TextBlock title = new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock sub = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        readonly WrapPanel scopes = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        readonly StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal };
        readonly ContentControl body = new ContentControl();
        readonly TextBlock summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12.5 };
        readonly Button apply, close;
        readonly DockPanel foot = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        readonly Grid choose = new Grid();
        CancellationTokenSource cts;
        readonly HashSet<string> expanded = new HashSet<string>();

        public TidyWindow(Controller controller, string folder, string tab, Window owner, TidyEnv environment)
        {
            c = controller; main = owner as MainWindow; env = environment ?? TidyEnv.Current;
            here = folder != null && !env.IsDownloads(folder) && !env.IsDesktop(folder) ? folder : null;
            Folder = folder ?? env.Downloads; Tab = tab == "junk" ? "junk" : "sort"; Mode = c.S.TidyMode == "month" ? "month" : "type";
            Title = "Tidy up - Hallow Files"; Width = 920; Height = 700; MinWidth = 560; MinHeight = 460;
            if (owner != null && owner.IsLoaded) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var root = new DockPanel { Margin = new Thickness(22, 16, 22, 16) };
            // header: what this is, and History
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var hist = Ui.Ghost("clock-rotate-left", "History", "Past tidies - each can be undone", () => ShowHistory()); DockPanel.SetDock(hist, Dock.Right); hist.VerticalAlignment = VerticalAlignment.Top; head.Children.Add(hist);
            var ht = new StackPanel(); ht.Children.Add(Ui.Label("Tidy up")); ht.Children.Add(title); sub.Foreground = Ui.Res("Muted"); ht.Children.Add(sub);
            sub.Text = "Only suggestions - nothing changes until you press Apply. Moves can be undone; anything removed goes to the Recycle Bin.";
            head.Children.Add(ht);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
            // where + which tab
            choose.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            choose.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            choose.Children.Add(scopes); Grid.SetColumn(tabs, 1); choose.Children.Add(tabs);
            choose.Margin = new Thickness(0, 0, 0, 6);
            DockPanel.SetDock(choose, Dock.Top); root.Children.Add(choose);
            // footer: the totals and the one accent action
            close = new Button { Style = Ui.St("Ghost"), Content = "Close", ToolTip = "Close Tidy up (nothing changes)", Padding = new Thickness(12, 6, 12, 6), VerticalAlignment = VerticalAlignment.Center }; close.Click += (s, e) => Close();
            apply = new Button { Style = Ui.St("Accent"), Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Asks once more with a summary" };
            apply.Click += (s, e) => ApplyClicked();
            var fb = new StackPanel { Orientation = Orientation.Horizontal }; fb.Children.Add(close); fb.Children.Add(apply); DockPanel.SetDock(fb, Dock.Right); foot.Children.Add(fb);
            summary.Foreground = Ui.Res("Muted"); foot.Children.Add(summary);
            DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
            root.Children.Add(body);
            Content = root;
            Closed += (s, e) => { if (cts != null) cts.Cancel(); };
            SizeChanged += (s, e) => FitNarrow(e.NewSize.Width);
            BuildChoose();
        }
        bool narrow;
        void FitNarrow(double w) { bool n = w > 0 && w < 760; if (n == narrow) return; narrow = n; BuildChoose(); Fill(); }
        public void SetNarrow(bool n) { narrow = n; Fill(); }   // --snap (it never gets a real size there)

        // ---------------------------------------------------------------- the choosers
        void BuildChoose()
        {
            scopes.Children.Clear(); tabs.Children.Clear();
            Action<string, string, string> scope = (text, path, tip) =>
            {
                var b = new SwitchToggle { Style = Ui.St("Pill"), Content = text, ToolTip = tip, IsChecked = Tidy.Same(path, Folder), Margin = new Thickness(0, 0, 6, 4) };
                b.Click += (s, e) => { Folder = path; BuildChoose(); Scan(); };
                scopes.Children.Add(b);
            };
            if (here != null) scope(narrow ? Trim(Places.Pretty(here), 16) : "This folder: " + Trim(Places.Pretty(here), 28), here, here);
            scope("Downloads", env.Downloads, env.Downloads); scope("Desktop", env.Desktop, env.Desktop);
            Action<string, string> tb = (key, text) =>
            {
                var b = new SwitchToggle { Style = Ui.St("Tab"), Content = text, IsChecked = Tab == key && View == "plan", Height = 34 };
                b.Click += (s, e) => { Tab = key; View = "plan"; BuildChoose(); Fill(); };
                tabs.Children.Add(b);
            };
            tb("sort", narrow ? "Sort" : "Sort loose files"); tb("junk", narrow ? "Junk" : "Clear junk");
            title.Text = View == "history" ? "Past tidies" : "Tidy up " + Places.Pretty(Folder);
        }
        static string Trim(string s, int n) { return s == null || s.Length <= n ? s : s.Substring(0, n - 1) + "…"; }

        // ---------------------------------------------------------------- scanning (a worker; the duplicates after the rest)
        public void Scan()
        {
            if (cts != null) cts.Cancel();
            cts = new CancellationTokenSource(); var stop = cts.Token;
            View = "plan"; SortPlan = null; JunkPlan = null; Fill();
            var folder = Folder; var mode = Mode; var e2 = env; var now = DateTime.UtcNow;
            if (Sync) { Plans(Tidy.PlanSort(folder, mode, e2), Tidy.PlanJunk(folder, e2, now, stop)); Dupes(Find(folder, stop, null)); return; }
            var t = new Thread(() =>
            {
                try { Native.SetThreadPriority(Native.GetCurrentThread(), Native.THREAD_MODE_BACKGROUND_BEGIN); } catch { }
                TidyPlan sp = null, jp = null;
                try { sp = Tidy.PlanSort(folder, mode, e2); jp = Tidy.PlanJunk(folder, e2, now, stop); } catch (Exception x) { sp = sp ?? new TidyPlan { Folder = folder, Blocked = "Couldn't look: " + x.Message }; jp = jp ?? new TidyPlan { Folder = folder, Mode = "junk", Blocked = "Couldn't look: " + x.Message }; }
                if (stop.IsCancellationRequested) return;
                Dispatcher.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) Plans(sp, jp); }));
                if (jp.Blocked != null) return;
                var dr = Find(folder, stop, GameCheck.Busy);
                Dispatcher.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) Dupes(dr); }));
            }) { IsBackground = true, Name = "tidy up", Priority = ThreadPriority.BelowNormal };
            t.Start();
        }
        static DupResult Find(string folder, CancellationToken stop, Func<bool> paused) { try { return HallowFiles.Dupes.Find(new[] { folder }, 1, stop, null, paused); } catch { return null; } }
        public void Plans(TidyPlan sort, TidyPlan junk) { SortPlan = sort; JunkPlan = junk; Fill(); }
        public void Dupes(DupResult r)
        {
            if (JunkPlan == null) return;
            var g = Tidy.Duplicates(r, env);
            var i = JunkPlan.Groups.FindIndex(x => x.Key == "dupes"); if (i >= 0) JunkPlan.Groups[i] = g; else JunkPlan.Groups.Add(g);
            Fill();
        }
        // re-sort by type / by month (the junk list stays)
        void SetMode(string m)
        {
            Mode = m; c.S.TidyMode = m; c.SaveSettingsSoon();
            if (Sync || Snap.On) { if (!Snap.On) SortPlan = Tidy.PlanSort(Folder, Mode, env); Fill(); return; }
            var folder = Folder; var e2 = env;
            new Thread(() => { TidyPlan p; try { p = Tidy.PlanSort(folder, m, e2); } catch (Exception x) { p = new TidyPlan { Folder = folder, Blocked = x.Message }; } Dispatcher.BeginInvoke(new Action(() => { if (Folder == folder && Mode == m) { SortPlan = p; Fill(); } })); }) { IsBackground = true }.Start();
        }

        // ---------------------------------------------------------------- the plan view
        TidyPlan Current { get { return Tab == "junk" ? JunkPlan : SortPlan; } }
        public void Fill()
        {
            BuildChoose();
            choose.Visibility = View == "plan" ? Visibility.Visible : Visibility.Collapsed;
            if (View == "result") { ShowResultView(); return; }
            if (View == "history") { ShowHistoryView(); return; }
            foot.Visibility = Visibility.Visible;
            var sp = new StackPanel();
            if (Tab == "sort") sp.Children.Add(SortOptions());
            var plan = Current;
            var list = new StackPanel();
            if (plan == null) list.Children.Add(Note("Looking..."));
            else if (plan.Blocked != null) list.Children.Add(Note(plan.Blocked));
            else
            {
                foreach (var g in plan.Groups.Where(g => g.Items.Count > 0 || g.Busy)) list.Children.Add(GroupBlock(g));
                var none = plan.Groups.Where(g => g.Items.Count == 0 && !g.Busy).Select(g => g.Title.ToLowerInvariant()).ToList();
                if (plan.Groups.All(g => g.Items.Count == 0 && !g.Busy)) list.Children.Add(Note(Tab == "sort" ? "Nothing to sort here - no loose files that Tidy up would move." : "No junk found here."));
                else if (none.Count > 0) list.Children.Add(Small("Nothing found: " + string.Join(", ", none) + ".", new Thickness(10, 4, 10, 4)));
            }
            var card = new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(16), Padding = new Thickness(6, 6, 6, 6), Child = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
            var dock = new DockPanel();
            DockPanel.SetDock(sp, Dock.Top); dock.Children.Add(sp);
            var skipped = plan == null ? null : plan.SkippedText();
            if (skipped != null) { var sk = Small(skipped, new Thickness(4, 8, 4, 0)); DockPanel.SetDock(sk, Dock.Bottom); dock.Children.Add(sk); }
            dock.Children.Add(card);
            body.Content = dock;
            UpdateTotals();
        }
        UIElement SortOptions()
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var modes = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var kv in new[] { new[] { "type", "By type" }, new[] { "month", "By month" } })
            {
                var key = kv[0];
                var b = new SwitchToggle { Style = Ui.St("Pill"), Content = kv[1], IsChecked = Mode == key, Margin = new Thickness(0, 0, 6, 0), ToolTip = key == "type" ? "Pictures, Videos, Music, Documents, Archives, Installers, Code, Other" : "A folder per month, like 2026-11" };
                b.Click += (s, e) => SetMode(key);
                modes.Children.Add(b);
            }
            DockPanel.SetDock(modes, Dock.Left); row.Children.Add(modes);
            if (env.IsDownloads(Folder))
            {
                var sw = Ui.Switch(narrow ? "Keep sorting new downloads" : "Keep sorting new downloads (a minute after they finish)", c.S.TidyRule, v => c.SetTidyRule(v));
                sw.Margin = new Thickness(16, 0, 0, 0); sw.HorizontalAlignment = HorizontalAlignment.Right; sw.VerticalAlignment = VerticalAlignment.Center;
                sw.ToolTip = "Off unless you turn it on. Only files that arrive after you turn it on, never a download still in progress; a notice with Undo after each batch.";
                row.Children.Add(sw);
            }
            return row;
        }
        static TextBlock Note(string t) { return new TextBlock { Text = t, Margin = new Thickness(12, 14, 12, 14), TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Muted") }; }
        static TextBlock Small(string t, Thickness m) { var s = Ui.Small(t); s.Margin = m; return s; }

        FrameworkElement GroupBlock(TidyGroup g)
        {
            var sp = new StackPanel { Margin = new Thickness(4, 4, 4, 10) };
            var head = new DockPanel { Margin = new Thickness(2, 2, 2, 4) };
            var cb = new SwitchBox { Style = Ui.St("Tick"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 10, 0), IsEnabled = !g.Busy && g.Items.Count > 0, ToolTip = "Tick or untick everything in this group" };
            cb.IsChecked = g.Items.Count > 0 && g.Items.All(i => i.On) ? true : g.Items.Any(i => i.On) ? (bool?)null : false;
            cb.Click += (s, e) => { bool on = !g.Items.All(i => i.On); foreach (var i in g.Items) i.On = on; Fill(); };
            DockPanel.SetDock(cb, Dock.Left); head.Children.Add(cb);
            var ic = Icons.Make(g.Icon ?? "folder", 14, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ic, Dock.Left); head.Children.Add(ic);
            var size = new TextBlock { Text = g.Busy || g.Items.All(i => i.IsDir) ? "" : Fmt.Size(g.Bytes), Foreground = Ui.Res("Muted"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) };
            DockPanel.SetDock(size, Dock.Right); head.Children.Add(size);
            if (g.Review)
            {
                var chip = new Border { Background = Ui.Res("PanelHi"), CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "Review", FontSize = 11, Foreground = Ui.Res("Muted") }, ToolTip = "Nothing here is ticked unless you tick it" };
                DockPanel.SetDock(chip, Dock.Right); head.Children.Add(chip);
            }
            var tt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var count = g.Busy ? "" : "  ·  " + Fmt.Count(g.Items.Count, g.Items.All(i => i.IsDir) && g.Items.Count > 0 ? "folder" : "file");
            tt.Children.Add(new TextBlock { Text = g.Title + count, FontWeight = FontWeights.SemiBold, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });
            tt.Children.Add(new TextBlock { Text = g.Busy ? "Looking for identical files... (low priority, pauses during games)" : g.Hint, Foreground = Ui.Res("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
            head.Children.Add(tt);
            sp.Children.Add(head);
            if (g.Busy) return sp;
            bool open = expanded.Contains(g.Key); int show = open ? g.Items.Count : Math.Min(g.Items.Count, 5);
            foreach (var it in g.Items.Take(show)) sp.Children.Add(ItemRow(it, g));
            if (g.Items.Count > 5)
            {
                var more = new Button { Style = Ui.St("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(40, 2, 0, 0), Padding = new Thickness(8, 3, 8, 3), Content = open ? "Show fewer" : "Show all " + g.Items.Count.ToString("N0"), FontSize = 11.5 };
                more.Click += (s, e) => { if (!expanded.Remove(g.Key)) expanded.Add(g.Key); Fill(); };
                sp.Children.Add(more);
            }
            return sp;
        }
        FrameworkElement ItemRow(TidyItem it, TidyGroup g)
        {
            var row = new Border { Padding = new Thickness(36, 3, 8, 3), CornerRadius = new CornerRadius(9), Background = Brushes.Transparent, ToolTip = it.Path + (it.Dest != null ? "\n-> " + it.Dest : "") };
            var d = new DockPanel();
            var cb = new SwitchBox { Style = Ui.St("Tick"), IsChecked = it.On, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            cb.Click += (s, e) => { it.On = cb.IsChecked == true; UpdateTotals(); };
            DockPanel.SetDock(cb, Dock.Left); d.Children.Add(cb);
            var size = new TextBlock { Text = it.IsDir ? "" : Fmt.Size(it.Size), Foreground = Ui.Res("Muted"), FontSize = 11.5, Width = narrow ? 64 : 80, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(size, Dock.Right); d.Children.Add(size);
            var name = new TextBlock { Text = it.Name, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            string second = it.IsMove ? (it.Note ?? null) : Join(Places.Pretty(Path.GetDirectoryName(it.Path)) == Places.Pretty(Folder) && !it.IsDir && g.Key != "dupes" && g.Key != "big" && g.Key != "temp" ? null : ShortFolder(Path.GetDirectoryName(it.Path)), it.Note);
            if (second == null) { d.Children.Add(name); }
            else
            {
                var two = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; two.Children.Add(name);
                two.Children.Add(new TextBlock { Text = second, Foreground = Ui.Res("Muted"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
                d.Children.Add(two);
            }
            row.Child = d;
            row.MouseEnter += (s, e) => row.Background = Ui.Res("HoverBg"); row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) Reveal(it.Path); };
            return row;
        }
        static string Join(string a, string b) { if (string.IsNullOrEmpty(a)) return string.IsNullOrEmpty(b) ? null : b; return string.IsNullOrEmpty(b) ? a : a + "  ·  " + b; }
        string ShortFolder(string dir) { if (dir == null) return null; var p = env.Profile; if (p != null && Tidy.Under(dir, p)) return "~" + dir.Substring(p.TrimEnd('\\').Length); return dir; }
        // double-click a row: its folder in the window Tidy up was opened from, the item selected
        void Reveal(string path)
        {
            if (main == null || Snap.On || Paths.TestMode) return;
            var dir = Path.GetDirectoryName(path.TrimEnd('\\')); if (dir == null) return;
            main.ActivePane.Navigate(dir); main.ActivePane.SelectWhenThere(new[] { Path.GetFileName(path.TrimEnd('\\')) }, null); main.Activate();
        }

        public int MoveCount { get { return SortPlan == null ? 0 : SortPlan.Ticked.Count(); } }
        public List<TidyItem> TickedJunk { get { return JunkPlan == null ? new List<TidyItem>() : JunkPlan.Ticked.ToList(); } }
        // only the open tab is applied
        public List<TidyItem> ToApply { get { var p = Current; return p == null || p.Blocked != null ? new List<TidyItem>() : p.Ticked.ToList(); } }
        void UpdateTotals()
        {
            var l = ToApply;
            if (Tab == "sort")
            {
                int folders = l.Select(i => Path.GetDirectoryName(i.Dest)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                summary.Text = l.Count == 0 ? "Nothing ticked." : "Move " + Fmt.Count(l.Count, "file") + " into " + Fmt.Count(folders, "folder") + "  ·  undo any time";
                apply.Content = Icons.WithText("broom", l.Count == 0 ? "Sort" : "Sort " + l.Count.ToString("N0") + " files", 13, Accent.FillTextBrush);
            }
            else
            {
                long bytes = l.Sum(i => Math.Max(0, i.Size));
                summary.Text = l.Count == 0 ? "Nothing ticked." : Fmt.Count(l.Count, "item") + " to the Recycle Bin  ·  restore or Undo any time";
                apply.Content = Icons.WithText("broom", l.Count == 0 ? "Free space" : "Free " + Fmt.Size(bytes), 13, Accent.FillTextBrush);
            }
            apply.IsEnabled = l.Count > 0;
        }

        // ---------------------------------------------------------------- apply: asks once more, then works on a worker (STA, for the shell)
        public TidyConfirm MakeConfirm() { return TidyConfirm.For(ToApply, Tab, Folder, IsLoaded ? this : null); }
        public void ApplyClicked()
        {
            var items = ToApply; if (items.Count == 0) return;
            var dlg = MakeConfirm();
            bool ok = Confirm != null ? Confirm(dlg) : dlg.ShowDialog() == true;
            if (Confirm != null) dlg.Close();
            if (!ok) return;
            Run(items);
        }
        public void Run(List<TidyItem> items)
        {
            var trash = c.TrashOf(); var t = (Tab == "sort" ? "Sorted " : "Cleared junk in ") + Places.Pretty(Folder); var folder = Folder; var e2 = env;
            if (Sync) { Done(Tidy.Apply(items, trash, t, folder, e2, null)); return; }
            apply.IsEnabled = false; summary.Text = "Working...";
            var th = new Thread(() =>
            {
                TidyLog log; try { log = Tidy.Apply(items, trash, t, folder, e2, (n, total) => Dispatcher.BeginInvoke(new Action(() => summary.Text = "Working... " + n + " / " + total))); }
                catch (Exception x) { log = new TidyLog { Title = t, Folder = folder, WhenUtc = AutoClean.Stamp(DateTime.UtcNow) }; log.Skipped.Add("Stopped: " + x.Message); log.Summary = log.Text(); }
                Dispatcher.BeginInvoke(new Action(() => Done(log)));
            }) { IsBackground = true, Name = "tidy apply" };
            th.SetApartmentState(ApartmentState.STA); th.Start();
        }
        void Done(TidyLog log) { LastLog = log; LastUndo = null; c.TidyDone(log); ShowResult(log); }

        // ---------------------------------------------------------------- the result (with Undo)
        public void ShowResult(TidyLog log) { LastLog = log; View = "result"; Fill(); }
        void ShowResultView()
        {
            foot.Visibility = Visibility.Collapsed;
            var log = LastLog; var sp = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
            bool undone = LastUndo != null;
            var top = new DockPanel();
            var ic = Icons.Make(undone ? "rotate-left" : "circle-check", 26, Accent.Brush); ic.Margin = new Thickness(0, 2, 16, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); top.Children.Add(ic);
            var tx = new StackPanel();
            tx.Children.Add(new TextBlock { Text = undone ? LastUndo.Text() : log.Text(), FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            tx.Children.Add(new TextBlock { Text = log.Title + "  ·  " + (undone ? "put back" : "just now") + (log.Recycled.Count > 0 && !undone ? "  ·  restore them from the Recycle Bin any time" : ""), Foreground = Ui.Res("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            top.Children.Add(tx);
            sp.Children.Add(top);
            var problems = undone ? LastUndo.Problems : log.Skipped;
            if (problems.Count > 0)
            {
                var l = Ui.Label(undone ? "Couldn't put back" : "Skipped - left exactly where they were"); l.Margin = new Thickness(42, 18, 0, 6); sp.Children.Add(l);
                foreach (var p in problems.Take(8)) sp.Children.Add(new TextBlock { Text = p, FontSize = 12, Margin = new Thickness(42, 1, 0, 1), TextWrapping = TextWrapping.Wrap });
                if (problems.Count > 8) sp.Children.Add(Small("... and " + (problems.Count - 8).ToString("N0") + " more", new Thickness(42, 2, 0, 0)));
            }
            var btns = new WrapPanel { Margin = new Thickness(38, 22, 0, 0) };
            if (!undone && !log.Empty) btns.Children.Add(Ui.Ghost("rotate-left", "Undo", "Move everything back and restore what went to the Recycle Bin", () => UndoLast()));
            btns.Children.Add(Ui.Ghost("clock-rotate-left", "History", "Past tidies", () => ShowHistory()));
            btns.Children.Add(Ui.Ghost("broom", "Tidy up more", "Back to the suggestions", () => { View = "plan"; Scan(); }));
            var done = new Button { Style = Ui.St("Accent"), Content = "Done", Padding = new Thickness(18, 6, 18, 6), Margin = new Thickness(8, 0, 0, 0) }; done.Click += (s, e) => Close();
            btns.Children.Add(done);
            sp.Children.Add(btns);
            body.Content = new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(16), VerticalAlignment = VerticalAlignment.Top, Child = sp };
        }
        public TidyUndoResult UndoLast()
        {
            if (LastLog == null || LastLog.Undone) return null;
            LastUndo = c.UndoTidy(LastLog, this);
            Fill(); return LastUndo;
        }

        // ---------------------------------------------------------------- history
        public void ShowHistory() { View = "history"; Fill(); }
        void ShowHistoryView()
        {
            foot.Visibility = Visibility.Collapsed;
            var list = new StackPanel { Margin = new Thickness(6) };
            var logs = c.TidyLogs.Items;
            if (logs.Count == 0) list.Children.Add(Note("No tidies yet. What Tidy up changes shows up here, and each one can be undone."));
            foreach (var l in logs)
            {
                var log = l;
                var row = new Border { Padding = new Thickness(12, 9, 10, 9), CornerRadius = new CornerRadius(12), Background = Brushes.Transparent };
                var d = new DockPanel();
                var ic = Icons.Make(l.Undone ? "rotate-left" : l.Auto ? "download" : "broom", 14, Ui.Res("Muted")); ic.Margin = new Thickness(0, 3, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
                FrameworkElement right;
                if (!l.Undone && !l.Empty) right = Ui.Ghost("rotate-left", narrow ? null : "Undo", "Move everything back and restore what went to the Recycle Bin", () => { c.UndoTidy(log, this); Fill(); });
                else right = new TextBlock { Text = l.Undone ? "Undone" : "", Foreground = Ui.Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                DockPanel.SetDock(right, Dock.Right); d.Children.Add(right);
                var tx = new StackPanel();
                tx.Children.Add(new TextBlock { Text = l.Title + (l.Auto ? "  (automatic)" : ""), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                tx.Children.Add(new TextBlock { Text = When(l.When) + "  ·  " + (l.Summary ?? l.Text()) + (l.Skipped.Count > 0 ? "  ·  " + l.Skipped.Count + " skipped" : ""), Foreground = Ui.Res("Muted"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
                d.Children.Add(tx); row.Child = d;
                row.MouseEnter += (s, e) => row.Background = Ui.Res("HoverBg"); row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                list.Children.Add(row);
            }
            var dock = new DockPanel();
            var back = Ui.Ghost("arrow-left", "Back to Tidy up", null, () => { View = "plan"; Fill(); }); back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(-8, 0, 0, 8);
            DockPanel.SetDock(back, Dock.Top); dock.Children.Add(back);
            var note = Small("The last " + TidyHistory.Keep + " tidies are kept on this PC. Undo moves files back and restores items from the Recycle Bin (if they're still there).", new Thickness(4, 8, 4, 0));
            DockPanel.SetDock(note, Dock.Bottom); dock.Children.Add(note);
            dock.Children.Add(new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(16), Child = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
            body.Content = dock;
        }
        public static Func<DateTime> Now = () => DateTime.UtcNow;   // --snap sets it
        static string When(DateTime utc)
        {
            if (utc == DateTime.MinValue) return "?";
            var d = Now() - utc;
            if (d.TotalMinutes < 1) return "just now";
            if (d.TotalHours < 1) return Fmt.Count((int)d.TotalMinutes, "minute") + " ago";
            if (d.TotalDays < 1) return Fmt.Count((int)d.TotalHours, "hour") + " ago";
            if (d.TotalDays < 7) return Fmt.Count((int)d.TotalDays, "day") + " ago";
            return utc.ToLocalTime().ToString("d MMM yyyy");
        }
    }

    // ---------------------------------------------------------------- "are you sure?" with the summary
    public class TidyConfirm : Window
    {
        public readonly List<string> Lines;
        public TidyConfirm(string heading, List<string> lines, string note, string okText, Window owner) : this(heading, lines, note, okText, owner, "Tidy up - Hallow Files", "broom") { }
        // 1.7: also the folder mirror's summary (its own title and icon)
        public TidyConfirm(string heading, List<string> lines, string note, string okText, Window owner, string title, string icon)
        {
            Lines = lines;
            Title = title; Width = 540; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            if (owner != null && owner.IsLoaded) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var sp = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var ic = Icons.Make(icon, 18, Ui.Res("Muted")); ic.Margin = new Thickness(0, 2, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); head.Children.Add(ic);
            var h = Ui.Heading(heading); h.TextWrapping = TextWrapping.Wrap; head.Children.Add(h);
            sp.Children.Add(head);
            var list = new StackPanel();
            foreach (var l in lines) list.Children.Add(new TextBlock { Text = l, FontSize = 12.5, Margin = new Thickness(0, 2, 0, 2), TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10, 14, 10), Child = list });
            var n = Ui.Small(note); n.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(n);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var ok = new Button { Content = okText, Style = Ui.St("Accent"), Padding = new Thickness(16, 6, 16, 6), IsDefault = true }; ok.Click += (s, e) => DialogResult = true;
            var cancel = new Button { Content = "Cancel", Style = Ui.St("Btn"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
            btns.Children.Add(ok); btns.Children.Add(cancel); sp.Children.Add(btns);
            Content = sp;
        }
        public static TidyConfirm For(List<TidyItem> items, string tab, string folder, Window owner)
        {
            var lines = new List<string>();
            var moves = items.Where(i => i.IsMove).ToList(); var bin = items.Where(i => !i.IsMove).ToList();
            if (moves.Count > 0)
            {
                var dirs = moves.Select(i => Path.GetFileName(Path.GetDirectoryName(i.Dest))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                lines.Add("Move " + Fmt.Count(moves.Count, "file") + " into " + Fmt.Count(dirs.Count, "folder") + ": " + string.Join(", ", dirs.Take(6)) + (dirs.Count > 6 ? " ..." : ""));
                int renamed = moves.Count(i => Path.GetFileName(i.Dest) != i.Name); if (renamed > 0) lines.Add(Fmt.Count(renamed, "file") + " get \" (2)\" because that name is already taken - nothing is replaced");
            }
            if (bin.Count > 0)
            {
                lines.Add("Move " + Fmt.Count(bin.Count, "item") + " (" + Fmt.Size(bin.Sum(i => Math.Max(0, i.Size))) + ") to the Recycle Bin");
                foreach (var g in bin.GroupBy(i => Kind(i)).OrderByDescending(g => g.Sum(i => i.Size))) lines.Add("    " + g.Key + ": " + Fmt.Count(g.Count(), "item") + (g.Sum(i => i.Size) > 0 ? ", " + Fmt.Size(g.Sum(i => i.Size)) : ""));
            }
            var heading = tab == "sort" ? "Sort " + Places.Pretty(folder) + "?" : "Free " + Fmt.Size(bin.Sum(i => Math.Max(0, i.Size))) + " from " + Places.Pretty(folder) + "?";
            var note = bin.Count > 0 ? "Nothing is deleted for good: anything that can't go to the Recycle Bin (too big, or a drive without one) is skipped and listed. Undo puts everything back." : "Nothing is replaced or deleted. Undo moves every file back.";
            return new TidyConfirm(heading, lines, note, tab == "sort" ? "Sort them" : "Move to the Recycle Bin", owner);
        }
        static string Kind(TidyItem i) { return i.IsDir ? "Empty folders" : Tidy.IsPartial(i.Name) ? "Partial downloads" : Tidy.InstallerExt.Contains(Path.GetExtension(i.Name)) ? "Installers" : "Files"; }
    }

    // ---------------------------------------------------------------- the quiet suggestion bar above a folder
    public class TidyBar : DockPanel
    {
        public readonly string Folder;
        public TidyBar(string folder, string message, Action open, Action dismiss)
        {
            Folder = folder;
            var x = new Button { Style = Ui.St("Ghost"), Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(2, 0, 0, 0), Content = Icons.Make("xmark", 11, Ui.Res("Muted")), ToolTip = "Don't suggest this for this folder again", VerticalAlignment = VerticalAlignment.Center };
            x.Click += (s, e) => dismiss();
            DockPanel.SetDock(x, Dock.Right); Children.Add(x);
            var go = new Button { Style = Ui.St("Ghost"), Padding = new Thickness(10, 5, 12, 5), Content = Icons.WithText("broom", "Tidy up...", 12, Accent.Brush), ToolTip = "See the suggestions - nothing changes until you press Apply", VerticalAlignment = VerticalAlignment.Center };
            go.Foreground = Accent.Brush; go.Click += (s, e) => open();
            DockPanel.SetDock(go, Dock.Right); Children.Add(go);
            var ic = Icons.Make("broom", 13, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ic, Dock.Left); Children.Add(ic);
            var text = new TextBlock { Text = message, Foreground = Ui.Res("Muted"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = message };
            Children.Add(text);
            // a narrow pane: the short version ("16 loose files here. Sort them into folders?")
            var shortMsg = message.Split('.')[0] + ". Sort them into folders?";
            SizeChanged += (s, e) => text.Text = e.NewSize.Width > 0 && e.NewSize.Width < 640 ? shortMsg : message;
        }
    }

    // ---------------------------------------------------------------- after the rule sorted a batch: a notice with Undo (bottom right,
    // never takes focus, goes away by itself)
    public class TidyNotice : Window
    {
        readonly DispatcherTimer hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        public TidyNotice(string msg, Action undo)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;
            WinFlags.NoActivate(this, false);
            var d = new DockPanel();
            var ic = Icons.Make("broom", 15, Accent.Brush); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            var u = new Button { Style = Ui.St("Ghost"), Content = Icons.WithText("rotate-left", "Undo", 12, Accent.Brush), Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(10, 4, 10, 4), VerticalAlignment = VerticalAlignment.Center };
            u.Click += (s, e) => { hide.Stop(); Close(); undo(); };
            DockPanel.SetDock(u, Dock.Right); d.Children.Add(u);
            d.Children.Add(new TextBlock { Text = msg, Foreground = Ui.Res("Text"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 340, VerticalAlignment = VerticalAlignment.Center });
            Content = new Border { Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 10, 10, 10), Child = d };
            hide.Tick += (s, e) => { hide.Stop(); Close(); };
        }
        public void Pop()
        {
            Show(); UpdateLayout();
            var wa = SystemParameters.WorkArea; Left = wa.Right - ActualWidth - 18; Top = wa.Bottom - ActualHeight - 18;
            hide.Start();
        }
    }
}
