// Hallow Files 1.1 - the Recycle Bin view: a read-only list through the shell's own namespace (shell:RecycleBinFolder ->
// IShellFolder.EnumObjects, names / original location / date deleted / size from each item's property store). Restore is the
// items' own shell verb ("undelete", Explorer's Restore); Empty is SHEmptyRecycleBin after Hallow asks first. Nothing in
// $Recycle.Bin is ever read or written directly. Tests (HALLOW_FILES_TESTDIR) always get a fake bin - the real one is never
// touched by a test.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace HallowFiles
{
    public interface IRecycleBin
    {
        List<FileEntry> List();                                  // Tag = the item's shell parsing name; RelFolder = original location
        string Restore(IList<FileEntry> items, Window owner);    // null = done
        string Empty(Window owner);                              // null = done (the caller has already asked)
    }

    public static class RecycleBin
    {
        public const string Key = "::recycle-bin";               // a tab's "path" for the Recycle Bin view (never a real path)
        static IRecycleBin def;
        public static IRecycleBin Default { get { if (def == null) def = Paths.TestMode || Snap.On ? (IRecycleBin)new FakeRecycleBin() : new ShellRecycleBin(); return def; } set { def = value; } }
        public static bool Is(string path) { return path == Key; }
    }

    public class ShellRecycleBin : IRecycleBin
    {
        [ComImport, Guid("000214F2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumIDList { [PreserveSig] int Next(uint celt, out IntPtr rgelt, out uint fetched); [PreserveSig] int Skip(uint celt); [PreserveSig] int Reset(); [PreserveSig] int Clone(out IEnumIDList e); }
        [DllImport("shell32.dll")] static extern int SHCreateItemWithParent(IntPtr pidlParent, IShellFolder psfParent, IntPtr pidl, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object item);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);
        static readonly Guid IID_IShellItem2 = new Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93");
        static readonly PROPERTYKEY DeletedFrom = new PROPERTYKEY("9B174B33-40FF-11D2-A27E-00C04FC30871", 2), DateDeleted = new PROPERTYKEY("9B174B33-40FF-11D2-A27E-00C04FC30871", 3),
            Size = new PROPERTYKEY("B725F130-47EF-101A-A5F1-02608C9EEBAC", 12);
        const uint SIGDN_PARENTRELATIVEEDITING = 0x80031001, SIGDN_NORMALDISPLAY = 0, SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000, SFGAO_FOLDER = 0x20000000, SFGAO_STREAM = 0x00400000;
        public const string Folder = "::{645FF040-5081-101B-9F08-00AA002F954E}";   // the Recycle Bin's shell folder

        public List<FileEntry> List()
        {
            var r = new List<FileEntry>();
            var bin = Shell.Folder(Folder); if (bin == null) throw new InvalidOperationException("Windows didn't open the Recycle Bin.");
            try
            {
                IntPtr pe; bin.EnumObjects(IntPtr.Zero, 0x20 | 0x40 | 0x80, out pe);   // folders, files, hidden
                if (pe == IntPtr.Zero) return r;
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
                            var it = (IShellItem2)o;
                            try
                            {
                                string name = Name(it, SIGDN_PARENTRELATIVEEDITING) ?? Name(it, SIGDN_NORMALDISPLAY) ?? "?";
                                string parse = Name(it, SIGDN_DESKTOPABSOLUTEPARSING);
                                string from; var k = DeletedFrom; if (it.GetString(ref k, out from) != 0) from = null;
                                long ft; k = DateDeleted; if (it.GetFileTime(ref k, out ft) != 0) ft = 0;
                                ulong size; k = Size; if (it.GetUInt64(ref k, out size) != 0) size = 0;
                                uint attrs = 0; try { it.GetAttributes(SFGAO_FOLDER | SFGAO_STREAM, out attrs); } catch { }
                                bool dir = (attrs & SFGAO_FOLDER) != 0 && (attrs & SFGAO_STREAM) == 0;
                                r.Add(new FileEntry(Folder, name, dir ? Native.AttrDirectory : Native.AttrArchive, (long)size, ft) { Virtual = true, Tag = parse, RelFolder = from ?? "", Created = ft });
                            }
                            finally { Shell.Release(it); }
                        }
                        finally { CoTaskMemFree(child); }
                    }
                }
                finally { Shell.Release(en); }
            }
            finally { Shell.Release(bin); }
            return r;
        }
        static string Name(IShellItem2 it, uint sigdn)
        {
            try { IntPtr p; it.GetDisplayName(sigdn, out p); try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); } }
            catch { return null; }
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
    }

    // tests and --snap: made-up items; records what was asked of it
    public class FakeRecycleBin : IRecycleBin
    {
        public readonly List<FileEntry> Items = new List<FileEntry>();
        public readonly List<string> Restored = new List<string>(); public int Emptied;
        public List<FileEntry> List() { lock (Items) return Items.Select(e => new FileEntry(e.Folder, e.Name, e.Attr, e.Size, e.Modified) { Virtual = true, Tag = e.Tag, RelFolder = e.RelFolder, Created = e.Created, Icon = e.HasIcon ? e.Icon : null }).ToList(); }
        public string Restore(IList<FileEntry> items, Window owner)
        {
            lock (Items) foreach (var e in items) { Restored.Add(e.Tag as string); Items.RemoveAll(x => Equals(x.Tag, e.Tag)); }
            return null;
        }
        public string Empty(Window owner) { lock (Items) { Emptied++; Items.Clear(); } return null; }
    }
}
