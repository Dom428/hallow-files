// Hallow Files 1.1 - Quick look: Space opens a big preview of the selected item over the window (pictures, text and code, PDFs
// and anything else with a registered preview handler - hosted out of process like the preview pane - and the shell's thumbnail
// plus media details for the rest). Left / Right / Up / Down move through the folder (the list's selection follows), Enter
// opens the item, Esc or Space closes. Items inside a zip are previewed from a temp copy (only files up to 64 MB); online-only
// cloud files aren't previewed (that would download them).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowFiles
{
    public class QuickLook : Border
    {
        readonly MainWindow w; readonly Controller c;
        readonly TextBlock title = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock sub = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly ContentControl icon = new ContentControl { Width = 28, Height = 28, Margin = new Thickness(0, 0, 12, 0) };
        readonly ContentControl body = new ContentControl();
        Pane pane; int gen; PreviewHandlerHost host;
        public FileEntry Current { get; private set; }
        public int Shown;   // tests: how many items it has shown

        public QuickLook(MainWindow w, Controller c)
        {
            this.w = w; this.c = c;
            Visibility = Visibility.Collapsed; Focusable = true;
            Background = new SolidColorBrush(Color.FromArgb(Look.IsLight ? (byte)0x70 : (byte)0xA0, 0, 0, 0));
            var card = new Border { Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Margin = new Thickness(48, 28, 48, 28), Padding = new Thickness(18, 14, 18, 16) };
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 4, Opacity = 0.45 };
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(btns, Dock.Right);
            var prev = Btn("chevron-left", "Previous (Left)", () => Move(-1)); var next = Btn("chevron-right", "Next (Right)", () => Move(1));
            var open = Btn("arrow-up-right-from-square", "Open (Enter)", OpenCurrent); var close = Btn("xmark", "Close (Esc / Space)", Close);
            foreach (var b in new[] { prev, next, open, close }) btns.Children.Add(b);
            head.Children.Add(btns);
            DockPanel.SetDock(icon, Dock.Left); head.Children.Add(icon);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; sub.Foreground = Ui.Res("Muted"); tx.Children.Add(title); tx.Children.Add(sub); head.Children.Add(tx);
            g.Children.Add(head);
            Grid.SetRow(body, 1); g.Children.Add(body);
            card.Child = g; Child = card;
            MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == this) Close(); };   // a click outside the card closes
        }
        Button Btn(string ic, string tip, Action a)
        {
            var b = new Button { Style = Ui.St("Flat"), Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(2, 0, 0, 0), ToolTip = tip, Content = Icons.Make(ic, 13, Ui.Res("Text")), Focusable = false };
            b.Click += (s, e) => a(); return b;
        }
        public bool IsOpen { get { return Visibility == Visibility.Visible; } }
        public object Body { get { return body.Content; } }   // tests

        public bool Open(Pane p)
        {
            if (p == null || p.Active == null || p.Active.Model == null) return false;
            var sel = p.Selected; if (sel.Count == 0) return false;
            pane = p; Visibility = Visibility.Visible; Focus();
            Show(sel[0]); return true;
        }
        public void Close()
        {
            if (!IsOpen) return;
            gen++; DropHost(); body.Content = null; Current = null; Visibility = Visibility.Collapsed;
            if (pane != null) pane.FocusList();
        }
        // the next / previous item in the folder (clamped at the ends); the list's selection follows
        public static int Step(int index, int delta, int count) { if (count <= 0) return -1; if (index < 0) return delta >= 0 ? 0 : count - 1; return Math.Max(0, Math.Min(count - 1, index + delta)); }
        public void Move(int delta)
        {
            if (!IsOpen || pane == null || pane.Active == null || pane.Active.Model == null) return;
            var items = pane.Active.Model.View.Items; int i = Step(items.IndexOf(Current), delta, items.Count); if (i < 0) return;
            var e = items[i]; if (e == Current) return;
            pane.List.SelectedItems.Clear(); pane.List.SelectedItem = e; pane.List.ScrollIntoView(e);
            Show(e);
        }
        void OpenCurrent() { var e = Current; var p = pane; if (e == null || p == null) return; Close(); w.Open(p, new List<FileEntry> { e }, false); }

        public void Show(FileEntry e)
        {
            Current = e; Shown++; var g = ++gen; DropHost();
            var items = pane != null && pane.Active != null && pane.Active.Model != null ? pane.Active.Model.View.Items : null;
            int idx = items == null ? -1 : items.IndexOf(e);
            title.Text = e.Name;
            sub.Text = (idx >= 0 ? (idx + 1).ToString("N0") + " of " + items.Count.ToString("N0") + "   " : "") + e.TypeText + (e.IsDir ? "" : "   " + Fmt.Size(e.Size)) + "   " + e.DateText + (e.IsCloudOnly ? "   online only" : "");
            icon.Content = new Image { Source = e.Icon, Stretch = Stretch.Uniform };
            body.Content = Note("");
            bool recycled = RecycleBin.IsItem(e);
            if (recycled) sub.Text += "   deleted from " + (string.IsNullOrEmpty(e.RelFolder) ? "?" : e.RelFolder);
            if (Snap.On) return;
            // 1.4: Recycle Bin items are read from the bin's own copy ($R), read only - never restored to be shown
            var data = recycled ? c.Bin.DataPath(e) : null;
            if (e.IsDir)
            {
                var dir = recycled ? data : e.Virtual ? null : e.FullPath;
                body.Content = Note(recycled ? "A folder in the Recycle Bin." : e.Virtual ? "A folder." : "A folder - Enter opens it.");
                if (dir != null) Async(g, () => { int n = 0; DirLister.List(dir, CancellationToken.None, l => n += l.Count, 4096, 1000); return n; }, r => body.Content = Big(IconFor(e), Fmt.Count(r is int ? (int)r : 0, "item") + " inside" + (recycled ? " (in the Recycle Bin)" : "")));
                return;
            }
            if (e.IsCloudOnly) { body.Content = Note("This file is online only. Previewing it would download it - Enter opens (and downloads) it."); return; }
            if (recycled && data != null) { Load(e, data, g); return; }
            if (recycled) { Async(g, () => Shell.Image(e.Tag as string, 512, Shell.SIIGBF_BIGGERSIZEOK), r => body.Content = Big(r as ImageSource ?? e.Icon, "In the Recycle Bin - from " + e.RelFolder)); return; }
            if (e.Virtual && e.Size > (MediaPreview.IsMedia(e.Ext) ? 128L : 64L) * 1024 * 1024) { body.Content = Note(e.DevObject != null ? "Too big to preview from the device - Enter opens it." : "Too big to preview from inside the archive - Enter opens it."); return; }
            Async(g, () => { try { return e.Virtual ? ZipBrowse.ToTemp(e) : e.FullPath; } catch (PasswordNeededException x) { return x; } }, r => { if (r is PasswordNeededException) { body.Content = Note("This file is protected with a password - Enter opens it and asks for the password."); return; } var path = r as string; if (path == null) { body.Content = Note("Couldn't read it."); return; } Load(e, path, g); });
        }
        // --snap: made-up content
        public void ShowFake(Pane p, FileEntry e, ImageSource img, string text)
        {
            pane = p; Visibility = Visibility.Visible; Show(e);
            if (img != null) body.Content = Ui.Round(new Image { Source = img, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.Both }, 16);
            if (text != null) body.Content = new TextBox { Style = Ui.St("Code"), Text = text };
        }
        void Load(FileEntry e, string path, int g)
        {
            var ext = e.Ext;
            if (PreviewPane.ImageExt.Contains(ext))
                Async(g, () =>
                {
                    try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; b.DecodePixelWidth = 1800; b.UriSource = new Uri(path); b.EndInit(); b.Freeze(); return b; }
                    catch { return Shell.Image(path, 1024, Shell.SIIGBF_BIGGERSIZEOK); }
                }, r => body.Content = r == null ? (UIElement)Note("Windows can't decode this picture here.") : Ui.Round(new Image { Source = (ImageSource)r, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly }, 16));
            else if (PreviewPane.TextExt.Contains(ext) || (e.Size < 512 * 1024 && ext.Length == 0)) Text(path, g, true);
            else if (MediaPreview.IsMedia(ext)) body.Content = new MediaPreview(c, path, MediaPreview.VideoExt.Contains(ext), null);   // 1.3: paused, muted, plays only when asked
            else if (c.S.PreviewHandlers && PreviewHandlerHost.HandlerFor(ext) != Guid.Empty)
            {
                host = new PreviewHandlerHost();
                var wrap = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(9), Child = host };
                body.Content = wrap;
                host.Failed += msg => { if (body.Content == wrap) Media(path, g); };
                host.Open(path);
            }
            else if (e.Size < 256 * 1024) Text(path, g, false);
            else Media(path, g);
        }
        void Text(string path, int g, bool sure)
        {
            Async(g, () =>
            {
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var buf = new byte[(int)Math.Min(f.Length, 512 * 1024)]; int n = 0, k;
                    while (n < buf.Length && (k = f.Read(buf, n, buf.Length - n)) > 0) n += k;
                    if (PreviewPane.LooksBinary(buf, n)) return null;
                    using (var r = new StreamReader(new MemoryStream(buf, 0, n), new UTF8Encoding(false), true)) return r.ReadToEnd() + (f.Length > n ? "\n\n... (the first 512 KB of " + Fmt.Size(f.Length) + ")" : "");
                }
            }, r => { var s = r as string; if (s == null) Media(path, g); else body.Content = new TextBox { Style = Ui.St("Code"), Text = s }; });
        }
        void Media(string path, int g)
        {
            Async(g, () => new object[] { Shell.MediaInfo(path), Shell.Image(path, 768, Shell.SIIGBF_BIGGERSIZEOK) }, r =>
            {
                var a = (object[])r; var facts = (List<KeyValuePair<string, string>>)a[0];
                var line = string.Join("   ", facts.Select(kv => kv.Key + ": " + kv.Value));
                body.Content = Big(a[1] as ImageSource ?? (Current != null ? Current.Icon : null), line.Length > 0 ? line : "No preview for this kind of file - Enter opens it.");
            });
        }
        static UIElement Big(ImageSource img, string text)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (img != null) sp.Children.Add(Ui.Round(new Image { Source = img, MaxWidth = 512, MaxHeight = 420, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly }, 16));
            sp.Children.Add(new TextBlock { Text = text, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
            return sp;
        }
        static ImageSource IconFor(FileEntry e) { return e.HasThumb ? e.Thumb : e.Icon; }
        static TextBlock Note(string s) { return new TextBlock { Text = s, Foreground = Ui.Res("Muted"), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }; }
        void Async(int g, Func<object> work, Action<object> done)
        {
            var t = new Thread(() =>
            {
                object r = null; try { r = work(); } catch { }
                Dispatcher.BeginInvoke(new Action(() => { if (g == gen && IsOpen) done(r); }));
            }) { IsBackground = true, Name = "quick look" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        void DropHost() { if (host != null) { try { host.Dispose(); } catch { } host = null; } var m = body.Content as MediaPreview; if (m != null) m.Stop(); }

        // keys while it's open: true = handled
        public bool Key(Key k)
        {
            if (!IsOpen) return false;
            switch (k)
            {
                case System.Windows.Input.Key.Escape: case System.Windows.Input.Key.Space: Close(); return true;
                case System.Windows.Input.Key.Left: case System.Windows.Input.Key.Up: Move(-1); return true;
                case System.Windows.Input.Key.Right: case System.Windows.Input.Key.Down: Move(1); return true;
                case System.Windows.Input.Key.Home: Move(-int.MaxValue / 2); return true;
                case System.Windows.Input.Key.End: Move(int.MaxValue / 2); return true;
                case System.Windows.Input.Key.Enter: OpenCurrent(); return true;
            }
            return false;
        }
    }
}
