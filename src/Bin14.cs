// Hallow Files 1.4 - a better Recycle Bin: filters (when it was deleted, what kind, how big, where from) and sorting for the bin
// view, per-drive sizes with Windows' maximum for each drive, "Undo last delete" (the newest items deleted together - also from
// Explorer - after showing what comes back), a warning before Hallow itself moves a lot to the bin, and an opt-in auto-clean of
// items older than N days (at most once a day, never during games, never anything newer). All of it works on an IRecycleBin, so
// the tests run every rule on a fake bin and never on the real one.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowFiles
{
    // ---------------------------------------------------------------- filters
    public static class BinKinds
    {
        public static readonly HashSet<string> Documents = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".pdf", ".doc", ".docx", ".docm", ".xls", ".xlsx", ".xlsm", ".ppt", ".pptx", ".odt", ".ods", ".odp", ".rtf", ".txt", ".md", ".csv", ".epub", ".pages", ".numbers", ".key", ".one", ".xps" };
        public static readonly HashSet<string> Archives = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".bz2", ".xz", ".zst", ".cab", ".iso", ".img", ".wim" };
        static readonly HashSet<string> RawPictures = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".cr2", ".cr3", ".nef", ".arw", ".dng", ".orf", ".rw2", ".raf", ".psd", ".svg" };
        public static readonly string[] Keys = { "any", "pictures", "video", "audio", "documents", "archives", "folders" };
        public static string Label(string k)
        {
            switch (k) { case "pictures": return "Pictures"; case "video": return "Video"; case "audio": return "Music and audio"; case "documents": return "Documents"; case "archives": return "Archives"; case "folders": return "Folders"; default: return "Any kind"; }
        }
        public static string Of(FileEntry e)
        {
            if (e.IsDir) return "folders";
            var x = e.Ext;
            if (PreviewPane.ImageExt.Contains(x) || RawPictures.Contains(x)) return "pictures";
            if (MediaPreview.VideoExt.Contains(x)) return "video";
            if (MediaPreview.AudioExt.Contains(x)) return "audio";
            if (Documents.Contains(x)) return "documents";
            if (Archives.Contains(x)) return "archives";
            return "other";
        }
    }

    public class BinFilter
    {
        public static Func<DateTime> Now = () => DateTime.Now;   // local; tests set it
        public string When = "any";    // any | today | week (the last 7 days) | older (more than 7 days ago)
        public string Kind = "any";    // BinKinds.Keys
        public string Size = "any";    // any | small (< 1 MB) | medium (1-100 MB) | large (100 MB - 1 GB) | huge (> 1 GB)
        public string From;            // null = anywhere; "C:\" = that drive; else a folder (and what's under it)
        public bool Active { get { return When != "any" || Kind != "any" || Size != "any" || From != null; } }
        public void Clear() { When = Kind = Size = "any"; From = null; }
        public static readonly string[] WhenKeys = { "any", "today", "week", "older" }, SizeKeys = { "any", "small", "medium", "large", "huge" };
        public static string WhenLabel(string k) { switch (k) { case "today": return "Deleted today"; case "week": return "This week (7 days)"; case "older": return "Older than a week"; default: return "Any time"; } }
        public static string SizeLabel(string k) { switch (k) { case "small": return "Under 1 MB"; case "medium": return "1 - 100 MB"; case "large": return "100 MB - 1 GB"; case "huge": return "Over 1 GB"; default: return "Any size"; } }
        public bool Passes(FileEntry e) { return Passes(e, Now()); }
        public bool Passes(FileEntry e, DateTime nowLocal)
        {
            if (When != "any")
            {
                if (e.Modified <= 0) return false;
                var d = DateTime.FromFileTimeUtc(e.Modified).ToLocalTime();
                if (When == "today" && d.Date != nowLocal.Date) return false;
                if (When == "week" && (nowLocal - d).TotalDays > 7) return false;
                if (When == "older" && (nowLocal - d).TotalDays <= 7) return false;
            }
            if (Kind != "any" && BinKinds.Of(e) != Kind) return false;
            if (Size != "any")
            {
                long s = e.Size, mb = 1024L * 1024;
                if (Size == "small" && s >= mb) return false;
                if (Size == "medium" && (s < mb || s >= 100 * mb)) return false;
                if (Size == "large" && (s < 100 * mb || s >= 1024 * mb)) return false;
                if (Size == "huge" && s < 1024 * mb) return false;
            }
            if (From != null)
            {
                var f = (e.RelFolder ?? "").TrimEnd('\\'); var want = From.TrimEnd('\\');
                if (!f.Equals(want, StringComparison.OrdinalIgnoreCase) && !f.StartsWith(want + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }
        // "From" choices: every drive the items came from, then the folders most items came from (at most 12)
        public static List<KeyValuePair<string, string>> FromChoices(IEnumerable<FileEntry> items)
        {
            var l = items.ToList(); var r = new List<KeyValuePair<string, string>>();
            foreach (var g in l.GroupBy(e => BinStats.DriveOf(e), StringComparer.OrdinalIgnoreCase).Where(g => g.Key.Length > 0).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
                r.Add(new KeyValuePair<string, string>(g.Key, "Drive " + g.Key.TrimEnd('\\') + "  (" + g.Count().ToString("N0") + ")"));
            foreach (var g in l.Where(e => !string.IsNullOrEmpty(e.RelFolder)).GroupBy(e => e.RelFolder.TrimEnd('\\'), StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Take(12))
                if (g.Key.Length > 3) r.Add(new KeyValuePair<string, string>(g.Key, Places.Pretty(g.Key) + "  (" + g.Count().ToString("N0") + ")"));
            return r;
        }
    }

    // ---------------------------------------------------------------- per-drive sizes
    public class BinDrive { public string Drive; public int Count; public long Bytes; public long Max = -1; }
    public static class BinStats
    {
        // the drive an item's bin is on = the drive it was deleted from (its $R file stays on that volume)
        public static string DriveOf(FileEntry e)
        {
            foreach (var s in new[] { e.RelFolder, e.Tag as string })
            {
                if (string.IsNullOrEmpty(s) || s.StartsWith("::")) continue;
                try { if (Path.IsPathRooted(s)) { var r = Path.GetPathRoot(s); if (!string.IsNullOrEmpty(r) && r != "\\") return r.Length == 2 && r[1] == ':' ? r + "\\" : r.ToUpperInvariant(); } } catch { }
            }
            return "";
        }
        public static List<BinDrive> PerDrive(IEnumerable<FileEntry> items, Func<string, long> max)
        {
            var r = items.GroupBy(DriveOf, StringComparer.OrdinalIgnoreCase).Select(g => new BinDrive { Drive = g.Key, Count = g.Count(), Bytes = g.Sum(e => Math.Max(0, e.Size)) }).OrderBy(d => d.Drive.Length == 0 ? 1 : 0).ThenBy(d => d.Drive, StringComparer.OrdinalIgnoreCase).ToList();
            if (max != null) foreach (var d in r) if (d.Drive.Length > 0) { try { d.Max = max(d.Drive); } catch { d.Max = -1; } }
            return r;
        }
        public static string Text(BinDrive d)
        {
            var s = (d.Drive.Length == 0 ? "Elsewhere" : d.Drive.TrimEnd('\\')) + "  " + Fmt.Count(d.Count, "item") + ", " + Fmt.Size(d.Bytes);
            if (d.Max > 0) s += " of " + Fmt.Size(d.Max) + " max";
            else if (d.Max == -2) s += " (bin off: deletes right away)";
            return s;
        }
    }

    // ---------------------------------------------------------------- undo last delete
    public static class UndoDelete
    {
        public const double GapSeconds = 5;
        // the newest items deleted together: newest first, each within GapSeconds of the one before it (a long delete of many
        // files is one batch); items with no date deleted are never picked
        public static List<FileEntry> LastBatch(IEnumerable<FileEntry> items, double gapSeconds)
        {
            var l = items.Where(e => e.Modified > 0).OrderByDescending(e => e.Modified).ToList();
            var r = new List<FileEntry>(); if (l.Count == 0) return r;
            r.Add(l[0]); long gap = (long)(gapSeconds * 10000000);
            for (int i = 1; i < l.Count; i++) { if (l[i - 1].Modified - l[i].Modified <= gap) r.Add(l[i]); else break; }
            return r;
        }
        public static string Ago(long ft, DateTime nowUtc)
        {
            var d = nowUtc - DateTime.FromFileTimeUtc(ft);
            if (d.TotalSeconds < 60) return "just now";
            if (d.TotalMinutes < 60) return Fmt.Count((int)d.TotalMinutes, "minute") + " ago";
            if (d.TotalHours < 24) return Fmt.Count((int)d.TotalHours, "hour") + " ago";
            return Fmt.Count((int)d.TotalDays, "day") + " ago";
        }
    }

    // ---------------------------------------------------------------- big-delete warning
    public class DeleteSize { public int Items; public long Bytes; public bool Partial; }
    public static class BigDelete
    {
        // everything that would go to the bin: the items, plus everything inside folders (links / junctions not followed); stops
        // counting after maxMs (Partial = "at least")
        public static DeleteSize Measure(IEnumerable<string> paths, int maxMs)
        {
            var r = new DeleteSize(); var sw = System.Diagnostics.Stopwatch.StartNew(); var dirs = new Stack<string>();
            foreach (var p in paths)
            {
                var e = DirLister.Stat(p.TrimEnd('\\')) ?? (Directory.Exists(p) ? new FileEntry(Path.GetDirectoryName(p.TrimEnd('\\')), Path.GetFileName(p.TrimEnd('\\')), Native.AttrDirectory, 0, 0) : null);
                if (e == null) continue;
                r.Items++;
                if (!e.IsDir) { r.Bytes += e.Size; continue; }
                if ((e.Attr & Native.AttrReparse) == 0) dirs.Push(p);
            }
            while (dirs.Count > 0)
            {
                if (sw.ElapsedMilliseconds > maxMs) { r.Partial = true; break; }
                var d = dirs.Pop();
                DirLister.List(d, CancellationToken.None, batch =>
                {
                    foreach (var e in batch)
                    {
                        r.Items++;
                        if (!e.IsDir) r.Bytes += e.Size;
                        else if ((e.Attr & Native.AttrReparse) == 0) dirs.Push(e.FullPath);
                    }
                }, 4096, 1000);
            }
            return r;
        }
        public static bool IsBig(DeleteSize s, int maxItems, double maxGb) { return s != null && (s.Items > maxItems || s.Bytes > (long)(maxGb * 1024 * 1024 * 1024)); }
        public static string Text(DeleteSize s)
        {
            return (s.Partial ? "At least " : "") + Fmt.Count(s.Items, "item") + " (" + (s.Partial ? "at least " : "") + Fmt.Size(s.Bytes) + ")";
        }
    }

    // ---------------------------------------------------------------- auto-clean
    public class AutoCleanResult { public bool Ran, SkippedForGame; public int Count; public long Bytes; public string Error, Note; }
    public static class AutoClean
    {
        // strictly older than days (by date deleted); anything newer, or with no date, is never picked
        public static List<FileEntry> Pick(IEnumerable<FileEntry> items, DateTime nowUtc, int days)
        {
            var cutoff = nowUtc.AddDays(-Math.Max(1, days));
            return items.Where(e => e.Modified > 0 && DateTime.FromFileTimeUtc(e.Modified) < cutoff).ToList();
        }
        // at most once a day: not again within 24 hours of the last run (a last run "in the future" - the clock went back - counts as long ago)
        public static bool Due(bool on, string lastUtc, DateTime nowUtc)
        {
            if (!on) return false;
            DateTime last; if (!DateTime.TryParse(lastUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out last)) return true;
            if (last > nowUtc.AddHours(1)) return true;
            return nowUtc - last >= TimeSpan.FromHours(24);
        }
        public static string Stamp(DateTime nowUtc) { return nowUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture); }
        // one run: never while a game is running (asked before listing and again just before deleting)
        public static AutoCleanResult Run(IRecycleBin bin, int days, DateTime nowUtc, Func<bool> gameBusy)
        {
            var r = new AutoCleanResult();
            if (gameBusy != null && gameBusy()) { r.SkippedForGame = true; return r; }
            List<FileEntry> all; try { all = bin.List(); } catch (Exception e) { r.Error = e.Message; return r; }
            var pick = Pick(all, nowUtc, days);
            if (pick.Count > 0 && gameBusy != null && gameBusy()) { r.SkippedForGame = true; return r; }
            r.Ran = true;
            if (pick.Count > 0) { r.Error = bin.Delete(pick); r.Count = pick.Count; r.Bytes = pick.Sum(e => Math.Max(0, e.Size)); }
            r.Note = r.Error != null ? "Recycle Bin auto-clean didn't finish: " + r.Error
                : r.Count == 0 ? "Recycle Bin auto-clean: nothing older than " + Fmt.Count(days, "day") + "."
                : "Recycle Bin auto-clean removed " + Fmt.Count(r.Count, "item") + " (" + Fmt.Size(r.Bytes) + ") deleted more than " + Fmt.Count(days, "day") + " ago.";
            return r;
        }
    }

    // ---------------------------------------------------------------- a confirmation that shows what it's about (undo last delete, big deletes)
    public class ConfirmList : Window
    {
        public ConfirmList(string title, string heading, IList<string> lines, string note, string okText, bool warn, Window owner)
        {
            Title = title + " - Hallow Files"; Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            if (owner != null && owner.IsLoaded) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var sp = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var ic = Icons.Make(warn ? "triangle-exclamation" : "trash-can-arrow-up", 18, warn ? Pal.B("#E8B04B") : Ui.Res("Muted")); ic.Margin = new Thickness(0, 2, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); head.Children.Add(ic);
            head.Children.Add(Ui.Heading(heading));
            sp.Children.Add(head);
            if (lines != null && lines.Count > 0)
            {
                var list = new StackPanel();
                foreach (var l in lines) list.Children.Add(new TextBlock { Text = l, FontSize = 12, Margin = new Thickness(0, 1, 0, 1), TextTrimming = TextTrimming.CharacterEllipsis });
                sp.Children.Add(new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 4, 0, 4), Child = new ScrollViewer { MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list } });
            }
            if (!string.IsNullOrEmpty(note)) sp.Children.Add(Ui.Small(note));
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var ok = new Button { Content = okText, Style = Ui.St("Accent"), Padding = new Thickness(14, 6, 14, 6), IsDefault = !warn }; ok.Click += (s, e) => DialogResult = true;
            var cancel = new Button { Content = "Cancel", Style = Ui.St("Btn"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0), IsCancel = true, IsDefault = warn };
            btns.Children.Add(ok); btns.Children.Add(cancel); sp.Children.Add(btns);
            Content = sp;
        }
        // undo last delete: what comes back (at most 12 names, then "and N more")
        public static ConfirmList ForUndo(List<FileEntry> batch, DateTime nowUtc, Window owner)
        {
            var lines = batch.Take(12).Select(e => e.Name + (e.IsDir ? "\\" : "") + "   -   " + (string.IsNullOrEmpty(e.RelFolder) ? "?" : e.RelFolder)).ToList();
            if (batch.Count > 12) lines.Add("... and " + (batch.Count - 12).ToString("N0") + " more");
            var heading = "Bring back " + Fmt.Count(batch.Count, "item") + " deleted " + UndoDelete.Ago(batch[0].Modified, nowUtc) + "?";
            return new ConfirmList("Undo last delete", heading, lines, Fmt.Size(batch.Sum(e => Math.Max(0, e.Size))) + " in all. Each goes back to the folder it was deleted from (Windows' own Restore) - also items deleted in Explorer.", "Restore", false, owner);
        }
        public static ConfirmList ForBigDelete(DeleteSize s, int selected, Window owner)
        {
            var lines = new List<string> { Fmt.Count(selected, "selected item") + " with everything inside: " + BigDelete.Text(s) };
            return new ConfirmList("Big delete", "Move " + BigDelete.Text(s) + " to the Recycle Bin?", lines,
                "That's more than your big-delete limit (Settings). If it's too big for the Recycle Bin, Windows asks before deleting anything for good.", "Move to the Recycle Bin", true, owner);
        }
    }

    // ---------------------------------------------------------------- the bar at the top of the Recycle Bin view
    // a combo choice: its value and what it says (ToString, so the closed combo shows the words)
    public class Opt { public string Key { get; set; } public string Label { get; set; } public override string ToString() { return Label; } }

    public class BinBar : StackPanel
    {
        readonly MainWindow w; readonly Controller c; readonly Pane p; readonly Tab t;
        readonly System.Windows.Controls.WrapPanel drives = new System.Windows.Controls.WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        readonly ComboBox when = new ComboBox(), kind = new ComboBox(), size = new ComboBox(), from = new ComboBox(), sort = new ComboBox();
        readonly TextBlock summary = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly Button clear; readonly TextBlock note = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        bool syncing; public List<BinDrive> Drives = new List<BinDrive>();
        static readonly string[][] Sorts = { new[] { "date", "1", "Newest deleted first" }, new[] { "date", "0", "Oldest deleted first" }, new[] { "size", "1", "Biggest first" }, new[] { "folder", "0", "Original location" }, new[] { "name", "0", "Name" }, new[] { "type", "0", "Type" } };

        public BinBar(MainWindow w, Controller c, Pane p, Tab t)
        {
            this.w = w; this.c = c; this.p = p; this.t = t;
            // row 1 (1.5, the Hallow Hub look): a page title with what's in it, quiet actions and Restore as the one filled button
            var top = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(btns, Dock.Right);
            btns.Children.Add(Btn("rotate-left", "Undo delete", "Bring back the last thing deleted - from here or Explorer (Ctrl+Shift+Z); shows what first", () => w.UndoLastDelete(), false));
            btns.Children.Add(Btn("folder-open", "Restore to...", "Put the selected items into a folder you choose", () => w.RestoreSelectedTo(p, null), false));
            btns.Children.Add(Btn("trash", "Empty", "Delete everything in the Recycle Bin for good (asks first)", () => w.EmptyRecycleBin(p), false));
            btns.Children.Add(Btn("trash-can-arrow-up", "Restore", "Put the selected items back where they were deleted from", () => w.RestoreSelected(p), true));
            top.Children.Add(btns);
            var head = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 12, 0) };
            head.Children.Add(new TextBlock { Text = "Recycle Bin", FontSize = 18, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            summary.Foreground = Ui.Res("Muted"); summary.Margin = new Thickness(0, 2, 0, 0); head.Children.Add(summary);
            top.Children.Add(head);
            Children.Add(top);
            // row 2: per-drive sizes (and Windows' maximum for each drive)
            drives.Margin = new Thickness(0, 12, 0, 0); Children.Add(drives);
            // row 3: filters and sort (the filter box above narrows by name)
            var row = new System.Windows.Controls.WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            Fill(when, BinFilter.WhenKeys.Select(k => new KeyValuePair<string, string>(k, BinFilter.WhenLabel(k))), "When it was deleted");
            Fill(kind, BinKinds.Keys.Select(k => new KeyValuePair<string, string>(k, BinKinds.Label(k))), "What kind of item");
            Fill(size, BinFilter.SizeKeys.Select(k => new KeyValuePair<string, string>(k, BinFilter.SizeLabel(k))), "How big");
            Fill(from, new[] { new KeyValuePair<string, string>("", "From anywhere") }, "The drive or folder it was deleted from");
            Fill(sort, Sorts.Select(s => new KeyValuePair<string, string>(s[0] + ":" + s[1], s[2])), "Sort");
            foreach (var cb in new[] { when, kind, size, from }) { row.Children.Add(cb); cb.SelectionChanged += (s, e) => Changed(); }
            var sl = Icons.Make("arrow-down-wide-short", 12, Ui.Res("Muted")); sl.Margin = new Thickness(8, 0, 6, 0); sl.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(sl);
            row.Children.Add(sort); sort.SelectionChanged += (s, e) => SortChanged();
            clear = new Button { Style = Ui.St("Flat"), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(4, 2, 0, 2), Content = Icons.WithText("xmark", "Clear filters", 11, Ui.Res("Muted")), ToolTip = "Show everything in the Recycle Bin", VerticalAlignment = VerticalAlignment.Center };
            clear.Click += (s, e) => { t.BinFilter.Clear(); p.FilterBox.Text = ""; p.ApplyBinFilter(); };
            row.Children.Add(clear);
            Children.Add(row);
            note.Foreground = Ui.Res("Muted"); Children.Add(note);
            Sync(); Update();
            SizeChanged += (s, e) => Fit(e.NewSize.Width);
        }
        readonly List<Tuple<Button, string, string>> actionBtns = new List<Tuple<Button, string, string>>(); bool compact;
        // 1.5: ghost buttons; the main one (Restore) filled with the accent
        Button Btn(string icon, string text, string tip, Action a, bool main)
        {
            var b = new Button { Style = Ui.St(main ? "Accent" : "Ghost"), Padding = main ? new Thickness(14, 6, 14, 6) : new Thickness(10, 6, 10, 6), Margin = new Thickness(main ? 8 : 2, 0, 0, 0), ToolTip = text + " - " + tip, VerticalAlignment = VerticalAlignment.Center, Tag = main ? "main" : null };
            b.Content = Icons.WithText(icon, text, 12, IconBrush(main)); b.Click += (s, e) => a(); actionBtns.Add(Tuple.Create(b, icon, text)); return b;
        }
        static Brush IconBrush(bool main) { return main ? (Brush)Accent.FillTextBrush : Ui.Res("Ghosted"); }
        // a narrow pane (dual pane, preview on): the actions show their icons only (the tooltips keep the words)
        void Fit(double width)
        {
            bool c2 = width > 0 && width < 640; if (c2 == compact) return; compact = c2;
            foreach (var t3 in actionBtns) { var main = (t3.Item1.Tag as string) == "main"; t3.Item1.Content = compact ? (object)Icons.Make(t3.Item2, 13, IconBrush(main)) : Icons.WithText(t3.Item2, t3.Item3, 12, IconBrush(main)); }
        }
        static void Fill(ComboBox cb, IEnumerable<KeyValuePair<string, string>> items, string tip)
        {
            cb.Style = Ui.St("Combo"); cb.Margin = new Thickness(0, 2, 6, 2); cb.MinWidth = 120; cb.ToolTip = tip; cb.FontSize = 12;
            cb.SelectedValuePath = "Key"; cb.ItemsSource = items.Select(kv => new Opt { Key = kv.Key, Label = kv.Value }).ToList();
        }
        // the combos show the tab's filter and sort
        public void Sync()
        {
            syncing = true;
            try
            {
                var f = t.BinFilter;
                when.SelectedValue = f.When; kind.SelectedValue = f.Kind; size.SelectedValue = f.Size;
                FromItems(); from.SelectedValue = f.From ?? "";
                var key = t.Sort + ":" + (t.Desc ? "1" : "0"); if (!Sorts.Any(s => s[0] + ":" + s[1] == key)) key = Sorts.Any(s => s[0] == t.Sort) ? Sorts.First(s => s[0] == t.Sort)[0] + ":" + Sorts.First(s => s[0] == t.Sort)[1] : "date:1";
                sort.SelectedValue = key;
                clear.Visibility = f.Active || p.FilterBox.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            finally { syncing = false; }
        }
        void FromItems()
        {
            var items = t.Model == null ? new List<FileEntry>() : t.Model.All.ToList();
            var l = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("", "From anywhere") };
            l.AddRange(BinFilter.FromChoices(items));
            if (t.BinFilter.From != null && !l.Any(x => string.Equals(x.Key, t.BinFilter.From, StringComparison.OrdinalIgnoreCase))) l.Add(new KeyValuePair<string, string>(t.BinFilter.From, Places.Pretty(t.BinFilter.From)));
            from.ItemsSource = l.Select(kv => new Opt { Key = kv.Key, Label = kv.Value }).ToList();
        }
        void Changed()
        {
            if (syncing) return;
            var f = t.BinFilter;
            f.When = when.SelectedValue as string ?? "any"; f.Kind = kind.SelectedValue as string ?? "any"; f.Size = size.SelectedValue as string ?? "any";
            var fr = from.SelectedValue as string; f.From = string.IsNullOrEmpty(fr) ? null : fr;
            p.ApplyBinFilter();
        }
        void SortChanged()
        {
            if (syncing) return;
            var k = sort.SelectedValue as string; if (k == null) return; var parts = k.Split(':');
            p.SetSort(parts[0], parts[1] == "1");
        }
        // after a listing: the drives and the "From" choices
        public void Update()
        {
            var items = t.Model == null ? new List<FileEntry>() : t.Model.All.ToList();
            Drives = BinStats.PerDrive(items, c.Bin.MaxBytes);
            drives.Children.Clear();
            summary.Text = t.Model != null && t.Model.Loading && items.Count == 0 ? "Reading the Recycle Bin..." : Drives.Count == 0 ? "The Recycle Bin is empty." : Fmt.Count(items.Count, "item") + ", " + Fmt.Size(Drives.Sum(d => d.Bytes)) + (Drives.Count > 1 ? " on " + Drives.Count + " drives" : "");
            foreach (var d in Drives) drives.Children.Add(Chip(d));
            drives.Visibility = Drives.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            syncing = true; try { var keep = t.BinFilter.From ?? ""; FromItems(); from.SelectedValue = keep; } finally { syncing = false; }
            var s = c.S;
            note.Text = s.AutoClean ? "Auto-clean is on: items deleted more than " + Fmt.Count(s.AutoCleanDays, "day") + " ago are emptied once a day (never during games)." + (string.IsNullOrEmpty(s.AutoCleanNote) ? "" : "  Last: " + s.AutoCleanNote) : "";
            note.Visibility = note.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        UIElement Chip(BinDrive d)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Icons.Make("hard-drive", 11, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 6, 0); ic.VerticalAlignment = VerticalAlignment.Center; sp.Children.Add(ic);
            sp.Children.Add(new TextBlock { Text = d.Drive.Length == 0 ? "Elsewhere" : d.Drive.TrimEnd('\\'), FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = Fmt.Count(d.Count, "item") + "  " + Fmt.Size(d.Bytes) + (d.Max > 0 ? " of " + Fmt.Size(d.Max) : d.Max == -2 ? "  (bin off)" : ""), FontSize = 12, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center });
            if (d.Max > 0) sp.Children.Add(new ProgressBar { Style = Ui.St("Prog"), Width = 54, Maximum = 100, Value = Math.Min(100, d.Bytes * 100.0 / d.Max), Foreground = Ui.Res("Muted"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = Math.Round(d.Bytes * 100.0 / d.Max) + "% of the most Windows keeps in this drive's Recycle Bin" });
            return new Border { Child = sp, Padding = new Thickness(10, 5, 12, 5), Margin = new Thickness(0, 0, 8, 4), CornerRadius = new CornerRadius(12), Background = Ui.Res("Panel"), ToolTip = BinStats.Text(d) };
        }
    }
}
