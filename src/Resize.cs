// Hallow Files 1.2 - resize / convert pictures in a batch with Windows Imaging (WIC, through WPF's codecs): the selected pictures are
// read (never changed), made smaller (never bigger) and / or turned into JPG / PNG / BMP / TIFF / GIF in a staging folder, then copied
// into a subfolder ("Resized") next to them with the same IFileOperation copy as everything else. EXIF orientation is applied;
// other metadata (camera, GPS) isn't carried over.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowFiles
{
    public class ResizeOptions
    {
        public string Format = "same";   // same | jpg | png | bmp | tiff | gif
        public int LongSide = 1920;      // 0 = keep the size
        public int Percent;              // > 0: this share of the size instead of LongSide
        public int Quality = 85;         // JPG
        public string Folder = "Resized";
    }

    public static class ImageBatch
    {
        public static readonly HashSet<string> Exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".jfif", ".webp", ".heic", ".heif", ".avif", ".ico" };
        public static bool IsImage(string path) { return Exts.Contains(Path.GetExtension(path ?? "")); }
        public static readonly string[] Formats = { "same", "jpg", "png", "bmp", "tiff", "gif" };

        // the new size: the long side at most LongSide (or Percent of it), never bigger than the picture
        public static Size Target(int w, int h, ResizeOptions o)
        {
            double k = 1;
            if (o.Percent > 0) k = Math.Min(1, o.Percent / 100.0);
            else if (o.LongSide > 0) k = Math.Min(1, o.LongSide / (double)Math.Max(w, h));
            return new Size(Math.Max(1, (int)Math.Round(w * k)), Math.Max(1, (int)Math.Round(h * k)));
        }
        // the output's extension: the same format where Windows can write it (WebP / HEIC / AVIF / ICO become PNG)
        public static string OutExt(string src, string format)
        {
            if (format != "same") return format == "tiff" ? ".tif" : "." + format;
            var e = Path.GetExtension(src).ToLowerInvariant();
            switch (e) { case ".jpg": case ".jpeg": case ".jfif": return ".jpg"; case ".png": return ".png"; case ".bmp": return ".bmp"; case ".gif": return ".gif"; case ".tif": case ".tiff": return ".tif"; }
            return ".png";
        }
        public static string OutName(string src, string format, ICollection<string> taken)
        {
            var stem = Path.GetFileNameWithoutExtension(src); var ext = OutExt(src, format);
            var n = stem + ext; int i = 2;
            while (taken.Contains(n)) n = stem + " (" + i++ + ")" + ext;
            taken.Add(n); return n;
        }
        // EXIF orientation (1 = as is, 3 = 180, 6 = 90 clockwise, 8 = 270)
        static int Orientation(BitmapFrame f)
        {
            try { var m = f.Metadata as BitmapMetadata; if (m == null) return 1; var v = m.GetQuery("/app1/ifd/{ushort=274}"); return v == null ? 1 : Convert.ToInt32(v); } catch { return 1; }
        }
        public static BitmapSource Make(string src, ResizeOptions o)
        {
            BitmapFrame f;
            using (var s = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                f = BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
            BitmapSource b = f;
            int rot = Orientation(f) == 3 ? 180 : Orientation(f) == 6 ? 90 : Orientation(f) == 8 ? 270 : 0;
            if (rot != 0) b = new TransformedBitmap(b, new RotateTransform(rot));
            var t = Target(b.PixelWidth, b.PixelHeight, o);
            if ((int)t.Width != b.PixelWidth || (int)t.Height != b.PixelHeight) b = new TransformedBitmap(b, new ScaleTransform(t.Width / b.PixelWidth, t.Height / b.PixelHeight));
            if (b.CanFreeze) b.Freeze();
            return b;
        }
        public static void Save(BitmapSource b, string path, ResizeOptions o)
        {
            BitmapEncoder enc; var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".jpg")
            {
                // JPG has no transparency: onto white
                var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, b.PixelWidth, b.PixelHeight)); dc.DrawImage(b, new Rect(0, 0, b.PixelWidth, b.PixelHeight)); }
                var rtb = new RenderTargetBitmap(b.PixelWidth, b.PixelHeight, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv); b = rtb;
                enc = new JpegBitmapEncoder { QualityLevel = Math.Max(30, Math.Min(100, o.Quality)) };
            }
            else if (ext == ".bmp") enc = new BmpBitmapEncoder();
            else if (ext == ".gif") enc = new GifBitmapEncoder();
            else if (ext == ".tif") enc = new TiffBitmapEncoder();
            else enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(b));
            using (var s = new FileStream(path, FileMode.CreateNew)) enc.Save(s);
        }
        // must run on an STA thread (WPF draws the JPG background). Returns the files made in outDir; errors are counted, not thrown.
        public static List<string> Run(IList<string> sources, string outDir, ResizeOptions o, CancellationToken stop, Action<int> progress, out int failed)
        {
            failed = 0; var made = new List<string>(); var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Directory.CreateDirectory(outDir);
            int i = 0;
            foreach (var src in sources)
            {
                if (stop.IsCancellationRequested) break;
                try { var b = Make(src, o); var p = Path.Combine(outDir, OutName(src, o.Format, taken)); Save(b, p, o); made.Add(p); }
                catch { failed++; }
                if (progress != null) progress(++i);
            }
            return made;
        }
    }

    // the dialog: format, size, quality, the subfolder's name
    public class ResizeDialog : Window
    {
        public ResizeOptions Options;
        readonly ComboBox fmt, size; readonly Slider quality; readonly TextBox folder; readonly TextBlock qv;
        static readonly int[] sides = { 640, 1280, 1920, 2560, 3840 };
        static readonly int[] pcts = { 25, 50, 75 };
        public ResizeDialog(ResizeOptions start, int count, Window owner)
        {
            Options = start ?? new ResizeOptions();
            Title = "Resize or convert pictures"; Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; Owner = owner;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var sp = new StackPanel { Margin = new Thickness(20, 16, 20, 18) };
            sp.Children.Add(new TextBlock { Text = Fmt.Count(count, "picture"), FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            sp.Children.Add(Ui.Small("The originals aren't changed: the new pictures go into a subfolder next to them."));
            Func<string, UIElement, FrameworkElement> row = (label, ctl) => { var d = new DockPanel { Margin = new Thickness(0, 10, 0, 0) }; var t = new TextBlock { Text = label, Width = 110, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(t, Dock.Left); d.Children.Add(t); d.Children.Add(ctl); return d; };
            fmt = new ComboBox { Style = Ui.St("Combo"), ItemsSource = new[] { "Keep the format", "JPG", "PNG", "BMP", "TIFF", "GIF" }, SelectedIndex = Math.Max(0, Array.IndexOf(ImageBatch.Formats, Options.Format)) };
            sp.Children.Add(row("Format", fmt));
            var sizeNames = new List<string> { "Keep the size" }; sizeNames.AddRange(sides.Select(s => "Long side " + s + " px")); sizeNames.AddRange(pcts.Select(p => p + " %"));
            int si = Options.Percent > 0 ? 1 + sides.Length + Math.Max(0, Array.IndexOf(pcts, Options.Percent)) : Options.LongSide <= 0 ? 0 : 1 + Math.Max(0, Array.IndexOf(sides, Options.LongSide));
            size = new ComboBox { Style = Ui.St("Combo"), ItemsSource = sizeNames, SelectedIndex = si };
            sp.Children.Add(row("Size", size));
            var qp = new DockPanel(); qv = new TextBlock { Width = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold }; DockPanel.SetDock(qv, Dock.Right); qp.Children.Add(qv);
            quality = new Slider { Minimum = 40, Maximum = 100, Value = Options.Quality, TickFrequency = 5, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, Style = Ui.St("HFader"), Foreground = Accent.FillBrush };
            quality.ValueChanged += (s, e) => qv.Text = (int)quality.Value + ""; qv.Text = Options.Quality + ""; qp.Children.Add(quality);
            sp.Children.Add(row("JPG quality", qp));
            folder = new TextBox { Style = Ui.St("Field"), Text = Options.Folder };
            sp.Children.Add(row("Into the folder", folder));
            sp.Children.Add(Ui.Small("Pictures are made smaller, never bigger. WebP, HEIC and AVIF become PNG when \"Keep the format\" is picked (Windows can read them, not write them). Camera and GPS details aren't copied."));
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var ok = new Button { Content = "Make them", Style = Ui.St("Accent"), IsDefault = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0) };
            ok.Click += (s, e) => { Read(); if (Options.Folder.Length == 0 || Options.Folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { Ask.Tell(this, "Pick another folder name", "That isn't a folder name Windows allows."); return; } DialogResult = true; };
            var cancel = new Button { Content = "Cancel", Style = Ui.St("Btn"), IsCancel = true, Padding = new Thickness(14, 7, 14, 7) };
            btns.Children.Add(ok); btns.Children.Add(cancel); sp.Children.Add(btns);
            Content = sp;
        }
        public void Read()
        {
            Options = new ResizeOptions { Format = ImageBatch.Formats[Math.Max(0, fmt.SelectedIndex)], Quality = (int)quality.Value, Folder = (folder.Text ?? "").Trim() };
            int i = size.SelectedIndex;
            if (i <= 0) Options.LongSide = 0; else if (i <= sides.Length) Options.LongSide = sides[i - 1]; else { Options.LongSide = 0; Options.Percent = pcts[i - 1 - sides.Length]; }
        }
    }

    // ---- Hallow Notes (a separate Hallow app): "Open in Hallow Notes" only when it's installed; just started with the file
    public static class HallowNotes
    {
        public static string DefaultExe { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Hallow Notes", "HallowNotes.exe"); } }
        public static string ExeOverride;                       // tests / --snap
        public static Func<string, bool> Exists = File.Exists;
        public static string Find() { var p = ExeOverride ?? DefaultExe; try { return Exists(p) ? p : null; } catch { return null; } }
        public static readonly HashSet<string> Exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".markdown", ".text", ".log", ".rst", ".org" };
        public static bool CanOpen(string path) { return path != null && Exts.Contains(Path.GetExtension(path)); }
        public static System.Diagnostics.ProcessStartInfo StartInfo(string exe, string file) { return new System.Diagnostics.ProcessStartInfo(exe, "\"" + file.Replace("\"", "") + "\"") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) }; }
        // null = started; never in test mode or --snap
        public static string Open(string file)
        {
            if (Paths.TestMode || Snap.On) return "test mode: Hallow Notes isn't started";
            var exe = Find(); if (exe == null) return "Hallow Notes isn't installed.";
            try { System.Diagnostics.Process.Start(StartInfo(exe, file)); return null; } catch (Exception e) { return "Couldn't start Hallow Notes: " + e.Message; }
        }
    }
}
