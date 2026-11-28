// Hallow Files 1.3 - the command palette (Ctrl+K): every action (toolbar, menus, settings, tags, workspaces) and every place
// (known folders, drives, phones, pins, recent folders) in one searchable list. Fuzzy matching ("nf" finds "New folder", "dl"
// finds "Downloads"): letters in order, with extra weight for word starts, runs of letters and a plain prefix / substring.
// Enter runs the top (or chosen) one; each row shows its shortcut.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowFiles
{
    public class PaletteCommand
    {
        public string Title, Group, Shortcut, Icon, Hint;   // Group: Action | Go to | Setting | Tag | Workspace
        public Action Run;
        public int Order;                                    // tie-break: the order commands were added in
        public override string ToString() { return Title; }
    }

    public static class Fuzzy
    {
        // -1 = not a match; else higher is better. Every query character must appear in order (case ignored; spaces in the query
        // are skipped but each word that appears whole adds weight).
        public static int Score(string query, string text)
        {
            if (string.IsNullOrEmpty(text)) return -1;
            var q = new string((query ?? "").Where(ch => !char.IsWhiteSpace(ch)).ToArray()).ToLowerInvariant();
            if (q.Length == 0) return 0;
            var t = text.ToLowerInvariant(); int m = q.Length, n = t.Length;
            if (m > n) return -1;
            const int NEG = int.MinValue / 4;
            var prev = new int[n]; var cur = new int[n];
            for (int i = 0; i < m; i++)
            {
                int gapBest = NEG;   // best of prev[k] - gaps for k < j-1
                for (int j = 0; j < n; j++)
                {
                    if (i > 0 && j >= 2) gapBest = Math.Max(gapBest - 1, prev[j - 2] - 3);   // a gap costs 3, then 1 a letter
                    cur[j] = NEG;
                    if (t[j] != q[i]) continue;
                    int bonus = 1 + Bonus(text, j);
                    if (i == 0) { cur[j] = bonus - Math.Min(j, 10); continue; }   // matches far from the start count a little less
                    if (j == 0) continue;
                    int best = Math.Max(prev[j - 1] == NEG ? NEG : prev[j - 1] + 8, gapBest);   // a run of letters counts most
                    if (best > NEG / 2) cur[j] = best + bonus;
                }
                var sw = prev; prev = cur; cur = sw;
            }
            int score = prev.Max(); if (score < NEG / 2) return -1;
            var whole = (query ?? "").Trim().ToLowerInvariant();
            if (t.StartsWith(whole)) score += 30; else if (t.Contains(whole)) score += 15;
            foreach (var w in whole.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) if (w.Length > 1 && t.Contains(w)) score += 6;
            return score;
        }
        // the start of the text or of a word (after a space / punctuation, or a capital after a small letter) weighs more
        static int Bonus(string s, int j)
        {
            if (j == 0) return 12;
            char p = s[j - 1], c = s[j];
            if (p == ' ' || p == '-' || p == '_' || p == '/' || p == '\\' || p == '.' || p == ':' || p == '(') return 10;
            if (char.IsLower(p) && char.IsUpper(c)) return 8;
            return 0;
        }
        // the commands that match, best first (title first; the group and hint count a little)
        public static List<PaletteCommand> Rank(IEnumerable<PaletteCommand> all, string query)
        {
            var q = (query ?? "").Trim();
            if (q.Length == 0) return all.OrderBy(c => GroupRank(c.Group)).ThenBy(c => c.Order).ToList();
            var scored = new List<KeyValuePair<PaletteCommand, int>>();
            foreach (var c in all)
            {
                int s = Score(q, c.Title);
                if (s < 0 && c.Hint != null) { var h = Score(q, c.Hint); if (h >= 0) s = h / 2; }
                if (s < 0 && c.Group != null) { var g = Score(q, c.Group + " " + c.Title); if (g >= 0) s = g / 2; }
                if (s >= 0) scored.Add(new KeyValuePair<PaletteCommand, int>(c, s));
            }
            return scored.OrderByDescending(kv => kv.Value).ThenBy(kv => GroupRank(kv.Key.Group)).ThenBy(kv => kv.Key.Order).Select(kv => kv.Key).ToList();
        }
        static int GroupRank(string g) { switch (g) { case "Action": return 0; case "Go to": return 1; case "Workspace": return 2; case "Tag": return 3; case "Setting": return 4; default: return 5; } }
    }

    // the palette itself: an overlay at the top of the window
    public class Palette : Border
    {
        readonly MainWindow w;
        public readonly TextBox Box = new TextBox();
        readonly ListBox list = new ListBox();
        List<PaletteCommand> all = new List<PaletteCommand>(), shown = new List<PaletteCommand>();
        public Palette(MainWindow w)
        {
            this.w = w;
            Visibility = Visibility.Collapsed; Background = new SolidColorBrush(Color.FromArgb(Look.IsLight ? (byte)0x40 : (byte)0x70, 0, 0, 0));
            var card = new Border { Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Width = 640, MaxWidth = 9999, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(20, 56, 20, 20), Padding = new Thickness(10) };
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 28, ShadowDepth = 3, Opacity = 0.45 };
            var sp = new DockPanel();
            var top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            Box.Style = Ui.St("Search"); Box.FontSize = 14; Box.Height = 38;
            top.Children.Add(Box);
            var mag = Icons.Make("bolt", 14, Ui.Res("Muted")); mag.HorizontalAlignment = HorizontalAlignment.Left; mag.Margin = new Thickness(12, 0, 0, 0); mag.IsHitTestVisible = false; top.Children.Add(mag);
            var hint = new TextBlock { Text = "Type a command, a folder, a setting...", Foreground = Ui.Res("Muted"), Margin = new Thickness(36, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, FontSize = 13.5 };
            top.Children.Add(hint);
            DockPanel.SetDock(top, Dock.Top); sp.Children.Add(top);
            var foot = new TextBlock { Text = "Enter runs it   ·   Up / Down choose   ·   Esc closes", Foreground = Ui.Res("Muted"), FontSize = 11, Margin = new Thickness(6, 6, 0, 0) };
            DockPanel.SetDock(foot, Dock.Bottom); sp.Children.Add(foot);
            list.Background = Brushes.Transparent; list.BorderThickness = new Thickness(0); list.MaxHeight = 430; list.Focusable = false;
            list.ItemContainerStyle = Ui.St("PaletteRow");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.PreviewMouseLeftButtonUp += (s, e) => { var it = ItemOf(e.OriginalSource as DependencyObject); if (it != null) RunCommand(it); };
            sp.Children.Add(list);
            card.Child = sp; Child = card;
            Box.TextChanged += (s, e) => { hint.Visibility = Box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Filter(); };
            Box.PreviewKeyDown += BoxKey;
            MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == this) Close(); };
        }
        static PaletteCommand ItemOf(DependencyObject d) { while (d != null && !(d is ListBoxItem)) d = VisualTreeHelper.GetParent(d); var li = d as ListBoxItem; return li == null ? null : li.Tag as PaletteCommand; }
        public bool IsOpen { get { return Visibility == Visibility.Visible; } }
        public List<PaletteCommand> Shown { get { return shown; } }   // tests
        public void Open(List<PaletteCommand> commands, string text)
        {
            all = commands; Visibility = Visibility.Visible;
            Box.Text = text ?? ""; Filter(); Box.Focus(); Keyboard.Focus(Box); Box.SelectAll();
        }
        public void Close() { if (!IsOpen) return; Visibility = Visibility.Collapsed; list.Items.Clear(); if (w.ActivePane != null && w.ActivePane.InFolder) w.ActivePane.FocusList(); }
        void Filter()
        {
            shown = Fuzzy.Rank(all, Box.Text).Take(60).ToList();
            list.Items.Clear();
            foreach (var c in shown) list.Items.Add(Row(c));
            if (list.Items.Count > 0) list.SelectedIndex = 0;
        }
        ListBoxItem Row(PaletteCommand c)
        {
            var d = new DockPanel { Margin = new Thickness(2, 1, 2, 1) };
            var ic = Icons.Make(c.Icon ?? "bolt", 13, c.Group == "Go to" ? Pal.B("#E8B84A") : Ui.Res("Muted")); ic.Margin = new Thickness(4, 0, 12, 0); ic.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            if (!string.IsNullOrEmpty(c.Shortcut))
            {
                var k = new Border { Background = Ui.Res("Bg"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(8, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = c.Shortcut, FontSize = 11, Foreground = Ui.Res("Muted") } };
                DockPanel.SetDock(k, Dock.Right); d.Children.Add(k);
            }
            var g = new TextBlock { Text = c.Group, FontSize = 11, Foreground = Ui.Res("Muted"), Width = 72, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right, Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(g, Dock.Right); d.Children.Add(g);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tx.Children.Add(new TextBlock { Text = c.Title, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13 });
            if (!string.IsNullOrEmpty(c.Hint)) tx.Children.Add(new TextBlock { Text = c.Hint, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 11, Foreground = Ui.Res("Muted") });
            d.Children.Add(tx);
            return new ListBoxItem { Content = d, Tag = c, Padding = new Thickness(6, 5, 6, 5) };
        }
        void BoxKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
            else if (e.Key == Key.Down) { if (list.Items.Count > 0) { list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1); list.ScrollIntoView(list.SelectedItem); } e.Handled = true; }
            else if (e.Key == Key.Up) { if (list.Items.Count > 0) { list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1); list.ScrollIntoView(list.SelectedItem); } e.Handled = true; }
            else if (e.Key == Key.PageDown) { if (list.Items.Count > 0) { list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 8); list.ScrollIntoView(list.SelectedItem); } e.Handled = true; }
            else if (e.Key == Key.PageUp) { if (list.Items.Count > 0) { list.SelectedIndex = Math.Max(0, list.SelectedIndex - 8); list.ScrollIntoView(list.SelectedItem); } e.Handled = true; }
            else if (e.Key == Key.Enter) { var li = list.SelectedItem as ListBoxItem; if (li != null) RunCommand((PaletteCommand)li.Tag); e.Handled = true; }
        }
        public void RunSelected() { var li = list.SelectedItem as ListBoxItem; if (li != null) RunCommand((PaletteCommand)li.Tag); }
        void RunCommand(PaletteCommand c)
        {
            Close();
            if (c.Run == null) return;
            w.Dispatcher.BeginInvoke(new Action(() => { try { c.Run(); } catch (Exception ex) { Controller.Current.Flash("triangle-exclamation", "That didn't work: " + ex.Message, 3); } }));
        }
    }
}
