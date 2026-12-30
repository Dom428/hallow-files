// Hallow Files 1.3 - video and audio in the preview pane and quick look (WPF's MediaElement - Windows Media Foundation). It opens
// paused on the first frame and never starts by itself; it starts muted every time Hallow Files starts (the mute button unmutes it
// for this session only - still nothing plays until you press play). Play / pause, a position bar and the time.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public class MediaPreview : Border
    {
        public static readonly System.Collections.Generic.HashSet<string> VideoExt = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".mov", ".avi", ".wmv", ".webm", ".m4v", ".3gp", ".mpg", ".mpeg", ".ts", ".mts", ".m2ts" };
        public static readonly System.Collections.Generic.HashSet<string> AudioExt = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp3", ".flac", ".wav", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".aiff", ".aif" };
        public static bool IsMedia(string ext) { return VideoExt.Contains(ext) || AudioExt.Contains(ext); }

        public readonly MediaElement Player;
        readonly Button play, mute; readonly Slider pos; readonly TextBlock time; readonly DispatcherTimer tick;
        readonly bool video; bool dragging;
        public static bool SessionMuted = true;   // every start of Hallow Files begins muted
        public bool IsPlaying { get; private set; }
        public bool IsMuted { get { return Player.IsMuted; } }
        public string Error { get; private set; }
        public bool Opened { get; private set; }
        readonly Controller c;

        public MediaPreview(Controller c, string path, bool isVideo, ImageSource poster)
        {
            this.c = c; video = isVideo;
            Player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, ScrubbingEnabled = true, Stretch = Stretch.Uniform, Volume = 0.8 };
            Player.IsMuted = SessionMuted;   // muted unless you unmuted one since Hallow Files started
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var stage = new Grid { Background = video ? Brushes.Black : Brushes.Transparent, MinHeight = video ? 120 : 0 };
            if (video) { Ui.Round(stage, 12); stage.Children.Add(Player); }
            else
            {
                stage.Children.Add(Player);   // audio: the element plays, the picture is the album art / an icon
                FrameworkElement art = poster != null ? (FrameworkElement)Ui.Round(new Image { Source = poster, Stretch = Stretch.Uniform, MaxHeight = 220 }, 12) : Icons.Make("music", 54, Ui.Res("Muted"));
                art.HorizontalAlignment = HorizontalAlignment.Center; art.VerticalAlignment = VerticalAlignment.Center; art.Margin = new Thickness(10, 16, 10, 16);
                stage.Children.Add(art);
            }
            g.Children.Add(stage);
            var bar = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            play = Btn("play", "Play (nothing plays until you press this)", TogglePlay); DockPanel.SetDock(play, Dock.Left); bar.Children.Add(play);
            mute = Btn(Player.IsMuted ? "volume-xmark" : "volume-high", "", ToggleMute); DockPanel.SetDock(mute, Dock.Right); bar.Children.Add(mute);
            time = new TextBlock { Text = "0:00", Foreground = Ui.Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0), MinWidth = 70, TextAlignment = TextAlignment.Right };
            DockPanel.SetDock(time, Dock.Right); bar.Children.Add(time);
            pos = new Slider { Minimum = 0, Maximum = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), IsMoveToPointEnabled = true, Focusable = false };
            pos.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((s, e) => dragging = true));
            pos.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, e) => { dragging = false; Seek(); }));
            pos.PreviewMouseLeftButtonUp += (s, e) => { if (!dragging) Seek(); };
            bar.Children.Add(pos);
            Grid.SetRow(bar, 1); g.Children.Add(bar);
            Child = g;
            SetMuteLook();
            Player.MediaOpened += (s, e) => { Opened = true; if (Player.NaturalDuration.HasTimeSpan) pos.Maximum = Math.Max(0.1, Player.NaturalDuration.TimeSpan.TotalSeconds); UpdateTime(); };
            Player.MediaFailed += (s, e) => { Error = e.ErrorException != null ? e.ErrorException.Message : "can't play"; time.Text = "can't play"; play.IsEnabled = false; };
            Player.MediaEnded += (s, e) => { Player.Pause(); Player.Position = TimeSpan.Zero; IsPlaying = false; SetPlayLook(); UpdateTime(); };
            tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; tick.Tick += (s, e) => UpdateTime();
            Unloaded += (s, e) => Stop();
            if (path != null)
            {
                try { Player.Source = new Uri(path); Player.Pause(); }   // opens it paused on the first frame - never Play() by itself
                catch (Exception ex) { Error = ex.Message; }
            }
        }
        Button Btn(string icon, string tip, Action a)
        {
            var b = new Button { Style = Ui.St("Flat"), Padding = new Thickness(9, 6, 9, 6), Content = Icons.Make(icon, 13, Ui.Res("Text")), ToolTip = tip, Focusable = false };
            b.Click += (s, e) => a(); return b;
        }
        public void TogglePlay()
        {
            if (IsPlaying) { Player.Pause(); IsPlaying = false; tick.Stop(); }
            else { Player.Play(); IsPlaying = true; tick.Start(); }
            SetPlayLook(); UpdateTime();
        }
        public void ToggleMute()
        {
            Player.IsMuted = !Player.IsMuted;
            SessionMuted = Player.IsMuted;
            SetMuteLook();
        }
        void SetMuteLook() { mute.Content = Icons.Make(Player.IsMuted ? "volume-xmark" : "volume-high", 13, Player.IsMuted ? Ui.Res("Muted") : Ui.Res("Text")); mute.ToolTip = Player.IsMuted ? "Muted - click to hear it" : "Sound on - click to mute"; }
        void SetPlayLook() { play.Content = Icons.Make(IsPlaying ? "pause" : "play", 13, Ui.Res("Text")); play.ToolTip = IsPlaying ? "Pause" : "Play"; }
        void Seek() { try { Player.Position = TimeSpan.FromSeconds(pos.Value); UpdateTime(); } catch { } }
        void UpdateTime()
        {
            var p = Player.Position; var d = Player.NaturalDuration.HasTimeSpan ? Player.NaturalDuration.TimeSpan : TimeSpan.Zero;
            if (!dragging) pos.Value = Math.Min(pos.Maximum, p.TotalSeconds);
            time.Text = T(p) + (d > TimeSpan.Zero ? " / " + T(d) : "");
        }
        static string T(TimeSpan t) { return t.TotalHours >= 1 ? ((int)t.TotalHours) + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00") : ((int)t.TotalMinutes) + ":" + t.Seconds.ToString("00"); }
        // stops and lets go of the file (when the preview moves on)
        public void Stop() { tick.Stop(); IsPlaying = false; try { Player.Stop(); Player.Close(); Player.Source = null; } catch { } }
        // --snap: a made-up frame and time
        public void Fake(ImageSource frame, string timeText)
        {
            var g = (Grid)Child; var stage = (Grid)g.Children[0];
            if (frame != null && video) stage.Children.Add(new Image { Source = frame, Stretch = Stretch.Uniform });
            time.Text = timeText; pos.Maximum = 100; pos.Value = 32;
        }
    }
}
