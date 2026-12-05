// Hallow Files 1.8 tests: sorting by date like Explorer - "Keep folders on top" (Automatic / Always / Never) for every column, the date
// groups (Today ... A long time ago) at their boundaries (midnight, Sunday and Monday weeks, months, years, future and missing dates),
// ascending / descending, search results, the grouped list in a window (both panes, icons view, keyboard, Ctrl+A, folding), a 12,000-item
// temp folder and 100,000 made-up entries; and Hallow Torrents' badges through a FAKE Torrents pipe (the test pipe name - the real Hallow
// Torrents is never asked). Everything is made up, in the generated test folder.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static void New18()
        {
            var keepNow = DateGroups.Now;
            try
            {
                FolderOrderAllColumns18();
                DateBoundaries18();
                GroupedModel18();
                OldSettings18();
                Window18();
                Big18();
                Torrents18();
            }
            finally { DateGroups.Now = keepNow; }
        }

        static readonly DateTime N18 = new DateTime(2026, 11, 25, 15, 0, 0);   // a Wednesday afternoon
        static long Ft18(DateTime local) { return DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime().ToFileTimeUtc(); }
        static FileEntry E18(string name, bool dir, DateTime modified, long size)
        {
            var e = new FileEntry(@"C:\made-up\Downloads", name, dir ? Native.AttrDirectory : Native.AttrArchive, size, Ft18(modified));
            e.Created = Ft18(modified.AddDays(-1)); return e;
        }
        static List<FileEntry> Mixed18()
        {
            return new List<FileEntry> {
                E18("Night.Sky.S01E05.mkv", false, N18.AddHours(-1), 1600), E18("Made Up Show", true, N18.AddHours(-2), 0), E18("Night.Sky.S01E04.mkv", false, N18.AddHours(-3), 1500),
                E18("invoice.pdf", false, N18.AddDays(-1), 40), E18("Lisbon photos", true, N18.AddDays(-1.2), 0), E18("notes.txt", false, N18.AddDays(-2.5), 9),
                E18("Old project", true, N18.AddDays(-9), 0), E18("report.docx", false, N18.AddDays(-10), 300), E18("archive.zip", false, N18.AddDays(-40), 9000),
                E18("2025 taxes", true, N18.AddDays(-400), 0), E18("song.flac", false, N18.AddDays(-401), 5000), E18("ancient.iso", false, new DateTime(2009, 3, 1), 70000) };
        }
        static FolderModel Model18(List<FileEntry> entries, string sort, bool desc, string mode, bool group, bool search)
        {
            var m = new FolderModel(@"C:\made-up\Downloads", Dispatcher.CurrentDispatcher) { Sort = sort, Desc = desc, FoldersOnTop = mode, GroupDates = group, IsSearch = search };
            m.LoadFake(entries); return m;
        }
        static bool SortedBy(List<FileEntry> l, Comparison<FileEntry> c) { for (int i = 1; i < l.Count; i++) if (c(l[i - 1], l[i]) > 0) return false; return true; }
        static bool DirsFirst(List<FileEntry> l) { bool file = false; foreach (var e in l) { if (!e.IsDir) file = true; else if (file) return false; } return true; }

        // ---------------- every column x every "Keep folders on top" choice x both directions
        static void FolderOrderAllColumns18()
        {
            DateGroups.Now = () => N18;
            var keys = new[] { "name", "date", "created", "type", "size", "dims", "duration", "status", "git", "tags", "torrent", "folder" };
            int checkedCount = 0; var bad = new List<string>();
            foreach (var key in keys)
                foreach (var mode in new[] { FolderOrder.Auto, FolderOrder.Always, FolderOrder.Never })
                    foreach (var desc in new[] { true, false })
                    {
                        var m = Model18(Mixed18(), key, desc, mode, false, false); var l = m.View.Items.ToList();
                        bool ff = mode == FolderOrder.Always || (mode == FolderOrder.Auto && key != "date" && key != "created");
                        bool ok = l.Count == 12 && SortedBy(l, Sorter.For(key, desc, ff)) && (!ff || DirsFirst(l)) && m.FoldersFirst == ff;
                        if (!ok) bad.Add(key + "/" + mode + "/" + (desc ? "desc" : "asc"));
                        checkedCount++;
                    }
            Ok(bad.Count == 0, "sort order for " + keys.Length + " columns x Automatic / Always / Never x both directions (" + checkedCount + " orders): folders on top exactly when they should be" + (bad.Count > 0 ? " - wrong: " + string.Join(", ", bad) : ""));
            var d = Model18(Mixed18(), "date", true, FolderOrder.Auto, false, false).View.Items.Select(e => e.Name).ToList();
            Ok(d.Take(4).SequenceEqual(new[] { "Night.Sky.S01E05.mkv", "Made Up Show", "Night.Sky.S01E04.mkv", "invoice.pdf" }), "Automatic + Date modified (newest first): today's folder sits between today's files, like Explorer: " + string.Join(", ", d.Take(4)));
            var n = Model18(Mixed18(), "name", false, FolderOrder.Auto, false, false).View.Items.ToList();
            Ok(DirsFirst(n) && n[0].Name == "2025 taxes", "Automatic + Name: folders on top (like Explorer)");
            var ty = Model18(Mixed18(), "type", false, FolderOrder.Auto, false, false).View.Items.ToList();
            Ok(DirsFirst(ty), "Automatic + Type: folders on top");
            var nv = Model18(Mixed18(), "name", false, FolderOrder.Never, false, false).View.Items.Select(e => e.Name).ToList();
            Ok(nv.IndexOf("Lisbon photos") > nv.IndexOf("invoice.pdf") && nv.IndexOf("Made Up Show") < nv.IndexOf("Night.Sky.S01E04.mkv"), "Never + Name: one A-Z list, folders and files mixed");
            var al = Model18(Mixed18(), "date", true, FolderOrder.Always, false, false).View.Items.ToList();
            Ok(DirsFirst(al) && al[0].Name == "Made Up Show", "Always + Date modified (no groups): every folder first, then the files, each by date");
            var cr = Model18(Mixed18(), "created", true, FolderOrder.Auto, false, false).View.Items.Select(e => e.Name).ToList();
            Ok(cr[1] == "Made Up Show", "Automatic + Date created: mixed too");
            var sm = Model18(Mixed18(), "size", true, FolderOrder.Auto, false, false); sm.SpaceMode = true; sm.Rebuild();
            Ok(!sm.FoldersFirst && sm.View.Items[0].Name == "ancient.iso", "What's using space: biggest first whatever the choice (as before)");
            Ok(FolderOrder.Normalize(null) == "auto" && FolderOrder.Normalize("weird") == "auto" && FolderOrder.Normalize("never") == "never" && FolderOrder.Label("always") == "Always", "unknown choices read as Automatic");
        }

        // ---------------- the date groups at their edges
        static void DateBoundaries18()
        {
            var mon = new DateGroups(N18, DayOfWeek.Monday); var sun = new DateGroups(N18, DayOfWeek.Sunday);
            Func<DateGroups, DateTime, string> L = (g, t) => g.Label(g.Rank(Ft18(t)));
            var today = N18.Date;
            Ok(L(mon, today) == "Today" && L(mon, today.AddTicks(-1)) == "Yesterday", "midnight: 00:00:00 is Today, a tick before is Yesterday");
            Ok(L(mon, today.AddDays(1).AddTicks(-1)) == "Today" && L(mon, today.AddDays(1)) == "In the future", "23:59:59.9999999 is still Today; tomorrow is In the future");
            Ok(L(mon, today.AddDays(-1)) == "Yesterday" && L(mon, today.AddDays(-1).AddTicks(-1)) == "Earlier this week", "the day before yesterday (Monday) is Earlier this week");
            var sunday = new DateTime(2026, 11, 22, 12, 0, 0);
            Ok(L(mon, sunday) == "Last week" && L(sun, sunday) == "Earlier this week", "Sunday 22 Nov: Last week when weeks start on Monday, Earlier this week when they start on Sunday");
            Ok(L(sun, new DateTime(2026, 11, 21, 23, 0, 0)) == "Last week" && L(sun, new DateTime(2026, 11, 15)) == "Last week" && L(sun, new DateTime(2026, 11, 14, 23, 59, 0)) == "Earlier this month", "Sunday weeks: Sun 15 - Sat 21 is Last week, Sat 14 is Earlier this month");
            Ok(L(mon, new DateTime(2026, 11, 16)) == "Last week" && L(mon, new DateTime(2026, 11, 15, 23, 0, 0)) == "Earlier this month", "Monday weeks: Mon 16 starts Last week");
            Ok(L(mon, new DateTime(2026, 11, 1)) == "Earlier this month" && L(mon, new DateTime(2026, 10, 31, 23, 0, 0)) == "Last month" && L(mon, new DateTime(2026, 10, 1)) == "Last month" && L(mon, new DateTime(2026, 9, 30)) == "Earlier this year", "month edges: 1 Nov this month, 31 Oct / 1 Oct last month, 30 Sep earlier this year");
            Ok(L(mon, new DateTime(2026, 1, 1)) == "Earlier this year" && L(mon, new DateTime(2025, 12, 31, 23, 0, 0)) == "2025" && L(mon, new DateTime(2016, 1, 1)) == "2016" && L(mon, new DateTime(2015, 12, 31)) == "A long time ago", "year edges: 1 Jan this year, then 2025 ... 2016 by year, before that A long time ago");
            Ok(mon.Label(mon.Rank(0)) == "No date" && mon.Label(mon.Rank(-5)) == "No date", "a missing date (0) is No date");
            Ok(L(mon, new DateTime(2030, 1, 1)) == "In the future", "a date years ahead is In the future");
            // a Monday with Monday weeks: yesterday (Sunday) is Yesterday, the rest of last week is Last week, nothing is "Earlier this week"
            var m2 = new DateGroups(new DateTime(2026, 11, 23, 9, 0, 0), DayOfWeek.Monday);
            Ok(L(m2, new DateTime(2026, 11, 22, 10, 0, 0)) == "Yesterday" && L(m2, new DateTime(2026, 11, 21, 10, 0, 0)) == "Last week" && L(m2, new DateTime(2026, 11, 16)) == "Last week" && L(m2, new DateTime(2026, 11, 15, 22, 0, 0)) == "Earlier this month", "on the first day of the week: Yesterday, then Last week (no empty 'Earlier this week')");
            // 1 December: yesterday is 30 Nov; earlier in November = Last week / Last month
            var dec1 = new DateGroups(new DateTime(2026, 12, 1, 8, 0, 0), DayOfWeek.Monday);
            Ok(L(dec1, new DateTime(2026, 11, 30, 20, 0, 0)) == "Yesterday" && L(dec1, new DateTime(2026, 11, 29)) == "Last week" && L(dec1, new DateTime(2026, 11, 22)) == "Last month" && L(dec1, new DateTime(2026, 10, 31)) == "Earlier this year", "1 Dec: Yesterday, Last week, then November is Last month");
            // 2 January: December is Last month (of last year), November 2026 is "2026"
            var jan2 = new DateGroups(new DateTime(2027, 1, 2, 8, 0, 0), DayOfWeek.Monday);
            Ok(L(jan2, new DateTime(2026, 12, 15)) == "Last month" && L(jan2, new DateTime(2026, 11, 10)) == "2026" && L(jan2, new DateTime(2027, 1, 1, 9, 0, 0)) == "Yesterday", "2 Jan: last December is Last month, November is 2026");
            // ranks always follow time (newer never gets a later group)
            bool mono = true; long prev = long.MaxValue; int pr = -1;
            for (var t = new DateTime(2027, 3, 1); t > new DateTime(2000, 1, 1); t = t.AddHours(-7)) { var r = mon.Rank(Ft18(t)); if (r < pr) mono = false; pr = r; }
            Ok(mono, "group order always follows the date (every 7 hours back to 2000)");
            Ok(mon.Key(DateGroups.Today) == mon.Key(DateGroups.Today) && mon.Key(DateGroups.Today).Upper == "TODAY", "one key per group (its folded state stays), header in small capitals");
            Ok(new DateGroups(N18, CultureInfo.GetCultureInfo("en-US").DateTimeFormat.FirstDayOfWeek).FirstDay == DayOfWeek.Sunday && new DateGroups(N18, CultureInfo.GetCultureInfo("de-DE").DateTimeFormat.FirstDayOfWeek).FirstDay == DayOfWeek.Monday, "week start from the culture: en-US Sunday, de-DE Monday");
            DateGroups.Now = () => new DateTime(2026, 11, 25, 23, 59, 0); var g1 = DateGroups.Current(); bool s1 = g1.Stale;
            DateGroups.Now = () => new DateTime(2026, 11, 26, 0, 0, 1); bool s2 = g1.Stale;
            Ok(!s1 && s2, "after midnight the groups are out of date (the list works them out again)");
            DateGroups.Now = () => N18;
        }

        // ---------------- a grouped folder model: order, direction, Always, search results, missing dates, live changes
        static void GroupedModel18()
        {
            DateGroups.Now = () => N18;
            var m = Model18(Mixed18(), "date", true, FolderOrder.Auto, true, false);
            var ranks = m.View.Items.Select(e => e.GroupRank).ToList();
            Ok(m.Grouped && SortedBy(m.View.Items.ToList(), (a, b) => a.GroupRank.CompareTo(b.GroupRank)), "grouped, newest first: groups Today -> ... -> A long time ago");
            Ok(m.View.Items.Take(3).All(e => e.GroupRank == DateGroups.Today) && m.View.Items[1].IsDir, "today's folder is in Today, between today's files");
            var asc = Model18(Mixed18(), "date", false, FolderOrder.Auto, true, false);
            Ok(SortedBy(asc.View.Items.ToList(), (x, y) => y.GroupRank.CompareTo(x.GroupRank)) && asc.View.Items[0].Name == "ancient.iso", "ascending: the groups turn round (A long time ago first)");
            var al = Model18(Mixed18(), "date", true, FolderOrder.Always, true, false).View.Items.ToList();
            bool inGroup = true; foreach (var g in al.GroupBy(e => e.GroupRank)) if (!DirsFirst(g.ToList())) inGroup = false;
            Ok(inGroup && al[0].Name == "Made Up Show" && al[3].Name == "Lisbon photos", "Always + groups: folders on top inside each date group");
            var s = Model18(Mixed18(), "date", true, FolderOrder.Never, true, true);
            Ok(s.IsSearch && s.Grouped && s.View.Items[1].Name == "Made Up Show" && s.View.Count == 12, "search results: grouped and mixed the same way");
            s.Filter = "night"; Ok(s.View.Count == 2 && s.View.Items.All(e => e.GroupRank == DateGroups.Today), "...and filtered");
            var nd = Mixed18(); nd[0].Created = 0;
            var c = Model18(nd, "created", true, FolderOrder.Auto, true, false);
            Ok(c.View.Items.Last().Name == "Night.Sky.S01E05.mkv" && c.View.Items.Last().GroupRank == DateGroups.NoDate, "a missing Date created: No date, last when newest first");
            var c2 = Model18(nd, "created", false, FolderOrder.Auto, true, false);
            Ok(c2.View.Items[0].GroupRank == DateGroups.NoDate, "...first when oldest first");
            var off = Model18(Mixed18(), "date", true, FolderOrder.Auto, false, false); Ok(!off.Grouped && off.View.Items[1].IsDir, "Group by date off: no groups, still mixed by date");
            var nm = Model18(Mixed18(), "name", false, FolderOrder.Auto, true, false); Ok(!nm.Grouped, "sorted by name: never grouped");
            // live: a file changed today moves into Today; a new file lands in its group
            var lm = Model18(Mixed18(), "date", true, FolderOrder.Auto, true, false);
            var rep = lm.Find("report.docx"); var now = new FileEntry(rep.Folder, rep.Name, rep.Attr, rep.Size, Ft18(N18.AddMinutes(-5))) { Created = rep.Created };
            lm.Apply(new List<KeyValuePair<string, FileEntry>> { new KeyValuePair<string, FileEntry>("report.docx", now) });
            Ok(lm.View.Items[0].Name == "report.docx" && lm.View.Items[0].GroupRank == DateGroups.Today, "a file saved now jumps to the top of Today");
            var nf = E18("fresh.mkv", false, N18.AddDays(-1).AddHours(2), 10);
            lm.Apply(new List<KeyValuePair<string, FileEntry>> { new KeyValuePair<string, FileEntry>("fresh.mkv", nf) });
            Ok(SortedBy(lm.View.Items.ToList(), lm.Cmp()) && nf.GroupRank == DateGroups.Yesterday, "a new file lands in its group (Yesterday) in order");
            DateGroups.Now = () => N18.AddDays(1);   // the next day: the next change regroups everything
            lm.Apply(new List<KeyValuePair<string, FileEntry>> { new KeyValuePair<string, FileEntry>("notes.txt", null) });
            Ok(lm.Find("report.docx").GroupRank == DateGroups.Yesterday && lm.View.Count == 12, "after midnight: Today's files become Yesterday's");
            DateGroups.Now = () => N18;
        }

        // ---------------- settings from 1.7.x
        static void OldSettings18()
        {
            var f = Path.Combine(Sub("v18\\old"), "settings.json");
            File.WriteAllText(f, "{\"ShowHidden\":true,\"FolderViews\":{\"c:\\\\made-up\\\\downloads\":{\"View\":\"details\",\"Sort\":\"date\",\"Desc\":true,\"Used\":5}}}");
            var s = JsonFile.Read<FilesSettings>(f); s.Fix();
            var fv = s.FolderViews.Values.FirstOrDefault();
            Ok(s.ShowHidden && s.FoldersOnTop == "auto" && s.GroupByDate && s.ShowTorrents, "a 1.7 settings.json loads: Keep folders on top Automatic, Group by date on, Torrents status on");
            Ok(fv != null && fv.Sort == "date" && fv.Desc && fv.FoldersOnTop == null && fv.GroupByDate == null, "...its folder views have no own choice (they follow the global ones)");
            File.WriteAllText(f, "{\"FoldersOnTop\":\"sideways\",\"GroupByDate\":false,\"ShowTorrents\":false}");
            s = JsonFile.Read<FilesSettings>(f); s.Fix();
            Ok(s.FoldersOnTop == "auto" && !s.GroupByDate && !s.ShowTorrents, "an unknown choice reads as Automatic; the switches load");
            var ts = JsonFile.Read<SessionData>(WriteTemp18("{\"Windows\":[{\"Panes\":[{\"Tabs\":[{\"Path\":\"C:\\\\x\",\"Sort\":\"date\"}],\"Active\":0}]}]}"));
            Ok(ts != null && ts.Windows[0].Panes[0].Tabs[0].FoldersOnTop == null && ts.Windows[0].Panes[0].Tabs[0].GroupByDate == null, "a 1.7 session.json: tabs follow the global choices");
            var s2 = new FilesSettings(); s2.Fix(); s2.RememberView(@"C:\made-up\x", "details", "date", true, null, "never", "off");
            var back = JsonFile.Read<FilesSettings>(WriteTemp18(Ser18(s2))); back.Fix();
            var v = back.ViewFor(@"C:\made-up\x"); Ok(v != null && v.FoldersOnTop == "never" && v.GroupByDate == "off", "a folder's own choices are remembered with its view");
        }
        static string WriteTemp18(string json) { var f = Path.Combine(Sub("v18\\json"), Guid.NewGuid().ToString("N") + ".json"); File.WriteAllText(f, json); return f; }
        static string Ser18(FilesSettings s)
        {
            var f = Path.Combine(Sub("v18\\json"), Guid.NewGuid().ToString("N") + ".json"); JsonFile.Write(f, s); return File.ReadAllText(f);
        }

        // ---------------- in a window: groups in both panes, icons view, keyboard, Ctrl+A, folding
        static string Folder18(string name, int extra)
        {
            var d = Sub(name); var now = DateTime.Now;
            Action<string, bool, DateTime> mk = (n, dir, t) =>
            {
                var p = Path.Combine(d, n);
                if (dir) { Directory.CreateDirectory(p); Directory.SetLastWriteTime(p, t); } else { File.WriteAllText(p, n); File.SetLastWriteTime(p, t); }
            };
            mk("today-a.mkv", false, now.AddMinutes(-2)); mk("today folder", true, now.AddMinutes(-3)); mk("today-b.mkv", false, now.AddMinutes(-4));
            mk("older-1.txt", false, now.AddDays(-40)); mk("older folder", true, now.AddDays(-41)); mk("older-2.txt", false, now.AddDays(-42));
            mk("ancient.txt", false, now.AddYears(-20));
            for (int i = 0; i < extra; i++) mk("filler " + i + ".txt", false, now.AddDays(-400 - i));
            return d;
        }
        static List<ListViewItem> Rows18(DependencyObject d) { var l = new List<ListViewItem>(); Walk18(d, l); return l; }
        static void Walk18(DependencyObject d, List<ListViewItem> l) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var ch = VisualTreeHelper.GetChild(d, i); var li = ch as ListViewItem; if (li != null) { l.Add(li); continue; } Walk18(ch, l); } }
        static void Key18(UIElement target, Key k)
        {
            var src = PresentationSource.FromVisual(target); if (src == null) return;
            target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, src, 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, src, 0, k) { RoutedEvent = Keyboard.KeyDownEvent });
            DoEvents();
        }
        static void Window18()
        {
            DateGroups.Now = () => DateTime.Now;
            var dir = Folder18("v18 window", 0);
            var c = new Controller(false, new FakeFileOps()); c.S.FoldersOnTop = FolderOrder.Auto; c.S.GroupByDate = true; c.S.ShowTorrents = false;
            var w = TestWindow(c, dir, true); var p = w.Panes[0];
            try
            {
                p.SetSort("date", true); DoEvents(); w.UpdateLayout();
                var groups = p.List.Items.Groups == null ? new List<string>() : p.List.Items.Groups.Cast<CollectionViewGroup>().Select(g => g.Name.ToString()).ToList();
                Ok(p.IsGrouped && groups.SequenceEqual(new[] { "Today", "Last month", "A long time ago" }) || (p.IsGrouped && groups.Count == 3 && groups[0] == "Today"), "a real folder sorted by date: grouped " + string.Join(" / ", groups));
                var flat = p.List.Items.Cast<FileEntry>().Select(e => e.Name).ToList();
                Ok(flat.Take(3).SequenceEqual(new[] { "today-a.mkv", "today folder", "today-b.mkv" }), "...today's folder between today's files: " + string.Join(", ", flat.Take(3)));
                Ok(flat.SequenceEqual(p.Active.Model.View.Items.Select(e => e.Name)), "...the list's own order is the model's (so Shift-select ranges and Home / End follow the groups)");
                var rows = Rows18(p.List);
                Ok(rows.Count == 7 && rows.All(r => r.DataContext is FileEntry), "rows are only files and folders (" + rows.Count + ") - headers are not items");
                Ok(p.RowFor(p.Active.Model.View.Items[4]) != null, "a row can be found inside its group (focus, rename)");
                // keyboard: Down from the last of Today goes to the first of the next group
                var lastToday = p.Active.Model.Find("today-b.mkv");
                p.List.SelectedItems.Clear(); p.List.SelectedItem = lastToday; var row = p.RowFor(lastToday); if (row != null) { row.Focus(); Keyboard.Focus(row); }
                DoEvents();
                if (row != null) Key18(row, Key.Down);
                var sel = p.List.SelectedItem as FileEntry;
                Ok(sel != null && sel.Name == "older-1.txt", "Down arrow skips the header into the next group: " + (sel == null ? "nothing" : sel.Name));
                var r2 = p.RowFor(sel); if (r2 != null) Key18(r2, Key.Up);
                sel = p.List.SelectedItem as FileEntry;
                Ok(sel != null && sel.Name == "today-b.mkv", "Up arrow back over the header: " + (sel == null ? "nothing" : sel.Name));
                // Ctrl+A (ListBox's own SelectAll): every item, no header
                p.List.SelectAll(); DoEvents();
                Ok(p.List.SelectedItems.Count == 7 && p.List.SelectedItems.Cast<object>().All(o => o is FileEntry), "Ctrl+A selects the 7 items, not the headers");
                // fold "Last month": its rows go away, Down from Today jumps to A long time ago
                var olderRank = p.Active.Model.Find("older-1.txt").GroupRank;   // 1.9: "Last month" in late November, "Earlier this year" in December - whichever the 40-day-old files are in
                var g2 = p.Active.Model.Groups.Key(olderRank); g2.Expanded = false; DoEvents(); w.UpdateLayout(); DoEvents();
                Ok(Rows18(p.List).Count(r => r.IsVisible) == 4, "folding the 40-day-old group hides its 3 rows (" + Rows18(p.List).Count(r => r.IsVisible) + " visible)");
                p.List.SelectedItems.Clear(); p.List.SelectedItem = lastToday; row = p.RowFor(lastToday); if (row != null) { row.Focus(); Keyboard.Focus(row); DoEvents(); Key18(row, Key.Down); }
                sel = p.List.SelectedItem as FileEntry;
                Ok(sel != null && sel.Name == "ancient.txt", "Down skips a folded group: " + (sel == null ? "nothing" : sel.Name));
                p.Active.Model.Rebuild(); DoEvents();
                Ok(!p.Active.Model.Groups.Key(olderRank).Expanded, "a folded group stays folded when the list is rebuilt");
                g2.Expanded = true;
                // ascending, then by name (no groups, folders on top), then back
                p.SetSort("date", false); DoEvents();
                Ok(p.IsGrouped && p.List.Items.Groups.Cast<CollectionViewGroup>().First().Name.ToString() == "A long time ago", "ascending: the oldest group first");
                p.SetSort("name", false); DoEvents();
                Ok(!p.IsGrouped && ((FileEntry)p.List.Items[0]).IsDir && ((FileEntry)p.List.Items[1]).IsDir, "sorted by name: no groups, folders on top (Automatic)");
                p.SetSort("date", true); DoEvents();
                // the View menu choices: this folder and the default
                p.SetFoldersOnTop(FolderOrder.Always); DoEvents();
                Ok(c.S.FoldersOnTop == "always" && p.Active.FoldersOnTop == "always" && ((FileEntry)p.List.Items[0]).Name == "today folder", "Keep folders on top: Always - folders first in each group; saved as the default and for this folder");
                var fv = c.S.ViewFor(dir); Ok(fv != null && fv.FoldersOnTop == "always", "...remembered with the folder's view");
                p.SetGroupByDate(false); DoEvents();
                Ok(!p.IsGrouped && !c.S.GroupByDate && c.S.ViewFor(dir).GroupByDate == "off", "Group by date off: no headers, remembered");
                p.SetGroupByDate(true); p.SetFoldersOnTop(FolderOrder.Auto); DoEvents();
                var menu = w.MakeViewMenu(null);
                var heads = menu.Items.OfType<MenuItem>().Select(mi => mi.Header as string).Where(h => h != null).ToList();
                Ok(heads.Contains("Group by date") && heads.Contains("Automatic (not when sorted by date)") && heads.Contains("Always") && heads.Contains("Never") && heads.Contains("Details") && heads.Contains("Dual pane"), "the View menu has Group by date and the three Keep folders on top choices (and everything it had)");
                // icons view: same order, no headers
                p.SetView("icons"); DoEvents();
                Ok(!p.IsGrouped && ((FileEntry)p.List.Items[1]).Name == "today folder", "icons view: interleaved by date, no headers");
                p.SetView("details"); DoEvents(); Ok(p.IsGrouped, "back to details: grouped again");
                // dual pane: the other pane by name, this one by date
                w.ToggleDual(); DoEvents(); var q = w.Panes[1]; q.Navigate(dir); WaitFor(() => q.Active.Model != null && !q.Active.Model.Loading, 5000); q.SetSort("name", false); DoEvents();
                Ok(p.IsGrouped && !q.IsGrouped, "dual pane: each pane groups on its own (left by date, right by name)");
                q.SetSort("date", true); DoEvents(); Ok(q.IsGrouped && q.List.Items.Groups.Count == 3, "...and the right one groups too when sorted by date");
                // a search in a grouped tab
                p.FilterBox.Text = "today"; DoEvents();
                Ok(p.IsGrouped && p.List.Items.Count == 3 && p.List.Items.Groups.Count == 1, "filtering keeps the groups (only Today left)");
                p.FilterBox.Text = "";
                // session: the tab's own choices are saved
                p.SetFoldersOnTop(FolderOrder.Never); var st = w.State();
                Ok(st.Panes[0].Tabs.Any(t => t.FoldersOnTop == "never"), "the tab's choice goes into the session");
                p.SetFoldersOnTop(FolderOrder.Auto);
            }
            finally { Close(w); }
        }

        // ---------------- big folders stay quick and virtualized
        static void Big18()
        {
            DateGroups.Now = () => DateTime.Now;
            // 100,000 made-up entries over 30 years: sort + group
            var rnd = new Random(18); var now = DateTime.Now; var big = new List<FileEntry>(100000);
            for (int i = 0; i < 100000; i++) { var e = new FileEntry(@"C:\made-up\big", "file " + i + ".bin", i % 9 == 0 ? Native.AttrDirectory : Native.AttrArchive, i, Ft18(now.AddMinutes(-rnd.Next(0, 30 * 365 * 24 * 60)))); big.Add(e); }
            var m = new FolderModel(@"C:\made-up\big", Dispatcher.CurrentDispatcher) { Sort = "date", Desc = true, GroupDates = true };
            var sw = Stopwatch.StartNew(); m.LoadFake(big); var ms = sw.ElapsedMilliseconds;
            sw.Restart(); m.SetSort("date", false); var ms2 = sw.ElapsedMilliseconds;
            Ok(m.View.Count == 100000 && SortedBy(m.View.Items, m.Cmp()) && ms < 1500 && ms2 < 1500, "100,000 made-up entries: sorted and grouped in " + ms + " ms, the other way round in " + ms2 + " ms");
            report.Add("1.8 date groups, 100,000 made-up entries: " + ms + " ms (newest first), " + ms2 + " ms (oldest first)");

            // a 12,000-item temp folder in a window, sorted by date with groups
            var dir = Sub("v18 big"); var t0 = DateTime.Now;
            for (int i = 0; i < 12000; i++) { var f = Path.Combine(dir, "item " + i.ToString("D5") + ".txt"); File.WriteAllBytes(f, new byte[0]); File.SetLastWriteTime(f, t0.AddHours(-i * 3)); }
            for (int i = 0; i < 20; i++) Directory.CreateDirectory(Path.Combine(dir, "folder " + i));
            var c = new Controller(false, new FakeFileOps()); c.S.GroupByDate = true; c.S.FoldersOnTop = FolderOrder.Auto; c.S.ShowTorrents = false;
            var w = TestWindow(c, dir, true); var p = w.Panes[0];
            try
            {
                sw.Restart(); p.SetSort("date", true); DoEvents(); w.UpdateLayout(); var grp = sw.ElapsedMilliseconds;
                var rows = Rows18(p.List).Count;
                Ok(p.IsGrouped && p.List.Items.Count == 12020 && grp < 2000, "12,020-item temp folder grouped by date in " + grp + " ms (" + p.List.Items.Groups.Count + " groups)");
                Ok(rows > 0 && rows < 300, "...still virtualized: " + rows + " rows built, not 12,020");
                sw.Restart(); var lastItem = p.Active.Model.View.Items.Last(); p.List.ScrollIntoView(lastItem); DoEvents(); w.UpdateLayout(); DoEvents();
                var found = p.RowFor(lastItem) != null; var jump = sw.ElapsedMilliseconds;
                Ok(found && Rows18(p.List).Count < 300, "...scrolling to the last item (" + jump + " ms) builds only the rows there");
                sw.Restart(); p.SetSort("date", false); DoEvents(); var flip = sw.ElapsedMilliseconds;
                Ok(flip < 2000, "...flipping to oldest first: " + flip + " ms");
                report.Add("1.8 date groups, 12,020-item temp folder in a window: grouped in " + grp + " ms, flipped in " + flip + " ms, " + rows + " rows built");
                p.SetSort("name", false);
            }
            finally { Close(w); }
        }

        // ---------------- Hallow Torrents' badges through a FAKE Torrents pipe (the test pipe name; never the real app)
        sealed class FakeTorrents18 : IDisposable
        {
            public readonly List<string> Seen = new List<string>(); public Func<string, string> Answer; volatile bool stop; readonly Thread t; public readonly string Name;
            public FakeTorrents18(Func<string, string> answer)
            {
                Answer = answer; Name = Family.PipeName("Torrents");
                t = new Thread(() =>
                {
                    while (!stop)
                    {
                        try
                        {
                            using (var s = new NamedPipeServerStream(Name, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.None))
                            {
                                s.WaitForConnection(); if (stop) break;
                                var buf = new List<byte>(); var one = new byte[1];
                                while (true) { int n = s.Read(one, 0, 1); if (n <= 0 || one[0] == (byte)'\n') break; buf.Add(one[0]); }
                                var line = Encoding.UTF8.GetString(buf.ToArray()); lock (Seen) Seen.Add(line);
                                var b = Encoding.UTF8.GetBytes((Answer(line) ?? "error unknown command") + "\n"); s.Write(b, 0, b.Length); s.Flush();
                                try { s.WaitForPipeDrain(); } catch { }
                            }
                        }
                        catch { Thread.Sleep(20); }
                    }
                }) { IsBackground = true }; t.Start();
                Thread.Sleep(100);
            }
            public void Dispose() { stop = true; try { using (var c = new NamedPipeClientStream(".", Name, PipeDirection.InOut)) { c.Connect(300); } } catch { } t.Join(2000); }
        }
        static string TorrentJson18(string folder, params string[][] items)
        {
            var l = items.Select(i => "{\"hash\":\"" + i[0] + "\",\"name\":" + Family.Json(i[1]) + ",\"savePath\":" + Family.Json(folder) + ",\"state\":\"" + i[2] + "\",\"status\":\"" + i[3] + "\",\"progress\":" + i[4] + ",\"downBps\":" + i[5] + ",\"upBps\":0,\"eta\":" + i[6] + ",\"paused\":" + (i[3] == "paused" ? "true" : "false") + ",\"complete\":" + (i[3] == "seeding" || i[3] == "done" ? "true" : "false") + "}");
            return "ok {\"count\":" + items.Length + ",\"torrents\":[" + string.Join(",", l) + "]}";
        }
        static void Torrents18()
        {
            // parsing and wording (no pipe)
            var p0 = TorrentLink.Parse(TorrentJson18(@"C:\made-up\dl", new[] { "aa", "Show.S01", "Downloading", "downloading", "0.4513", "2097152", "125" }, new[] { "bb", "film.mkv", "Seeding", "seeding", "1", "0", "null" }, new[] { "cc", "Paused one", "Paused", "paused", "0.2", "0", "null" }, new[] { "dd", "bad", "Error", "error", "0", "0", "null" }));
            Ok(p0 != null && p0.Count == 4 && p0[0].Text == "Downloading 45%" && p0[0].Pct == "45%" && p0[0].Icon == "download" && p0[1].Text == "Seeding" && p0[1].Icon == "circle-check" && p0[2].Text == "Paused 20%" && p0[2].Icon == "pause" && p0[3].Icon == "triangle-exclamation", "the badges: arrow with 45%, tick for seeding, pause, warning for errors");
            Ok(p0[0].Tip.Contains("Down 2.0 MB/s") && p0[0].Tip.Contains("2 min left"), "the tooltip has the speed and the time left: " + p0[0].Tip.Replace("\n", " | "));
            Ok(TorrentLink.Parse(null) == null && TorrentLink.Parse("error unknown command") == null && TorrentLink.Parse("ok {bad json") == null, "an older Torrents (unknown command) or garbage: no badges, no error");
            Ok(new TorrentItem { Status = "done" }.Text == "Completed" && new TorrentItem { Status = "queued" }.Text == "Queued" && new TorrentItem { Status = "checking" }.Text == "Checking", "Completed, Queued, Checking");
            Ok(Family.PipeName("Torrents").Contains(".test"), "tests use a pipe of their own - the real Hallow Torrents is never asked");

            // not running: answers at once with nothing
            var sw = Stopwatch.StartNew(); var none = TorrentLink.Query(); var noneMs = sw.ElapsedMilliseconds;
            Ok(none == null && noneMs < 500, "Torrents not running: no answer, in " + noneMs + " ms (no waiting for a pipe that isn't there)");

            var dir = Sub("v18 torrents"); Directory.CreateDirectory(Path.Combine(dir, "Made.Up.Show.S01")); File.WriteAllText(Path.Combine(dir, "made-up-film.mkv"), "x"); File.WriteAllText(Path.Combine(dir, "plain.txt"), "x");
            string answer = TorrentJson18(dir, new[] { "1111222233334444", "made.up.show.s01", "Downloading", "downloading", "0.45", "1048576", "60" }, new[] { "5555666677778888", "Made-Up-Film.mkv", "Seeding", "seeding", "1", "0", "null" }, new[] { "9999", "not here", "Queued", "queued", "0", "0", "null" });
            var fake = new FakeTorrents18(l => l == "files-status" ? answer : l.StartsWith("pause ") || l.StartsWith("resume ") ? "ok {}" : l == "open transfers" ? "ok" : null);
            var c = new Controller(false, new FakeFileOps()); c.S.ShowTorrents = true; c.S.Columns = new List<string> { "torrent", "date", "size" };
            TorrentWatch.EverySeconds = 3;
            var w = TestWindow(c, dir, true); var p = w.Panes[0];
            try
            {
                WaitFor(() => p.Active.Model.Find("Made.Up.Show.S01") != null && p.Active.Model.Find("Made.Up.Show.S01").Torrent != null, 5000);
                var show = p.Active.Model.Find("Made.Up.Show.S01"); var film = p.Active.Model.Find("made-up-film.mkv"); var plain = p.Active.Model.Find("plain.txt");
                Ok(show.Torrent != null && show.TorrentText == "Downloading 45%" && show.TorrentPct == "45%", "a folder Torrents is downloading gets the badge (names match whatever the case): " + show.TorrentText);
                Ok(film.Torrent != null && film.TorrentText == "Seeding" && plain.Torrent == null, "a seeding file gets the tick; other files nothing");
                Ok(c.Torrents.Running, "a folder with torrent items: asked again every few seconds");
                Ok(p.VisibleColumnKeys.Contains("torrent"), "the optional Torrent column is there when chosen");
                Ok(Cols.All.Contains("torrent") && !Cols.Default.Contains("torrent") && Cols.Label("torrent") == "Torrent", "...it's optional (not in the default columns)");
                // pause / resume / show - only the commands Torrents already has
                TorrentLink.Pause(show.Torrent.Hash, true); TorrentLink.Pause(film.Torrent.Hash, false); TorrentLink.ShowInTorrents();
                List<string> seen; lock (fake.Seen) seen = fake.Seen.ToList();
                Ok(seen.Contains("pause 1111222233334444") && seen.Contains("resume 5555666677778888") && seen.Contains("open transfers"), "right-click: pause <hash>, resume <hash>, open transfers (" + string.Join(" / ", seen.Distinct()) + ")");
                // progress changes show up
                answer = answer.Replace("\"progress\":0.45", "\"progress\":0.9");
                c.Torrents.Kick(); WaitFor(() => show.TorrentText == "Downloading 90%", 4000);
                Ok(show.TorrentText == "Downloading 90%", "the next answer updates the badge: " + show.TorrentText);
                // status.json never carries a torrent's name or the folder
                c.WriteStatus(true); Thread.Sleep(200); var stf = Path.Combine(Paths.Dir, "status.json"); var stj = File.Exists(stf) ? File.ReadAllText(stf) : "";
                Ok(stj.Length > 0 && stj.IndexOf("Made.Up", StringComparison.OrdinalIgnoreCase) < 0 && stj.IndexOf("film", StringComparison.OrdinalIgnoreCase) < 0 && stj.IndexOf("v18 torrents", StringComparison.OrdinalIgnoreCase) < 0, "status.json has no torrent names or paths");
                // the setting off: no badges, no asking
                int q0 = c.Torrents.Queries; c.SetShowTorrents(false); DoEvents();
                Ok(show.Torrent == null && film.Torrent == null && !c.Torrents.Running, "Show Hallow Torrents status off: badges gone, no polling");
                c.Torrents.Kick(); DoEvents(); Ok(c.Torrents.Queries == q0, "...and nothing is asked");
                c.SetShowTorrents(true); WaitFor(() => show.Torrent != null, 4000); Ok(show.Torrent != null, "on again: the badges come back");
                // a folder without torrent items: asked once, then no polling
                var other = Sub("v18 no torrents"); File.WriteAllText(Path.Combine(other, "a.txt"), "x");
                p.Navigate(other); WaitFor(() => !p.Active.Model.Loading, 4000); int q1 = c.Torrents.Queries; WaitFor(() => c.Torrents.Queries > q1 || !c.Torrents.Running, 4000); DoEvents(); WaitFor(() => !c.Torrents.Running, 2000);
                Ok(!c.Torrents.Running, "a folder with no torrent items: no polling");
                p.Navigate(dir); WaitFor(() => p.Active.Model.Find("Made.Up.Show.S01") != null && p.Active.Model.Find("Made.Up.Show.S01").Torrent != null, 5000);
                Ok(p.Active.Model.Find("Made.Up.Show.S01").Torrent != null && c.Torrents.Running, "back in the downloads folder: badges and polling again");
                // Torrents quits: badges go, polling stops, no error
                fake.Dispose(); fake = null;
                var shown = p.Active.Model.Find("Made.Up.Show.S01");
                c.Torrents.Kick(); WaitFor(() => shown.Torrent == null, 5000);
                Ok(shown.Torrent == null && !c.Torrents.Running, "Hallow Torrents closed: no badges, no polling, no error");
                Ok(p.Active.Model.Error == null, "...and the folder shows no error");
            }
            finally { if (fake != null) fake.Dispose(); Close(w); }
            // matching inside search results (the same matcher, in-process)
            var w2 = TestWindow(c, dir, true); var p2 = w2.Panes[0];
            var fake2 = new FakeTorrents18(l => l == "files-status" ? answer : null);
            try
            {
                p2.SearchAt(dir, "made"); WaitFor(() => p2.Active.Model != null && p2.Active.Model.IsSearch && !p2.Active.Model.Loading, 8000); DoEvents();
                c.Torrents.Kick(); WaitFor(() => p2.Active.Model.All.Any(e => e.Torrent != null), 5000);
                var hits = p2.Active.Model.All.Where(e => e.Torrent != null).Select(e => e.Name).ToList();
                Ok(hits.Count == 2, "search results get the badges too (" + string.Join(", ", hits) + ")");
            }
            finally { fake2.Dispose(); c.Torrents.Stop(); Close(w2); }
        }
    }
}
