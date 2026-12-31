// Hallow Files - a faster, better file manager for Windows 11. Part of the Hallow family: one "server" process (the first
// HallowFiles.exe) owns every window and answers the family pipe; starting it again just asks that process for a new window
// (on the folder given, if any). status.json (counts only), theme.json light / dark + accent, crash reports on this PC, updates
// from GitHub that ask first, --snap for developer screenshots. Normal windows (as many as you like), no tray icon.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("Hallow Files")]
[assembly: AssemblyProduct("Hallow Files")]
[assembly: AssemblyCompany("Hallow")]
[assembly: AssemblyDescription("A faster file manager: tabs, dual pane, real shell menus, previews, bulk rename")]
[assembly: AssemblyVersion("1.14.1.0")]
[assembly: AssemblyFileVersion("1.14.1.0")]

namespace HallowFiles
{
    public static class Program
    {
        public const string Version = "1.14.1";
        [STAThread]
        public static int Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? string.Join(" ", args.Skip(ci + 1)) : "");
            // the uninstaller: put back whatever "Open folders with Hallow Files" replaced (exactly, from the saved backup)
            if (args.Contains("--undo-default-fm"))
            {
                try
                {
                    var s = FilesSettings.Load();
                    IRegistryLayer reg = Paths.TestMode ? (IRegistryLayer)new FakeRegistry(Path.Combine(Paths.TestDir, "fake-registry.json")) : new RealRegistry();
                    new DefaultFileManager(reg, ExePath, s.FmBackup, s.FmCreatedKeys).TurnOff(); s.Save(); return 0;
                }
                catch { return 1; }
            }
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Crash.Write(e.ExceptionObject as Exception, "app"); Environment.Exit(1); };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Crash.Write(e.Exception, "background task"); e.SetObserved(); };
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && si + 1 < args.Length)
            {
                Snap.On = true; FilesSettings.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                // "--snap <folder> --only tidy": just the 1.6 Tidy up views (into <folder>\dark and \light)
                int oi = Array.IndexOf(args, "--only");
                if (oi >= 0 && oi + 1 < args.Length && args[oi + 1] == "tidy") { Snaps.Tidy16(sa, args[si + 1]); return 0; }
                // "--snap <folder> --only v17": just the 1.7 views (zip Extract to, tags column, compare / mirror, network locations)
                if (oi >= 0 && oi + 1 < args.Length && args[oi + 1] == "v17") { Snaps.V17(sa, args[si + 1]); return 0; }
                // "--snap <folder> --only v18": just the 1.8 views (date groups, Keep folders on top, the View menu, Hallow Torrents badges)
                if (oi >= 0 && oi + 1 < args.Length && args[oi + 1] == "v18") { Snaps.V18(sa, args[si + 1]); return 0; }
                // "--snap <folder> --only v181": just the 1.8.1 dialogs (Hallow's own, instead of Windows' MessageBox)
                if (oi >= 0 && oi + 1 < args.Length && args[oi + 1] == "v181") { Snaps.V181(sa, args[si + 1]); return 0; }
                // "--snap <folder> --only v19": just the 1.9 views (On Gloam badges from a made-up Jellyfin library, Settings > Gloam)
                if (oi >= 0 && oi + 1 < args.Length && args[oi + 1] == "v19") { Snaps.V19(sa, args[si + 1]); return 0; }
                // "--snap <folder> --only v112": just the 1.12 views (passwords for archives, two-way sync)
                if (oi >= 0 && oi + 1 < args.Length && args[oi + 1] == "v112") { Snaps.V112(sa, args[si + 1]); return 0; }
                // "--snap <folder> --only v111": just the 1.11 views (the compact right-click menu, a zip you can change, search inside files)
                if (oi >= 0 && oi + 1 < args.Length && args[oi + 1] == "v111") { Snaps.V111(sa, args[si + 1]); return 0; }
                Snaps.All(sa, args[si + 1]); return 0;
            }
            var folder = args.FirstOrDefault(a => !a.StartsWith("--"));
            var startS = FilesSettings.Load();
            Accent.Hex = Accent.Pick(startS.UseHallowAccent);
            Look.IsLight = Look.Resolve(startS.Look, Accent.FilePath);
            var leaf = Paths.TestMode ? ".Test" + (Paths.TestDir.ToLowerInvariant().GetHashCode() & 0x7FFFFFFF) : "";
            bool created;
            var mutex = new Mutex(true, @"Local\HallowFiles" + leaf, out created);
            if (!created)
            {
                // the running copy opens the window (it answers within a moment; if it's busy we keep asking for a few seconds)
                string arg = null; if (folder != null) { arg = folder.Trim('"'); try { if (!arg.StartsWith("::") && !arg.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) arg = Path.GetFullPath(arg); } catch { } }
                var line = arg == null ? "open" : "open " + arg;
                for (int i = 0; i < 12; i++) { var r = Family.Send("Files", line, 5000); if (r != null) return r.StartsWith("ok") ? 0 : 1; Thread.Sleep(250); }
                return 2;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception, "window"); e.Handled = true; Environment.Exit(1); };
            var c = new Controller(false, null);
            c.Start(folder);
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }
        public static void LoadTheme(Application app)
        {
            string xaml; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowFiles.Theme.xaml")) using (var r = new StreamReader(s)) xaml = r.ReadToEnd();
            xaml = xaml.Replace(";assembly=HallowFiles\"", ";assembly=" + Assembly.GetExecutingAssembly().GetName().Name + "\"");   // the tests' exe has its own name
            using (var m = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Accent.Themed(xaml))))
            {
                var d = (ResourceDictionary)XamlReader.Load(m);
                // selection / hover tints from the accent
                var fill = (Color)ColorConverter.ConvertFromString(Accent.FillHex); var line = (Color)ColorConverter.ConvertFromString(Accent.TextHex);
                d["SelBg"] = Frozen(Color.FromArgb((byte)(Look.IsLight ? 0x38 : 0x40), fill.R, fill.G, fill.B));
                d["SelLine"] = Frozen(Color.FromArgb(0xB0, line.R, line.G, line.B));
                d["HoverBg"] = Frozen(Look.IsLight ? Color.FromArgb(0x0E, 0, 0, 0) : Color.FromArgb(0x10, 255, 255, 255));
                app.Resources.MergedDictionaries.Clear(); app.Resources.MergedDictionaries.Add(d);
            }
        }
        static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static ImageSource icon;
        public static ImageSource AppIcon()
        {
            if (icon != null) return icon;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowFiles.hallow.ico"))
            {
                if (s == null) return null;
                var d = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                icon = d.Frames.OrderByDescending(f => f.PixelWidth).First(); icon.Freeze(); return icon;
            }
        }
        public static string ExePath { get { return Snap.On ? @"C:\Users\you\AppData\Local\Programs\Hallow Files\HallowFiles.exe" : Assembly.GetExecutingAssembly().Location; } }
    }

    public partial class Controller
    {
        public static Controller Current;
        public readonly FilesSettings S;
        public readonly bool SnapMode;
        public readonly Operations Ops;
        public readonly List<MainWindow> Windows = new List<MainWindow>();
        public MainWindow LastActive;
        public readonly Stack<TabState> ClosedTabs = new Stack<TabState>();
        public readonly List<SizeJob> Jobs = new List<SizeJob>(); public event Action JobsChanged;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly Notice notice = new Notice();
        DispatcherTimer sessionSoon, statusSoon; string lastStatus; bool exiting;
        public IRegistryLayer Registry;   // set by tests; else real (normal) or fake (test mode / --snap)
        public IRecycleBin Bin = RecycleBin.Default;   // the Recycle Bin view's source: the shell's (normal) or a fake (test mode / --snap)

        public Controller(bool snap, IFileOpEngine engine)
        {
            Current = this; SnapMode = snap;
            S = snap ? new FilesSettings() : FilesSettings.Load(); S.Fix();
            FileEntry.ShowExtensions = S.ShowExtensions;
            ContentSearch.UseIndex = S.ContentIndex;   // 1.11
            Ops = new Operations(engine ?? (snap ? (IFileOpEngine)new FakeFileOps() : new ShellFileOps()), ui);
            Ops.Changed += () => WriteStatus(false);
            IconCache.Init(ui); PropCache.Init(ui);
            // 1.2: colour tags (tags.json, by file ID) - they follow Hallow's own renames / moves at once, others' at the next look
            Tags = new TagStore(snap ? null : Path.Combine(Paths.Dir, "tags.json"));
            if (!snap) Tags.Load();
            FileEntry.TagLookup = Tags.For;
            TagColors.Custom = S.TagNames;   // 1.7: your own tag names
            Places.Saved = () => S.NetPlaces;   // 1.7: network locations you added
            Searcher.TagSource = (tag, root) => Tags.Tagged(tag, root);
            Tags.Changed += paths => ui.BeginInvoke(new Action(() => TagsChanged(paths)));
            Ops.Finished += (kind, done) => { if (kind == OpKind.Move || kind == OpKind.Rename) Tags.Moved(done); };
            Torrents = new TorrentWatch(this, ui);   // 1.8: Hallow Torrents' badges (asks its pipe only while a folder with torrent items is shown)
            Gloam = new GloamWatch(this, ui); Gloam.Arrived = t => Flash("circle-check", t, 5);   // 1.10: a file that just reached Gloam         // 1.9: "On Gloam" badges (Jellyfin, off until set up; asked once a folder is listed)
        }
        public TorrentWatch Torrents;
        public GloamWatch Gloam;
        // 1.9: "Show On Gloam badges" on / off (only once a server and key are saved), and the server / key changed (answers forgotten, asked again)
        public void SetGloamOn(bool on) { S.GloamOn = on && Gloam.SetUp; S.Save(); if (S.GloamOn) Gloam.Refresh(); else Gloam.Kick(); }
        public void GloamChanged() { if (!Gloam.SetUp) S.GloamOn = false; S.Save(); Gloam.Refresh(); }
        // 1.8: "Keep folders on top" / "Group by date" changed - every pane in every window follows
        public void ListPrefsChanged() { foreach (var w in AllWindows()) foreach (var p in w.Panes) p.ApplyListPrefs(); }
        // the open windows (also ones made without Show - tests, --snap)
        public IEnumerable<MainWindow> AllWindows()
        {
            var seen = new List<MainWindow>(Windows);
            var app = Application.Current;
            if (app != null) foreach (var w in app.Windows.OfType<MainWindow>()) if (!seen.Contains(w)) seen.Add(w);
            return seen;
        }
        // 1.8: "Show Hallow Torrents status" on / off
        public void SetShowTorrents(bool on) { S.ShowTorrents = on; S.Save(); if (on) Torrents.Kick(); else { Torrents.Clear(); Torrents.Stop(); } }
        DispatcherTimer settingsSoon;
        public void SaveSettingsSoon()
        {
            if (SnapMode) return;
            if (settingsSoon == null) { settingsSoon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; settingsSoon.Tick += (s, e) => { settingsSoon.Stop(); S.Save(); }; }
            settingsSoon.Stop(); settingsSoon.Start();
        }

        public void Start(string folder)
        {
            if (Paths.TestMode) Notice.Log = msg => { try { File.AppendAllText(Path.Combine(Paths.Dir, "notice.log"), DateTime.Now.ToString("HH:mm:ss") + " " + msg + Environment.NewLine); } catch { } };
            Family.Serve("Files", Command);
            new Thread(TempArea.Tidy) { IsBackground = true, Name = "tidy temp" }.Start();
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => ApplyLook(false); look.Start();
            if (folder != null) OpenArg(folder, true);
            else
            {
                var sess = S.RestoreSession ? SessionData.Load() : null;
                if (sess != null && sess.Windows.Count > 0) foreach (var ws in sess.Windows.Take(8)) Show(new MainWindow(this, ws));
                else NewWindow(null);
            }
            WriteStatus(true);
            DateTime lastCheck;
            if (!Paths.TestMode && (!DateTime.TryParse(S.LastUpdateCheck, out lastCheck) || (DateTime.Now - lastCheck).TotalHours > 20)) CheckForUpdate(false);
            ShowCrashNotice();
            RefreshDevicesSoon();   // 1.3: phones and cameras for the sidebar
            // 1.4: Recycle Bin auto-clean (only when turned on): a look 3 minutes after start, then every 30 minutes - it runs at
            // most once a day and never while a game is running (developer tests never start this timer)
            if (!Paths.TestMode && !SnapMode)
            {
                autoCleanTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(3) };
                autoCleanTimer.Tick += (s, e) => { autoCleanTimer.Interval = TimeSpan.FromMinutes(30); AutoCleanTick(); };
                autoCleanTimer.Start();
            }
            TidyRuleTimer();   // 1.6: only when "keep sorting new downloads" is on
        }
        void Show(MainWindow w) { Windows.Add(w); w.Show(); LastActive = w; WriteStatus(false); }

        // ================================================================ 1.4: Recycle Bin auto-clean
        DispatcherTimer autoCleanTimer; bool autoCleanBusy;
        public Func<bool> GameBusy = GameCheck.Busy;   // tests set it
        // turned on just now: the first look in a minute (not at once)
        public void AutoCleanSoon() { if (autoCleanTimer != null && S.AutoClean) { autoCleanTimer.Stop(); autoCleanTimer.Interval = TimeSpan.FromMinutes(1); autoCleanTimer.Start(); } }
        // the timer's look: listing and deleting run on a worker (STA, for the shell); the result comes back here
        void AutoCleanTick()
        {
            var now = DateTime.UtcNow;
            if (autoCleanBusy || !AutoClean.Due(S.AutoClean, S.AutoCleanLast, now) || GameBusy()) return;
            autoCleanBusy = true; var bin = Bin; int days = S.AutoCleanDays; var busy = GameBusy;
            var t = new Thread(() =>
            {
                AutoCleanResult r; try { r = AutoClean.Run(bin, days, now, busy); } catch (Exception e) { r = new AutoCleanResult { Ran = true, Error = e.Message, Note = "Recycle Bin auto-clean didn't finish: " + e.Message }; }
                ui.BeginInvoke(new Action(() => { autoCleanBusy = false; AutoCleanDone(r, now); }));
            }) { IsBackground = true, Name = "recycle bin auto-clean", Priority = ThreadPriority.BelowNormal };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        // tests: the same rules, on this thread (Due -> game check -> run -> remember)
        public AutoCleanResult AutoCleanCheck(DateTime nowUtc)
        {
            if (!AutoClean.Due(S.AutoClean, S.AutoCleanLast, nowUtc)) return null;
            var r = AutoClean.Run(Bin, S.AutoCleanDays, nowUtc, GameBusy);
            AutoCleanDone(r, nowUtc); return r;
        }
        void AutoCleanDone(AutoCleanResult r, DateTime nowUtc)
        {
            if (r == null || !r.Ran) return;   // skipped for a game: the next look tries again
            S.AutoCleanLast = AutoClean.Stamp(nowUtc); S.AutoCleanNote = r.Note; SaveSettingsSoon();
            if (r.Count > 0 || r.Error != null) Flash(r.Error != null ? "triangle-exclamation" : "trash", r.Note, 5);
            foreach (var w in Windows) foreach (var p in w.Panes) if (p.Kind == "recycle") p.Refresh();
        }

        // ================================================================ 1.6: Tidy up
        public ITidyTrash Trash;   // set by tests; else the shell's Recycle Bin (normal) or a fake one (test mode / --snap)
        public ITidyTrash TrashOf()
        {
            if (Trash == null) Trash = SnapMode || Paths.TestMode ? (ITidyTrash)new FakeTrash(Bin as FakeRecycleBin ?? new FakeRecycleBin()) : new ShellTrash(Bin);
            return Trash;
        }
        TidyHistory tidyLogs;
        public TidyHistory TidyLogs { get { if (tidyLogs == null) tidyLogs = SnapMode ? new TidyHistory() : TidyHistory.Load(); return tidyLogs; } set { tidyLogs = value; } }
        public event Action TidyChanged;
        void TidyFire() { var h = TidyChanged; if (h != null) h(); foreach (var w in Windows) foreach (var p in w.Panes) if (p.InRealFolder) p.Refresh(); }
        public void TidyDone(TidyLog log)
        {
            if (log == null || log.Empty) return;
            TidyLogs.Add(log); TidyLogs.Save(); TidyFire();
        }
        public TidyUndoResult UndoTidy(TidyLog log, Window owner)
        {
            var r = log != null && log.SyncLeft != null ? SyncRun.Undo(log, Bin, owner, TrashOf()) : Tidy.Undo(log, Bin, owner, log != null && log.Copied.Count > 0 ? TrashOf() : null);   // 1.7: a mirror's copies go to the Recycle Bin
            TidyLogs.Save(); TidyFire();
            Flash("rotate-left", r.Text(), 4);
            return r;
        }
        public TidyLog UndoLastTidy(Window owner) { var l = TidyLogs.LastUndoable; if (l == null) { Flash("rotate-left", "No tidy to undo.", 2.5); return null; } UndoTidy(l, owner); return l; }
        // a folder's suggestion closed: remembered in settings.json
        public void DismissTidy(string folder) { if (folder == null) return; if (!S.TidyDismissed.Any(d => Tidy.Same(d, folder))) S.TidyDismissed.Add(folder.TrimEnd('\\')); S.Save(); }
        public TidyWindow OpenTidy(string folder, string tab, Window owner)
        {
            var w = new TidyWindow(this, folder, tab, owner, null);
            if (!SnapMode && !Paths.TestMode) { w.Show(); w.Scan(); }
            return w;
        }
        // "Keep sorting new downloads": off unless turned on; only files that arrive after that, a minute after they finish, never a
        // download in progress, never while a game runs; a notice with Undo after each batch
        DispatcherTimer tidyRuleTimer; bool tidyRuleBusy;
        public void SetTidyRule(bool on)
        {
            S.TidyRule = on; S.TidyRuleSince = on ? AutoClean.Stamp(DateTime.UtcNow) : null; S.Save();
            TidyRuleTimer();
            Flash("download", on ? "New downloads are sorted into folders a minute after they finish. Turn it off in Tidy up." : "New downloads stay where they land.", 3);
        }
        void TidyRuleTimer()
        {
            if (SnapMode || Paths.TestMode) return;   // tests call TidyRuleCheck themselves
            if (!S.TidyRule) { if (tidyRuleTimer != null) tidyRuleTimer.Stop(); return; }
            if (tidyRuleTimer == null) { tidyRuleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(75) }; tidyRuleTimer.Tick += (s, e) => TidyRuleTick(); }
            tidyRuleTimer.Start();
        }
        void TidyRuleTick()
        {
            if (tidyRuleBusy || !S.TidyRule || GameBusy()) return;
            tidyRuleBusy = true; var env = TidyEnv.Current; var since = Tidy.ParseUtc(S.TidyRuleSince); var trash = TrashOf();
            new Thread(() =>
            {
                TidyLog log = null;
                try { log = TidyRuleRun(env, DateTime.UtcNow, since, trash); } catch { }
                ui.BeginInvoke(new Action(() => { tidyRuleBusy = false; TidyRuleDone(log); }));
            }) { IsBackground = true, Name = "tidy rule", Priority = ThreadPriority.BelowNormal }.Start();
        }
        static TidyLog TidyRuleRun(TidyEnv env, DateTime nowUtc, DateTime? since, ITidyTrash trash)
        {
            var plan = Tidy.PlanRule(env.Downloads, env, nowUtc, since);
            var items = plan.Ticked.ToList(); if (items.Count == 0) return null;
            var log = Tidy.Apply(items, trash, "Sorted new downloads", env.Downloads, env, null);
            log.Auto = true; return log;
        }
        // tests: the same rule, on this thread
        public TidyLog TidyRuleCheck(DateTime nowUtc)
        {
            if (!S.TidyRule || GameBusy()) return null;
            var log = TidyRuleRun(TidyEnv.Current, nowUtc, Tidy.ParseUtc(S.TidyRuleSince), TrashOf());
            TidyRuleDone(log); return log;
        }
        public string LastTidyNotice;   // tests
        void TidyRuleDone(TidyLog log)
        {
            if (log == null || log.Empty) return;
            TidyDone(log);
            var msg = "Sorted " + Fmt.Count(log.Moves.Count, "new download") + " into " + string.Join(", ", log.Moves.Select(m => Path.GetFileName(Path.GetDirectoryName(m.To))).Distinct(StringComparer.OrdinalIgnoreCase).Take(4)) + ".";
            LastTidyNotice = msg;
            if (Paths.TestMode) { if (Notice.Log != null) Notice.Log(msg); return; }
            if (SnapMode) return;
            var l = log; new TidyNotice(msg, () => UndoTidy(l, null)).Pop();
        }

        // a folder (or file) given on the command line / over the pipe; anything that isn't a real folder goes to Explorer
        public string OpenArg(string arg, bool newWindow)
        {
            var a = (arg ?? "").Trim().Trim('"');
            if (a.Length == 0 || a.Equals("home", StringComparison.OrdinalIgnoreCase)) { NewWindow(null); return null; }
            if (a.Equals("downloads", StringComparison.OrdinalIgnoreCase)) a = Places.DownloadsPath;
            if (a.Equals("settings", StringComparison.OrdinalIgnoreCase)) { OpenSettings(LastActive, null); return null; }
            try
            {
                if (a.Length == 2 && a[1] == ':') a += "\\";
                if (Directory.Exists(a)) { a = Path.GetFullPath(a); if (newWindow || LastActive == null) NewWindow(a); else { LastActive.ActivePane.NewTab(a, true); Bring(LastActive); } return null; }
                if (File.Exists(a)) { var full = Path.GetFullPath(a); var w = NewWindow(Path.GetDirectoryName(full)); w.ActivePane.SelectWhenThere(new[] { Path.GetFileName(full) }, null); return null; }
            }
            catch { }
            if (a.StartsWith("::") || a.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) { try { Process.Start("explorer.exe", a); } catch { } return null; }
            return "no such folder";
        }
        public MainWindow NewWindow(string path)
        {
            var ws = new WindowState(); ws.Panes.Add(new PaneState { Tabs = new List<TabState> { new TabState { Path = path, View = S.DefaultView } } });
            if (LastActive != null && LastActive.IsLoaded && LastActive.WindowState == System.Windows.WindowState.Normal) { ws.Left = LastActive.Left + 30; ws.Top = LastActive.Top + 30; ws.Width = LastActive.Width; ws.Height = LastActive.Height; }
            var w = new MainWindow(this, ws); Show(w); Bring(w);
            if (path != null) Visited(path);
            return w;
        }
        static void Bring(Window w) { if (w.WindowState == System.Windows.WindowState.Minimized) w.WindowState = System.Windows.WindowState.Normal; w.Activate(); }
        public void OpenFolderInNewWindow(string path) { try { Directory.CreateDirectory(path); } catch { } NewWindow(path); }

        // ================================================================ places
        public List<string> Pins { get { return S.Pins ?? (SnapMode ? new List<string>() : Places.DefaultPins()); } }
        public bool IsPinned(string p) { return Pins.Any(x => string.Equals(x.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)); }
        public void Pin(string p) { var l = Pins.ToList(); if (!IsPinned(p)) l.Add(p); S.Pins = l; S.Save(); Flash("thumbtack", "Pinned to Home.", 1.5); }
        public void Unpin(string p) { var l = Pins.Where(x => !string.Equals(x.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)).ToList(); S.Pins = l; S.Save(); }
        public List<string> RecentFolders { get { return S.Recent; } }
        public void ForgetRecentFile(string p) { S.RecentFiles.RemoveAll(r => string.Equals(r, p, StringComparison.OrdinalIgnoreCase)); S.Save(); }
        public void ForgetRecent(string p) { S.Recent.RemoveAll(r => string.Equals(r, p, StringComparison.OrdinalIgnoreCase)); S.Save(); }
        DispatcherTimer recentSoon;
        public void Visited(string path)
        {
            if (SnapMode || path == null) return;
            S.AddRecent(path);
            if (recentSoon == null) { recentSoon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; recentSoon.Tick += (s, e) => { recentSoon.Stop(); S.Save(); }; }
            recentSoon.Stop(); recentSoon.Start();
        }

        // ================================================================ actions
        public void Flash(string icon, string msg, double seconds) { if (!SnapMode) notice.Flash(icon, msg, seconds); }
        public void ShellOpen(string path, Window owner)
        {
            if (SnapMode) return;
            if (!TempArea.Inside(path) && !Directory.Exists(path)) { S.AddRecentFile(path); SaveSettingsSoon(); }
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) ?? "" }); }
            catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode != 1223) Flash("triangle-exclamation", "Windows couldn't open it: " + e.Message, 4); }   // 1223 = you cancelled
            catch (Exception e) { Flash("triangle-exclamation", "Windows couldn't open it: " + e.Message, 4); }
        }
        public void OpenTerminal(string dir)
        {
            if (SnapMode || dir == null) return;
            var d = dir.EndsWith("\\") ? dir + "." : dir;
            try { Process.Start(new ProcessStartInfo("wt.exe", "-d \"" + d + "\"") { UseShellExecute = true }); }
            catch { try { Process.Start(new ProcessStartInfo("powershell.exe") { WorkingDirectory = dir, UseShellExecute = true }); } catch (Exception e) { Flash("triangle-exclamation", "No terminal started: " + e.Message, 3); } }
        }
        // "Open in Hallow Find": Hallow Find 1.1+ takes  HallowFind.exe --in "<folder>"  (a local process start - nothing goes over
        // the family pipe, which by design carries no file names). Older versions are just opened, with a hint.
        public static string FindExe { get { var e = Environment.GetEnvironmentVariable("HALLOW_FILES_FIND_EXE"); if (!string.IsNullOrEmpty(e)) return e; return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Hallow Find", "HallowFind.exe"); } }
        // true when this Hallow Find understands --in: its file version is 1.1 or newer (the version the switch arrives in)
        public static bool FindSupportsIn(string exe)
        {
            try
            {
                if (exe == null || !File.Exists(exe)) return false;
                var vi = FileVersionInfo.GetVersionInfo(exe);
                return vi.FileMajorPart > 1 || (vi.FileMajorPart == 1 && vi.FileMinorPart >= 1);
            }
            catch { return false; }
        }
        public static string FindArgs(string dir) { var d = dir.TrimEnd('\\'); return "--in \"" + d + (d.Length <= 2 ? "\\\\" : "") + "\""; }   // a drive root ends "C:\\" so the closing quote isn't escaped
        public void OpenInFind(string dir)
        {
            if (SnapMode || dir == null) return;
            var exe = FindExe;
            if (FindSupportsIn(exe))
            {
                try { Process.Start(new ProcessStartInfo(exe, FindArgs(dir)) { UseShellExecute = false }); Flash("magnifying-glass", "Hallow Find is searching inside " + Places.Pretty(dir) + ".", 3); return; }
                catch (Exception e) { Flash("triangle-exclamation", "Hallow Find didn't start: " + e.Message, 4); return; }
            }
            var r = Family.Send("Find", "open", 2000);
            if (r == null && File.Exists(exe)) { try { Process.Start(exe); r = "ok"; } catch { } }
            if (r == null) { Flash("magnifying-glass", "Hallow Find isn't installed. The filter box here searches this folder (Enter) - with Hallow Find's index once it's installed.", 5); return; }
            Flash("magnifying-glass", "Hallow Find is open. To stay inside this folder, add  in:" + Path.GetFileName(dir.TrimEnd('\\')) + "  to your search (Hallow Find 1.1 does that by itself).", 5);
        }

        // ================================================================ zips (read only; extraction goes through IFileOperation)
        SizeJob BackgroundJob(string title) { var j = new SizeJob { Title = title, Name = title }; lock (Jobs) Jobs.Add(j); FireJobs(); return j; }
        void EndJob(SizeJob j) { lock (Jobs) Jobs.Remove(j); FireJobs(); }
        // a file inside a zip: extracted to Hallow's temp folder, then opened with its app
        public void OpenFromZip(FileEntry e, Window owner)
        {
            if (SnapMode || e == null) return;
            var job = BackgroundJob("Opening " + e.Name + " from the zip");
            WithArchive(ZipPath.ArchiveOf(e.Folder) ?? e.Folder, owner, () => ZipBrowse.ToTemp(e), (p, err) =>   // 1.12: asks for the password when it needs one
            {
                EndJob(job);
                if (p != null) ShellOpen(p, owner); else if (err != null) Flash("triangle-exclamation", "Couldn't take it out of the zip: " + err, 4);
            });
        }
        // zip entries (null = everything) -> staging -> IFileOperation copy into dest (a new folder named after the zip when asked)
        public void ExtractZip(string zip, IList<string> entries, string dest, string intoFolder, IntPtr owner, Action<OpResult> done)
        {
            if (SnapMode) return;
            var job = BackgroundJob("Unpacking " + Path.GetFileName(zip)); var stop = job.Cts.Token;
            ArchivePassword.Hold(zip);
            new Thread(() =>
            {
                string stage = null, err = null; List<string> tops = null; PasswordNeededException pw = null;
                try
                {
                    stage = TempArea.New("stage");
                    var into = intoFolder == null ? stage : Path.Combine(stage, intoFolder);
                    Directory.CreateDirectory(into);
                    // 1.12: everything out of a .tar.gz = what's in the .tar, in one step
                    string from = zip, tarDir = null;
                    if (entries == null && SevenZip.IsTarball(zip)) { tarDir = TempArea.New("stage"); from = SevenZip.InnerTar(zip, tarDir, long.MaxValue, stop) ?? zip; }
                    List<string> made;
                    try { made = ZipBrowse.Extract(from, entries ?? ZipBrowse.TopEntries(from), into, stop, b => job.Bytes = b); } finally { TempArea.Remove(tarDir); }
                    tops = intoFolder == null ? made : new List<string> { into };
                }
                catch (PasswordNeededException x) { pw = x; }
                catch (Exception x) { err = x.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    EndJob(job);
                    // 1.12: a password is needed (or the last one was wrong): ask and start over from empty staging; Cancel = nothing was unpacked
                    if (pw != null)
                    {
                        TempArea.Remove(stage);
                        bool again = !job.Cancelled && ArchivePassword.AskFor(LastActive, pw.Archive, pw.Wrong);
                        if (again) ExtractZip(zip, entries, dest, intoFolder, owner, done);
                        ArchivePassword.Release(zip);
                        if (!again) { ForgetPasswords(); if (done != null) done(new OpResult { Error = "cancelled", Cancelled = true, Hr = -1 }); }
                        return;
                    }
                    ArchivePassword.Release(zip); ForgetPasswords();
                    if (job.Cancelled || err != null || tops == null || tops.Count == 0)
                    {
                        TempArea.Remove(stage);
                        if (!job.Cancelled) Flash("triangle-exclamation", err != null ? "Couldn't unpack the zip: " + err : "Nothing to unpack.", 4);
                        if (done != null) done(new OpResult { Error = err ?? "nothing", Cancelled = job.Cancelled, Hr = -1 });
                        return;
                    }
                    Ops.Start(new OpRequest { Kind = OpKind.Copy, Sources = tops, DestFolder = dest, Owner = owner, Title = "Extracting " + (tops.Count == 1 ? "\"" + Path.GetFileName(tops[0]) + "\"" : tops.Count + " items") + " to " + Places.Pretty(dest) }, r =>
                    {
                        new Thread(() => TempArea.Remove(stage)) { IsBackground = true }.Start();
                        if (!r.Ok && !r.Cancelled && r.Error != null) Flash("triangle-exclamation", r.Error, 4);
                        if (done != null) done(r);
                    });
                }));
            }) { IsBackground = true, Name = "zip extract" }.Start();
        }
        // "Compress to .zip": built in staging (the sources are only read), then copied into dest through IFileOperation
        public void Compress(List<string> sources, string dest, IntPtr owner, Action<OpResult> done)
        {
            if (SnapMode || sources.Count == 0) return;
            var name = ZipBrowse.ZipNameFor(sources, dest);
            var job = BackgroundJob("Compressing to " + name); var stop = job.Cts.Token;
            new Thread(() =>
            {
                string stage = null, err = null, zip = null;
                try { stage = TempArea.New("stage"); zip = Path.Combine(stage, name); ZipBrowse.Compress(sources, zip, stop, b => job.Bytes = b); }
                catch (Exception x) { err = x.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    EndJob(job);
                    if (job.Cancelled || err != null) { TempArea.Remove(stage); if (err != null) Flash("triangle-exclamation", "Couldn't make the zip: " + err, 4); if (done != null) done(new OpResult { Error = err ?? "stopped", Cancelled = job.Cancelled, Hr = -1 }); return; }
                    Ops.Start(new OpRequest { Kind = OpKind.Copy, Sources = new List<string> { zip }, DestFolder = dest, Owner = owner, Title = "Adding " + name + " to " + Places.Pretty(dest) }, r =>
                    {
                        new Thread(() => TempArea.Remove(stage)) { IsBackground = true }.Start();
                        if (done != null) done(r);
                    });
                }));
            }) { IsBackground = true, Name = "zip compress" }.Start();
        }
        // ================================================================ 1.3: phones and cameras (read only; copying off goes through staging + IFileOperation)
        DispatcherTimer devicesSoon; bool devicesBusy;
        // the device list, looked at again on a background thread (at start, and when Windows says devices changed)
        public void RefreshDevicesSoon()
        {
            if (SnapMode || Paths.TestMode) return;   // tests drive the device list themselves (a fake one)
            if (devicesSoon == null) { devicesSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) }; devicesSoon.Tick += (s, e) => { devicesSoon.Stop(); RefreshDevicesNow(); }; }
            devicesSoon.Stop(); devicesSoon.Start();
        }
        void RefreshDevicesNow()
        {
            if (devicesBusy) { RefreshDevicesSoon(); return; }
            devicesBusy = true;
            new Thread(() =>
            {
                try { MtpBrowse.RefreshDevices(); } catch { }
                ui.BeginInvoke(new Action(() => { devicesBusy = false; foreach (var w in Windows) w.Side.Rebuild(); }));
            }) { IsBackground = true, Name = "devices" }.Start();
        }
        // name clashes: Hallow asks once per item (with "for all"); tests answer through Ask
        public Func<FileEntry, MtpBrowse.Clash> AskClash;
        // copies items off a phone into dest: clashes decided first, then the device is read into staging, then one IFileOperation copy
        public void CopyFromDevice(List<FileEntry> items, string dest, Window owner, Action<OpResult> done)
        {
            if (SnapMode || items == null || items.Count == 0 || dest == null) return;
            var plan = new List<KeyValuePair<FileEntry, string>>(); bool replace = false;
            var clashes = new HashSet<FileEntry>(MtpBrowse.Clashes(items, dest));
            MtpBrowse.Clash? all = null; var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in items)
            {
                var name = e.Name;
                if (clashes.Contains(e))
                {
                    MtpBrowse.Clash what;
                    if (all.HasValue) what = all.Value;
                    else if (AskClash != null) what = AskClash(e);
                    else { bool forAll; what = ClashDialog.Ask(owner, e.Name, dest, clashes.Count, out forAll); if (forAll) all = what; }
                    if (what == MtpBrowse.Clash.Skip) continue;
                    if (what == MtpBrowse.Clash.KeepBoth) name = MtpBrowse.FreeName(dest, e.Name, taken);
                    else replace = true;
                }
                taken.Add(name); plan.Add(new KeyValuePair<FileEntry, string>(e, name));
            }
            if (plan.Count == 0) { if (done != null) done(new OpResult { Error = "nothing", Hr = -1 }); return; }
            long total = MtpBrowse.TotalSize(plan.Select(p => p.Key));
            var job = BackgroundJob("Copying " + Fmt.Count(plan.Count, "item") + " off the device"); job.Total = total; var stop = job.Cts.Token;
            new Thread(() =>
            {
                string stage = null, err = null; List<string> tops = null;
                try { stage = TempArea.New("stage"); tops = MtpBrowse.CopyOut(plan, stage, stop, b => job.Bytes = b); }
                catch (Exception x) { err = x.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    EndJob(job);
                    if (job.Cancelled || err != null || tops == null || tops.Count == 0)
                    {
                        TempArea.Remove(stage);
                        if (!job.Cancelled) Flash("triangle-exclamation", err != null ? "Couldn't copy from the device: " + err : "Nothing was copied.", 4);
                        if (done != null) done(new OpResult { Error = err ?? "nothing", Cancelled = job.Cancelled, Hr = -1 });
                        return;
                    }
                    Ops.Start(new OpRequest { Kind = OpKind.Copy, Sources = tops, DestFolder = dest, Owner = owner == null ? IntPtr.Zero : new System.Windows.Interop.WindowInteropHelper(owner).Handle, Replace = replace, Title = "Copying " + (tops.Count == 1 ? "\"" + Path.GetFileName(tops[0]) + "\"" : tops.Count + " items") + " from the device to " + Places.Pretty(dest) }, r =>
                    {
                        new Thread(() => TempArea.Remove(stage)) { IsBackground = true }.Start();
                        if (!r.Ok && !r.Cancelled && r.Error != null) Flash("triangle-exclamation", r.Error, 4);
                        if (done != null) done(r);
                    });
                }));
            }) { IsBackground = true, Name = "copy from device" }.Start();
        }
        // a file on a phone: copied to Hallow's temp folder, then opened with its app
        public void OpenFromDevice(FileEntry e, Window owner)
        {
            if (SnapMode || e == null) return;
            var job = BackgroundJob("Opening " + e.Name + " from the device"); job.Total = e.Size;
            new Thread(() =>
            {
                string p = null, err = null; try { p = MtpBrowse.ToTemp(e); } catch (Exception x) { err = x.Message; }
                ui.BeginInvoke(new Action(() => { EndJob(job); if (p != null) ShellOpen(p, owner); else Flash("triangle-exclamation", "Couldn't copy it from the device" + (err != null ? ": " + err : "."), 4); }));
            }) { IsBackground = true, Name = "device open" }.Start();
        }

        // ================================================================ 1.3: workspaces (named sets of tabs, settings.json)
        public event Action WorkspacesChanged;
        public Workspace SaveWorkspace(string name, MainWindow w)
        {
            name = (name ?? "").Trim(); if (name.Length == 0 || w == null) return null;
            var st = w.State();
            var ws = new Workspace { Name = name, Dual = st.Dual, ActivePane = st.ActivePane, Panes = st.Panes.Select(p => new PaneState { Active = p.Active, Tabs = p.Tabs.Select(t => new TabState { Path = t.Path, View = t.View, Sort = t.Sort, Desc = t.Desc }).ToList() }).ToList(), Saved = DateTime.Now.ToString("s") };
            S.Workspaces.RemoveAll(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            S.Workspaces.Add(ws); S.Save();
            var h = WorkspacesChanged; if (h != null) h();
            return ws;
        }
        public void DeleteWorkspace(string name)
        {
            if (S.Workspaces.RemoveAll(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)) == 0) return;
            S.Save(); var h = WorkspacesChanged; if (h != null) h();
        }
        public Workspace WorkspaceNamed(string name) { return S.Workspaces.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)); }

        // ================================================================ 1.2: tags, resize / convert, Hallow Notes
        public readonly TagStore Tags;
        public event Action TagCountsChanged;
        void TagsChanged(List<string> paths)
        {
            var set = new HashSet<string>(paths.Select(p => p.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
            foreach (var w in Windows) foreach (var p in w.Panes) foreach (var t in p.Tabs) if (t.Model != null) foreach (var e in t.Model.All) if (set.Contains(e.FullPath.TrimEnd('\\'))) { e.Raise("TagBrushes"); e.Raise("TagText"); }
            var h = TagCountsChanged; if (h != null) h();
            WriteStatus(false);
        }
        // ================================================================ 1.7: network locations (paths and names only - Windows keeps passwords)
        public event Action NetPlacesChanged;
        void NetFire() { S.Save(); var h = NetPlacesChanged; if (h != null) h(); }
        // null = added; else why not
        public string AddNetPlace(string path, string name)
        {
            var why = NetLocations.Check(path); if (why != null) return why;
            var p = NetLocations.Normalize(path);
            if (S.NetPlaces.Any(n => string.Equals(n.Path.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) return "That location is in the sidebar already.";
            if (S.NetPlaces.Count >= 50) return "That's 50 network locations already - remove one first.";
            var nm = string.IsNullOrWhiteSpace(name) ? NetLocations.DefaultName(p) : name.Trim();
            S.NetPlaces.Add(new NetPlace { Path = p, Name = nm.Length > 60 ? nm.Substring(0, 60) : nm }); NetFire();
            return null;
        }
        public bool RemoveNetPlace(string path) { if (S.NetPlaces.RemoveAll(n => string.Equals(n.Path, path, StringComparison.OrdinalIgnoreCase)) == 0) return false; NetFire(); return true; }
        public bool RenameNetPlace(string path, string name)
        {
            var n = S.NetPlaces.FirstOrDefault(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase)); if (n == null || string.IsNullOrWhiteSpace(name)) return false;
            n.Name = name.Trim(); NetFire(); return true;
        }
        // after adding: is it there? (a worker thread, 5 s at most - never in tests or --snap, which never touch the network)
        public void CheckNetPlaceSoon(string path)
        {
            if (SnapMode || Paths.TestMode) return;
            NetLocations.Reachable(path, 5000, ok => ui.BeginInvoke(new Action(() =>
            {
                if (ok == true) Flash("network-wired", "Added " + Places.Pretty(path) + " to the sidebar.", 2.5);
                else Flash("network-wired", "Added. It isn't reachable right now - if it needs a password, right-click it > Connect (Windows asks).", 5);
            })));
        }
        // Windows' own dialogs: its credential prompt for a share, its Map Network Drive window (never in tests or --snap)
        public void ConnectNetPlace(string path, Window owner)
        {
            if (SnapMode || Paths.TestMode) return;
            var hwnd = owner == null ? IntPtr.Zero : new System.Windows.Interop.WindowInteropHelper(owner).Handle;
            var err = NetLocations.Connect(hwnd, path);
            if (err == null) { Flash("network-wired", "Connected to " + Places.Pretty(path) + ".", 2.5); var mw = owner as MainWindow; if (mw != null) mw.ActivePane.Navigate(path); }
            else if (err.Length > 0) Flash("triangle-exclamation", err, 4);
        }
        public void MapNetworkDrive(Window owner)
        {
            if (SnapMode || Paths.TestMode) return;
            var hwnd = owner == null ? IntPtr.Zero : new System.Windows.Interop.WindowInteropHelper(owner).Handle;
            if (NetLocations.MapDriveDialog(hwnd)) NetFire();   // a new drive shows under DRIVES / NETWORK
        }

        // 1.7: your own name for a tag (null / the colour's name = back to the colour); kept in settings.json, tags.json is unchanged
        public string RenameTag(string tag, string name)
        {
            tag = TagColors.Normalize(tag); if (tag == null) return "Unknown tag.";
            var clean = TagColors.CleanName(name ?? "");
            if (clean.Length == 0 || string.Equals(clean, TagColors.ColourName(tag), StringComparison.OrdinalIgnoreCase)) S.TagNames.Remove(tag);
            else { var why = TagColors.RenameProblem(tag, clean); if (why != null) return why; S.TagNames[tag] = clean; }
            TagColors.Custom = S.TagNames; S.Save();
            foreach (var w in Windows) foreach (var p in w.Panes) foreach (var t in p.Tabs) if (t.Model != null) foreach (var e in t.Model.All) if (e.TagNames != null) e.Raise("TagText");
            var h = TagCountsChanged; if (h != null) h();
            return null;
        }
        public string SetTag(IList<string> paths, string tag, bool on) { var err = Tags.Set(paths, tag, on); if (err != null) Flash("tag", err, 3); return err; }
        // after changes made elsewhere: tags whose files moved are found by their ID (worker thread)
        public void ResolveTagsSoon() { if (SnapMode || Tags.Count == 0) return; new Thread(() => { try { Tags.Resolve(); } catch { } }) { IsBackground = true, Name = "tags", Priority = ThreadPriority.BelowNormal }.Start(); }
        // pictures -> staging\<folder>\... (made on an STA thread) -> one IFileOperation copy of that folder into dest
        public void ResizeImages(List<string> sources, string dest, ResizeOptions o, IntPtr owner, Action<OpResult, int> done)
        {
            if (SnapMode || sources.Count == 0) return;
            var job = BackgroundJob("Making " + Fmt.Count(sources.Count, "picture")); var stop = job.Cts.Token;
            var t = new Thread(() =>
            {
                string stage = null, err = null, folder = null; int failed = 0; List<string> made = null;
                try { stage = TempArea.New("stage"); folder = Path.Combine(stage, o.Folder); made = ImageBatch.Run(sources, folder, o, stop, n => job.Bytes = n, out failed); }
                catch (Exception x) { err = x.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    EndJob(job);
                    if (job.Cancelled || err != null || made == null || made.Count == 0)
                    {
                        TempArea.Remove(stage);
                        if (!job.Cancelled) Flash("triangle-exclamation", err != null ? "Couldn't make the pictures: " + err : "None of those could be read as pictures.", 4);
                        if (done != null) done(new OpResult { Error = err ?? "nothing", Cancelled = job.Cancelled, Hr = -1 }, failed);
                        return;
                    }
                    Ops.Start(new OpRequest { Kind = OpKind.Copy, Sources = new List<string> { folder }, DestFolder = dest, Owner = owner, Title = "Adding " + Fmt.Count(made.Count, "picture") + " to " + o.Folder }, r =>
                    {
                        new Thread(() => TempArea.Remove(stage)) { IsBackground = true }.Start();
                        if (r.Ok) Flash("image", Fmt.Count(made.Count, "picture") + " in " + o.Folder + (failed > 0 ? " (" + failed + " couldn't be read)" : "") + ".", 3);
                        if (done != null) done(r, failed);
                    });
                }));
            }) { IsBackground = true, Name = "resize" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        public void OpenInNotes(string file) { var err = HallowNotes.Open(file); if (err != null && !Paths.TestMode) Flash("note-sticky", err, 3); }

        public void CalculateSize(FileEntry e, string folder)
        {
            var path = e != null ? e.FullPath : folder; if (path == null || SnapMode) return;
            var job = new SizeJob { Name = Places.Pretty(path) };
            lock (Jobs) Jobs.Add(job); FireJobs();
            if (e != null) e.SizeKnown(-2);
            var stop = job.Cts.Token;
            new Thread(() =>
            {
                try { Native.SetThreadPriority(Native.GetCurrentThread(), Native.THREAD_MODE_BACKGROUND_BEGIN); } catch { }
                var r = FolderSizer.Compute(path, stop, b => job.Bytes = b);
                ui.BeginInvoke(new Action(() =>
                {
                    lock (Jobs) Jobs.Remove(job); FireJobs();
                    if (r.Cancelled) { if (e != null) e.SizeKnown(-1); return; }
                    if (e != null) e.SizeKnown(r.Bytes);
                    Flash("calculator", job.Name + ": " + Fmt.Size(r.Bytes) + " in " + Fmt.Count(r.Files, "file") + " and " + Fmt.Count(r.Folders, "folder") + (r.Unreadable > 0 ? " (" + Fmt.Count(r.Unreadable, "folder") + " couldn't be read)" : "") + ".", 6);
                }));
            }) { IsBackground = true, Name = "folder size" }.Start();
        }
        void FireJobs() { var h = JobsChanged; if (h != null) h(); WriteStatus(false); }
        SettingsWindow settings;
        public SettingsWindow OpenSettings(Window owner, string page)
        {
            if (settings != null && settings.IsLoaded) { settings.Go(page); settings.Activate(); return settings; }
            settings = new SettingsWindow(this, owner); if (page != null) settings.Go(page);
            settings.Closed += (s, e) => settings = null;
            if (!SnapMode) settings.Show();
            return settings;
        }
        public void RefreshAll()
        {
            foreach (var w in Windows) foreach (var p in w.Panes) foreach (var t in p.Tabs) if (t.Model != null) { t.Model.ShowHidden = S.ShowHidden; t.Model.Rebuild(); foreach (var e in t.Model.All) e.Raise("DisplayName"); }
        }
        public void ReopenTab(Pane p) { if (ClosedTabs.Count > 0) p.NewTab(ClosedTabs.Pop(), true); }

        string lookKey;
        public void ApplyLook(bool force)
        {
            try
            {
                var hex = Accent.Pick(S.UseHallowAccent); var light = Look.Resolve(S.Look, Accent.FilePath); var key = hex + light;
                if (!force && (key == lookKey || (lookKey == null && hex == Accent.Hex && light == Look.IsLight))) { lookKey = key; return; }
                lookKey = key; Accent.Hex = hex; Look.IsLight = light; Program.LoadTheme(Application.Current);
                Look.TitleBars();
                // windows are built in code with the colours of the time: rebuild them from their state
                SaveSessionNow();
                foreach (var w in Windows.ToList())
                {
                    var st = w.State(); var nw = new MainWindow(this, st);
                    Windows.Add(nw); nw.Show();
                    w.ClosingForQuit = true; Windows.Remove(w); w.Close();
                }
                if (settings != null && settings.IsLoaded) { var s = settings; settings = null; var nsw = OpenSettings(null, null); nsw.Left = s.Left; nsw.Top = s.Top; s.Close(); }
                WriteStatus(false);
            }
            catch { }
        }

        // ================================================================ "Open folders with Hallow Files"
        public DefaultFileManager Fm()
        {
            if (Registry == null) Registry = SnapMode ? (IRegistryLayer)new FakeRegistry(null) : Paths.TestMode ? (IRegistryLayer)new FakeRegistry(Path.Combine(Paths.TestDir, "fake-registry.json")) : new RealRegistry();
            return new DefaultFileManager(Registry, Program.ExePath, S.FmBackup, S.FmCreatedKeys);
        }
        // only ever called from the Settings button the user pressed
        public string SetDefaultFm(bool on, bool winE)
        {
            try { var f = Fm(); if (on) f.TurnOn(winE); else f.TurnOff(); S.Save(); WriteStatus(false); return null; }
            catch (Exception e) { return "Windows didn't take the change: " + e.Message; }
        }

        // ================================================================ windows and the session
        public void SaveSessionSoon()
        {
            if (SnapMode) return;
            if (sessionSoon == null) { sessionSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) }; sessionSoon.Tick += (s, e) => { sessionSoon.Stop(); SaveSessionNow(); }; }
            sessionSoon.Stop(); sessionSoon.Start();
        }
        public void SaveSessionNow()
        {
            if (SnapMode || exiting && Windows.Count == 0) return;
            var sd = new SessionData { Windows = Windows.Where(w => w.IsLoaded || w.IsVisible).Select(w => w.State()).ToList() };
            if (sd.Windows.Count > 0) sd.Save();
        }
        public void WindowClosing(MainWindow w)
        {
            if (w.ClosingForQuit) return;
            if (Windows.Count == 1) SaveSessionNow();   // the last window: remember its tabs for next time
        }
        public void WindowClosed(MainWindow w)
        {
            foreach (var p in w.Panes) foreach (var t in p.Tabs) { if (t.Model != null) t.Model.Dispose(); if (t.SizeJob != null) t.SizeJob.Cancel(); }
            if (w.ClosingForQuit) return;
            Windows.Remove(w);
            if (Windows.Count > 0) { SaveSessionSoon(); WriteStatus(false); return; }
            if (!SnapMode && !Paths.TestMode) Quit();
        }
        public void Quit()
        {
            if (exiting) return; exiting = true;
            if (Windows.Count > 0) SaveSessionNow();
            foreach (var j in Jobs.ToList()) j.Cancel();
            Torrents.Stop(); Gloam.Stop();
            try { WriteStatusNow(); } catch { }
            Family.Stopping = true;
            // a copy still running (Windows' own dialog may be up): wait for it, then go
            if (Ops.RunningCount > 0) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; t.Tick += (s, e) => { if (Ops.RunningCount == 0) { t.Stop(); Application.Current.Shutdown(); } }; t.Start(); return; }
            foreach (var w in Windows.ToList()) { w.ClosingForQuit = true; w.Close(); }
            Application.Current.Shutdown();
        }
        void ShowCrashNotice()
        {
            if (Paths.TestMode) return;
            var f = Crash.Files().FirstOrDefault(); if (f == null || f.Name == S.LastCrashShown) return;
            S.LastCrashShown = f.Name; S.Save();
            if (f.LastWriteTime < DateTime.Now.AddDays(-30)) return;
            Flash("triangle-exclamation", "Hallow Files closed unexpectedly last time. A crash report was saved on this PC (Settings > About). Nothing was sent anywhere.", 8);
        }

        // ================================================================ the family pipe
        bool OnUi(Action a) { var op = ui.BeginInvoke(a); return op.Wait(TimeSpan.FromSeconds(10)) == DispatcherOperationStatus.Completed; }
        static string Ok(Dictionary<string, object> d) { return "ok " + Family.Json(d); }
        public string Command(string line)
        {
            var l = (line ?? "").Trim(); if (l.Length == 0) return "error no command";
            int sp = l.IndexOf(' '); var cmd = (sp < 0 ? l : l.Substring(0, sp)).ToLowerInvariant(); var arg = sp < 0 ? "" : l.Substring(sp + 1).Trim();
            if (cmd == "ping") return Ok(new Dictionary<string, object> { { "app", "Files" }, { "version", Program.Version }, { "look", Look.IsLight ? "light" : "dark" } });
            if (cmd == "status") { string json = null; return OnUi(() => json = StatusJson()) && json != null ? "ok " + json : "error busy"; }
            if (cmd == "open" || cmd == "tab") { string err = null; if (!OnUi(() => err = OpenArg(arg, cmd == "open"))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "menu") { List<object> items = null; return OnUi(() => items = MenuItems()) ? Ok(new Dictionary<string, object> { { "app", "Files" }, { "items", items } }) : "error busy"; }
            if (cmd == "invoke") { string err = null; if (!OnUi(() => err = Invoke(arg))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "quit") { new Timer(_ => ui.BeginInvoke(new Action(Quit)), null, 300, Timeout.Infinite); return "ok"; }
            return "error unknown command";
        }
        public List<object> MenuItems()
        {
            Func<string, string, Dictionary<string, object>> it = (id, label) => new Dictionary<string, object> { { "id", id }, { "label", label } };
            return new List<object> { it("new-window", "New window"), it("downloads", "Downloads"), it("home", "Home"), new Dictionary<string, object> { { "id", "-" } }, it("settings", "Settings") };
        }
        public string Invoke(string id)
        {
            switch (id)
            {
                case "new-window": case "home": NewWindow(null); return null;
                case "downloads": NewWindow(Places.DownloadsPath); return null;
                case "settings": OpenSettings(LastActive, null); return null;
            }
            return "unknown item";
        }

        // ---- status.json: counts and states only - never a file name, folder or path
        public string StatusJson()
        {
            int tabs = Windows.Sum(w => w.Panes.Where(p => p.Visibility == Visibility.Visible).Sum(p => p.Tabs.Count));
            bool fm = false; try { if (!SnapMode) fm = Fm().IsOn; } catch { }
            return Family.Json(new Dictionary<string, object> {
                { "app", "Files" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", !exiting },
                { "windows", Windows.Count }, { "tabs", tabs }, { "dualPane", Windows.Count(w => w.Dual) }, { "previewOpen", Windows.Count(w => w.PreviewOn) },
                { "operationsRunning", Ops.RunningCount }, { "operationsDone", Ops.Completed }, { "itemsDone", Ops.ItemsDoneTotal }, { "undoSteps", Ops.Undo.Count },
                { "sizeJobs", Jobs.Count }, { "defaultFileManager", fm }, { "findIndex", FindIndex.Exists(Paths.FindIndex) }, { "taggedItems", Tags.Count },
                { "look", Look.IsLight ? "light" : "dark" }, { "lastCrash", Crash.Last().HasValue ? Family.Time(Crash.Last().Value) : null } });
        }
        public void WriteStatus(bool force)
        {
            if (SnapMode) return;
            if (statusSoon == null) { statusSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; statusSoon.Tick += (s, e) => { statusSoon.Stop(); var json = StatusJson(); var key = StripTime(json); if (key == lastStatus && !force) return; lastStatus = key; new Thread(() => Family.WriteStatus(json)) { IsBackground = true }.Start(); }; }
            if (force) lastStatus = null;
            statusSoon.Stop(); statusSoon.Start();
        }
        static string StripTime(string json) { return System.Text.RegularExpressions.Regex.Replace(json, "\"updated\":\"[^\"]*\"", ""); }
        public void WriteStatusNow() { Family.WriteStatus(StatusJson()); }

        // ================================================================ updates
        GhRelease pending;
        public string UpdateText;
        public void CheckForUpdate(bool manual)
        {
            if (Paths.TestMode || SnapMode) return;
            if (manual) UpdateText = "Checking GitHub for a newer Hallow Files...";
            new Thread(() =>
            {
                var r = Updater.Latest();
                ui.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("s"); S.Save();
                    if (r == null) { if (manual) UpdateText = "Couldn't reach GitHub - try again later."; }
                    else if (!Updater.IsNewer(r)) { if (manual) UpdateText = "You have the newest version (v" + Program.Version + ")."; }
                    else { pending = r; UpdateText = "Hallow Files v" + Updater.Ver(r.Version) + " is available."; if (!manual) Flash("arrows-rotate", UpdateText + " Settings > About installs it.", 6); }
                    if (settings != null && settings.IsLoaded) settings.Go("about");
                }));
            }) { IsBackground = true }.Start();
        }
        public bool HasUpdate { get { return pending != null; } }
        public void InstallUpdate(Window owner)
        {
            if (pending == null) return;
            if (Ops.RunningCount > 0) { Ask.Tell(owner, "Update Hallow Files", "A copy or move is still running - update when it's done."); return; }
            if (!Ask.Confirm(owner, "Install Hallow Files v" + Updater.Ver(pending.Version) + " now?", "It downloads from GitHub, checks the file, and reopens by itself with your tabs.", "Install update", "Not now", false)) return;
            SaveSessionNow();
            var r = pending; UpdateText = "Updating...";
            new Thread(() => { var err = Updater.Install(r); ui.BeginInvoke(new Action(() => { UpdateText = err ?? "Installing - Hallow Files reopens by itself."; if (settings != null && settings.IsLoaded) settings.Go("about"); })); }) { IsBackground = true }.Start();
        }
    }
}
