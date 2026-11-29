// Hallow Files - the sidebar's places: Home, Windows' known folders (SHGetKnownFolderPath, so OneDrive-redirected Desktop /
// Documents / Pictures land where Windows says they are), OneDrive itself, the Hallow Captures folder (Hallow Capture's save
// folder), drives with free space, and network locations - what Windows already lists (mapped drives and the "Network Shortcuts"
// folder) plus, 1.7, the shares you add yourself (NetLocations.cs). Nothing on the network is ever scanned or browsed for.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace HallowFiles
{
    public class Place
    {
        public string Name, Path, Icon, Group;   // Group: home | folders | drives | devices (phones, 1.3) | network
        public long Free = -1, Total = -1; public string DriveType;
        public bool Saved;   // 1.7: a network location you added (settings.json)
        public double UsedFraction { get { return Total > 0 && Free >= 0 ? 1.0 - (double)Free / Total : 0; } }
        public string SpaceText { get { return Total > 0 && Free >= 0 ? Fmt.Size(Free) + " free of " + Fmt.Size(Total) : ""; } }
    }

    public static class Places
    {
        public static readonly Guid Desktop = new Guid("B4BFCC3A-DB2C-424C-B029-7FE99A87C641"), Downloads = new Guid("374DE290-123F-4565-9164-39C4925E467B"),
            Documents = new Guid("FDD39AD0-238F-46AF-ADB4-6C85480369C7"), Pictures = new Guid("33E28130-4E1E-4676-835A-98395C3BC3BB"),
            Music = new Guid("4BD8D571-6D19-48D3-BE97-422220080E43"), Videos = new Guid("18989B1D-99B5-455B-841C-AB7C74E4DDFC"),
            NetHood = new Guid("C5ABBF53-E17F-4121-8900-86626FC2C973"), Profile = new Guid("5E6C858F-0E22-4760-9AFE-EA3317B67173");
        public static Func<List<Place>> FakeSource;   // --snap
        public static Func<List<NetPlace>> Saved;     // 1.7: the network locations you added (settings.json)

        public static string Known(Guid g)
        {
            if (Snap.On) return null;
            try { return Native.KnownFolder(g); } catch { return null; }
        }
        public static string DownloadsPath { get { return Known(Downloads) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); } }

        // where Hallow Capture saves: its settings' SaveRoot, else %USERPROFILE%\Hallow Captures (only shown when it exists)
        public static string HallowCaptures()
        {
            try
            {
                var s = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowCapture", "settings.json");
                if (File.Exists(s))
                {
                    var m = Regex.Match(File.ReadAllText(s), "\"SaveRoot\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                    if (m.Success) { var p = Regex.Unescape(m.Groups[1].Value); if (p.Length > 2 && Directory.Exists(p)) return p; }
                }
                var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Hallow Captures");
                return Directory.Exists(d) ? d : null;
            }
            catch { return null; }
        }
        public static string OneDrive()
        {
            try
            {
                foreach (var v in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
                {
                    var p = Environment.GetEnvironmentVariable(v);
                    if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) return p;
                }
            }
            catch { }
            return null;
        }

        // everything except drives' free space (that's filled in off the UI thread: a network drive can take seconds)
        public static List<Place> All()
        {
            if (FakeSource != null) return FakeSource();
            var l = new List<Place>();
            l.Add(new Place { Name = "Home", Path = null, Icon = "house", Group = "home" });
            Action<string, Guid, string> known = (name, g, icon) => { var p = Known(g); if (p != null && Directory.Exists(p)) l.Add(new Place { Name = name, Path = p, Icon = icon, Group = "folders" }); };
            known("Desktop", Desktop, "desktop"); known("Downloads", Downloads, "download"); known("Documents", Documents, "file-lines");
            known("Pictures", Pictures, "image"); known("Music", Music, "music"); known("Videos", Videos, "film");
            var hc = HallowCaptures(); if (hc != null) l.Add(new Place { Name = "Hallow Captures", Path = hc, Icon = "image", Group = "folders" });
            var od = OneDrive(); if (od != null) l.Add(new Place { Name = "OneDrive", Path = od, Icon = "cloud", Group = "folders" });
            l.Add(new Place { Name = "Recycle Bin", Path = RecycleBin.Key, Icon = "trash-can", Group = "folders" });
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    if (d.DriveType == System.IO.DriveType.CDRom && !SafeReady(d)) continue;
                    var net = d.DriveType == System.IO.DriveType.Network;
                    l.Add(new Place { Name = d.Name.TrimEnd('\\'), Path = d.Name, Icon = net ? "network-wired" : "hard-drive", Group = net ? "network" : "drives", DriveType = d.DriveType.ToString() });
                }
            }
            catch { }
            // 1.3: phones and cameras (the device list is looked at on a background thread; this is what it found last)
            foreach (var d in MtpBrowse.Known) l.Add(new Place { Name = d.Name, Path = MtpPath.Prefix + d.Name, Icon = Pane.DeviceIcon(d.Kind), Group = "devices" });
            // Network Shortcuts (what "Add a network location" makes) - folders with a target.lnk; listed, never browsed
            try
            {
                var nh = Known(NetHood);
                if (nh != null && Directory.Exists(nh))
                    foreach (var d in Directory.GetDirectories(nh))
                    {
                        var target = LinkTarget(Path.Combine(d, "target.lnk"));
                        if (target != null && target.StartsWith(@"\\")) l.Add(new Place { Name = Path.GetFileName(d), Path = target, Icon = "network-wired", Group = "network" });
                    }
            }
            catch { }
            AddSaved(l);
            return l;
        }
        // 1.7: the ones you added, after what Windows lists (a path Windows already shows isn't listed twice) - never looked at here
        public static void AddSaved(List<Place> l)
        {
            var saved = Saved == null ? null : Saved(); if (saved == null) return;
            foreach (var n in saved.ToList())
            {
                if (n == null || n.Path == null || l.Any(x => x.Path != null && string.Equals(x.Path.TrimEnd('\\'), n.Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) continue;
                l.Add(new Place { Name = string.IsNullOrWhiteSpace(n.Name) ? NetLocations.DefaultName(n.Path) : n.Name, Path = n.Path, Icon = "network-wired", Group = "network", Saved = true });
            }
        }
        // the sidebar's order: Home, folders, drives, phones, network (network drives used to sit between the local ones)
        public static List<Place> Ordered(List<Place> l)
        {
            Func<Place, int> rank = p => p.Group == "home" ? 0 : p.Group == "folders" ? 1 : p.Group == "drives" ? 2 : p.Group == "devices" ? 3 : 4;
            return l.Select((p, i) => new { p, i }).OrderBy(x => rank(x.p)).ThenBy(x => x.i).Select(x => x.p).ToList();
        }
        static bool SafeReady(DriveInfo d) { try { return d.IsReady; } catch { return false; } }

        // free space for local drives right away; network drives get 2 seconds each, on their own thread
        public static void FillSpace(List<Place> places, Action changed)
        {
            foreach (var p in places.Where(x => x.Group == "drives" || (x.Group == "network" && x.Path != null && x.Path.Length <= 3)))
            {
                var pp = p;
                var t = new Thread(() =>
                {
                    ulong free, total, tf;
                    if (Native.GetDiskFreeSpaceEx(pp.Path, out free, out total, out tf)) { pp.Free = (long)free; pp.Total = (long)total; if (changed != null) changed(); }
                }) { IsBackground = true, Name = "free space" };
                t.Start();
            }
        }

        // a .lnk's target through the shell's own ShellLink object (read only)
        public static string LinkTarget(string lnk)
        {
            if (!File.Exists(lnk)) return null;
            object sh = null;
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell"); sh = Activator.CreateInstance(t);
                var sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                var target = sc.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, sc, null) as string;
                Shell.Release(sc);
                return string.IsNullOrEmpty(target) ? null : target;
            }
            catch { return null; }
            finally { Shell.Release(sh); }
        }

        public static List<string> DefaultPins()
        {
            var l = new List<string>();
            foreach (var g in new[] { Desktop, Downloads, Documents, Pictures }) { var p = Known(g); if (p != null) l.Add(p); }
            return l;
        }
        public static string Pretty(string path)
        {
            if (string.IsNullOrEmpty(path)) return "Home";
            if (RecycleBin.Is(path)) return "Recycle Bin";
            var t = path.TrimEnd('\\'); if (t.Length <= 2) return path.Length >= 2 ? path.Substring(0, 2) : path;
            var n = Path.GetFileName(t); return string.IsNullOrEmpty(n) ? path : n;
        }
    }
}
