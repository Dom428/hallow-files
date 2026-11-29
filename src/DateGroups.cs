// Hallow Files 1.8 - sorting by date like Windows Explorer. Folders and files are mixed and ordered by the date when sorting by Date
// modified / Date created ("Keep folders on top": Automatic = on for every other column, like Explorer; Always; Never), and the list
// gets Explorer's date groups - Today, Yesterday, Earlier this week, Last week, Earlier this month, Last month, Earlier this year, then
// each earlier year, "A long time ago" (more than 10 years back) and "No date". The week starts on the Windows culture's first day of
// the week. Each entry's group is a number worked out once per rebuild from a handful of thresholds (FILETIMEs), so a 100,000-item
// folder sorts and groups in a few milliseconds more; WPF groups the virtualized list (headers fold, keyboard and selection skip them).
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;

namespace HallowFiles
{
    // one date group: what the header says, its order, and whether it's folded (kept while the folder stays open)
    public sealed class GroupKey : INotifyPropertyChanged
    {
        public readonly int Rank; readonly string label; bool expanded = true;
        public GroupKey(int rank, string label) { Rank = rank; this.label = label; }
        public string Label { get { return label; } }
        public string Upper { get { return label.ToUpper(CultureInfo.CurrentCulture); } }
        public bool Expanded { get { return expanded; } set { if (expanded == value) return; expanded = value; var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs("Expanded")); } }
        public event PropertyChangedEventHandler PropertyChanged;
        public override string ToString() { return label; }
    }

    public sealed class DateGroups
    {
        public static Func<DateTime> Now = () => DateTime.Now;   // tests / --snap: a fixed clock
        public const int Future = 0, Today = 1, Yesterday = 2, ThisWeek = 3, LastWeek = 4, ThisMonth = 5, LastMonth = 6, ThisYear = 7, FirstYear = 8, Years = 10;
        public const int LongAgo = FirstYear + Years, NoDate = LongAgo + 1;
        public readonly DateTime Day; public readonly DayOfWeek FirstDay;
        readonly long[] from;          // from[r] = the first FILETIME (UTC) in group r (r = 0 .. LongAgo - 1); later groups are older
        readonly string[] labels = new string[NoDate + 1];
        readonly GroupKey[] keys = new GroupKey[NoDate + 1];

        public DateGroups(DateTime now, DayOfWeek firstDay)
        {
            Day = now.Date; FirstDay = firstDay;
            var week = Day.AddDays(-(((int)Day.DayOfWeek - (int)firstDay + 7) % 7));
            var month = new DateTime(Day.Year, Day.Month, 1);
            var list = new List<DateTime> { Day.AddDays(1), Day, Day.AddDays(-1), week, week.AddDays(-7), month, month.AddMonths(-1), new DateTime(Day.Year, 1, 1) };
            for (int i = 1; i <= Years; i++) list.Add(new DateTime(Day.Year - i, 1, 1));
            from = new long[list.Count];
            for (int i = 0; i < list.Count; i++) from[i] = Ft(list[i]);
            string[] names = { "In the future", "Today", "Yesterday", "Earlier this week", "Last week", "Earlier this month", "Last month", "Earlier this year" };
            for (int i = 0; i < names.Length; i++) labels[i] = names[i];
            for (int i = 1; i <= Years; i++) labels[FirstYear + i - 1] = (Day.Year - i).ToString(CultureInfo.InvariantCulture);
            labels[LongAgo] = "A long time ago"; labels[NoDate] = "No date";
        }
        public static DateGroups Current() { return new DateGroups(Now(), CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek); }
        // local midnight as a FILETIME (UTC); a midnight that doesn't exist (a DST jump) counts from the next valid moment
        static long Ft(DateTime local)
        {
            try { return DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime().ToFileTimeUtc(); } catch { return 0; }
        }
        // the group of a FILETIME (UTC); 0 or less = no date
        public int Rank(long ft)
        {
            if (ft <= 0) return NoDate;
            for (int i = 0; i < from.Length; i++) if (ft >= from[i]) return i;
            return LongAgo;
        }
        public string Label(int rank) { return rank >= 0 && rank <= NoDate ? labels[rank] : ""; }
        public GroupKey Key(int rank)
        {
            if (rank < 0 || rank > NoDate) rank = NoDate;
            return keys[rank] ?? (keys[rank] = new GroupKey(rank, labels[rank]));
        }
        public bool Stale { get { return Now().Date != Day; } }
    }

    // "Keep folders on top": auto (Explorer: on, except when sorting by a date) | always | never
    public static class FolderOrder
    {
        public const string Auto = "auto", Always = "always", Never = "never";
        public static string Normalize(string m) { return m == Always || m == Never ? m : Auto; }
        public static bool IsDateKey(string sort) { return sort == "date" || sort == "created"; }
        public static bool KeepFolders(string mode, string sort) { mode = Normalize(mode); return mode == Always || (mode == Auto && !IsDateKey(sort)); }
        public static string Label(string m) { m = Normalize(m); return m == Always ? "Always" : m == Never ? "Never" : "Automatic"; }
    }

    // WPF's grouping of the list: the entry's group from its rank, the groups in the sort's order (newest first when descending)
    public sealed class DateGroupDescription : GroupDescription
    {
        public readonly FolderModel Model;
        public DateGroupDescription(FolderModel m) { Model = m; CustomSort = new ByRank(m); }
        public override object GroupNameFromItem(object item, int level, CultureInfo culture)
        {
            var e = item as FileEntry; var g = Model.Groups ?? DateGroups.Current();
            return g.Key(e == null ? DateGroups.NoDate : e.GroupRank);
        }
        public override bool NamesMatch(object groupName, object itemName) { return ReferenceEquals(groupName, itemName); }
        sealed class ByRank : IComparer
        {
            readonly FolderModel m; public ByRank(FolderModel m) { this.m = m; }
            public int Compare(object x, object y)
            {
                var a = x as CollectionViewGroup; var b = y as CollectionViewGroup;
                int ra = a != null && a.Name is GroupKey ? ((GroupKey)a.Name).Rank : DateGroups.NoDate, rb = b != null && b.Name is GroupKey ? ((GroupKey)b.Name).Rank : DateGroups.NoDate;
                return m.Desc ? ra.CompareTo(rb) : rb.CompareTo(ra);
            }
        }
    }
}
