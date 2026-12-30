// Hallow Files - the preview pane (Alt+P): images (WPF / Windows Imaging codecs, else the shell thumbnail), text and code in a
// monospace view (first 256 KB, binary files are detected and not shown as text), media details from the shell's property
// system (length, dimensions, artist...), and - when "Use Windows preview handlers" is on - PDFs, Office files and anything
// else with a registered IPreviewHandler, hosted out of process (CLSCTX_LOCAL_SERVER, like Explorer's prevhost.exe) so a
// broken handler can't take Hallow Files down. Everything loads off the UI thread; a newer selection wins.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace HallowFiles
{
    public class PreviewPane : Border
    {
        public static readonly HashSet<string> TextExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".log", ".ini", ".cfg", ".conf", ".json", ".xml", ".yml", ".yaml", ".toml", ".csv", ".tsv",
            ".cs", ".c", ".h", ".cpp", ".hpp", ".py", ".js", ".ts", ".tsx", ".jsx", ".java", ".kt", ".go", ".rs", ".rb", ".php", ".lua", ".sh", ".ps1", ".psm1", ".bat", ".cmd",
            ".html", ".htm", ".css", ".scss", ".sql", ".xaml", ".csproj", ".sln", ".props", ".targets", ".gitignore", ".gitattributes", ".editorconfig", ".reg", ".srt", ".vtt", ".nfo", ".swift", ".dart", ".vue", ".svg" };
        public static readonly HashSet<string> ImageExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".ico", ".webp", ".heic", ".heif", ".jxr", ".wdp", ".dds", ".avif" };
        static readonly HashSet<string> MediaExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".mov", ".avi", ".wmv", ".webm", ".m4v", ".mp3", ".flac", ".wav", ".m4a", ".aac", ".ogg", ".opus", ".wma" };

        readonly Controller c;
        readonly Image thumb = new Image { Width = 48, Height = 48, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };
        readonly TextBlock name = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        readonly TextBlock kind = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        readonly StackPanel facts = new StackPanel { Margin = new Thickness(0, 16, 0, 14) };
        readonly ContentControl body = new ContentControl();
        PreviewHandlerHost host; int generation; FileEntry current;

        public PreviewPane(Controller c)
        {
            this.c = c;
            Background = Ui.Res("Panel"); Padding = new Thickness(18, 16, 18, 16); CornerRadius = new CornerRadius(16); Margin = new Thickness(2, 4, 8, 8);   // 1.14: a round card
            kind.Foreground = Ui.Res("Muted");
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var head = new DockPanel();
            thumb.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(thumb, Dock.Left); head.Children.Add(thumb);
            var ht = new StackPanel(); ht.Children.Add(name); ht.Children.Add(kind); head.Children.Add(ht);
            g.Children.Add(head);
            Grid.SetRow(facts, 1); g.Children.Add(facts);
            Grid.SetRow(body, 2); g.Children.Add(body);
            Child = g;
            Clear();
        }
        public object Body { get { return body.Content; } }   // tests
        void StopMedia() { var m = body.Content as MediaPreview; if (m != null) m.Stop(); }
        public void Clear()
        {
            generation++; current = null; DropHost(); StopMedia();
            thumb.Source = null; name.Text = "Preview"; kind.Text = "Select a file to see it here."; facts.Children.Clear(); body.Content = null;
        }
        void Fact(string k, string v)
        {
            if (string.IsNullOrEmpty(v)) return;
            var d = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var kt = new TextBlock { Text = k, Width = 92, Foreground = Ui.Res("Muted"), FontSize = 11.5 }; DockPanel.SetDock(kt, Dock.Left);
            d.Children.Add(kt); d.Children.Add(new TextBlock { Text = v, TextWrapping = TextWrapping.Wrap, FontSize = 12 });
            facts.Children.Add(d);
        }
        static TextBlock Note(string s) { return new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Muted"), FontSize = 12, Margin = new Thickness(0, 8, 0, 0) }; }

        public void Show(FileEntry e)
        {
            if (e == null) { Clear(); return; }
            if (current == e) return;
            current = e; var gen = ++generation; DropHost(); StopMedia();
            name.Text = e.Name; kind.Text = e.TypeText + (e.IsCloudOnly ? "  -  online only" : "");
            thumb.Source = e.Icon;
            facts.Children.Clear(); body.Content = null;
            if (!e.IsDir) Fact("Size", Fmt.Size(e.Size) + (e.Size >= 1024 ? " (" + e.Size.ToString("N0") + " bytes)" : ""));
            bool recycled = RecycleBin.IsItem(e);
            Fact(recycled ? "Deleted" : "Modified", e.DateText);
            if (e.RelFolder != null) Fact(recycled ? "From" : e.DevObject != null ? "Space" : "Folder", e.RelFolder.Length == 0 ? "(here)" : e.RelFolder);
            if (e.Cloud != CloudState.None) Fact("Status", e.StatusText);
            if (e.IsDir)
            {
                if (recycled && !Snap.On) ShowBinFolder(e, gen);
                if (e.Virtual) return;
                Fact("Contains", e.FolderSize >= 0 ? Fmt.Size(e.FolderSize) : "");
                body.Content = Ui.Btn("Calculate folder size", "Adds up everything inside (in the background)", () => c.CalculateSize(e, null));
                return;
            }
            if (e.IsCloudOnly) { body.Content = Note("This file is online only. Previewing it would download it, so Hallow Files doesn't - open it to download."); return; }
            if (Snap.On) return;
            if (recycled)
            {
                // 1.4: read straight from the bin's own copy ($R), read only - nothing is restored to show it
                var data = c.Bin.DataPath(e);
                if (data == null) { body.Content = Note("In the Recycle Bin. Restore it to open it."); return; }
                LoadByType(e, data, gen);
                return;
            }
            if (e.Virtual)
            {
                // inside an archive or on a phone: preview a temp copy (small files only; media up to 128 MB)
                var where = e.DevObject != null ? "on the device" : "inside the archive";
                if (e.Size > (MediaPreview.IsMedia(e.Ext) ? 128L : 32L) * 1024 * 1024) { body.Content = Note("Too big to preview " + where + " - open it to see it."); return; }
                Async(gen, () => { try { return ZipBrowse.ToTemp(e); } catch (PasswordNeededException x) { return x; } }, r => { var p = r as string; var pw = r as PasswordNeededException; if (pw != null) ShowLocked(e, pw); else if (p != null) LoadByType(e, p, gen); else body.Content = Note("Couldn't read it " + where + "."); });
                return;
            }
            LoadByType(e, e.FullPath, gen);
        }
        // 1.12: a file with a password: a quiet note and a button (the preview never pops a dialog up by itself)
        public void ShowLocked(FileEntry e, PasswordNeededException pw)
        {
            var sp = new StackPanel(); sp.Children.Add(Note(pw.Wrong ? "That password didn't open this file." : "This file is protected with a password."));
            var b = Ui.Btn(pw.Wrong ? "Try again..." : "Enter password...", "Unlock it to preview it", () => { if (ArchivePassword.AskFor(Window.GetWindow(this), pw.Archive, pw.Wrong) && current == e) { current = null; Show(e); } });
            b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(b);
            body.Content = sp;
        }
        void LoadByType(FileEntry e, string path, int gen)
        {
            var ext = e.Ext; bool onDisk = !e.Virtual || RecycleBin.IsItem(e);
            if (ext == ".zip" && onDisk) LoadZip(path, gen);
            else if (SevenZip.IsArchiveName(e.Name) && onDisk) LoadArchive(path, gen);
            else if (ImageExt.Contains(ext)) LoadImage(path, gen);
            else if (MediaPreview.IsMedia(ext)) ShowMedia(e, path, gen);
            else if (TextExt.Contains(ext) || (e.Size < 512 * 1024 && ext.Length == 0)) LoadText(path, gen, e.Size);
            else if (MediaExt.Contains(ext)) LoadMedia(path, gen);
            else if (c.S.PreviewHandlers && PreviewHandlerHost.HandlerFor(ext) != Guid.Empty) ShowHandler(path, ext);
            else if (e.Size < 256 * 1024) LoadText(path, gen, e.Size);   // maybe text with an unknown extension (binary is detected)
            else LoadMedia(path, gen);
        }
        // 1.4: a deleted folder: what's in it (from its $R folder, top level only, read only)
        void ShowBinFolder(FileEntry e, int gen)
        {
            var data = c.Bin.DataPath(e); if (data == null) { body.Content = Note("A folder in the Recycle Bin. Restore it to open it."); return; }
            Async(gen, () =>
            {
                var names = new List<string>(); int n = 0;
                DirLister.List(data, CancellationToken.None, l => { n += l.Count; foreach (var x in l) if (names.Count < 400) names.Add(x.Name + (x.IsDir ? "\\" : "")); }, 4096, 1000);
                names.Sort(Natural.Compare);
                return new object[] { n, string.Join("\n", names) + (n > names.Count ? "\n..." : "") };
            }, r =>
            {
                var a = r as object[]; if (a == null) { body.Content = Note("Couldn't read this folder in the Recycle Bin."); return; }
                Fact("Contains", Fmt.Count((int)a[0], "item"));
                body.Content = (int)a[0] == 0 ? (UIElement)Note("An empty folder.") : new TextBox { Style = Ui.St("Code"), Text = (string)a[1] };
            });
        }
        // --snap: made-up content
        public void ShowFake(FileEntry e, ImageSource img, string text)
        {
            Show(e);
            if (img != null) { thumb.Source = img; body.Content = Ui.Round(new Image { Source = img, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, VerticalAlignment = VerticalAlignment.Top }, 12); Fact("Dimensions", (int)img.Width + " x " + (int)img.Height); }
            if (text != null) body.Content = new TextBox { Style = Ui.St("Code"), Text = text };
        }

        void Async(int gen, Func<object> work, Action<object> done)
        {
            var t = new Thread(() =>
            {
                object r = null; try { r = work(); } catch { }
                Dispatcher.BeginInvoke(new Action(() => { if (gen == generation) done(r); }));
            }) { IsBackground = true, Name = "preview" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        void LoadImage(string path, int gen)
        {
            Async(gen, () =>
            {
                try
                {
                    var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    b.DecodePixelWidth = 900; b.UriSource = new Uri(path); b.EndInit(); b.Freeze();
                    var dims = BitmapFrame.Create(new Uri(path), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    return new object[] { b, dims.PixelWidth + " x " + dims.PixelHeight };
                }
                catch { return new object[] { Shell.Image(path, 512, Shell.SIIGBF_BIGGERSIZEOK), null }; }
            }, r =>
            {
                var a = r as object[]; var img = a == null ? null : a[0] as ImageSource;
                if (a != null && a[1] != null) Fact("Dimensions", (string)a[1]);
                body.Content = img == null ? (UIElement)Note("Windows can't decode this image here.") : Ui.Round(new Image { Source = img, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, VerticalAlignment = VerticalAlignment.Top }, 12);
            });
        }
        // 1.3: video / audio - paused on the first frame, muted, plays only when asked; the media details underneath
        void ShowMedia(FileEntry e, string path, int gen)
        {
            var mp = new MediaPreview(c, path, MediaPreview.VideoExt.Contains(e.Ext), null) { MaxHeight = 420, VerticalAlignment = VerticalAlignment.Top };
            body.Content = mp;
            Async(gen, () => Shell.MediaInfo(path), r => { var l = r as List<KeyValuePair<string, string>>; if (l != null) foreach (var kv in l) Fact(kv.Key, kv.Value); });
        }
        public MediaPreview ShowFakeMedia(FileEntry e, ImageSource frame, string time)
        {
            Show(e); var mp = new MediaPreview(c, null, true, null) { MaxHeight = 420, VerticalAlignment = VerticalAlignment.Top }; mp.Fake(frame, time); body.Content = mp;
            Fact("Length", "4:12"); Fact("Frame size", "3840 x 2160"); Fact("Frame rate", "60 frames/second");
            return mp;
        }
        // 1.3: a .7z / .rar / .tar / .gz: what's inside (7-Zip's listing), or how to see it
        void LoadArchive(string path, int gen)
        {
            if (!SevenZip.Available) { body.Content = Note("Install 7-Zip (7-zip.org) and Hallow Files shows what's inside ." + System.IO.Path.GetExtension(path).TrimStart('.') + " files and opens them like folders (read only). Until then it opens with its own app."); return; }
            Async(gen, () =>
            {
                List<ArcEntry> l; try { l = SevenZip.List(path); } catch (PasswordNeededException) { return "locked"; }
                return new object[] { l.Count, l.Sum(x => x.Size), string.Join("\n", l.Select(x => x.Path).Take(400)) + (l.Count > 400 ? "\n..." : "") };
            }, r =>
            {
                if (r is string) { body.Content = Note("This archive is protected with a password. Open it to type the password and see what's inside."); return; }   // 1.12
                var a = r as object[]; if (a == null) { body.Content = Note("Couldn't read this archive (it may be damaged)."); return; }
                Fact("Entries", ((int)a[0]).ToString("N0")); Fact("Unpacked", Fmt.Size((long)a[1]));
                body.Content = new TextBox { Style = Ui.St("Code"), Text = (string)a[2] };
            });
        }
        // a .zip: what's inside (read from its directory only)
        void LoadZip(string path, int gen)
        {
            Async(gen, () =>
            {
                using (var z = System.IO.Compression.ZipFile.OpenRead(path))
                {
                    long total = z.Entries.Sum(x => x.Length);
                    var names = z.Entries.Select(x => x.FullName).Where(n => n.Length > 0).Take(400).ToList();
                    return new object[] { z.Entries.Count, total, string.Join("\n", names) + (z.Entries.Count > 400 ? "\n..." : "") };
                }
            }, r =>
            {
                var a = r as object[]; if (a == null) { body.Content = Note("Windows says this zip is damaged or not a zip."); return; }
                Fact("Entries", ((int)a[0]).ToString("N0")); Fact("Unpacked", Fmt.Size((long)a[1]));
                body.Content = new TextBox { Style = Ui.St("Code"), Text = (string)a[2] };
            });
        }
        void LoadText(string path, int gen, long size)
        {
            Async(gen, () =>
            {
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var buf = new byte[(int)Math.Min(f.Length, 256 * 1024)]; int n = 0, k;
                    while (n < buf.Length && (k = f.Read(buf, n, buf.Length - n)) > 0) n += k;
                    if (LooksBinary(buf, n)) return null;
                    using (var r = new StreamReader(new MemoryStream(buf, 0, n), new UTF8Encoding(false), true)) return r.ReadToEnd() + (f.Length > n ? "\n\n... (the first 256 KB of " + Fmt.Size(f.Length) + ")" : "");
                }
            }, r =>
            {
                var s = r as string;
                if (s == null) { LoadMedia(path, gen); return; }
                body.Content = new TextBox { Style = Ui.St("Code"), Text = s };
            });
        }
        public static bool LooksBinary(byte[] b, int n)
        {
            int check = Math.Min(n, 8192);
            if (check >= 2 && ((b[0] == 0xFF && b[1] == 0xFE) || (b[0] == 0xFE && b[1] == 0xFF))) return false;   // UTF-16 with a BOM
            int ctrl = 0;
            for (int i = 0; i < check; i++) { if (b[i] == 0) return true; if (b[i] < 8 || (b[i] > 13 && b[i] < 32 && b[i] != 27)) ctrl++; }
            return check > 0 && ctrl * 20 > check;
        }
        void LoadMedia(string path, int gen)
        {
            Async(gen, () => new object[] { Shell.MediaInfo(path), Shell.Image(path, 320, Shell.SIIGBF_BIGGERSIZEOK) }, r =>
            {
                var a = (object[])r; if (a == null) return;
                foreach (var kv in (List<KeyValuePair<string, string>>)a[0]) Fact(kv.Key, kv.Value);
                var img = a[1] as ImageSource;
                if (img != null) { thumb.Source = img; body.Content = Ui.Round(new Image { Source = img, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, VerticalAlignment = VerticalAlignment.Top, MaxHeight = 320 }, 12); }
                else body.Content = Note("No preview for this kind of file.");
            });
        }
        void ShowHandler(string path, string ext)
        {
            host = new PreviewHandlerHost();
            var wrap = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(9), Child = host, MinHeight = 200 };
            body.Content = wrap;
            host.Failed += msg => { if (body.Content == wrap) body.Content = Note("Windows' preview for " + ext + " files didn't load (" + msg + ")."); };
            host.Open(path);
        }
        void DropHost() { if (host != null) { try { host.Dispose(); } catch { } host = null; } }
    }

    // IPreviewHandler in a child window (out of process), the way Explorer's preview pane does it
    public class PreviewHandlerHost : HwndHost
    {
        [ComImport, Guid("8895b1c6-b41f-4c1c-a562-0d564250836f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPreviewHandler { void SetWindow(IntPtr hwnd, ref RECT rect); void SetRect(ref RECT rect); void DoPreview(); void Unload(); void SetFocus(); void QueryFocus(out IntPtr hwnd); [PreserveSig] int TranslateAccelerator(IntPtr msg); }
        [ComImport, Guid("b7d14566-0509-4cce-a71f-0a554233bd9b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IInitializeWithFile { void Initialize([MarshalAs(UnmanagedType.LPWStr)] string path, uint mode); }
        [ComImport, Guid("7f73be3f-fb79-493c-a6c7-7ee14e245841"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IInitializeWithItem { void Initialize(IShellItem item, uint mode); }
        [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IInitializeWithStream { void Initialize(System.Runtime.InteropServices.ComTypes.IStream stream, uint mode); }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint ctx, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHCreateStreamOnFileEx(string file, uint mode, uint attrs, bool create, IntPtr template, out System.Runtime.InteropServices.ComTypes.IStream s);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);

        IntPtr child; IPreviewHandler handler; string pending;
        public event Action<string> Failed;

        public static Guid HandlerFor(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return Guid.Empty;
            const string key = @"\ShellEx\{8895b1c6-b41f-4c1c-a562-0d564250836f}";
            try
            {
                var candidates = new List<string> { ext + key, @"SystemFileAssociations\" + ext + key };
                using (var k = Registry.ClassesRoot.OpenSubKey(ext)) { var prog = k == null ? null : k.GetValue("") as string; if (!string.IsNullOrEmpty(prog)) candidates.Insert(1, prog + key); }
                foreach (var cnd in candidates)
                    using (var k = Registry.ClassesRoot.OpenSubKey(cnd)) { var v = k == null ? null : k.GetValue("") as string; Guid g; if (v != null && Guid.TryParse(v, out g)) return g; }
            }
            catch { }
            return Guid.Empty;
        }
        public void Open(string path) { pending = path; if (child != IntPtr.Zero) Start(); }
        void Start()
        {
            var path = pending; pending = null; if (path == null) return;
            try
            {
                var clsid = HandlerFor(Path.GetExtension(path)); var iid = typeof(IPreviewHandler).GUID; object o;
                int hr = CoCreateInstance(ref clsid, IntPtr.Zero, 4 /* CLSCTX_LOCAL_SERVER */, ref iid, out o);
                if (hr != 0 || o == null) { Fail("not available out of process"); return; }
                handler = (IPreviewHandler)o;
                var f = o as IInitializeWithFile; var it = o as IInitializeWithItem; var st = o as IInitializeWithStream;
                if (f != null) f.Initialize(path, 0);
                else if (it != null) { var si = Shell.Item(path); it.Initialize(si, 0); }
                else if (st != null) { System.Runtime.InteropServices.ComTypes.IStream s; if (SHCreateStreamOnFileEx(path, 0x40 /* read, share deny none */, 0, false, IntPtr.Zero, out s) != 0) { Fail("couldn't open the file"); return; } st.Initialize(s, 0); }
                else { Fail("the handler takes no file"); return; }
                var r = Rect(); handler.SetWindow(child, ref r); handler.DoPreview();
            }
            catch (Exception e) { Fail(e.Message); }
        }
        void Fail(string msg) { Unload(); var h = Failed; if (h != null) Dispatcher.BeginInvoke(new Action(() => h(msg))); }
        RECT Rect()
        {
            var src = PresentationSource.FromVisual(this); double sx = 1, sy = 1;
            if (src != null && src.CompositionTarget != null) { sx = src.CompositionTarget.TransformToDevice.M11; sy = src.CompositionTarget.TransformToDevice.M22; }
            return new RECT { Left = 0, Top = 0, Right = (int)(ActualWidth * sx), Bottom = (int)(ActualHeight * sy) };
        }
        protected override HandleRef BuildWindowCore(HandleRef parent)
        {
            child = CreateWindowEx(0, "Static", "", 0x40000000 | 0x10000000 | 0x02000000, 0, 0, 100, 100, parent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);   // WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN
            Dispatcher.BeginInvoke(new Action(Start));
            return new HandleRef(this, child);
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo info) { base.OnRenderSizeChanged(info); if (handler != null) try { var r = Rect(); handler.SetRect(ref r); } catch { } }
        void Unload() { if (handler != null) { try { handler.Unload(); } catch { } Shell.Release(handler); handler = null; } }
        protected override void DestroyWindowCore(HandleRef h) { Unload(); DestroyWindow(h.Handle); child = IntPtr.Zero; }
    }
}
