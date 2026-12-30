// Hallow Files - Settings: General (look, hidden files, extensions, typing, preview handlers...), "Open folders with Hallow
// Files" (explained, and only ever changed by the button you press - with Undo), About (version, updates, crash reports).
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowFiles
{
    public partial class SettingsWindow : Window
    {
        readonly Controller c; readonly ContentControl page = new ContentControl(); readonly StackPanel nav = new StackPanel();
        string current = "general";
        public SettingsWindow(Controller c, Window owner)
        {
            this.c = c;
            Title = "Settings - Hallow Files"; Width = 860; Height = 640; MinWidth = 620; MinHeight = 420;
            if (owner != null && owner.IsLoaded) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            Ui.Prepare(this);
            Build();
        }
        public void Build()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var side = new Border { BorderBrush = Ui.Res("BarLine"), BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(10, 16, 10, 16), Child = nav };
            g.Children.Add(side);
            var sc = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page, Padding = new Thickness(24, 18, 24, 18) };
            Grid.SetColumn(sc, 1); g.Children.Add(sc);
            Content = g;
            Go(current);
        }
        public void Go(string p)
        {
            current = p ?? "general";
            nav.Children.Clear();
            var title = new TextBlock { Text = "Settings", FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 14) }; nav.Children.Add(title);
            foreach (var kv in new[] { new[] { "general", "General", "gear" }, new[] { "default", "Open folders with Hallow Files", "folder-open" }, new[] { "gloam", "Gloam", "film" }, new[] { "about", "About", "circle-info" } })
            {
                var key = kv[0];
                var b = new Border { Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 2), CornerRadius = new CornerRadius(12), Cursor = System.Windows.Input.Cursors.Hand, Background = key == current ? Ui.Res("PanelHi") : Brushes.Transparent };
                var d = new DockPanel();
                var ic = Icons.Make(kv[2], 13, key == current ? Ui.Res("Text") : Ui.Res("Muted")); ic.Margin = new Thickness(0, 2, 10, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left);
                d.Children.Add(ic); d.Children.Add(new TextBlock { Text = kv[1], TextWrapping = TextWrapping.Wrap, FontWeight = key == current ? FontWeights.SemiBold : FontWeights.Normal });
                b.Child = d;
                b.MouseEnter += (s, e) => { if (key != current) b.Background = Ui.Res("HoverBg"); };
                b.MouseLeave += (s, e) => { if (key != current) b.Background = Brushes.Transparent; };
                b.MouseLeftButtonUp += (s, e) => Go(key);
                nav.Children.Add(b);
            }
            page.Content = current == "default" ? DefaultPage() : current == "about" ? AboutPage() : current == "gloam" ? GloamPage() : General();   // 1.9: Gloam
        }
        static TextBlock H1(string s) { return new TextBlock { Text = s, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) }; }
        static TextBlock P(string s) { return new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 2, 0, 8), FontSize = 12.5 }; }

        UIElement General()
        {
            var sp = new StackPanel { MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(H1("General"));
            var look = new StackPanel();
            look.Children.Add(Ui.Label("LOOK"));
            var lk = new ComboBox { Style = Ui.St("Combo"), Width = 260, HorizontalAlignment = HorizontalAlignment.Left, ItemsSource = new[] { "Follow Hallow (theme.json)", "Light", "Dark" } };
            lk.SelectedIndex = c.S.Look == Look.Light ? 1 : c.S.Look == Look.Dark ? 2 : 0;
            lk.SelectionChanged += (s, e) => { c.S.Look = lk.SelectedIndex == 1 ? Look.Light : lk.SelectedIndex == 2 ? Look.Dark : Look.Follow; c.S.Save(); c.ApplyLook(true); };
            look.Children.Add(lk);
            look.Children.Add(Ui.Switch("Use the Hallow accent colour (from Hallow Toolkit)", c.S.UseHallowAccent, v => { c.S.UseHallowAccent = v; c.S.Save(); c.ApplyLook(true); }));
            sp.Children.Add(Ui.Card(look));
            var view = new StackPanel();
            view.Children.Add(Ui.Label("FILES AND FOLDERS"));
            view.Children.Add(Ui.Switch("Show hidden files", c.S.ShowHidden, v => { c.S.ShowHidden = v; c.S.Save(); c.RefreshAll(); }));
            view.Children.Add(Ui.Small("Windows' protected system files stay hidden either way."));
            view.Children.Add(Ui.Switch("Show file name extensions (.txt, .jpg ...)", c.S.ShowExtensions, v => { c.S.ShowExtensions = v; FileEntry.ShowExtensions = v; c.S.Save(); c.RefreshAll(); }));
            view.Children.Add(Ui.Switch("Typing in the list filters it", c.S.TypingFilters, v => { c.S.TypingFilters = v; c.S.Save(); }));
            view.Children.Add(Ui.Small("Off: typing jumps to the first name that starts with what you type, like Explorer."));
            view.Children.Add(Ui.Switch("Icons view for new tabs", c.S.DefaultView == "icons", v => { c.S.DefaultView = v ? "icons" : "details"; c.S.Save(); }));
            view.Children.Add(Ui.Switch("Reopen my tabs when Hallow Files starts", c.S.RestoreSession, v => { c.S.RestoreSession = v; c.S.Save(); }));
            view.Children.Add(Ui.Switch("Ask before F5 / F6 copy or move to the other pane", c.S.ConfirmDualCopy, v => { c.S.ConfirmDualCopy = v; c.S.Save(); }));
            view.Children.Add(Ui.Switch("Remember each folder's view, sort and columns", c.S.RememberFolderViews, v => { c.S.RememberFolderViews = v; if (!v) c.S.FolderViews.Clear(); c.S.Save(); }));
            view.Children.Add(Ui.Switch("Open .zip files as folders (off: with whatever Windows opens zips with)", c.S.OpenZipsInside, v => { c.S.OpenZipsInside = v; c.S.Save(); }));
            view.Children.Add(Ui.Switch("Show Hallow Torrents status", c.S.ShowTorrents, v => c.SetShowTorrents(v)));   // 1.8
            view.Children.Add(Ui.Small("A badge and the Torrent column on files Hallow Torrents is downloading or seeding. Asked over its local pipe, only while such a folder is open."));
            view.Children.Add(Ui.Switch("Short right-click menu first (\"Show more options\" or Shift+right-click for Windows' full menu)", c.S.CompactMenu, v => { c.S.CompactMenu = v; c.S.Save(); }));   // 1.11
            view.Children.Add(Ui.Switch("Searches inside files use Windows Search's index when it covers the folder (off: always read the files)", c.S.ContentIndex, v => { c.S.ContentIndex = v; ContentSearch.UseIndex = v; c.S.Save(); }));   // 1.11
            view.Children.Add(Ui.Small("Windows Search only knows the text of file types it has a filter for, and matches whole words; reading the files finds any text (binaries, files over 50 MB and online-only cloud files are skipped)."));
            sp.Children.Add(Ui.Card(view));
            var prev = new StackPanel();
            prev.Children.Add(Ui.Label("PREVIEW PANE"));
            prev.Children.Add(Ui.Switch("Use Windows' preview handlers (PDF, Word, Excel, PowerPoint, ...)", c.S.PreviewHandlers, v => { c.S.PreviewHandlers = v; c.S.Save(); }));
            prev.Children.Add(Ui.Small("They run in their own process, like in Explorer, and only exist when the app that provides them (Office, a PDF reader, Edge) is installed. Images, text, code and media details work without them."));
            sp.Children.Add(Ui.Card(prev));
            // 1.4: the Recycle Bin
            var bin = new StackPanel();
            bin.Children.Add(Ui.Label("RECYCLE BIN"));
            bin.Children.Add(Ui.Switch("Ask before moving a lot to the Recycle Bin at once", c.S.BigDeleteWarn, v => { c.S.BigDeleteWarn = v; c.S.Save(); }));
            bin.Children.Add(Row("More than", NumBox(c.S.BigDeleteItems.ToString(CultureInfo.CurrentCulture), s => { int n; if (int.TryParse(s, NumberStyles.Integer, CultureInfo.CurrentCulture, out n) && n >= 1) { c.S.BigDeleteItems = n; c.SaveSettingsSoon(); } }), "items, or more than",
                NumBox(c.S.BigDeleteGB.ToString("0.##", CultureInfo.CurrentCulture), s => { double g; if (double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out g) && g > 0 && g < 1e6) { c.S.BigDeleteGB = g; c.SaveSettingsSoon(); } }), "GB"));
            bin.Children.Add(Ui.Small("Everything inside folders counts. Only for deletes Hallow Files does itself (Delete key, the menu) - small deletes never ask."));
            var ac = Ui.Switch("Auto-clean: empty items deleted more than", c.S.AutoClean, v => { c.S.AutoClean = v; c.S.Save(); c.AutoCleanSoon(); }); ac.Margin = new Thickness(0, 12, 0, 0);
            bin.Children.Add(ac);
            bin.Children.Add(Row("", NumBox(c.S.AutoCleanDays.ToString(CultureInfo.CurrentCulture), s => { int n; if (int.TryParse(s, NumberStyles.Integer, CultureInfo.CurrentCulture, out n) && n >= 1 && n <= 3650) { c.S.AutoCleanDays = n; c.SaveSettingsSoon(); } }), "days ago", null, null));
            bin.Children.Add(Ui.Small("Off unless you turn it on. At most once a day while Hallow Files is open, never while a game is running, and only items older than that - anything newer is never touched. It uses Windows' own delete for exactly those Recycle Bin items, then says what it removed." + (string.IsNullOrEmpty(c.S.AutoCleanNote) ? "" : "\nLast run: " + c.S.AutoCleanNote)));
            sp.Children.Add(Ui.Card(bin));
            return sp;
        }
        static TextBox NumBox(string text, Action<string> changed)
        {
            var b = new TextBox { Style = Ui.St("Field"), Text = text, Width = 80, Height = 28, Margin = new Thickness(6, 0, 6, 0), VerticalContentAlignment = VerticalAlignment.Center };
            b.TextChanged += (s, e) => changed(b.Text.Trim());
            return b;
        }
        static UIElement Row(string a, TextBox b1, string mid, TextBox b2, string end)
        {
            var sp = new WrapPanel { Margin = new Thickness(0, 6, 0, 2) };
            Func<string, TextBlock> t = s => new TextBlock { Text = s, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
            if (!string.IsNullOrEmpty(a)) sp.Children.Add(t(a));
            sp.Children.Add(b1);
            if (mid != null) sp.Children.Add(t(mid));
            if (b2 != null) sp.Children.Add(b2);
            if (end != null) sp.Children.Add(t(end));
            return sp;
        }

        UIElement DefaultPage()
        {
            var sp = new StackPanel { MaxWidth = 660, HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(H1("Open folders with Hallow Files"));
            var fm = c.Fm();
            var state = new StackPanel();
            bool on = fm.IsOn;
            var st = Icons.WithText(on ? "check" : "circle-info", on ? "Folders open in Hallow Files." : "Folders open in File Explorer (Windows' default).", 14, on ? Pal.B("#6ED28C") : Ui.Res("Muted"));
            ((FrameworkElement)st).Margin = new Thickness(0, 0, 0, 10);
            state.Children.Add(Ui.Label("NOW"));
            state.Children.Add(st);
            if (Paths.TestMode) state.Children.Add(P("Test mode: these buttons change a pretend registry in the test folder, never Windows'."));
            if (fm.PointsElsewhere) state.Children.Add(P("The setting points at another copy of Hallow Files. Press the button again to point it at this one."));
            var winE = Ui.Switch("Also for Win+E and \"This PC\"", fm.WinEOn || !on, null);
            if (!on) state.Children.Add(winE);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            if (!on)
            {
                var b = new Button { Content = "Open folders with Hallow Files", Style = Ui.St("Accent") };
                b.Click += (s, e) => { var err = c.SetDefaultFm(true, winE.IsChecked == true); if (err != null) Ask.Tell(this, "Default file manager", err); Go("default"); };
                btns.Children.Add(b);
            }
            else btns.Children.Add(Ui.Btn("Undo - use Explorer again", "Puts back exactly what was there before", () => { var err = c.SetDefaultFm(false, false); if (err != null) Ask.Tell(this, "Default file manager", err); Go("default"); }));
            state.Children.Add(btns);
            sp.Children.Add(Ui.Card(state));

            var how = new StackPanel();
            how.Children.Add(Ui.Label("WHAT THE BUTTON DOES"));
            how.Children.Add(P("Windows has no setting for \"default file manager\". Apps like Hallow Files can only add a per-user \"open\" command for folders and drives, which Windows then uses when you double-click a folder on the desktop, open one from another app, or press Win+E. Nothing changes until you press the button, and nothing is changed for other users or the whole PC (no admin)."));
            how.Children.Add(P("It writes these values under HKEY_CURRENT_USER\\Software\\Classes (and saves whatever was there first, so Undo puts back exactly that):"));
            var keys = string.Join("\n", fm.Plan(true).Select(p => p[0].Replace(DefaultFileManager.Classes + "\\", "") + "   " + (p[1].Length == 0 ? "(Default)" : p[1]) + " = " + (p[2].Length == 0 ? "\"\"" : p[2])));
            how.Children.Add(new TextBox { Style = Ui.St("Code"), Text = keys, TextWrapping = TextWrapping.NoWrap, Margin = new Thickness(0, 4, 0, 10), MaxHeight = 160 });
            how.Children.Add(P("Left alone on purpose: the Recycle Bin, Control Panel, phones and cameras, network and other virtual folders keep opening in Explorer - Hallow Files shows real folders on disks and shares only."));
            how.Children.Add(P("Uninstalling Hallow Files undoes this too. If something ever opens wrongly, the Undo button here (or uninstalling) restores Explorer."));
            sp.Children.Add(Ui.Card(how));
            return sp;
        }

        UIElement AboutPage()
        {
            var sp = new StackPanel { MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(H1("About"));
            var v = new StackPanel();
            v.Children.Add(new TextBlock { Text = "Hallow Files " + Program.Version, FontSize = 15, FontWeight = FontWeights.SemiBold });
            v.Children.Add(P("A faster file manager for Windows 11, part of the Hallow family. Copies, moves, deletes and renames go through Windows' own copy engine (IFileOperation), so the Recycle Bin, conflict dialogs and admin prompts are Windows' own."));
            var ub = new StackPanel { Orientation = Orientation.Horizontal };
            ub.Children.Add(Ui.Btn(c.HasUpdate ? "Update to the new version" : "Check for updates", null, () => { if (c.HasUpdate) c.InstallUpdate(this); else c.CheckForUpdate(true); Go("about"); }));
            v.Children.Add(ub);
            if (!string.IsNullOrEmpty(c.UpdateText)) v.Children.Add(P(c.UpdateText));
            sp.Children.Add(Ui.Card(v));
            var pr = new StackPanel();
            pr.Children.Add(Ui.Label("PRIVACY"));
            pr.Children.Add(P("Everything stays on this PC. Other Hallow apps only see counts (open windows and tabs, whether a copy is running) - never a file name, folder or path. Search reads Hallow Find's index (read only) when it's there."));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Ui.Btn("Crash reports", "Saved on this PC only", () => c.OpenFolderInNewWindow(Crash.Dir)));
            var dataBtn = Ui.Btn("Open the data folder", "Settings, open tabs, status.json", () => c.OpenFolderInNewWindow(Paths.Dir)); dataBtn.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(dataBtn);
            pr.Children.Add(row);
            var last = Crash.Last(); if (last.HasValue) pr.Children.Add(P("Last crash report: " + last.Value.ToString("g")));
            sp.Children.Add(Ui.Card(pr));
            // 1.7.1: what powers Hallow Files - the one place that names the parts underneath (everyday screens use Hallow's own words)
            var pw = new StackPanel();
            pw.Children.Add(Ui.Label("WHAT POWERS HALLOW FILES"));
            pw.Children.Add(P("Copy, move, delete, rename, right-click menus, thumbnails and previews: Windows' own shell (IFileOperation, the shell's menus and preview handlers).\n" +
                "Zips: .NET's System.IO.Compression. .7z / .rar / .tar / .gz (the archive engine): 7-Zip's 7z.exe (7-zip.org, GNU LGPL), only when 7-Zip is installed.\n" +
                "Git status: git.exe, when it's installed. Search: Hallow Find's index, when it's there."));
            sp.Children.Add(Ui.Card(pw));
            sp.Children.Add(Ui.Small("Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0)."));
            return sp;
        }
    }
}
