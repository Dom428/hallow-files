// Hallow Files 1.3 - phones and cameras (MTP / PTP) through the Windows Portable Devices API (IPortableDeviceManager,
// IPortableDevice, IPortableDeviceContent / Properties / Resources - hand-declared COM interfaces, PortableDeviceApi.dll).
// Read only: devices are opened with GENERIC_READ, so nothing on a phone can be changed from here. A device shows up in the
// sidebar (PHONES AND CAMERAS); its storages and folders are browsed like folders through paths such as
//   mtp:\Pixel 8\Internal shared storage\DCIM\Camera
// Thumbnails come from the device's own thumbnail resource (WPD_RESOURCE_THUMBNAIL) when it has one. Files are copied OFF the
// device by streaming them into Hallow's staging folder first; Hallow asks about name clashes itself (Replace / Skip / Keep
// both), then copies them into the PC folder with the same IFileOperation copy as everything else. Removable drives that
// Windows also lists as portable devices (WPDBUSENUM) are left out - they're drives already.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using IStream = System.Runtime.InteropServices.ComTypes.IStream;

namespace HallowFiles
{
    public class PortableDeviceInfo { public string Id, Name, Kind = "device"; }   // Kind: phone | camera | player | device
    public class PortableItem
    {
        public string Id, Name; public bool IsFolder, IsStorage, Hidden;
        public long Size, Modified, Created;   // FILETIME (UTC); 0 = unknown
        public long Capacity = -1, Free = -1;  // storages
    }
    // the device layer (real WPD, or a fake one in tests / --snap): read only
    public interface IPortableSource
    {
        List<PortableDeviceInfo> Devices();
        // the children of an object ("DEVICE" = the device itself, whose children are its storages), in batches; null or an error
        string Children(string deviceId, string parentId, CancellationToken stop, Action<List<PortableItem>> batch);
        Stream OpenRead(string deviceId, string objectId);   // the object's data (WPD_RESOURCE_DEFAULT)
        byte[] Thumbnail(string deviceId, string objectId);  // the device's own thumbnail, or null
    }

    public static class MtpPath
    {
        public const string Prefix = "mtp:\\";
        public static bool Is(string path) { return path != null && path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase); }
        // "mtp:\Pixel 8\Internal shared storage\DCIM" -> device "Pixel 8", parts { "Internal shared storage", "DCIM" }
        public static bool Split(string path, out string device, out List<string> parts)
        {
            device = null; parts = null; if (!Is(path)) return false;
            var segs = path.Substring(Prefix.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            if (segs.Count == 0) return false;
            device = segs[0]; segs.RemoveAt(0); parts = segs; return true;
        }
        public static string Of(string device, IEnumerable<string> parts) { var p = Prefix + device; foreach (var s in parts) p += "\\" + s; return p; }
        public static string Parent(string path)
        {
            string dev; List<string> parts; if (!Split(path, out dev, out parts)) return null;
            if (parts.Count == 0) return null;   // a device's root goes Home
            parts.RemoveAt(parts.Count - 1); return Of(dev, parts);
        }
        // a name that's safe as one path part (devices can use characters Windows file names can't)
        public static string Clean(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "(no name)";
            var bad = Path.GetInvalidFileNameChars(); var c = new string(name.Select(ch => bad.Contains(ch) ? '_' : ch).ToArray()).Trim();
            if (c == "." || c == "..") c = "_"; return c.TrimEnd('.', ' ').Length == 0 ? "_" : c.TrimEnd('.', ' ');
        }
    }

    // browsing and copying off, over whichever IPortableSource is in use
    public static class MtpBrowse
    {
        static IPortableSource source;
        // test mode never reaches a real device: without a fake one set, there are simply no devices
        public static IPortableSource Source { get { if (source == null) source = Paths.TestMode || Snap.On ? (IPortableSource)new FakePortableSource() : new WpdSource(); return source; } set { source = value; Forget(); } }
        static readonly object gate = new object();
        static List<PortableDeviceInfo> known = new List<PortableDeviceInfo>();
        static readonly Dictionary<string, string> ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // path -> object ID
        public static event Action DevicesChanged;

        // the devices found last time (sidebar); names are made unique ("Pixel 8 (2)")
        public static List<PortableDeviceInfo> Known { get { lock (gate) return known.ToList(); } }
        public static List<PortableDeviceInfo> RefreshDevices()
        {
            List<PortableDeviceInfo> got;
            try { got = Source.Devices() ?? new List<PortableDeviceInfo>(); } catch { got = new List<PortableDeviceInfo>(); }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var list = new List<PortableDeviceInfo>();
            foreach (var d in got)
            {
                var n = MtpPath.Clean(d.Name); var u = n; for (int i = 2; !seen.Add(u); i++) u = n + " (" + i + ")";
                list.Add(new PortableDeviceInfo { Id = d.Id, Name = u, Kind = d.Kind ?? "device" });
            }
            bool changed;
            lock (gate)
            {
                changed = list.Count != known.Count || list.Where((d, i) => d.Id != known[i].Id || d.Name != known[i].Name).Any();
                known = list; if (changed) ids.Clear();
            }
            var h = DevicesChanged; if (changed && h != null) h();
            return list;
        }
        static void Forget() { lock (gate) { known = new List<PortableDeviceInfo>(); ids.Clear(); } }
        public static PortableDeviceInfo DeviceNamed(string name)
        {
            lock (gate) { var d = known.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)); if (d != null) return d; }
            return RefreshDevices().FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        }
        public static string KindOf(string path) { string dev; List<string> parts; if (!MtpPath.Split(path, out dev, out parts)) return null; var d = Known.FirstOrDefault(x => string.Equals(x.Name, dev, StringComparison.OrdinalIgnoreCase)); return d == null ? "device" : d.Kind; }

        // the device and the object a path stands for (walks down by name; what's been listed is remembered)
        public static bool Resolve(string path, out PortableDeviceInfo dev, out string objectId, out string error)
        {
            objectId = null; error = null; dev = null;
            string name; List<string> parts;
            if (!MtpPath.Split(path, out name, out parts)) { error = "Not a phone path."; return false; }
            dev = DeviceNamed(name);
            if (dev == null) { error = "\"" + name + "\" isn't connected (or is locked - unlock it and choose \"File transfer\")."; return false; }
            var cur = "DEVICE"; var acc = MtpPath.Prefix + name;
            foreach (var p in parts)
            {
                acc += "\\" + p; string id;
                lock (gate) ids.TryGetValue(acc, out id);
                if (id == null)
                {
                    var parentPath = acc.Substring(0, acc.Length - p.Length - 1);
                    var err = Source.Children(dev.Id, cur, CancellationToken.None, b => Remember(parentPath, b, cur == "DEVICE"));
                    lock (gate) ids.TryGetValue(acc, out id);
                    if (id == null) { error = err ?? "\"" + p + "\" isn't on the device any more."; return false; }
                }
                cur = id;
            }
            objectId = cur; return true;
        }
        static void Remember(string folderPath, List<PortableItem> items, bool storagesOnly)
        {
            lock (gate) foreach (var it in items) { if (storagesOnly && !it.IsStorage) continue; ids[folderPath + "\\" + MtpPath.Clean(it.Name)] = it.Id; }
        }

        // a folder of the device as list entries, in batches (the device can be slow: rows show up as they come)
        public static string List(string path, CancellationToken stop, Action<List<FileEntry>> batch)
        {
            PortableDeviceInfo dev; string id, err;
            if (!Resolve(path, out dev, out id, out err)) return err;
            var folder = path.TrimEnd('\\'); bool root = id == "DEVICE";
            return Source.Children(dev.Id, id, stop, items =>
            {
                Remember(folder, items, root);
                var l = new List<FileEntry>();
                foreach (var it in items)
                {
                    if (root && !it.IsStorage) continue;
                    var dir = it.IsFolder || it.IsStorage;
                    var e = new FileEntry(folder, MtpPath.Clean(it.Name), dir ? Native.AttrDirectory : Native.AttrArchive, dir ? 0 : it.Size, it.Modified) { Virtual = true, DevObject = it.Id, Created = it.Created };
                    if (it.Hidden) e.Attr |= Native.AttrHidden;
                    if (it.IsStorage && it.Capacity > 0) { e.FolderSize = it.Capacity - Math.Max(0, it.Free); e.RelFolder = Fmt.Size(Math.Max(0, it.Free)) + " free of " + Fmt.Size(it.Capacity); }
                    l.Add(e);
                }
                if (l.Count > 0) batch(l);
            });
        }
        public static List<FileEntry> ListAll(string path) { var all = new List<FileEntry>(); var err = List(path, CancellationToken.None, all.AddRange); if (err != null && all.Count == 0) throw new IOException(err); return all; }

        static bool Device(FileEntry e, out PortableDeviceInfo dev)
        {
            dev = null; string name; List<string> parts;
            if (e == null || e.DevObject == null || !MtpPath.Split(e.Folder, out name, out parts)) return false;
            dev = DeviceNamed(name); return dev != null;
        }
        public static byte[] Thumbnail(FileEntry e) { PortableDeviceInfo dev; if (!Device(e, out dev) || e.IsDir) return null; try { return Source.Thumbnail(dev.Id, e.DevObject); } catch { return null; } }
        public static byte[] Thumbnail(string fullPath)
        {
            PortableDeviceInfo dev; string id, err;
            try { if (!Resolve(fullPath, out dev, out id, out err) || id == "DEVICE") return null; return Source.Thumbnail(dev.Id, id); } catch { return null; }
        }
        // one file to Hallow's temp "open" folder (open with its app, preview, quick look, drag out)
        public static string ToTemp(FileEntry e)
        {
            if (e == null || e.IsDir) return null;
            var dir = TempArea.New("open"); var target = Path.Combine(dir, e.Name);
            CopyFile(e, target, CancellationToken.None, null);
            return File.Exists(target) ? target : null;
        }
        static void CopyFile(FileEntry e, string target, CancellationToken stop, Action<long> bytes)
        {
            PortableDeviceInfo dev; if (!Device(e, out dev)) throw new IOException("The phone isn't connected any more.");
            CopyObject(dev.Id, e.DevObject, e.Modified, target, stop, bytes, new long[1]);
        }
        static void CopyObject(string devId, string objId, long modified, string target, CancellationToken stop, Action<long> bytes, long[] copied)
        {
            using (var src = Source.OpenRead(devId, objId))
            using (var f = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buf = new byte[256 * 1024]; int k;
                while ((k = src.Read(buf, 0, buf.Length)) > 0)
                {
                    f.Write(buf, 0, k); copied[0] += k; if (bytes != null) bytes(copied[0]);
                    if (stop.IsCancellationRequested) break;
                }
            }
            if (stop.IsCancellationRequested) { try { File.Delete(target); } catch { } return; }
            if (modified > 0) try { File.SetLastWriteTimeUtc(target, DateTime.FromFileTimeUtc(modified)); } catch { }
        }

        // name clashes in the PC folder: what to do with each (Hallow asks; tests answer)
        public enum Clash { Replace, Skip, KeepBoth }
        public static List<FileEntry> Clashes(IEnumerable<FileEntry> items, string dest)
        {
            return items.Where(e => File.Exists(Path.Combine(dest, e.Name)) || Directory.Exists(Path.Combine(dest, e.Name))).ToList();
        }
        // a free "name (2).ext" in dest (and not already planned)
        public static string FreeName(string dest, string name, ICollection<string> taken)
        {
            var b = Path.GetFileNameWithoutExtension(name); var x = Path.GetExtension(name);
            for (int i = 2; i < 10000; i++)
            {
                var n = b + " (" + i + ")" + x;
                if (!File.Exists(Path.Combine(dest, n)) && !Directory.Exists(Path.Combine(dest, n)) && (taken == null || !taken.Contains(n))) return n;
            }
            return b + " " + Guid.NewGuid().ToString("N").Substring(0, 6) + x;
        }
        // streams the items (files, and folders with everything inside) into stage under the given names; returns the top-level
        // paths made. Only new files inside stage are written (the device is only read).
        public static List<string> CopyOut(List<KeyValuePair<FileEntry, string>> items, string stage, CancellationToken stop, Action<long> bytes)
        {
            var copied = new long[1]; var tops = new List<string>();
            foreach (var kv in items)
            {
                if (stop.IsCancellationRequested) break;
                var e = kv.Key; var target = Path.Combine(stage, kv.Value);
                PortableDeviceInfo dev; if (!Device(e, out dev)) throw new IOException("The phone isn't connected any more.");
                if (!e.IsDir) { CopyObject(dev.Id, e.DevObject, e.Modified, target, stop, bytes, copied); if (File.Exists(target)) tops.Add(target); continue; }
                Directory.CreateDirectory(target);
                var q = new Queue<KeyValuePair<string, string>>(); q.Enqueue(new KeyValuePair<string, string>(e.DevObject, target));
                while (q.Count > 0 && !stop.IsCancellationRequested)
                {
                    var cur = q.Dequeue(); var kids = new List<PortableItem>();
                    Source.Children(dev.Id, cur.Key, stop, kids.AddRange);
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var it in kids)
                    {
                        if (stop.IsCancellationRequested) break;
                        var n = MtpPath.Clean(it.Name); if (!names.Add(n)) n = FreeName(cur.Value, n, names);
                        var t = Path.Combine(cur.Value, n);
                        if (it.IsFolder || it.IsStorage) { Directory.CreateDirectory(t); q.Enqueue(new KeyValuePair<string, string>(it.Id, t)); }
                        else CopyObject(dev.Id, it.Id, it.Modified, t, stop, bytes, copied);
                    }
                }
                tops.Add(target);
            }
            return tops;
        }
        public static long TotalSize(IEnumerable<FileEntry> items) { return items.Where(e => !e.IsDir).Sum(e => e.Size); }
    }

    // ---- a made-up device tree (tests and --snap): nothing real is touched
    public class FakePortableSource : IPortableSource
    {
        public class Node { public string Id, Name; public bool Folder, Storage; public byte[] Data; public byte[] Thumb; public long Modified; public List<Node> Kids = new List<Node>(); }
        public readonly List<PortableDeviceInfo> DeviceList = new List<PortableDeviceInfo>();
        public readonly Dictionary<string, Node> Roots = new Dictionary<string, Node>();   // device ID -> "DEVICE" node
        readonly Dictionary<string, Node> byId = new Dictionary<string, Node>();
        public int Reads, ListCalls;   // tests
        int next;
        public Node AddDevice(string id, string name, string kind) { DeviceList.Add(new PortableDeviceInfo { Id = id, Name = name, Kind = kind }); var n = new Node { Id = "DEVICE", Folder = true }; Roots[id] = n; return n; }
        public Node Add(Node parent, string name, bool folder, byte[] data, DateTime modifiedUtc)
        {
            var n = new Node { Id = "o" + (++next), Name = name, Folder = folder, Data = data, Modified = modifiedUtc.ToFileTimeUtc() };
            parent.Kids.Add(n); byId[n.Id] = n; return n;
        }
        public Node AddStorage(Node device, string name) { var n = Add(device, name, true, null, DateTime.UtcNow); n.Storage = true; return n; }
        Node Find(string dev, string id) { Node n; if (id == "DEVICE") return Roots.TryGetValue(dev, out n) ? n : null; return byId.TryGetValue(id, out n) ? n : null; }
        public List<PortableDeviceInfo> Devices() { return DeviceList.ToList(); }
        public string Children(string deviceId, string parentId, CancellationToken stop, Action<List<PortableItem>> batch)
        {
            ListCalls++;
            var n = Find(deviceId, parentId); if (n == null) return "The device isn't connected.";
            var l = n.Kids.Select(k => new PortableItem { Id = k.Id, Name = k.Name, IsFolder = k.Folder && !k.Storage, IsStorage = k.Storage, Size = k.Data == null ? 0 : k.Data.Length, Modified = k.Modified, Capacity = k.Storage ? 128L << 30 : -1, Free = k.Storage ? 41L << 30 : -1 }).ToList();
            if (l.Count > 0) batch(l);
            return null;
        }
        public Stream OpenRead(string deviceId, string objectId) { Reads++; var n = Find(deviceId, objectId); if (n == null || n.Data == null) throw new IOException("Not a file."); return new MemoryStream(n.Data, false); }
        public byte[] Thumbnail(string deviceId, string objectId) { var n = Find(deviceId, objectId); return n == null ? null : n.Thumb; }
    }

    // ---- the real thing: Windows Portable Devices (read only)
    public class WpdSource : IPortableSource
    {
        static readonly Guid CLSID_Manager = new Guid("0af10cec-2ecd-4b92-9581-34f6ae0637f3"), CLSID_DeviceFTM = new Guid("f7c0039a-4762-488a-b4b3-760ef9a1ba9b"),
            CLSID_Values = new Guid("0c15d503-d017-47ce-9016-7b3f978721cc"), CLSID_Keys = new Guid("de2d022d-2480-43be-97f0-d1fa2cf98f4f");
        static readonly Guid ObjProps = new Guid("EF6B490D-5CD8-437A-AFFC-DA8B60EE4A3C");
        static PK K(Guid g, uint p) { return new PK { Fmt = g, Pid = p }; }
        static readonly PK P_NAME = K(ObjProps, 4), P_CONTENT_TYPE = K(ObjProps, 7), P_HIDDEN = K(ObjProps, 9), P_SYSTEM = K(ObjProps, 10), P_SIZE = K(ObjProps, 11),
            P_ORIGINAL_NAME = K(ObjProps, 12), P_CREATED = K(ObjProps, 18), P_MODIFIED = K(ObjProps, 19),
            P_CATEGORY = K(new Guid("8F052D93-ABCA-4FC5-A5AC-B01DF4DBE598"), 2),
            P_CAPACITY = K(new Guid("01A3057A-74D6-4E80-BEA7-DC4C212CE50A"), 4), P_FREE = K(new Guid("01A3057A-74D6-4E80-BEA7-DC4C212CE50A"), 5),
            P_DEVICE_TYPE = K(new Guid("26D4979A-E643-4626-9E2B-736DC0C92FDC"), 15),
            R_DEFAULT = K(new Guid("E81E79BE-34F0-41BF-B53F-F1A06AE87842"), 0), R_THUMBNAIL = K(new Guid("C7C407BA-98FA-46B5-9960-23FEC124CFDE"), 8);
        static readonly Guid CT_FUNCTIONAL = new Guid("99ED0160-17FF-4C44-9D98-1D7A6F941921"), CT_FOLDER = new Guid("27E2E392-A111-48E0-AB0C-E17705A05F85"),
            CAT_STORAGE = new Guid("23F05BBC-15DE-4C2A-A55B-A9AF5CE412EF");
        static readonly Guid ClientInfo = new Guid("204D9F0C-2292-4080-9F42-40664E70F859");

        class Conn { public IPortableDevice Dev; public IPortableDeviceContent Content; public IPortableDeviceProperties Props; public IPortableDeviceResources Res; public readonly object Lock = new object(); }
        readonly Dictionary<string, Conn> conns = new Dictionary<string, Conn>();
        public int SkippedDrives;   // the probe: removable drives Windows also lists as portable devices

        // WPD objects live in the multithreaded apartment: calls from an STA thread (the UI, the list threads) hop to the thread pool
        static T Mta<T>(Func<T> f)
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.MTA) return f();
            var t = Task.Run(f);
            try { return t.Result; } catch (AggregateException a) { throw a.InnerException; }
        }

        public List<PortableDeviceInfo> Devices()
        {
            return Mta(() =>
            {
                var list = new List<PortableDeviceInfo>();
                var mgr = (IPortableDeviceManager)Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_Manager));
                try
                {
                    try { mgr.RefreshDeviceList(); } catch { }
                    SkippedDrives = 0; uint n = 0; mgr.GetDevices(null, ref n); if (n == 0) return list;
                    var ptrs = new IntPtr[n]; mgr.GetDevices(ptrs, ref n);
                    var idsFound = new List<string>();
                    for (int i = 0; i < n; i++) { if (ptrs[i] == IntPtr.Zero) continue; idsFound.Add(Marshal.PtrToStringUni(ptrs[i])); Marshal.FreeCoTaskMem(ptrs[i]); }
                    foreach (var id in idsFound)
                    {
                        if (id.IndexOf("WPDBUSENUM", StringComparison.OrdinalIgnoreCase) >= 0) { SkippedDrives++; continue; }   // a removable drive: shown as a drive already
                        var name = Text(mgr, id, 0); if (string.IsNullOrWhiteSpace(name)) name = Text(mgr, id, 1);
                        list.Add(new PortableDeviceInfo { Id = id, Name = string.IsNullOrWhiteSpace(name) ? "Portable device" : name.Trim(), Kind = KindOf(id) });
                    }
                }
                finally { Marshal.ReleaseComObject(mgr); }
                // devices that went away: drop their connections
                lock (conns) foreach (var gone in conns.Keys.Where(k => !list.Any(d => d.Id == k)).ToList()) { Close(conns[gone]); conns.Remove(gone); }
                return list;
            });
        }
        static string Text(IPortableDeviceManager mgr, string id, int which)
        {
            uint n = 0;
            try
            {
                if (which == 0) mgr.GetDeviceFriendlyName(id, IntPtr.Zero, ref n); else mgr.GetDeviceDescription(id, IntPtr.Zero, ref n);
                if (n == 0 || n > 4096) return null;
                var buf = Marshal.AllocHGlobal((int)n * 2);
                try { if (which == 0) mgr.GetDeviceFriendlyName(id, buf, ref n); else mgr.GetDeviceDescription(id, buf, ref n); return Marshal.PtrToStringUni(buf); }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch { return null; }
        }
        string KindOf(string id)
        {
            try
            {
                var c = Open(id); IPortableDeviceValues v;
                lock (c.Lock) v = Values(c, "DEVICE", P_DEVICE_TYPE);
                uint t; var k = P_DEVICE_TYPE; if (v == null || v.GetUnsignedIntegerValue(ref k, out t) != 0) return "device";
                Marshal.ReleaseComObject(v);
                switch (t) { case 1: return "camera"; case 2: case 6: return "player"; case 3: return "phone"; case 4: return "camera"; default: return "device"; }
            }
            catch { return "device"; }
        }
        Conn Open(string id)
        {
            lock (conns)
            {
                Conn c; if (conns.TryGetValue(id, out c)) return c;
                var dev = (IPortableDevice)Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_DeviceFTM));
                var info = (IPortableDeviceValues)Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_Values));
                var k = K(ClientInfo, 2); info.SetStringValue(ref k, "Hallow Files");
                k = K(ClientInfo, 3); info.SetUnsignedIntegerValue(ref k, 1);
                k = K(ClientInfo, 4); info.SetUnsignedIntegerValue(ref k, 3);
                k = K(ClientInfo, 5); info.SetUnsignedIntegerValue(ref k, 0);
                k = K(ClientInfo, 8); info.SetUnsignedIntegerValue(ref k, 0x20000);       // SECURITY_IMPERSONATION
                k = K(ClientInfo, 9); info.SetUnsignedIntegerValue(ref k, 0x80000000);    // GENERIC_READ only: nothing can be written
                k = K(ClientInfo, 10); info.SetUnsignedIntegerValue(ref k, 3);            // share read / write with other apps
                try { dev.Open(id, info); } finally { Marshal.ReleaseComObject(info); }
                c = new Conn { Dev = dev };
                dev.Content(out c.Content); c.Content.Properties(out c.Props); c.Content.Transfer(out c.Res);
                conns[id] = c; return c;
            }
        }
        static void Close(Conn c) { try { c.Dev.Close(); } catch { } foreach (var o in new object[] { c.Res, c.Props, c.Content, c.Dev }) try { if (o != null) Marshal.ReleaseComObject(o); } catch { } }
        void Drop(string id) { lock (conns) { Conn c; if (conns.TryGetValue(id, out c)) { Close(c); conns.Remove(id); } } }

        static IPortableDeviceValues Values(Conn c, string obj, params PK[] keys)
        {
            var kc = (IPortableDeviceKeyCollection)Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_Keys));
            try { foreach (var k in keys) { var kk = k; kc.Add(ref kk); } IPortableDeviceValues v; c.Props.GetValues(obj, kc, out v); return v; }
            catch { return null; }
            finally { Marshal.ReleaseComObject(kc); }
        }

        public string Children(string deviceId, string parentId, CancellationToken stop, Action<List<PortableItem>> batch)
        {
            return Mta(() =>
            {
                Conn c;
                try { c = Open(deviceId); } catch (Exception e) { return "The device didn't open: " + e.Message + " (unlock it and choose \"File transfer\")."; }
                var idsFound = new List<string>();
                try
                {
                    lock (c.Lock)
                    {
                        IEnumPortableDeviceObjectIDs en; c.Content.EnumObjects(0, parentId, null, out en);
                        try
                        {
                            var buf = new IntPtr[64];
                            while (!stop.IsCancellationRequested)
                            {
                                uint got; int hr = en.Next((uint)buf.Length, buf, out got);
                                for (int i = 0; i < got; i++) { idsFound.Add(Marshal.PtrToStringUni(buf[i])); Marshal.FreeCoTaskMem(buf[i]); }
                                if (hr != 0 || got == 0) break;
                            }
                        }
                        finally { Marshal.ReleaseComObject(en); }
                    }
                }
                catch (Exception e) { Drop(deviceId); return "The device stopped answering: " + e.Message; }
                var l = new List<PortableItem>();
                foreach (var id in idsFound)
                {
                    if (stop.IsCancellationRequested) return null;
                    var it = Item(c, id); if (it != null) l.Add(it);
                    if (l.Count >= 100) { batch(l); l = new List<PortableItem>(); }
                }
                if (l.Count > 0) batch(l);
                return null;
            });
        }
        static PortableItem Item(Conn c, string id)
        {
            IPortableDeviceValues v;
            lock (c.Lock) v = Values(c, id, P_NAME, P_ORIGINAL_NAME, P_CONTENT_TYPE, P_SIZE, P_MODIFIED, P_CREATED, P_HIDDEN, P_SYSTEM, P_CATEGORY, P_CAPACITY, P_FREE);
            if (v == null) return null;
            try
            {
                var it = new PortableItem { Id = id };
                string s; var k = P_ORIGINAL_NAME;
                if (v.GetStringValue(ref k, out s) == 0 && !string.IsNullOrEmpty(s)) it.Name = s; else { k = P_NAME; if (v.GetStringValue(ref k, out s) == 0) it.Name = s; }
                if (string.IsNullOrEmpty(it.Name)) it.Name = id;
                Guid ct; k = P_CONTENT_TYPE; v.GetGuidValue(ref k, out ct);
                if (ct == CT_FUNCTIONAL) { Guid cat; k = P_CATEGORY; it.IsStorage = v.GetGuidValue(ref k, out cat) == 0 && cat == CAT_STORAGE; it.IsFolder = !it.IsStorage; }
                else it.IsFolder = ct == CT_FOLDER;
                ulong u; k = P_SIZE; if (v.GetUnsignedLargeIntegerValue(ref k, out u) == 0) it.Size = (long)u;
                k = P_CAPACITY; if (it.IsStorage && v.GetUnsignedLargeIntegerValue(ref k, out u) == 0) it.Capacity = (long)u;
                k = P_FREE; if (it.IsStorage && v.GetUnsignedLargeIntegerValue(ref k, out u) == 0) it.Free = (long)u;
                it.Modified = Date(v, P_MODIFIED); it.Created = Date(v, P_CREATED);
                int b; k = P_HIDDEN; if (v.GetBoolValue(ref k, out b) == 0 && b != 0) it.Hidden = true;
                k = P_SYSTEM; if (v.GetBoolValue(ref k, out b) == 0 && b != 0) it.Hidden = true;
                return it;
            }
            finally { Marshal.ReleaseComObject(v); }
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(IntPtr pv);
        static long Date(IPortableDeviceValues v, PK key)
        {
            var pv = Marshal.AllocHGlobal(24);
            try
            {
                for (int i = 0; i < 24; i++) Marshal.WriteByte(pv, i, 0);
                if (v.GetValue(ref key, pv) != 0) return 0;
                try
                {
                    var vt = (ushort)Marshal.ReadInt16(pv);
                    if (vt == 7) { var d = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(pv, 8)); if (d <= 0) return 0; return DateTime.SpecifyKind(DateTime.FromOADate(d), DateTimeKind.Local).ToUniversalTime().ToFileTimeUtc(); }   // VT_DATE (device local time)
                    if (vt == 64) return Marshal.ReadInt64(pv, 8);   // VT_FILETIME
                    return 0;
                }
                finally { PropVariantClear(pv); }
            }
            catch { return 0; }
            finally { Marshal.FreeHGlobal(pv); }
        }

        public Stream OpenRead(string deviceId, string objectId)
        {
            return Mta(() =>
            {
                var c = Open(deviceId); IStream s; uint opt = 0; var k = R_DEFAULT;
                int hr; lock (c.Lock) hr = c.Res.GetStream(objectId, ref k, 0 /* STGM_READ */, ref opt, out s);
                if (hr != 0 || s == null) throw new IOException("The device didn't hand over the file (0x" + hr.ToString("X8") + ").");
                return (Stream)new ComReadStream(s, c.Lock);
            });
        }
        public byte[] Thumbnail(string deviceId, string objectId)
        {
            return Mta(() =>
            {
                try
                {
                    var c = Open(deviceId); IStream s; uint opt = 0; var k = R_THUMBNAIL;
                    lock (c.Lock) { if (c.Res.GetStream(objectId, ref k, 0, ref opt, out s) != 0 || s == null) return null; }
                    using (var r = new ComReadStream(s, c.Lock)) using (var m = new MemoryStream())
                    {
                        var buf = new byte[65536]; int n; while ((n = r.Read(buf, 0, buf.Length)) > 0) { m.Write(buf, 0, n); if (m.Length > 8 * 1024 * 1024) return null; }
                        return m.Length > 0 ? m.ToArray() : null;
                    }
                }
                catch { return null; }
            });
        }

        // a read-only .NET stream over the device's IStream (each read takes the device's lock, on the thread pool)
        class ComReadStream : Stream
        {
            IStream s; readonly object gate; readonly IntPtr got = Marshal.AllocHGlobal(4);
            public ComReadStream(IStream s, object gate) { this.s = s; this.gate = gate; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                if (s == null) return 0;
                var tmp = offset == 0 ? buffer : new byte[count];
                int n = Mta(() => { lock (gate) { Marshal.WriteInt32(got, 0); s.Read(tmp, count, got); return Marshal.ReadInt32(got); } });
                if (offset != 0 && n > 0) Buffer.BlockCopy(tmp, 0, buffer, offset, n);
                return n;
            }
            protected override void Dispose(bool disposing) { if (s != null) { try { Marshal.ReleaseComObject(s); } catch { } s = null; } Marshal.FreeHGlobal(got); base.Dispose(disposing); }
            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin so) { throw new NotSupportedException(); }
            public override void SetLength(long v) { throw new NotSupportedException(); }
            public override void Write(byte[] b, int o, int c) { throw new NotSupportedException(); }
        }

        // ---- COM declarations (PortableDeviceApi.idl / PortableDeviceTypes.idl; only the methods up to the last one used)
        [StructLayout(LayoutKind.Sequential)] public struct PK { public Guid Fmt; public uint Pid; }
        [ComImport, Guid("a1567595-4c2f-4574-a6fa-ecef917b9a40"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPortableDeviceManager
        {
            void GetDevices([In, Out] IntPtr[] ids, ref uint count);
            void RefreshDeviceList();
            [PreserveSig] int GetDeviceFriendlyName([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr name, ref uint count);
            [PreserveSig] int GetDeviceDescription([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr desc, ref uint count);
        }
        [ComImport, Guid("625e2df8-6392-4cf0-9ad1-3cfa5f17775c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPortableDevice
        {
            void Open([MarshalAs(UnmanagedType.LPWStr)] string id, IPortableDeviceValues clientInfo);
            void SendCommand(uint flags, IntPtr parameters, out IntPtr results);
            void Content(out IPortableDeviceContent content);
            void Capabilities(out IntPtr caps);
            void Cancel();
            void Close();
        }
        [ComImport, Guid("6a96ed84-7c73-4480-9938-bf5af477d426"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPortableDeviceContent
        {
            void EnumObjects(uint flags, [MarshalAs(UnmanagedType.LPWStr)] string parent, IPortableDeviceValues filter, out IEnumPortableDeviceObjectIDs en);
            void Properties(out IPortableDeviceProperties props);
            void Transfer(out IPortableDeviceResources res);
        }
        [ComImport, Guid("10ece955-cf41-4728-bfa0-41eedf1bbf19"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumPortableDeviceObjectIDs
        {
            [PreserveSig] int Next(uint count, [Out] IntPtr[] ids, out uint fetched);
        }
        [ComImport, Guid("7f6d695c-03df-4439-a809-59266beee3a6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPortableDeviceProperties
        {
            void GetSupportedProperties([MarshalAs(UnmanagedType.LPWStr)] string id, out IntPtr keys);
            void GetPropertyAttributes([MarshalAs(UnmanagedType.LPWStr)] string id, ref PK key, out IntPtr attrs);
            void GetValues([MarshalAs(UnmanagedType.LPWStr)] string id, IPortableDeviceKeyCollection keys, out IPortableDeviceValues values);
        }
        [ComImport, Guid("fd8878ac-d841-4d17-891c-e6829cdb6934"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPortableDeviceResources
        {
            void GetSupportedResources([MarshalAs(UnmanagedType.LPWStr)] string id, out IntPtr keys);
            void GetResourceAttributes([MarshalAs(UnmanagedType.LPWStr)] string id, ref PK key, out IntPtr attrs);
            [PreserveSig] int GetStream([MarshalAs(UnmanagedType.LPWStr)] string id, ref PK key, uint mode, ref uint optimalBuffer, out IStream stream);
        }
        [ComImport, Guid("dada2357-e0ad-492e-98db-dd61c53ba353"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPortableDeviceKeyCollection
        {
            void GetCount(out uint count);
            void GetAt(uint index, ref PK key);
            void Add(ref PK key);
        }
        [ComImport, Guid("6848f6f2-3155-4f86-b6f5-263eeeab3143"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPortableDeviceValues
        {
            void GetCount(out uint count);
            void GetAt(uint index, ref PK key, IntPtr value);
            void SetValue(ref PK key, IntPtr value);
            [PreserveSig] int GetValue(ref PK key, IntPtr value);
            void SetStringValue(ref PK key, [MarshalAs(UnmanagedType.LPWStr)] string value);
            [PreserveSig] int GetStringValue(ref PK key, [MarshalAs(UnmanagedType.LPWStr)] out string value);
            void SetUnsignedIntegerValue(ref PK key, uint value);
            [PreserveSig] int GetUnsignedIntegerValue(ref PK key, out uint value);
            void SetSignedIntegerValue(ref PK key, int value);
            [PreserveSig] int GetSignedIntegerValue(ref PK key, out int value);
            void SetUnsignedLargeIntegerValue(ref PK key, ulong value);
            [PreserveSig] int GetUnsignedLargeIntegerValue(ref PK key, out ulong value);
            void SetSignedLargeIntegerValue(ref PK key, long value);
            [PreserveSig] int GetSignedLargeIntegerValue(ref PK key, out long value);
            void SetFloatValue(ref PK key, float value);
            [PreserveSig] int GetFloatValue(ref PK key, out float value);
            void SetErrorValue(ref PK key, int value);
            [PreserveSig] int GetErrorValue(ref PK key, out int value);
            void SetKeyValue(ref PK key, ref PK value);
            [PreserveSig] int GetKeyValue(ref PK key, out PK value);
            void SetBoolValue(ref PK key, int value);
            [PreserveSig] int GetBoolValue(ref PK key, out int value);
            void SetIUnknownValue(ref PK key, [MarshalAs(UnmanagedType.IUnknown)] object value);
            [PreserveSig] int GetIUnknownValue(ref PK key, out IntPtr value);
            void SetGuidValue(ref PK key, ref Guid value);
            [PreserveSig] int GetGuidValue(ref PK key, out Guid value);
        }
    }
}
