// Hallow Files 1.12 - the two-way sync window (Compare > "Sync both ways...", Ctrl+K, the View menu): saved pairs, what would happen
// file by file with a tick on each, clashes with a choice, deletions first in the list - then a summary to say yes to, progress with
// Stop, and Undo. Opening it, looking and choosing never change a file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowFiles
{
    public partial class SyncWindow : Window
    {
        readonly Controller c; public string Left, Right;
        public SyncPairs Pairs; public SyncPair Pair; public SyncPlan Plan; public SyncResult Last; public TidyUndoResult LastUndo;
        public bool Busy, Sync;                     // Sync: tests / --snap: everything on this thread
        public string Filter = "all"; int shown = 400;
        public Func<TidyConfirm, bool> Confirm;     // tests: answers the summary (null = ask)
        CancellationTokenSource cts;
        readonly TextBlock leftPath = PathText(), rightPath = PathText(), summary = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        readonly ComboBox pick = new ComboBox(); bool filling;
        readonly WrapPanel chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        readonly StackPanel notes = new StackPanel(), rows = new StackPanel();
        readonly Button save, forget, again, newest, undo, go;
        static readonly string[] Filters = { "all", "clash", "delete", "right", "left", "off" };

        // one sync window at a time: two of them could run the same pair at once
        static SyncWindow current;
        public static SyncWindow Open(Controller c, string l, string r, SyncPair pair, Window owner)
        {
            if (current != null) { if (current.Busy) { current.Activate(); return current; } current.Close(); }
            var w = new SyncWindow(c, l, r, pair, owner); current = w; w.Closed += (s, e) => { if (current == w) current = null; };
            w.Show(); w.Start(); return w;
        }
        static TextBlock PathText() { return new TextBlock { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }; }

        public SyncWindow(Controller controller, string left, string right, SyncPair pair, Window owner)
        {
            c = controller; Pairs = SyncPairs.Load();
            Title = "Hallow Files - Two-way sync"; Width = 940; Height = 680; MinWidth = 640; MinHeight = 420; Owner = owner; WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var root = new DockPanel { Margin = new Thickness(18, 14, 18, 14) };
            var head = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            head.ColumnDefinitions.Add(new ColumnDefinition()); head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); head.ColumnDefinitions.Add(new ColumnDefinition());
            Func<string, TextBlock, int, StackPanel> side = (label, t, col) => { var sp = new StackPanel(); sp.Children.Add(Ui.Label(label)); sp.Children.Add(t); Grid.SetColumn(sp, col); return sp; };
            head.Children.Add(side("LEFT", leftPath, 0)); head.Children.Add(side("RIGHT", rightPath, 2));
            var ar = Icons.Make("arrow-right-arrow-left", 16, Ui.Res("Muted")); ar.Margin = new Thickness(18, 14, 18, 0); Grid.SetColumn(ar, 1); head.Children.Add(ar);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            pick.Style = Ui.St("Combo"); pick.Width = 230; pick.Margin = new Thickness(0, 0, 8, 4); AutomationProperties.SetName(pick, "Saved pairs");
            pick.SelectionChanged += (s, e) => { if (!filling && pick.SelectedItem is ComboBoxItem) Use(((ComboBoxItem)pick.SelectedItem).Tag as SyncPair); };
            bar.Children.Add(pick);
            save = Ui.Ghost("floppy-disk", "Save this pair...", "Give these two folders a name: Hallow Files then remembers how they looked after each sync, which is what lets it tell a deleted file from a new one", () => SaveAsk()); bar.Children.Add(save);
            forget = Ui.Ghost("trash-can", "Forget pair", "Remove the saved pair and what's remembered about it - the files stay", () => ForgetAsk()); bar.Children.Add(forget);
            again = Ui.Ghost("arrows-rotate", "Look again", "Compare the two folders again", () => Start()); bar.Children.Add(again);
            DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);
            DockPanel.SetDock(notes, Dock.Top); root.Children.Add(notes);
            DockPanel.SetDock(chips, Dock.Top); root.Children.Add(chips);

            var foot = new StackPanel { Margin = new Thickness(0, 10, 0, 0) }; summary.Foreground = Ui.Res("Muted"); foot.Children.Add(summary);
            var acts = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            acts.Children.Add(MakeOld());   // 1.13
            undo = Ui.Ghost("rotate-left", "Undo sync", "Send the copies to the Recycle Bin and bring back what the sync replaced or deleted", () => UndoSync()); acts.Children.Add(undo);
            newest = Ui.Ghost("clock", "Newest for all clashes", "For every clash that's still open, take the file with the newer date", () => { if (Plan != null) { SyncPlanner.UseNewest(Plan, DateTime.UtcNow); Fill(); } }); acts.Children.Add(newest);
            go = new Button { Style = Ui.St("Accent"), Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0) }; go.Click += (s, e) => { if (Busy) { if (cts != null) cts.Cancel(); } else Ask2(); }; acts.Children.Add(go);
            foot.Children.Add(acts); DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
            root.Children.Add(new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(16), Padding = new Thickness(6), Child = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } });
            Content = root;
            Closing += (s, e) => { if (Busy) { e.Cancel = true; if (cts != null) cts.Cancel(); summary.Text = "Stopping..."; } };   // the file that's being copied is finished or taken back first
            Closed += (s, e) => { if (cts != null) cts.Cancel(); };
            if (pair != null && Snap.On && Pairs.Items.All(x => x.Id != pair.Id)) Pairs.Items.Add(pair);
            Set(left, right, pair ?? (left == null ? null : Pairs.Find(left, right)));
        }
        void Set(string l, string r, SyncPair p)
        {
            if (p != null) p = Pairs.Items.FirstOrDefault(x => x.Id == p.Id) ?? p;   // this window's own copy: that's the one that's saved after a run
            Pair = p; if (p != null) { l = p.Left; r = p.Right; } Left = l; Right = r; Plan = null; Last = null; LastUndo = null; Old = new List<SyncOldRun>(); oldText = null; shown = 400; Filter = "all";
            leftPath.Text = l ?? ""; leftPath.ToolTip = l; rightPath.Text = r ?? ""; rightPath.ToolTip = r;
            filling = true; pick.Items.Clear();
            if (p == null) pick.Items.Add(new ComboBoxItem { Content = Pairs.Items.Count == 0 ? "No saved pairs yet" : "Not saved", IsSelected = true });
            foreach (var x in Pairs.Items.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)) pick.Items.Add(new ComboBoxItem { Content = x.Name, Tag = x, ToolTip = x.Left + "  -  " + x.Right, IsSelected = x == p });
            filling = false; Fill();
        }
        public void Use(SyncPair p) { if (p == null || p == Pair || Busy) return; Set(null, null, p); Start(); }
        void SaveAsk()
        {
            if (Busy || Pair != null || Left == null) return;
            var box = new TextBox { Style = Ui.St("Field"), Margin = new Thickness(0, 12, 0, 0), Text = Path.GetFileName(Left.TrimEnd('\\')) }; AutomationProperties.SetName(box, "Name"); box.SelectAll();
            var a = new Ask("Save this pair", "A name for these two folders:", "Save", "Cancel", false, box);
            a.AddNote("Hallow Files remembers the size and date of their files after each sync, on this PC only.");
            if (HallowFiles.Ask.Show(a, this) && box.Text.Trim().Length > 0) SavePair(box.Text.Trim());
        }
        public void SavePair(string name) { var bad = SyncPlanner.Check(Left, Right); if (bad != null) { summary.Text = bad; return; } Set(null, null, Pairs.Add(name, Left, Right)); Start(); }
        void ForgetAsk()
        {
            if (Busy || Pair == null || !HallowFiles.Ask.Confirm(this, "Forget \"" + Pair.Name + "\"?", "The saved pair and what's remembered about it go. The files on both sides stay as they are.", "Forget", "Cancel", false)) return;
            var l = Left; var r = Right; Pairs.Remove(Pair); Set(l, r, null); Start();
        }
        // what's remembered goes, the pair stays: the next sync is a first one (copies and clashes, never a deletion)
        public void StartOver()
        {
            if (Busy || Pair == null || !HallowFiles.Ask.Confirm(this, "Start over with \"" + Pair.Name + "\"?", "What's remembered from the last sync is forgotten. Nothing is deleted: files missing on one side are copied there, and files that differ are yours to decide.", "Start over", "Cancel", false)) return;
            SyncPairs.Forget(Pair); Pair.LastRun = null; Pairs.Save(); Start();
        }

        public void Start()
        {
            if (Busy || Left == null) return;
            if (cts != null) cts.Cancel(); cts = new CancellationTokenSource(); var stop = cts.Token; Plan = null; oldText = null; Fill(); summary.Text = "Looking at both folders...";
            string l = Left, r = Right; var id = Pair == null ? null : Pair.Id;
            Func<SyncPlan> work = () => SyncPlanner.Make(l, r, id == null ? null : SyncState.Load(id), stop, msg => { if (!Sync) Dispatcher.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) summary.Text = msg; })); });
            if (Sync) { Done(work()); LookOld(stop); return; }
            new Thread(() =>
            {
                SyncPlan p; try { p = work(); } catch (Exception e) { p = new SyncPlan { Left = l, Right = r, Blocked = "The folders couldn't be compared: " + e.Message }; }
                Dispatcher.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) { Done(p); LookOld(stop); } }));
            }) { IsBackground = true, Name = "sync look" }.Start();
        }
        public void Done(SyncPlan p)
        {
            Plan = p; shown = 400; if (!Has(Filter)) Filter = "all";
            if (p.State != null && p.Blocked == null && !p.Cancelled && p.Items.Count == 0 && !Snap.On) { if (SyncRun.Remember(p) == null && Pair != null) { Pair.LastRun = p.State.LastRun; Pairs.Save(); } }
            Fill();
        }

        // ---------------------------------------------------------------- the list
        bool Shows(SyncItem i, string f)
        {
            switch (f) { case "clash": return i.Kind == "clash"; case "delete": return i.Deletes || i.Kind == "delete" || i.Kind == "rmdir"; case "right": return i.Kind != "clash" && i.Copies && i.Go > 0; case "left": return i.Kind != "clash" && i.Copies && i.Go < 0; case "off": return false; default: return true; }
        }
        int CountOf(string f) { return Plan == null ? 0 : f == "off" ? Plan.Off.Count : Plan.Items.Count(i => Shows(i, f)); }
        bool Has(string f) { return f == "all" || CountOf(f) > 0; }
        static string FilterText(string f) { switch (f) { case "clash": return "Clashes"; case "delete": return "Deletions"; case "right": return "To the right"; case "left": return "To the left"; case "off": return "Left out"; default: return "Everything"; } }
        public void SetFilter(string f) { Filter = Filters.Contains(f) ? f : "all"; shown = 400; Fill(); }
        static int Order(SyncItem i) { return i.Kind == "clash" ? 0 : i.Kind == "delete" || i.Kind == "rmdir" ? 1 : 2; }

        public void Fill()
        {
            rows.Children.Clear(); notes.Children.Clear(); chips.Children.Clear();
            if (Plan != null && Plan.Blocked != null)
            {
                var sp = new StackPanel { Margin = new Thickness(10, 10, 10, 12) }; sp.Children.Add(Ui.Heading("Not synced"));
                sp.Children.Add(new TextBlock { Text = Plan.Blocked, TextWrapping = TextWrapping.Wrap, LineHeight = 18 });
                if (Plan.CanStartOver && Pair != null) { var b = Ui.Btn("Start over...", "Forget what's remembered - nothing is deleted", StartOver); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(b); }
                rows.Children.Add(sp);
            }
            else if (Plan != null)
            {
                var say = new List<string>(Plan.Notes);
                if (Pair == null) say.Insert(0, "This pair isn't saved, so Hallow Files doesn't know what these folders looked like before. Files missing on one side are copied, never deleted. Save the pair to carry deletions over next time.");
                foreach (var t in say) notes.Children.Add(NoteBar(t, Plan.Big && t == Plan.Notes.LastOrDefault()));
                foreach (var f in Filters)
                {
                    if (!Has(f)) continue; var key = f; var b = new SwitchToggle { Style = Ui.St("Pill"), Content = FilterText(f) + (f == "all" ? "" : " " + CountOf(f).ToString("N0")), Margin = new Thickness(0, 0, 6, 4), IsChecked = f == Filter };
                    b.Click += (s, e) => SetFilter(key); chips.Children.Add(b);
                }
                if (Filter == "delete" && !Busy) { bool on = Plan.Items.Any(i => i.Kind != "clash" && Shows(i, Filter) && i.Go == 0); chips.Children.Add(Ui.Ghost(on ? "check" : "xmark", on ? "Tick all" : "Untick all", on ? "Tick every deletion in this list" : "Untick every deletion in this list", () => TickAll(on))); }
                if (Filter == "off") foreach (var o in Plan.Off.Take(shown)) rows.Children.Add(new TextBlock { Text = o, Margin = new Thickness(8, 4, 8, 4), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = o });
                var list = Plan.Items.Where(i => Shows(i, Filter)).OrderBy(Order).ToList();
                if (list.Count > 0) rows.Children.Add(Row(null));
                foreach (var i in list.Take(shown)) rows.Children.Add(Row(i));
                int total = Filter == "off" ? Plan.Off.Count : list.Count;
                if (total > shown) { var more = Ui.Btn("Show " + Math.Min(400, total - shown) + " more (" + (total - shown).ToString("N0") + " left)", null, () => { shown += 400; Fill(); }); more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(8); rows.Children.Add(more); }
                if (Plan.Items.Count == 0 && Filter != "off") rows.Children.Add(new TextBlock { Text = "Both sides match. Nothing to do.", Margin = new Thickness(8, 12, 8, 12), Foreground = Ui.Res("Muted") });
            }
            Foot();
        }
        static FrameworkElement NoteBar(string t, bool warn)
        {
            var d = new DockPanel(); var ic = Icons.Make(warn ? "triangle-exclamation" : "circle-info", 13, warn ? Pal.B("#F08C2E") : Ui.Res("Muted")); ic.Margin = new Thickness(0, 2, 10, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            d.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, FontSize = 12 });
            return new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 8), Child = d };
        }
        void Foot()
        {
            bool can = Plan != null && Plan.Blocked == null && !Busy;
            pick.IsEnabled = !Busy && Pairs.Items.Count > 0; again.IsEnabled = !Busy && Left != null;
            save.Visibility = Pair == null ? Visibility.Visible : Visibility.Collapsed; save.IsEnabled = !Busy && Left != null; forget.Visibility = Pair != null ? Visibility.Visible : Visibility.Collapsed; forget.IsEnabled = !Busy;
            newest.Visibility = can && Plan.Undecided > 0 ? Visibility.Visible : Visibility.Collapsed;
            undo.Visibility = !Busy && Last != null && Last.Log != null && !Last.Log.Empty && !Last.Log.Undone ? Visibility.Visible : Visibility.Collapsed;
            go.Content = Busy ? "Stop" : "Sync..."; go.IsEnabled = Busy || (can && Plan.Chosen.Any());
            FootOld(); if (Busy) return;
            var l = new List<string>(); if (oldText != null) l.Add(oldText);
            if (LastUndo != null) l.Add(LastUndo.Text() + (LastUndo.Problems.Count > 0 ? " " + string.Join("; ", LastUndo.Problems.Take(3)) : ""));
            else if (Last != null) { l.Add((Last.Error ?? (Last.Stopped ? "Stopped. " : "Done. ") + SyncRun.Text(Last)) + (Last.Log.Skipped.Count > 0 ? "  \u00b7  " + Fmt.Count(Last.Log.Skipped.Count, "item") + " left alone: " + string.Join("; ", Last.Log.Skipped.Take(3)) : "")); if (Last.Log.Moves.Count > 0) l.Add("One side has no Recycle Bin: its old copies are in its " + SyncDisk.AsideName + " folder."); }
            if (Plan != null && Plan.Blocked == null) l.Add((Plan.Items.Count > 0 && !Plan.Chosen.Any() && Plan.Undecided == 0 ? "Nothing is ticked" : Plan.Counts()) + (Plan.Off.Count > 0 ? "  \u00b7  " + Plan.Off.Count.ToString("N0") + " left out" : ""));
            if (Pair != null && Pair.LastRun != null && Last == null) l.Add("Last sync: " + Fmt.Date(StampOf(Pair.LastRun)));
            summary.Text = string.Join("\n", l);
        }
        static long StampOf(string s) { var d = Tidy.ParseUtc(s); return d.HasValue ? d.Value.ToFileTimeUtc() : 0; }

        // what the choice on a row does, in words
        public static string What(SyncItem i)
        {
            if (i.Fixed) return "Rename one of them"; if (i.Go == 0) return i.Kind == "clash" ? "Decide" : "Leave"; var to = i.Go > 0 ? "right" : "left";
            if (i.Kind == "recase") return "Rename on the " + to; if (i.Kind == "mkdir") return "New folder on the " + to; if (i.Kind == "rmdir") return "Remove empty folder"; if (i.Deletes) return "Delete on the " + to;
            return i.Replaces ? "Replace on the " + to : "Copy to the " + to;
        }
        FrameworkElement Row(SyncItem i)
        {
            var g = new Grid { Margin = new Thickness(4, 2, 4, 2) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            foreach (var w in new[] { 2.6, 1.5, 1.9, 1.5 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
            Func<string, int, Brush, bool, TextBlock> cell = (text, col, fg, bold) => { var t = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = fg, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(4, 2, 4, 2), FontSize = i == null ? 11 : 12, VerticalAlignment = VerticalAlignment.Center, ToolTip = i == null ? null : text }; Grid.SetColumn(t, col); g.Children.Add(t); return t; };
            if (i == null) { cell("NAME", 1, Ui.Res("Muted"), true); cell("LEFT", 2, Ui.Res("Muted"), true); cell("WHAT HAPPENS", 3, Ui.Res("Muted"), true); cell("RIGHT", 4, Ui.Res("Muted"), true); return g; }
            var name = new StackPanel { Margin = new Thickness(4, 2, 4, 2), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(name, 1); g.Children.Add(name);
            name.Children.Add(new TextBlock { Text = i.Rel, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = i.Rel });
            name.Children.Add(new TextBlock { Text = i.Why, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = i.Why, Foreground = Ui.Res("Muted"), FontSize = 11 });
            Func<SyncFile, string> side = f => f == null ? "-" : (f.Dir ? "folder" : Fmt.Size(f.Size) + "\n" + Fmt.Date(f.Time));
            cell(side(i.L), 2, i.L != null ? Ui.Res("Text") : Ui.Res("Muted"), i.Go > 0 && i.L != null); cell(side(i.R), 4, i.R != null ? Ui.Res("Text") : Ui.Res("Muted"), i.Go < 0 && i.R != null);
            var what = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 2, 4, 2) };
            Action paint = () => { what.Text = What(i); what.ToolTip = what.Text; what.Foreground = i.Go == 0 ? Ui.Res("Muted") : i.Deletes || i.Kind == "rmdir" ? Pal.B("#E05A64") : i.Go > 0 ? Pal.B("#3E8BF5") : Pal.B("#F08C2E"); };
            paint();
            if (i.Kind != "clash")
            {
                var tick = new SwitchBox { Style = Ui.St("Tick"), IsChecked = i.Go != 0, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; AutomationProperties.SetName(tick, i.Rel);
                int dir = Way(i);
                tick.Click += (s, e) => { i.Go = tick.IsChecked == true ? dir : 0; paint(); Foot(); }; tick.IsEnabled = !Busy; g.Children.Add(tick);
                Grid.SetColumn(what, 3); g.Children.Add(what); return g;
            }
            var col3 = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(col3, 3); g.Children.Add(col3); col3.Children.Add(what);
            if (i.Fixed) return g;
            var choice = new WrapPanel(); col3.Children.Add(choice); var grp = "clash" + i.GetHashCode();
            foreach (var kv in new[] { new KeyValuePair<int, string>(1, i.L == null ? "Delete" : i.R == null ? "Keep" : "Left"), new KeyValuePair<int, string>(0, "Skip"), new KeyValuePair<int, string>(-1, i.R == null ? "Delete" : i.L == null ? "Keep" : "Right") })
            {
                int v = kv.Key; var r = new SwitchRadio { Style = Ui.St("Pill"), Content = kv.Value, GroupName = grp, IsChecked = i.Go == v, Padding = new Thickness(9, 2, 9, 2), FontSize = 11, Margin = new Thickness(2, 0, 2, 2), IsEnabled = !Busy };
                AutomationProperties.SetName(r, kv.Value + ": " + i.Rel); r.Click += (s, e) => { i.Go = v; paint(); Foot(); }; choice.Children.Add(r);
            }
            return g;
        }

        // which way an item goes when it's ticked (a deletion goes to the side that still has the file)
        static int Way(SyncItem i)
        {
            if (i.Go != 0) return i.Go; if (i.Default != 0) return i.Default; bool del = i.Kind == "delete" || i.Kind == "rmdir";
            return i.L == null ? (del ? 1 : -1) : i.R == null ? (del ? -1 : 1) : 0;
        }
        // everything under the chosen filter at once (never clashes: those are decided one by one, or by date)
        public void TickAll(bool on) { if (Busy || Plan == null) return; foreach (var i in Plan.Items.Where(i => i.Kind != "clash" && Shows(i, Filter)).ToList()) i.Go = on ? Way(i) : 0; Fill(); }

        // ---------------------------------------------------------------- the run
        public TidyConfirm MakeConfirm()
        {
            var lines = new List<string> { "Left      " + Left, "Right    " + Right, "" }; lines.AddRange(Plan.Lines());
            var del = Plan.Deletes; if (del.Count > 0) { lines.Add(""); lines.Add("To delete:"); foreach (var d in del.Take(10)) lines.Add("    " + d.To.Rel + (d.Go > 0 ? "  (right)" : "  (left)")); if (del.Count > 10) lines.Add("    ... and " + (del.Count - 10).ToString("N0") + " more - see Deletions in the list"); }
            var bare = new[] { Left, Right }.Where(r => SyncTrash.NoBin(c.TrashOf(), r) != null).ToList();
            var note = "Nothing is deleted for good: deleted files and replaced copies go to the Recycle Bin." + (bare.Count > 0 ? " " + string.Join(" and ", bare) + (bare.Count == 1 ? " has" : " have") + " no Recycle Bin, so there they're moved into the folder " + SyncDisk.AsideName + "." : "") + " Undo puts everything back.";
            return new TidyConfirm("Sync these two folders?", lines, note, "Sync", IsLoaded ? this : null, "Two-way sync - Hallow Files", "arrow-right-arrow-left");
        }
        public void Ask2()
        {
            if (Busy || Plan == null || Plan.Blocked != null || !Plan.Chosen.Any()) return;
            var dlg = MakeConfirm(); bool ok = Confirm != null ? Confirm(dlg) : dlg.ShowDialog() == true; if (Confirm != null) dlg.Close(); if (!ok) return;
            var del = Plan.Deletes.Count;
            if (del >= 50 || (Plan.Big && del > 0)) if (!HallowFiles.Ask.Confirm(this, "Delete " + Fmt.Count(del, "file") + "?", "That's a lot of the files in this pair. Go ahead only if you really deleted them on the other side.", "Delete them", "Cancel", true)) return;
            Run();
        }
        public void Run()
        {
            var plan = Plan; var trash = c.TrashOf(); var bin = c.Bin; Busy = true; Last = null; LastUndo = null; cts = new CancellationTokenSource(); var stop = cts.Token; Fill(); summary.Text = "Syncing...";
            int total = plan.Chosen.Count(); long bytes = plan.Bytes(true) + plan.Bytes(false); int tick = 0;
            Action<int, long, string> say = (n, b, name) => { if (Sync) return; int now = Environment.TickCount; if (now - tick < 200 && now >= tick) return; tick = now; Dispatcher.BeginInvoke(new Action(() => { if (Busy) summary.Text = (stop.IsCancellationRequested ? "Stopping...  " : "Syncing  ") + (n + 1).ToString("N0") + " of " + total.ToString("N0") + "  \u00b7  " + Fmt.Size(b) + " of " + Fmt.Size(bytes) + "  \u00b7  " + name; })); };
            Action<SyncResult> done = r =>
            {
                Busy = false; Last = r; if (Pair != null) { if (r.Error == null && !r.Stopped) Pair.LastRun = plan.State.LastRun; Pair.LastText = SyncRun.Text(r); Pairs.Save(); }
                c.TidyDone(r.Log); Start();
            };
            if (Sync) { done(SyncRun.Go(plan, trash, bin, stop, say)); return; }
            var th = new Thread(() => { var r = SyncRun.Go(plan, trash, bin, stop, say); Dispatcher.BeginInvoke(new Action(() => done(r))); }) { IsBackground = false, Name = "two-way sync" };
            th.SetApartmentState(ApartmentState.STA); th.Start();
        }
        public void UndoSync()
        {
            if (Busy || Last == null || Last.Log == null || Last.Log.Undone) return;
            LastUndo = c.UndoTidy(Last.Log, this); Start();
        }
    }

    public partial class MainWindow
    {
        // the sync window: a saved pair, or the two panes' folders (a saved pair when they are one), or the first saved pair
        public SyncWindow OpenSync(SyncPair pair)
        {
            string l = null, r = null;
            if (pair == null && Dual && Panes.Count > 1 && Panes[0].InRealFolder && Panes[1].InRealFolder) { l = Panes[0].CurrentFolder; r = Panes[1].CurrentFolder; }
            if (pair == null && l == null) pair = SyncPairs.Load().Items.OrderByDescending(p => p.LastRun ?? "").FirstOrDefault();
            if (pair == null && l == null) { c.Flash("arrow-right-arrow-left", "Open the dual pane (F4) with a folder on each side to sync them.", 3.5); return null; }
            return Snap.On || Paths.TestMode ? new SyncWindow(c, l, r, pair, this) : SyncWindow.Open(c, l, r, pair, this);
        }
    }
}
