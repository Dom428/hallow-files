// Hallow Files 1.1 - the Recycle Bin view: a list through the shell's own namespace (shell:RecycleBinFolder ->
// IShellFolder.EnumObjects, names / original location / date deleted / size from each item's property store). Restore is the
// items' own shell verb ("undelete", Explorer's Restore); Empty is SHEmptyRecycleBin after Hallow asks first.
// 1.4: "Restore to..." moves the bin's OWN shell items (children of the Recycle Bin folder, not the raw $R files) with
// IFileOperation into a chosen folder, under their original names - the same thing Explorer does when you drag an item out of
// the Recycle Bin, so the bin's folder handles it as a restore and drops the item's $I record itself. Auto-clean deletes specific
// bin items the same way (IFileOperation.DeleteItem on the bin's own items, matched by parsing name AND date deleted). The
// preview reads an item's content from its $R file, read only (FileShare.ReadWrite | Delete, never a write handle), and never
// restores anything to show it. Hallow never writes, moves or deletes anything in $Recycle.Bin directly.
// Tests (HALLOW_FILES_TESTDIR) and --snap always get a fake bin - the real one is never touched by a test.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace HallowFiles
{
    public interface IRecycleBin
    {
        List<FileEntry> List();                                  // Tag = the item's shell parsing name; RelFolder = original location; Modified = date deleted
        string Restore(IList<FileEntry> items, Window owner);    // null = done
        string Empty(Window owner);                              // null = done (the caller has already asked)
        // 1.4
        string RestoreTo(IList<FileEntry> items, string folder, Window owner);   // into folder, original names (Windows asks about clashes); null = done
        string Delete(IList<FileEntry> items);                   // these bin items only, for good, no UI (auto-clean); null = done
        string DataPath(FileEntry e);                            // the item's own content ($R file / folder) to read, read only; null = none
        long MaxBytes(string driveRoot);                         // Windows' maximum size of that drive's bin: -1 = unknown, -2 = off (deletes right away)
    }

    public static class RecycleBin
    {
        public const string Key = "::recycle-bin";               // a tab's "path" for the Recycle Bin view (never a real path)
        static IRecycleBin def;
        public static IRecycleBin Default { get { if (def == null) def = Paths.TestMode || Snap.On ? (IRecycleBin)new FakeRecycleBin() : new ShellRecycleBin(); return def; } set { def = value; } }
        public static bool Is(string path) { return path == Key; }
        // an item in the Recycle Bin view (not a zip entry, not a phone object)
        public static bool IsItem(FileEntry e) { return e != null && e.Virtual && e.ZipEntry == null && e.DevObject == null; }
    }

    public class ShellRecycleBin : IRecycleBin
    {
        [ComImport, Guid("000214F2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumIDList { [PreserveSig] int Next(uint celt, out IntPtr rgelt, out uint fetched); [PreserveSig] int Skip(uint celt); [PreserveSig] int Reset(); [PreserveSig] int Clone(out IEnumIDList e); }
        [DllImport("shell32.dll")] static extern int SHCreateItemWithParent(IntPtr pidlParent, IShellFolder psfParent, IntPtr pidl, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object item);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumeNameForVolumeMountPoint(string mountPoint, StringBuilder name, int size);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);
        static readonly Guid IID_IShellItem2 = new Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93");
        static readonly PROPERTYKEY DeletedFrom = new PROPERTYKEY("9B174B33-40FF-11D2-A27E-00C04FC30871", 2), DateDeleted = new PROPERTYKEY("9B174B33-40FF-11D2-A27E-00C04FC30871", 3),
            Size = new PROPERTYKEY("B725F130-47EF-101A-A5F1-02608C9EEBAC", 12);
        const uint SIGDN_PARENTRELATIVEEDITING = 0x80031001, SIGDN_NORMALDISPLAY = 0, SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000, SFGAO_FOLDER = 0x20000000, SFGAO_STREAM = 0x00400000;
        public const string Folder = "::{645FF040-5081-101B-9F08-00AA002F954E}";   // the Recycle Bin's shell folder

        // every item of the bin: each(item object, IShellItem2, entry) - return true to keep the item (the caller then releases it)
        static void Walk(Func<object, FileEntry, bool> each)
        {
            var bin = Shell.Folder(Folder); if (bin == null) throw new InvalidOperationException("Windows didn't open the Recycle Bin.");
            try
            {
                IntPtr pe; bin.EnumObjects(IntPtr.Zero, 0x20 | 0x40 | 0x80, out pe);   // folders, files, hidden
                if (pe == IntPtr.Zero) return;
                var en = (IEnumIDList)Marshal.GetObjectForIUnknown(pe); Marshal.Release(pe);
                try
                {
                    IntPtr child; uint got;
                    while (en.Next(1, out child, out got) == 0 && got == 1)
                    {
                        try
                        {
                            object o; var g = IID_IShellItem2;
                            if (SHCreateItemWithParent(IntPtr.Zero, bin, child, ref g, out o) != 0 || o == null) continue;
                            var it = (IShellItem2)o; bool keep = false;
                            try
                            {
                                string name = Name(it, SIGDN_PARENTRELATIVEEDITING) ?? Name(it, SIGDN_NORMALDISPLAY) ?? "?";
                                string parse = Name(it, SIGDN_DESKTOPABSOLUTEPARSING);
                                string from; var k = DeletedFrom; if (it.GetString(ref k, out from) != 0) from = null;
                                long ft; k = DateDeleted; if (it.GetFileTime(ref k, out ft) != 0) ft = 0;
                                ulong size; k = Size; if (it.GetUInt64(ref k, out size) != 0) size = 0;
                                uint attrs = 0; try { it.GetAttributes(SFGAO_FOLDER | SFGAO_STREAM, out attrs); } catch { }
                                bool dir = (attrs & SFGAO_FOLDER) != 0 && (attrs & SFGAO_STREAM) == 0;
                                keep = each(o, new FileEntry(Folder, name, dir ? Native.AttrDirectory : Native.AttrArchive, (long)size, ft) { Virtual = true, Tag = parse, RelFolder = from ?? "", Created = ft });
                            }
                            finally { if (!keep) Shell.Release(it); }
                        }
                        finally { CoTaskMemFree(child); }
                    }
                }
                finally { Shell.Release(en); }
            }
            finally { Shell.Release(bin); }
        }
        public List<FileEntry> List() { var r = new List<FileEntry>(); Walk((o, e) => { r.Add(e); return false; }); return r; }
        static string Name(IShellItem2 it, uint sigdn)
        {
            try { IntPtr p; it.GetDisplayName(sigdn, out p); try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); } }
            catch { return null; }
        }
        // the bin's own shell items for these entries: same parsing name AND the same date deleted (a reused $R name never matches)
        static List<KeyValuePair<FileEntry, IShellItem>> Find(IList<FileEntry> items)
        {
            var want = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in items) { var t = e.Tag as string; if (!string.IsNullOrEmpty(t)) want[t] = e; }
            var r = new List<KeyValuePair<FileEntry, IShellItem>>();
            if (want.Count == 0) return r;
            Walk((o, e) =>
            {
                FileEntry w; var t = e.Tag as string;
                if (t == null || !want.TryGetValue(t, out w) || w.Modified != e.Modified) return false;
                r.Add(new KeyValuePair<FileEntry, IShellItem>(w, (IShellItem)o)); return true;
            });
            return r;
        }
        public string Restore(IList<FileEntry> items, Window owner)
        {
            var names = items.Select(e => e.Tag as string).Where(s => !string.IsNullOrEmpty(s)).ToList();
            if (names.Count == 0) return "Nothing to restore.";
            return ShellMenu.InvokeVerb(owner, null, names, "undelete") ? null : "Windows didn't restore them.";
        }
        public string Empty(Window owner)
        {
            var hwnd = owner == null ? IntPtr.Zero : new System.Windows.Interop.WindowInteropHelper(owner).Handle;
            int hr = SHEmptyRecycleBin(hwnd, null, 0x1 /* SHERB_NOCONFIRMATION: Hallow has asked */);
            return hr == 0 || hr == 1 ? null : "Windows didn't empty the Recycle Bin (0x" + hr.ToString("X8") + ").";
        }
        // the bin's items moved into folder by Windows' copy engine (a drag out of the Recycle Bin in Explorer does the same)
        public string RestoreTo(IList<FileEntry> items, string folder, Window owner)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return "That folder isn't there.";
            var hwnd = owner == null ? IntPtr.Zero : new System.Windows.Interop.WindowInteropHelper(owner).Handle;
            return Perform(items, ShellFileOps.FOF_ALLOWUNDO | ShellFileOps.FOF_NOCONFIRMMKDIR | ShellFileOps.FOFX_ADDUNDORECORD | ShellFileOps.FOFX_SHOWELEVATIONPROMPT, hwnd, folder, "restore");
        }
        // auto-clean: these items only, for good, without dialogs
        public string Delete(IList<FileEntry> items) { return Perform(items, ShellFileOps.FOF_NO_UI, IntPtr.Zero, null, "delete"); }
        static string Perform(IList<FileEntry> items, uint flags, IntPtr hwnd, string folder, string what)
        {
            if (items.Count == 0) return null;
            List<KeyValuePair<FileEntry, IShellItem>> found; try { found = Find(items); } catch (Exception e) { return e.Message; }
            if (found.Count == 0) return "Those items aren't in the Recycle Bin any more.";
            IFileOperation op = null; IShellItem dest = null;
            try
            {
                op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(Shell.CLSID_FileOperation));
                op.SetOperationFlags(flags);
                if (hwnd != IntPtr.Zero) op.SetOwnerWindow(hwnd);
                if (folder != null) { dest = Shell.Item(folder); if (dest == null) return "That folder isn't there."; }
                foreach (var kv in found) { if (folder != null) op.MoveItem(kv.Value, dest, kv.Key.Name, null); else op.DeleteItem(kv.Value, null); }
                int hr = op.PerformOperations(); bool aborted = false; try { aborted = op.GetAnyOperationsAborted(); } catch { }
                if (hr != 0 && hr != unchecked((int)0x80270000)) return "Windows didn't " + what + " them (0x" + hr.ToString("X8") + ").";
                if (aborted || hr != 0) return "Stopped - some items are still in the Recycle Bin.";
                return found.Count < items.Count ? Fmt.Count(items.Count - found.Count, "item") + " weren't in the Recycle Bin any more." : null;
            }
            catch (Exception e) { return e.Message; }
            finally
            {
                Shell.Release(op); Shell.Release(dest);
                foreach (var kv in found) Shell.Release(kv.Value);
            }
        }
        // the $R file / folder behind an item: only a path inside a $Recycle.Bin folder, only read
        public string DataPath(FileEntry e)
        {
            var t = e == null ? null : e.Tag as string;
            if (string.IsNullOrEmpty(t) || t.StartsWith("::") || !Path.IsPathRooted(t)) return null;
            if (t.IndexOf("\\$Recycle.Bin\\", StringComparison.OrdinalIgnoreCase) < 0 || !Path.GetFileName(t).StartsWith("$R", StringComparison.OrdinalIgnoreCase)) return null;
            try { return e.IsDir ? (Directory.Exists(t) ? t : null) : (File.Exists(t) ? t : null); } catch { return null; }
        }
        // HKCU\...\Explorer\BitBucket\Volume\{volume GUID}: MaxCapacity (MB) / NukeOnDelete - read only
        public long MaxBytes(string driveRoot)
        {
            try
            {
                if (string.IsNullOrEmpty(driveRoot) || driveRoot.StartsWith(@"\\")) return -1;
                var sb = new StringBuilder(64); if (!GetVolumeNameForVolumeMountPoint(driveRoot.TrimEnd('\\') + "\\", sb, sb.Capacity)) return -1;
                var v = sb.ToString(); int a = v.IndexOf('{'), b = v.IndexOf('}'); if (a < 0 || b < a) return -1;
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + v.Substring(a, b - a + 1), false))
                {
                    if (k == null) return -1;
                    var nuke = k.GetValue("NukeOnDelete"); if (nuke is int && (int)nuke == 1) return -2;
                    var mb = k.GetValue("MaxCapacity"); if (mb is int && (int)mb > 0) return (long)(uint)(int)mb * 1024 * 1024;
                }
            }
            catch { }
            return -1;
        }
    }

    // tests and --snap: made-up items; records what was asked of it. Items made with Add() have a real "$R" file (and a "$I"
    // record) in a folder of the test folder, so the preview, Restore and Restore to... can be checked byte for byte - it only ever
    // moves files that are inside the test folder (in --snap it never touches a disk at all).
    public class FakeRecycleBin : IRecycleBin
    {
        public readonly List<FileEntry> Items = new List<FileEntry>();
        public readonly List<string> Restored = new List<string>(); public int Emptied;
        public readonly List<string> Deleted = new List<string>();                                       // 1.4: auto-clean
        public readonly List<KeyValuePair<string, string>> RestoredTo = new List<KeyValuePair<string, string>>();   // tag -> where it went
        public readonly Dictionary<string, long> Max = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        public string Root;    // stands in for $Recycle.Bin\<SID> (inside the test folder)
        int next;

        public List<FileEntry> List() { lock (Items) return Items.Select(e => new FileEntry(e.Folder, e.Name, e.Attr, e.Size, e.Modified) { Virtual = true, Tag = e.Tag, RelFolder = e.RelFolder, Created = e.Created, Icon = e.HasIcon ? e.Icon : null }).ToList(); }
        // a made-up deleted item: data = the file's bytes (null = a folder with files: name -> bytes)
        public FileEntry Add(string name, byte[] data, Dictionary<string, byte[]> folder, DateTime deletedUtc, string from)
        {
            string tag = "fake:" + name + ":" + (next++); long size = data != null ? data.Length : folder != null ? folder.Values.Sum(b => (long)b.Length) : 0;
            if (Root != null && Paths.InTestDir(Root))
            {
                Directory.CreateDirectory(Root);
                var id = (next * 7919 % 1000000).ToString("D6") + "X"; var ext = data != null ? Path.GetExtension(name) : "";
                var r = Path.Combine(Root, "$R" + id + ext);
                if (data != null) File.WriteAllBytes(r, data);
                else { Directory.CreateDirectory(r); if (folder != null) foreach (var kv in folder) File.WriteAllBytes(Path.Combine(r, kv.Key), kv.Value); }
                File.WriteAllBytes(Path.Combine(Root, "$I" + id + ext), InfoRecord(Path.Combine(from ?? "", name), size, deletedUtc));
                tag = r;
            }
            var e = new FileEntry(ShellRecycleBin.Folder, name, data == null ? Native.AttrDirectory : Native.AttrArchive, size, deletedUtc.ToFileTimeUtc()) { Virtual = true, Tag = tag, RelFolder = from ?? "", Created = deletedUtc.ToFileTimeUtc() };
            lock (Items) Items.Add(e);
            return e;
        }
        // Windows' $I record, version 2: version, size, date deleted, name length, the original path (UTF-16, with its 0)
        public static byte[] InfoRecord(string path, long size, DateTime deletedUtc)
        {
            var name = Encoding.Unicode.GetBytes(path + "\0");
            using (var m = new MemoryStream())
            using (var w = new BinaryWriter(m))
            {
                w.Write(2L); w.Write(size); w.Write(deletedUtc.ToFileTimeUtc()); w.Write(name.Length / 2); w.Write(name);
                w.Flush(); return m.ToArray();
            }
        }
        static string InfoOf(string r) { var f = Path.GetFileName(r); return Path.Combine(Path.GetDirectoryName(r), "$I" + f.Substring(2)); }
        bool OnDisk(string tag) { return tag != null && Root != null && Paths.InTestDir(tag) && (File.Exists(tag) || Directory.Exists(tag)); }
        // moves the $R file / folder to dest (inside the test folder only) and drops its $I record
        void MoveOut(string tag, string dest)
        {
            if (!OnDisk(tag) || !Paths.InTestDir(dest)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            if (Directory.Exists(tag)) Directory.Move(tag, dest); else File.Move(tag, dest);
            var i = InfoOf(tag); if (File.Exists(i) && Paths.InTestDir(i)) File.Delete(i);
        }
        public string Restore(IList<FileEntry> items, Window owner)
        {
            lock (Items)
                foreach (var e in items)
                {
                    var tag = e.Tag as string; Restored.Add(tag);
                    if (OnDisk(tag) && !string.IsNullOrEmpty(e.RelFolder)) MoveOut(tag, FreeName(e.RelFolder, e.Name));
                    Items.RemoveAll(x => Equals(x.Tag, e.Tag));
                }
            return null;
        }
        public string Empty(Window owner) { lock (Items) { Emptied++; Items.Clear(); } return null; }
        public string RestoreTo(IList<FileEntry> items, string folder, Window owner)
        {
            if (string.IsNullOrEmpty(folder)) return "That folder isn't there.";
            lock (Items)
                foreach (var e in items)
                {
                    var tag = e.Tag as string; if (!Items.Any(x => Equals(x.Tag, tag))) continue;
                    var dest = FreeName(folder, e.Name);
                    MoveOut(tag, dest);
                    RestoredTo.Add(new KeyValuePair<string, string>(tag, dest));
                    Items.RemoveAll(x => Equals(x.Tag, tag));
                }
            return null;
        }
        // records only (the $R files stay for the test folder's own cleanup)
        public string Delete(IList<FileEntry> items)
        {
            lock (Items) foreach (var e in items) { var tag = e.Tag as string; if (Items.RemoveAll(x => Equals(x.Tag, tag) && x.Modified == e.Modified) > 0) Deleted.Add(tag); }
            return null;
        }
        public string DataPath(FileEntry e) { var t = e == null ? null : e.Tag as string; return OnDisk(t) ? t : null; }
        public long MaxBytes(string driveRoot) { long v; return driveRoot != null && Max.TryGetValue(driveRoot, out v) ? v : -1; }
        // "name", else "name (2)", "name (3)"...
        public static string FreeName(string folder, string name)
        {
            var p = Path.Combine(folder, name); if (!File.Exists(p) && !Directory.Exists(p)) return p;
            var bare = Path.GetFileNameWithoutExtension(name); var ext = Path.GetExtension(name);
            for (int i = 2; i < 10000; i++) { p = Path.Combine(folder, bare + " (" + i + ")" + ext); if (!File.Exists(p) && !Directory.Exists(p)) return p; }
            return Path.Combine(folder, bare + " " + Guid.NewGuid().ToString("N").Substring(0, 6) + ext);
        }
    }
}
