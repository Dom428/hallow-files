// Hallow Files 1.9 - Settings > Gloam: the "On Gloam" badges' switch (off until a server and key are saved), Jellyfin's address, the API
// key (masked; stored with Windows' DPAPI, never shown again or logged), Test connection, Check again now, and one quiet status line -
// an unreachable server never shows a popup.
using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowFiles
{
    public partial class SettingsWindow
    {
        public TextBlock GloamStatusLine;   // tests / --snap
        public TextBox GloamServerBox; public PasswordBox GloamKeyBox; public CheckBox GloamSwitch;
        public Button GloamSave, GloamTest, GloamRefresh;
        Action gloamListen;

        UIElement GloamPage()
        {
            var g = c.Gloam;
            var sp = new StackPanel { MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(H1("Gloam"));
            sp.Children.Add(P("Gloam is your media site. With this on, video files and release folders get a small badge saying whether they're already in Gloam's library on its Jellyfin server. Hallow Files only reads from Jellyfin - it never changes anything there."));

            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Muted"), FontSize = 12, Margin = new Thickness(0, 10, 0, 0), Tag = "gloam-status" };
            AutomationProperties.SetName(status, "Gloam connection status");
            Action<string> say = t => { status.Text = t ?? ""; status.Visibility = string.IsNullOrEmpty(t) ? Visibility.Collapsed : Visibility.Visible; };
            say(g.Status);
            GloamStatusLine = status;
            if (gloamListen != null) g.StatusChanged -= gloamListen;
            gloamListen = () => say(g.Status); g.StatusChanged += gloamListen;
            Closed -= GloamClosed; Closed += GloamClosed;

            // the switch and what the badges mean
            var badges = new StackPanel();
            badges.Children.Add(Ui.Label("BADGES"));
            bool setUp = g.SetUp;
            var sw = Ui.Switch("Show On Gloam badges on video files and release folders", c.S.GloamOn && setUp, v => { c.SetGloamOn(v); Go("gloam"); });
            sw.IsEnabled = setUp; GloamSwitch = sw;
            badges.Children.Add(sw);
            if (!setUp) badges.Children.Add(Ui.Small("Save the server address and API key below first."));
            var legend = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            legend.Children.Add(LegendRow(new GloamMatch { State = GloamState.On, GloamRes = 1080 }, "On Gloam", "Tulsa King S04E08 - on Gloam (1080p)"));
            legend.Children.Add(LegendRow(new GloamMatch { State = GloamState.Lower, GloamRes = 720, FileRes = 1080 }, "On Gloam in lower quality", "Gloam has it, but smaller than this copy (Gloam's resolution next to the mark)"));
            legend.Children.Add(LegendRow(new GloamMatch { State = GloamState.NotYet }, "Not on Gloam yet", "Gloam doesn't have this movie or episode"));
            badges.Children.Add(legend);
            badges.Children.Add(Ui.Small("Hover a badge to see what it matched. Each folder is asked in one go once it's listed, on a background thread; answers are kept for 10 minutes."));
            sp.Children.Add(Ui.Card(badges));

            // the server
            var srv = new StackPanel();
            srv.Children.Add(Ui.Label("JELLYFIN SERVER"));
            srv.Children.Add(new TextBlock { Text = "Server address", Margin = new Thickness(0, 0, 0, 4) });
            var addr = new TextBox { Style = Ui.St("Field"), MaxWidth = 380, HorizontalAlignment = HorizontalAlignment.Stretch, Text = c.S.GloamServer ?? "" };
            AutomationProperties.SetName(addr, "Jellyfin server address"); GloamServerBox = addr;
            srv.Children.Add(addr);
            srv.Children.Add(Ui.Small("The address you open Jellyfin's web page with on your network, for example http://192.168.1.20:8096 (Jellyfin on this PC: http://localhost:8096). A pasted .../web/ address is fine."));
            srv.Children.Add(new TextBlock { Text = "API key", Margin = new Thickness(0, 12, 0, 4) });
            var key = new PasswordBox { Style = (Style)Application.Current.FindResource("SecretField"), MaxWidth = 380, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(key, "Jellyfin API key"); GloamKeyBox = key;
            srv.Children.Add(key);
            bool saved = !string.IsNullOrEmpty(c.S.GloamKey);
            srv.Children.Add(Ui.Small(saved ? "A key is saved (encrypted with Windows' own DPAPI, for your Windows user only). Type a new one to replace it."
                : "In Jellyfin: Dashboard > API Keys > + (New API key), call it Hallow Files. It's stored encrypted with Windows' own DPAPI - never shown again, never in a log."));
            var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var save = new Button { Content = "Save", Style = Ui.St("Accent"), Margin = new Thickness(0, 0, 8, 6) };
            save.Click += (s, e) =>
            {
                var a = (addr.Text ?? "").Trim();
                if (a.Length > 0 && JellyfinClient.NormalizeServer(a) == null) { say("That isn't a server address - try http://192.168.1.20:8096"); return; }
                c.S.GloamServer = a.Length == 0 ? null : a;
                if (key.Password.Length > 0) { c.S.GloamKey = GloamSecret.Protect(key.Password.Trim()); key.Clear(); }
                c.GloamChanged(); Go("gloam");
                if (GloamStatusLine != null && string.IsNullOrEmpty(GloamStatusLine.Text)) { GloamStatusLine.Text = c.Gloam.SetUp ? (c.S.GloamOn ? "Saved." : "Saved - turn on the badges above when you're ready.") : "Saved."; GloamStatusLine.Visibility = Visibility.Visible; }
            };
            GloamSave = save; row.Children.Add(save);
            var test = Ui.Btn("Test connection", "Asks Jellyfin for its name and version with this address and key", null); test.Margin = new Thickness(0, 0, 8, 6);
            test.Click += (s, e) =>
            {
                var k = key.Password.Length > 0 ? key.Password.Trim() : GloamSecret.Unprotect(c.S.GloamKey);
                test.IsEnabled = false; say("Testing...");
                g.Test(addr.Text, k, (ok, msg) => { test.IsEnabled = true; say(msg); });
            };
            GloamTest = test; row.Children.Add(test);
            var again = Ui.Btn("Check again now", "Forgets what Jellyfin said and asks again for the folders on screen", () => { c.Gloam.Refresh(); say(c.S.GloamOn ? "Checking again..." : c.Gloam.Status); });
            again.Margin = new Thickness(0, 0, 8, 6); again.IsEnabled = setUp; GloamRefresh = again; row.Children.Add(again);
            if (saved)
            {
                var rm = Ui.Btn("Remove key", "Forgets the saved API key (the badges turn off)", () => { c.S.GloamKey = null; c.S.GloamOn = false; c.GloamChanged(); Go("gloam"); });
                rm.Margin = new Thickness(0, 0, 8, 6); row.Children.Add(rm);
            }
            srv.Children.Add(row);
            srv.Children.Add(status);
            sp.Children.Add(Ui.Card(srv));
            return sp;
        }
        void GloamClosed(object s, EventArgs e) { if (gloamListen != null) { c.Gloam.StatusChanged -= gloamListen; gloamListen = null; } }
        static UIElement LegendRow(GloamMatch m, string title, string text)
        {
            var d = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var mark = new StackPanel { Orientation = Orientation.Horizontal, Width = 54, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
            mark.Children.Add(new Path { Data = GloamMatch.Mark, Fill = m.Fill, Stroke = m.Stroke, StrokeThickness = 1.2, Stretch = Stretch.Uniform, Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Center });
            if (m.Short.Length > 0) mark.Children.Add(new TextBlock { Text = m.Short, Foreground = m.TextBrush, FontSize = 11, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            AutomationProperties.SetName(mark, m.Text);
            DockPanel.SetDock(mark, Dock.Left); d.Children.Add(mark);
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold });
            t.Children.Add(Ui.Small(text));
            d.Children.Add(t);
            return d;
        }
    }
}
