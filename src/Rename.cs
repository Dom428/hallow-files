// Hallow Files - bulk rename: find / replace (plain or regex), case, numbering, with or without the extension. Every row is
// previewed (and checked: invalid characters, reserved names, two rows ending up with the same name, a name that's already
// taken) before anything changes; Apply renames through IFileOperation in one go, two-phase when names swap (a -> b, b -> a);
// Undo (Ctrl+Z) renames everything back the same way.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public class RenameRule
    {
        public string Find = "", Replace = "";
        public bool Regex, MatchCase, IncludeExt;
        public int Case;                      // 0 keep, 1 lower, 2 UPPER, 3 Title
        public bool Number; public string Template = "{name} {n}"; public int Start = 1, Step = 1, Digits = 2;
    }
    public class RenameRow
    {
        public string Folder { get; set; } public string Old { get; set; } public string New { get; set; } public string Status { get; set; }
        public bool IsDir { get; set; } public bool Changes { get; set; } public bool Bad { get; set; }
        public RenameRow() { Status = ""; }
        public string FullOld { get { return Path.Combine(Folder, Old); } }
        public Brush StatusBrush { get { return Bad ? Pal.B("#E05A64") : Changes ? Pal.B("#6ED28C") : Pal.B("#8F88A0"); } }
    }

    public static class BulkRename
    {
        static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        public static string Invalid(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Empty name";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "Has a character Windows doesn't allow (\\ / : * ? \" < > |)";
            if (name.EndsWith(".") || name.EndsWith(" ")) return "Ends with a dot or space";
            if (name.Length > 255) return "Longer than 255 characters";
            var b = name.Split('.')[0].TrimEnd();
            if (Reserved.Contains(b)) return "\"" + b + "\" is reserved by Windows";
            return null;
        }

        // the new name for one item (null + error = the rule itself is broken, e.g. a bad regex)
        public static string Apply(string name, bool isDir, int index, RenameRule r, out string error)
        {
            error = null;
            string bas = name, ext = "";
            if (!isDir && !r.IncludeExt) { int i = name.LastIndexOf('.'); if (i > 0) { bas = name.Substring(0, i); ext = name.Substring(i); } }
            if (!string.IsNullOrEmpty(r.Find))
            {
                try
                {
                    var opts = (r.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase) | RegexOptions.CultureInvariant;
                    bas = r.Regex ? System.Text.RegularExpressions.Regex.Replace(bas, r.Find, r.Replace ?? "", opts, TimeSpan.FromMilliseconds(200))
                                  : System.Text.RegularExpressions.Regex.Replace(bas, System.Text.RegularExpressions.Regex.Escape(r.Find), (r.Replace ?? "").Replace("$", "$$"), opts);
                }
                catch (Exception e) { error = "Find: " + e.Message; return null; }
            }
            var ti = CultureInfo.CurrentCulture.TextInfo;
            switch (r.Case)
            {
                case 1: bas = bas.ToLower(CultureInfo.CurrentCulture); ext = ext.ToLower(CultureInfo.CurrentCulture); break;
                case 2: bas = bas.ToUpper(CultureInfo.CurrentCulture); break;
                case 3: bas = ti.ToTitleCase(bas.ToLower(CultureInfo.CurrentCulture)); break;
            }
            if (r.Number)
            {
                var n = (r.Start + (long)index * r.Step).ToString(CultureInfo.InvariantCulture);
                if (n.Length < r.Digits && !n.StartsWith("-")) n = n.PadLeft(Math.Min(9, r.Digits), '0');
                var t = string.IsNullOrEmpty(r.Template) ? "{name} {n}" : r.Template;
                if (t.IndexOf("{n}", StringComparison.OrdinalIgnoreCase) < 0) t += " {n}";
                bas = System.Text.RegularExpressions.Regex.Replace(t, "\\{name\\}", bas.Replace("$", "$$"), RegexOptions.IgnoreCase);
                bas = System.Text.RegularExpressions.Regex.Replace(bas, "\\{n\\}", n, RegexOptions.IgnoreCase);
            }
            return bas + ext;
        }

        // rows for the preview; exists(folder, name) says whether a name is taken on disk
        public static List<RenameRow> Preview(IList<FileEntry> items, RenameRule r, Func<string, string, bool> exists)
        {
            var rows = new List<RenameRow>();
            for (int i = 0; i < items.Count; i++)
            {
                var e = items[i]; string err;
                var nn = Apply(e.Name, e.IsDir, i, r, out err);
                var row = new RenameRow { Folder = e.Folder, Old = e.Name, IsDir = e.IsDir, New = nn ?? e.Name };
                if (err != null) { row.Bad = true; row.Status = err; }
                rows.Add(row);
            }
            var olds = new HashSet<string>(rows.Select(x => x.FullOld), StringComparer.OrdinalIgnoreCase);
            var news = rows.GroupBy(x => Path.Combine(x.Folder, x.New), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key);
            var dup = new HashSet<string>(news, StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                if (row.Bad) continue;
                row.Changes = !string.Equals(row.Old, row.New, StringComparison.Ordinal);
                if (!row.Changes) { row.Status = "Unchanged"; continue; }
                var bad = Invalid(row.New);
                var full = Path.Combine(row.Folder, row.New);
                if (bad == null && dup.Contains(full)) bad = "Same new name as another item";
                if (bad == null && !olds.Contains(full) && !string.Equals(row.Old, row.New, StringComparison.OrdinalIgnoreCase) && exists != null && exists(row.Folder, row.New)) bad = "Something with that name is already there";
                if (bad != null) { row.Bad = true; row.Status = bad; } else row.Status = "OK";
            }
            return rows;
        }

        // full path -> new name, as IFileOperation steps. Names that collide with another item's current name go through a
        // temporary name first (so a <-> b swaps and shifting numbers work).
        public static List<OpRequest> Steps(List<KeyValuePair<string, string>> renames, IntPtr owner, bool noUi)
        {
            var current = new HashSet<string>(renames.Select(p => p.Key), StringComparer.OrdinalIgnoreCase);
            bool twoPhase = renames.Any(p =>
            {
                var target = Path.Combine(Path.GetDirectoryName(p.Key), p.Value);
                return current.Contains(target) && !string.Equals(target, p.Key, StringComparison.OrdinalIgnoreCase);
            });
            if (!twoPhase)
                return new List<OpRequest> { new OpRequest { Kind = OpKind.Rename, Sources = renames.Select(p => p.Key).ToList(), NewNames = renames.Select(p => p.Value).ToList(), Owner = owner, NoUi = noUi, Title = "Renaming " + Fmt.Count(renames.Count, "item") } };
            var tag = Guid.NewGuid().ToString("N").Substring(0, 8);
            var temps = renames.Select((p, i) => "~hallow-" + tag + "-" + i + (p.Key.EndsWith("\\") ? "" : Path.GetExtension(p.Key))).ToList();
            var step1 = new OpRequest { Kind = OpKind.Rename, Sources = renames.Select(p => p.Key).ToList(), NewNames = temps, Owner = owner, NoUi = noUi, Title = "Renaming " + Fmt.Count(renames.Count, "item") };
            var step2 = new OpRequest { Kind = OpKind.Rename, Sources = renames.Select((p, i) => Path.Combine(Path.GetDirectoryName(p.Key), temps[i])).ToList(), NewNames = renames.Select(p => p.Value).ToList(), Owner = owner, NoUi = noUi, Undoable = false };
            return new List<OpRequest> { step1, step2 };
        }
    }

    public class BulkRenameWindow : Window
    {
        readonly Controller c; readonly List<FileEntry> items; readonly RenameRule rule = new RenameRule();
        readonly ListView grid = new ListView(); readonly TextBlock summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        readonly Button apply; readonly DispatcherTimer soon;
        readonly TextBox find, repl, tmpl, start, step, digits; readonly CheckBox num;
        List<RenameRow> rows = new List<RenameRow>();
        public Action<int> Applied;

        public BulkRenameWindow(Controller c, List<FileEntry> items, Window owner)
        {
            this.c = c; this.items = items;
            Title = "Rename " + Fmt.Count(items.Count, "item") + " - Hallow Files"; Width = 860; Height = 640; MinWidth = 640; MinHeight = 420;
            if (owner != null && owner.IsLoaded) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            Ui.Prepare(this);
            soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; soon.Tick += (s, e) => { soon.Stop(); Recompute(); };

            var root = new Grid { Margin = new Thickness(18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var form = new Grid();
            for (int i = 0; i < 4; i++) form.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 0 ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 4; i++) form.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Func<string, int, int, UIElement, UIElement> cell = (label, r, col, el) =>
            {
                var t = new TextBlock { Text = label, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(col == 0 ? 0 : 16, 0, 10, 8) };
                Grid.SetRow(t, r); Grid.SetColumn(t, col); form.Children.Add(t);
                var fe = (FrameworkElement)el; fe.Margin = new Thickness(0, 0, 0, 8); Grid.SetRow(fe, r); Grid.SetColumn(fe, col + 1); form.Children.Add(fe);
                return el;
            };
            find = Field(""); repl = Field(""); tmpl = Field(rule.Template); start = Field("1"); step = Field("1"); digits = Field("2");
            cell("Find", 0, 0, find); cell("Replace with", 0, 2, repl);
            var opts = new WrapPanel();
            var rx = Ui.Switch("Regular expression", false, v => { rule.Regex = v; Soon(); });
            var mc = Ui.Switch("Match case", false, v => { rule.MatchCase = v; Soon(); });
            var ext = Ui.Switch("Include the extension", false, v => { rule.IncludeExt = v; Soon(); });
            foreach (var x in new[] { rx, mc, ext }) { x.Margin = new Thickness(0, 0, 18, 0); opts.Children.Add(x); }
            Grid.SetRow(opts, 1); Grid.SetColumn(opts, 1); Grid.SetColumnSpan(opts, 3); opts.Margin = new Thickness(0, 0, 0, 8); form.Children.Add(opts);
            var caseBox = new ComboBox { Style = Ui.St("Combo"), ItemsSource = new[] { "Keep as it is", "lower case", "UPPER CASE", "Title Case" }, SelectedIndex = 0 };
            caseBox.SelectionChanged += (s, e) => { rule.Case = caseBox.SelectedIndex; Soon(); };
            cell("Case", 2, 0, caseBox);
            num = Ui.Switch("Add numbers", false, v => { rule.Number = v; tmpl.IsEnabled = start.IsEnabled = step.IsEnabled = digits.IsEnabled = v; Soon(); });
            num.Margin = new Thickness(16, 0, 0, 8); Grid.SetRow(num, 2); Grid.SetColumn(num, 2); Grid.SetColumnSpan(num, 2); form.Children.Add(num);
            var nrow = new StackPanel { Orientation = Orientation.Horizontal };
            tmpl.Width = 200; start.Width = 64; step.Width = 64; digits.Width = 64;
            Func<string, TextBlock> lab = s => new TextBlock { Text = s, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0) };
            nrow.Children.Add(tmpl); nrow.Children.Add(lab("Start")); nrow.Children.Add(start); nrow.Children.Add(lab("Step")); nrow.Children.Add(step); nrow.Children.Add(lab("Digits")); nrow.Children.Add(digits);
            cell("Pattern", 3, 0, nrow); Grid.SetColumnSpan(nrow, 3);
            tmpl.IsEnabled = start.IsEnabled = step.IsEnabled = digits.IsEnabled = false;
            tmpl.ToolTip = "{name} = the name after find / replace, {n} = the number";
            find.TextChanged += (s, e) => { rule.Find = find.Text; Soon(); };
            repl.TextChanged += (s, e) => { rule.Replace = repl.Text; Soon(); };
            tmpl.TextChanged += (s, e) => { rule.Template = tmpl.Text; Soon(); };
            Func<TextBox, int, int> num0 = (tb, d) => { int v; return int.TryParse(tb.Text.Trim(), out v) ? v : d; };
            start.TextChanged += (s, e) => { rule.Start = num0(start, 1); Soon(); };
            step.TextChanged += (s, e) => { rule.Step = num0(step, 1); Soon(); };
            digits.TextChanged += (s, e) => { rule.Digits = Math.Max(1, Math.Min(9, num0(digits, 2))); Soon(); };
            root.Children.Add(form);

            grid.Style = Ui.St("List"); grid.ItemContainerStyle = Ui.St("Row"); grid.Margin = new Thickness(0, 8, 0, 8);
            var gv = new GridView { ColumnHeaderContainerStyle = Ui.St("ColHead") };
            gv.Columns.Add(new GridViewColumn { Header = "Now", Width = 300, DisplayMemberBinding = new Binding("Old") });
            gv.Columns.Add(new GridViewColumn { Header = "After", Width = 300, DisplayMemberBinding = new Binding("New") });
            var st = new DataTemplate(); var tf = new FrameworkElementFactory(typeof(TextBlock));
            tf.SetBinding(TextBlock.TextProperty, new Binding("Status")); tf.SetBinding(TextBlock.ForegroundProperty, new Binding("StatusBrush"));
            st.VisualTree = tf;
            gv.Columns.Add(new GridViewColumn { Header = "Check", Width = 190, CellTemplate = st });
            grid.View = gv;
            var gb = new Border { Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = grid, Margin = new Thickness(0, 8, 0, 8) };
            Grid.SetRow(gb, 1); root.Children.Add(gb);

            var bottom = new DockPanel();
            apply = new Button { Content = "Rename", Style = Ui.St("Accent"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true };
            apply.Click += (s, e) => DoApply();
            var cancel = Ui.Btn("Cancel", null, Close); cancel.IsCancel = true;
            var bp = new StackPanel { Orientation = Orientation.Horizontal }; bp.Children.Add(cancel); bp.Children.Add(apply);
            DockPanel.SetDock(bp, Dock.Right); bottom.Children.Add(bp); bottom.Children.Add(summary);
            Grid.SetRow(bottom, 2); root.Children.Add(bottom);
            Content = root;
            Loaded += (s, e) => find.Focus();
            Recompute();
        }
        static TextBox Field(string text) { return new TextBox { Text = text, Style = Ui.St("Field") }; }
        void Soon() { soon.Stop(); soon.Start(); }
        // tests / snaps drive the rule directly
        // --snap / tests: fill the form as if typed
        public void Preset(string f, string r, bool number, string template)
        {
            find.Text = f; repl.Text = r; tmpl.Text = template;
            if (number) { num.IsChecked = true; rule.Number = true; tmpl.IsEnabled = start.IsEnabled = step.IsEnabled = digits.IsEnabled = true; }
            Recompute();
        }
        public RenameRule Rule { get { return rule; } }
        public List<RenameRow> Rows { get { return rows; } }
        public void Recompute()
        {
            rows = BulkRename.Preview(items, rule, (folder, name) => !Snap.On && (File.Exists(Path.Combine(folder, name)) || Directory.Exists(Path.Combine(folder, name))));
            grid.ItemsSource = rows;
            int changing = rows.Count(r => r.Changes && !r.Bad), bad = rows.Count(r => r.Bad);
            summary.Text = bad > 0 ? Fmt.Count(bad, "problem") + " to fix first - nothing is renamed while a row is red." : changing == 0 ? "Nothing changes yet." : Fmt.Count(changing, "item") + " will be renamed. Ctrl+Z undoes it afterwards.";
            summary.Foreground = bad > 0 ? Pal.B("#E05A64") : Ui.Res("Muted");
            apply.IsEnabled = bad == 0 && changing > 0;
        }
        void DoApply()
        {
            var todo = rows.Where(r => r.Changes && !r.Bad).Select(r => new KeyValuePair<string, string>(r.FullOld, r.New)).ToList();
            if (todo.Count == 0 || rows.Any(r => r.Bad)) return;
            apply.IsEnabled = false;
            var owner = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            c.Ops.Start(BulkRename.Steps(todo, owner, false), res =>
            {
                if (Applied != null) Applied(res.Done.Count);
                if (!res.Ok && !res.Cancelled) c.Flash("triangle-exclamation", "Some items weren't renamed" + (res.Error != null ? ": " + res.Error : "."), 4);
                else c.Flash("pen", "Renamed " + Fmt.Count(todo.Count, "item") + " - Ctrl+Z undoes it.", 3);
                Close();
            });
        }
    }
}
