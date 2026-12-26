// Hallow Files 1.3 - find duplicate files in a folder tree or on a drive: files are grouped by size, then by a quick hash of their
// first and last 64 KB, and only the files still alike get a full SHA-256. Hard links to the same file count once. The walk runs at
// Windows' background I/O priority, can be stopped, and pauses while a game is running (full-screen / Direct3D, or a program from a
// game library folder). Results are grouped, with "keep newest / oldest / the ones in this folder" helpers; deleting only ever goes
// to the Recycle Bin, through IFileOperation, after a confirmation that lists how many files and how much space - and one copy of
// every group is always kept.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowFiles
{
    public class DupFile { public string Path; public long Size; public DateTime Modified; public bool Delete; }
    public class DupGroup { public long Size; public string Hash; public List<DupFile> Files = new List<DupFile>(); public long Wasted { get { return Size * Math.Max(0, Files.Count - 1); } } }
    public class DupResult { public List<DupGroup> Groups = new List<DupGroup>(); public int Scanned, Hashed, Unreadable; public bool Cancelled; public long Bytes; }

    // is a game running? (Windows says a full-screen / D3D app is in front, or a program runs from a game library folder) - read only
    public static class GameCheck
    {
        public static Func<bool> Override;   // tests
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, System.Text.StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        static List<string> roots; static DateTime lastLook; static bool lastAnswer;
        public static bool Busy()
        {
            if (Override != null) return Override();
            if ((DateTime.UtcNow - lastLook).TotalSeconds < 3) return lastAnswer;
            lastLook = DateTime.UtcNow; lastAnswer = false;
            try { int st; if (SHQueryUserNotificationState(out st) == 0 && (st == 2 || st == 3 || st == 4)) return lastAnswer = true; } catch { }   // busy / D3D full screen / presentation
            try
            {
                if (roots == null) roots = Roots();
                if (roots.Count == 0) return false;
                foreach (var p in Process.GetProcesses())
                {
                    try
                    {
                        var h = OpenProcess(0x1000, false, p.Id); if (h == IntPtr.Zero) continue;   // PROCESS_QUERY_LIMITED_INFORMATION
                        try { var sb = new System.Text.StringBuilder(1024); int n = sb.Capacity; if (QueryFullProcessImageName(h, 0, sb, ref n)) { var path = sb.ToString(); if (roots.Any(r => path.StartsWith(r, StringComparison.OrdinalIgnoreCase))) return lastAnswer = true; } }
                        finally { CloseHandle(h); }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            return false;
        }
        // 1.6: the same folders for Tidy up (never touched there)
        public static List<string> LibraryRoots() { if (roots == null) roots = Roots(); return roots.ToList(); }
        // Steam's libraries (its own settings, read only) and the usual game folders on each fixed drive
        static List<string> Roots()
        {
            var l = new List<string>();
            try
            {
                var steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (steam != null)
                {
                    steam = steam.Replace('/', '\\'); l.Add(Path.Combine(steam, @"steamapps\common"));
                    var vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                    if (File.Exists(vdf)) foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"")) l.Add(Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\"), @"steamapps\common"));
                }
            }
            catch { }
            try { foreach (var d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed) foreach (var s in new[] { "XboxGames", @"Program Files\Epic Games", "Epic Games", "Riot Games", "Games", @"Program Files\EA Games" }) l.Add(Path.Combine(d.RootDirectory.FullName, s)); } catch { }
            return l.Where(r => { try { return Directory.Exists(r); } catch { return false; } }).Select(r => r.TrimEnd('\\') + "\\").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    public static class Dupes
    {
        public const int Part = 64 * 1024;
        // folders a whole-drive scan leaves out (Windows and installed programs - never something to tidy by hand)
        static readonly string[] SkipAtRoot = { "Windows", "Program Files", "Program Files (x86)", "ProgramData", "$Recycle.Bin", "System Volume Information", "Recovery", "$WinREAgent", "PerfLogs" };
        public static Func<string, string> FileIdOf = p => { var id = FileIds.Of(p); return id == null ? null : id.Item1 + ":" + id.Item2; };

        public static DupResult Find(IList<string> roots, long minSize, CancellationToken stop, Action<string> progress, Func<bool> paused)
        {
            var res = new DupResult();
            var bySize = new Dictionary<long, List<DupFile>>();
            // 1. walk (junctions / links never followed; protected OS files left out like the list does)
            foreach (var root in roots)
            {
                var q = new Stack<string>(); q.Push(root);
                bool driveRoot = root.TrimEnd('\\').Length <= 2;
                while (q.Count > 0)
                {
                    if (Wait(stop, paused, progress)) { res.Cancelled = true; return res; }
                    var dir = q.Pop(); DirectoryInfo di = new DirectoryInfo(dir); FileSystemInfo[] items;
                    try { items = di.GetFileSystemInfos(); } catch { res.Unreadable++; continue; }
                    foreach (var fi in items)
                    {
                        var a = fi.Attributes;
                        if ((a & FileAttributes.Hidden) != 0 && (a & FileAttributes.System) != 0) continue;
                        if ((a & FileAttributes.Directory) != 0)
                        {
                            if ((a & FileAttributes.ReparsePoint) != 0) continue;
                            if (driveRoot && string.Equals(dir.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && SkipAtRoot.Contains(fi.Name, StringComparer.OrdinalIgnoreCase)) continue;
                            q.Push(fi.FullName); continue;
                        }
                        if ((a & (FileAttributes.Offline | (FileAttributes)0x400000 | (FileAttributes)0x40000)) != 0) continue;   // online-only cloud files: reading would download them
                        var f = (FileInfo)fi; long len = f.Length; if (len < Math.Max(1, minSize)) continue;
                        List<DupFile> l; if (!bySize.TryGetValue(len, out l)) bySize[len] = l = new List<DupFile>();
                        l.Add(new DupFile { Path = f.FullName, Size = len, Modified = f.LastWriteTime });
                        if (++res.Scanned % 2000 == 0 && progress != null) progress("Looked at " + res.Scanned.ToString("N0") + " files...");
                    }
                }
            }
            // 2. same size -> quick hash of the start and end; 3. still alike -> full SHA-256
            var cands = bySize.Values.Where(l => l.Count > 1).ToList();
            int total = cands.Sum(l => l.Count), done = 0;
            foreach (var group in cands)
            {
                var byQuick = new Dictionary<string, List<DupFile>>();
                foreach (var f in group)
                {
                    if (Wait(stop, paused, progress)) { res.Cancelled = true; return res; }
                    var h = Quick(f.Path, f.Size); done++;
                    if (progress != null && done % 50 == 0) progress("Comparing files of the same size... " + done.ToString("N0") + " / " + total.ToString("N0"));
                    if (h == null) { res.Unreadable++; continue; }
                    List<DupFile> l; if (!byQuick.TryGetValue(h, out l)) byQuick[h] = l = new List<DupFile>(); l.Add(f);
                }
                foreach (var qg in byQuick.Values.Where(l => l.Count > 1))
                {
                    var byFull = new Dictionary<string, List<DupFile>>();
                    foreach (var f in qg)
                    {
                        if (Wait(stop, paused, progress)) { res.Cancelled = true; return res; }
                        // small files: the quick hash already read all of them
                        var h = f.Size <= 2 * Part ? "q" + Quick(f.Path, f.Size) : Full(f.Path, stop);
                        if (h == null) { if (stop.IsCancellationRequested) { res.Cancelled = true; return res; } res.Unreadable++; continue; }
                        res.Hashed++; res.Bytes += f.Size;
                        List<DupFile> l; if (!byFull.TryGetValue(h, out l)) byFull[h] = l = new List<DupFile>(); l.Add(f);
                    }
                    foreach (var kv in byFull.Where(x => x.Value.Count > 1))
                    {
                        // hard links: the same file under two names is one file
                        var ids = new HashSet<string>(); var files = new List<DupFile>();
                        foreach (var f in kv.Value.OrderBy(x => x.Path, StringComparer.OrdinalIgnoreCase)) { var id = FileIdOf(f.Path); if (id == null || ids.Add(id)) files.Add(f); }
                        if (files.Count > 1) res.Groups.Add(new DupGroup { Size = files[0].Size, Hash = kv.Key, Files = files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList() });
                    }
                }
            }
            res.Groups = res.Groups.OrderByDescending(g => g.Wasted).ToList();
            return res;
        }
        // true = stop. While a game runs it waits (and says so).
        static bool Wait(CancellationToken stop, Func<bool> paused, Action<string> progress)
        {
            if (stop.IsCancellationRequested) return true;
            if (paused == null || !paused()) return false;
            if (progress != null) progress("Paused while a game is running - it carries on by itself afterwards.");
            while (paused()) { if (stop.WaitHandle.WaitOne(1500)) return true; }
            return stop.IsCancellationRequested;
        }
        public static string Quick(string path, long size)
        {
            try
            {
                using (var sha = SHA256.Create())
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
                {
                    var buf = new byte[Part]; int n = Read(f, buf, (int)Math.Min(Part, size));
                    sha.TransformBlock(buf, 0, n, null, 0);
                    if (size > Part)
                    {
                        long from = Math.Max(Part, size - Part); f.Seek(from, SeekOrigin.Begin);
                        n = Read(f, buf, (int)(size - from)); sha.TransformBlock(buf, 0, n, null, 0);
                    }
                    sha.TransformFinalBlock(buf, 0, 0);
                    return BitConverter.ToString(sha.Hash).Replace("-", "");
                }
            }
            catch { return null; }
        }
        static int Read(Stream s, byte[] buf, int want) { int n = 0, k; while (n < want && (k = s.Read(buf, n, want - n)) > 0) n += k; return n; }
        public static string Full(string path, CancellationToken stop) { var h = FolderCompare.Hash(path, stop); return h == null ? null : h.Replace("-", ""); }

        // ---- keep rules: mark the others for deletion; one copy of every group always stays
        public static void KeepNewest(IEnumerable<DupGroup> groups) { foreach (var g in groups) Keep(g, g.Files.OrderByDescending(f => f.Modified).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).First()); }
        public static void KeepOldest(IEnumerable<DupGroup> groups) { foreach (var g in groups) Keep(g, g.Files.OrderBy(f => f.Modified).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).First()); }
        // keep the copies inside folder, mark the ones outside it; groups with no copy inside the folder are left alone
        public static void KeepIn(IEnumerable<DupGroup> groups, string folder)
        {
            var pre = folder.TrimEnd('\\') + "\\";
            foreach (var g in groups)
            {
                var inside = g.Files.Where(f => f.Path.StartsWith(pre, StringComparison.OrdinalIgnoreCase)).ToList();
                if (inside.Count == 0) { foreach (var f in g.Files) f.Delete = false; continue; }
                foreach (var f in g.Files) f.Delete = !inside.Contains(f);
            }
        }
        public static void ClearMarks(IEnumerable<DupGroup> groups) { foreach (var g in groups) foreach (var f in g.Files) f.Delete = false; }
        static void Keep(DupGroup g, DupFile keep) { foreach (var f in g.Files) f.Delete = f != keep; }
        // what would go to the Recycle Bin: never every copy of a group (the newest unmarked... or the first is kept if all are marked)
        public static List<DupFile> ToDelete(IEnumerable<DupGroup> groups)
        {
            var l = new List<DupFile>();
            foreach (var g in groups)
            {
                var marked = g.Files.Where(f => f.Delete).ToList();
                if (marked.Count >= g.Files.Count) marked = marked.OrderByDescending(f => f.Modified).Skip(1).ToList();
                l.AddRange(marked);
            }
            return l;
        }
        public static string ConfirmText(List<DupFile> files)
        {
            long bytes = files.Sum(f => f.Size);
            return "Move " + Fmt.Count(files.Count, "duplicate file") + " (" + Fmt.Size(bytes) + ") to the Recycle Bin?\n\nOne copy of every group stays where it is. You can restore them from the Recycle Bin.";
        }
    }

    // the window: where to look, the groups, the keep helpers, and "Move to Recycle Bin"
    public class DupesWindow : Window
    {
        readonly Controller c; public DupResult Result; public string Folder;
        readonly ComboBox scope = new ComboBox(); readonly StackPanel rows = new StackPanel();
        readonly TextBlock summary = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        readonly Button run, del; CancellationTokenSource cts;
        public Func<string, bool> Confirm;   // tests: answers the confirmation
        public bool Sync;                    // tests / --snap: on this thread
        readonly List<string> scopes = new List<string>();

        public DupesWindow(Controller controller, string folder, Window owner)
        {
            c = controller; Folder = folder;
            Title = "Hallow Files - Find duplicates"; Width = 960; Height = 680; MinWidth = 720; MinHeight = 420; Owner = owner; WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var root = new DockPanel { Margin = new Thickness(18, 14, 18, 14) };
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var t = new StackPanel(); t.Children.Add(Ui.Label("FIND DUPLICATES")); t.Children.Add(new TextBlock { Text = "Same size, then a quick hash, then SHA-256 - only identical files are listed.", Foreground = Ui.Res("Muted"), FontSize = 12 });
            head.Children.Add(t);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            var opts = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            scope.Style = Ui.St("Combo"); scope.Width = 420; scope.Margin = new Thickness(0, 0, 10, 0);
            if (folder != null) { scopes.Add(folder); scope.Items.Add("This folder and its subfolders - " + Places.Pretty(folder)); }
            if (!Snap.On) try { foreach (var d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) { scopes.Add(d.Name); scope.Items.Add("The whole drive " + d.Name.TrimEnd('\\') + " (leaves out Windows and Program Files)"); } } catch { }
            else { scopes.Add(@"D:\"); scope.Items.Add(@"The whole drive D: (leaves out Windows and Program Files)"); }
            if (scope.Items.Count > 0) scope.SelectedIndex = 0;
            opts.Children.Add(scope);
            run = Ui.Btn("Find duplicates", "Look for identical files (low priority; pauses during games)", () => Start()); opts.Children.Add(run);
            var stop = Ui.Btn("Stop", "Stop looking", () => { if (cts != null) cts.Cancel(); }); stop.Margin = new Thickness(6, 0, 0, 0); opts.Children.Add(stop);
            DockPanel.SetDock(opts, Dock.Top); root.Children.Add(opts);

            var helpers = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            helpers.Children.Add(new TextBlock { Text = "Mark the extra copies:", Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            Func<string, string, Action, Button> hb = (text, tip, a) => { var b = Ui.Btn(text, tip, () => { if (Result == null) return; a(); Fill(); }); b.Margin = new Thickness(0, 0, 6, 0); return b; };
            helpers.Children.Add(hb("Keep newest", "In every group keep the newest copy, mark the others", () => Dupes.KeepNewest(Result.Groups)));
            helpers.Children.Add(hb("Keep oldest", "In every group keep the oldest copy, mark the others", () => Dupes.KeepOldest(Result.Groups)));
            if (folder != null) helpers.Children.Add(hb("Keep the ones in " + Places.Pretty(folder), "Keep the copies inside this folder, mark the ones elsewhere", () => Dupes.KeepIn(Result.Groups, folder)));
            helpers.Children.Add(hb("Clear marks", "Nothing marked", () => Dupes.ClearMarks(Result.Groups)));
            DockPanel.SetDock(helpers, Dock.Top); root.Children.Add(helpers);

            var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            del = new Button { Style = Ui.St("Accent"), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(8, 0, 0, 0) }; del.Click += (s, e) => DeleteMarked();
            DockPanel.SetDock(del, Dock.Right); foot.Children.Add(del);
            summary.Foreground = Ui.Res("Muted"); foot.Children.Add(summary);
            DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);

            root.Children.Add(new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(6),
                Child = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } });
            Content = root;
            Closed += (s, e) => { if (cts != null) cts.Cancel(); };
            summary.Text = "Choose where to look and press Find duplicates.";
            SetButton();
        }
        public string Scope { get { return scope.SelectedIndex >= 0 && scope.SelectedIndex < scopes.Count ? scopes[scope.SelectedIndex] : Folder; } }
        public void Start()
        {
            var where = Scope; if (where == null) return;
            if (cts != null) cts.Cancel();
            cts = new CancellationTokenSource(); var stop = cts.Token; var min = c.S.DupesMinSize;
            rows.Children.Clear(); Result = null; summary.Text = "Looking..."; run.IsEnabled = false; SetButton();
            if (Sync) { Done(Dupes.Find(new[] { where }, min, stop, null, null)); return; }
            var t = new Thread(() =>
            {
                try { Native.SetThreadPriority(Native.GetCurrentThread(), Native.THREAD_MODE_BACKGROUND_BEGIN); } catch { }   // background I/O priority
                var res = Dupes.Find(new[] { where }, min, stop, msg => Dispatcher.BeginInvoke(new Action(() => summary.Text = msg)), GameCheck.Busy);
                Dispatcher.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested || res.Cancelled) Done(res); }));
            }) { IsBackground = true, Name = "duplicates", Priority = ThreadPriority.BelowNormal };
            t.Start();
        }
        public void Done(DupResult res) { Result = res; run.IsEnabled = true; Fill(); }
        public void Fill()
        {
            rows.Children.Clear(); if (Result == null) { SetButton(); return; }
            int shown = 0;
            foreach (var g in Result.Groups)
            {
                if (shown++ >= 400) { rows.Children.Add(Ui.Small("... and " + (Result.Groups.Count - 400).ToString("N0") + " more groups (the helpers mark them too).")); break; }
                rows.Children.Add(GroupBlock(g));
            }
            if (Result.Groups.Count == 0) rows.Children.Add(new TextBlock { Text = Result.Cancelled ? "Stopped." : "No duplicates found.", Margin = new Thickness(8, 12, 8, 12), Foreground = Ui.Res("Muted") });
            long wasted = Result.Groups.Sum(g => g.Wasted);
            summary.Text = Fmt.Count(Result.Groups.Count, "group") + " of identical files  ·  " + Fmt.Size(wasted) + " in extra copies  ·  " + Result.Scanned.ToString("N0") + " files looked at" + (Result.Unreadable > 0 ? "  ·  " + Result.Unreadable + " couldn't be read" : "") + (Result.Cancelled ? "  ·  stopped" : "");
            SetButton();
        }
        FrameworkElement GroupBlock(DupGroup g)
        {
            var sp = new StackPanel { Margin = new Thickness(4, 4, 4, 8) };
            sp.Children.Add(new TextBlock { Text = Fmt.Count(g.Files.Count, "copy").Replace("copys", "copies") + "  ·  " + Fmt.Size(g.Size) + " each", FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 0, 0, 2) });
            foreach (var f in g.Files)
            {
                var ff = f;
                var d = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
                var cb = new SwitchBox { IsChecked = f.Delete, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0), ToolTip = "Marked = goes to the Recycle Bin" };
                cb.Click += (s, e) => { ff.Delete = cb.IsChecked == true; SetButton(); };
                DockPanel.SetDock(cb, Dock.Left); d.Children.Add(cb);
                var date = new TextBlock { Text = f.Modified.ToString("yyyy-MM-dd HH:mm"), Foreground = Ui.Res("Muted"), Width = 120, TextAlignment = TextAlignment.Right, FontSize = 12 };
                DockPanel.SetDock(date, Dock.Right); d.Children.Add(date);
                d.Children.Add(new TextBlock { Text = f.Path, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = f.Path, Foreground = f.Delete ? Pal.B("#E05A64") : Ui.Res("Text"), FontSize = 12.5 });
                sp.Children.Add(d);
            }
            return sp;
        }
        void SetButton()
        {
            var l = Result == null ? new List<DupFile>() : Dupes.ToDelete(Result.Groups);
            del.Content = Icons.WithText("trash-can", "Move " + l.Count + " to the Recycle Bin (" + Fmt.Size(l.Sum(f => f.Size)) + ")", 13, Ui.Res("Text"));
            del.IsEnabled = l.Count > 0;
        }
        public OpRequest LastRequest;   // tests
        public void DeleteMarked()
        {
            if (Result == null) return;
            var files = Dupes.ToDelete(Result.Groups); if (files.Count == 0) return;
            var msg = Dupes.ConfirmText(files);
            var parts = msg.Split(new[] { "\n\n" }, 2, StringSplitOptions.None);   // 1.8.1: the question as the heading, the rest under it
            bool ok = Confirm != null ? Confirm(msg) : Ask.Confirm(this, parts[0], parts.Length > 1 ? parts[1] : "", "Move to the Recycle Bin", "Cancel", true);
            if (!ok) return;
            var req = new OpRequest { Kind = OpKind.Recycle, Sources = files.Select(f => f.Path).ToList(), Owner = new System.Windows.Interop.WindowInteropHelper(this).Handle, Title = "Moving " + Fmt.Count(files.Count, "duplicate") + " to the Recycle Bin" };
            LastRequest = req; summary.Text = "Moving to the Recycle Bin...";
            c.Ops.Start(req, r =>
            {
                var gone = new HashSet<string>(r.Done.Select(x => x.Key).Where(x => x != null), StringComparer.OrdinalIgnoreCase);
                foreach (var g in Result.Groups) g.Files.RemoveAll(f => gone.Contains(f.Path));
                Result.Groups.RemoveAll(g => g.Files.Count < 2);
                Fill();
                summary.Text = (r.Ok ? "Moved " + Fmt.Count(gone.Count, "file") + " to the Recycle Bin.  " : (r.Error ?? "Not everything was moved.") + "  ") + summary.Text;
            });
        }
    }
}
