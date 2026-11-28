// Hallow Files - the Windows shell's COM interfaces: IShellItem(2), IShellItemImageFactory (icons and thumbnails),
// IFileOperation (+ its progress sink), IShellFolder / IContextMenu(2/3) (the real right-click menu), PIDL helpers.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowFiles
{
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; public SIZE(int x, int y) { cx = x; cy = y; } }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] public struct PROPERTYKEY { public Guid fmtid; public uint pid; public PROPERTYKEY(string g, uint p) { fmtid = new Guid(g); pid = p; } }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdn, out IntPtr name);
        void GetAttributes(uint mask, out uint attrs);
        void Compare(IShellItem psi, uint hint, out int order);
    }

    [ComImport, Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem2
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdn, out IntPtr name);
        void GetAttributes(uint mask, out uint attrs);
        void Compare(IShellItem psi, uint hint, out int order);
        [PreserveSig] int GetPropertyStore(int flags, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetPropertyStoreWithCreateObject(int flags, IntPtr punk, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetPropertyStoreForKeys(IntPtr keys, uint count, int flags, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetPropertyDescriptionList(ref PROPERTYKEY key, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int Update(IntPtr pbc);
        [PreserveSig] int GetProperty(ref PROPERTYKEY key, IntPtr pv);
        [PreserveSig] int GetCLSID(ref PROPERTYKEY key, out Guid clsid);
        [PreserveSig] int GetFileTime(ref PROPERTYKEY key, out long ft);
        [PreserveSig] int GetInt32(ref PROPERTYKEY key, out int v);
        [PreserveSig] int GetString(ref PROPERTYKEY key, [MarshalAs(UnmanagedType.LPWStr)] out string v);
        [PreserveSig] int GetUInt32(ref PROPERTYKEY key, out uint v);
        [PreserveSig] int GetUInt64(ref PROPERTYKEY key, out ulong v);
        [PreserveSig] int GetBool(ref PROPERTYKEY key, out int v);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbitmap); }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IFileOperation
    {
        uint Advise(IFileOperationProgressSink sink);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string msg);
        void SetProgressDialog(IntPtr dlg);
        void SetProperties(IntPtr props);
        void SetOwnerWindow(IntPtr hwnd);
        void ApplyPropertiesToItem(IShellItem item);
        void ApplyPropertiesToItems(IntPtr items);
        void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink sink);
        void RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        void MoveItem(IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink sink);
        void MoveItems(IntPtr items, IShellItem dest);
        void CopyItem(IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string copyName, IFileOperationProgressSink sink);
        void CopyItems(IntPtr items, IShellItem dest);
        void DeleteItem(IShellItem item, IFileOperationProgressSink sink);
        void DeleteItems(IntPtr items);
        void NewItem(IShellItem destFolder, uint attrs, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IFileOperationProgressSink sink);
        [PreserveSig] int PerformOperations();
        [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
    }

    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int hr);
        [PreserveSig] int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        [PreserveSig] int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, int hr, IShellItem created);
        [PreserveSig] int PreMoveItem(uint flags, IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        [PreserveSig] int PostMoveItem(uint flags, IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName, int hr, IShellItem created);
        [PreserveSig] int PreCopyItem(uint flags, IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        [PreserveSig] int PostCopyItem(uint flags, IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName, int hr, IShellItem created);
        [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
        [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int hr, IShellItem created);
        [PreserveSig] int PreNewItem(uint flags, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        [PreserveSig] int PostNewItem(uint flags, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName, [MarshalAs(UnmanagedType.LPWStr)] string template, uint attrs, int hr, IShellItem created);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellFolder
    {
        void ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string name, out uint eaten, out IntPtr pidl, ref uint attrs);
        void EnumObjects(IntPtr hwnd, int flags, out IntPtr ppenum);
        void BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        void BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        void CreateViewObject(IntPtr hwnd, ref Guid riid, out IntPtr ppv);
        void GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref uint inOut);
        void GetUIObjectOf(IntPtr hwnd, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref Guid riid, IntPtr reserved, out IntPtr ppv);
        void GetDisplayNameOf(IntPtr pidl, uint flags, IntPtr strret);
        void SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string name, uint flags, out IntPtr pidlOut);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct CMINVOKECOMMANDINFOEX
    {
        public int cbSize; public uint fMask; public IntPtr hwnd; public IntPtr lpVerb;
        [MarshalAs(UnmanagedType.LPStr)] public string lpParameters;
        [MarshalAs(UnmanagedType.LPStr)] public string lpDirectory;
        public int nShow; public uint dwHotKey; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.LPStr)] public string lpTitle;
        public IntPtr lpVerbW;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpParametersW;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpDirectoryW;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpTitleW;
        public Native.POINT ptInvoke;
    }

    [ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr id, uint type, IntPtr reserved, StringBuilder name, int cch);
    }
    [ComImport, Guid("000214f4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr id, uint type, IntPtr reserved, StringBuilder name, int cch);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr wp, IntPtr lp);
    }
    [ComImport, Guid("bcfce0a0-ec17-11d0-8d10-00a0c90f2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr id, uint type, IntPtr reserved, StringBuilder name, int cch);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr wp, IntPtr lp);
        [PreserveSig] int HandleMenuMsg2(uint msg, IntPtr wp, IntPtr lp, out IntPtr result);
    }

    public static class Shell
    {
        public static readonly Guid IID_IShellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
        public static readonly Guid IID_IShellFolder = new Guid("000214E6-0000-0000-C000-000000000046");
        public static readonly Guid IID_IContextMenu = new Guid("000214e4-0000-0000-c000-000000000046");
        public static readonly Guid IID_IDataObject = new Guid("0000010e-0000-0000-C000-000000000046");
        public static readonly Guid CLSID_FileOperation = new Guid("3ad05575-8857-4850-9277-11b85bdb8e09");
        public const uint SIGDN_FILESYSPATH = 0x80058000, SIGDN_NORMALDISPLAY = 0;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHParseDisplayName(string name, IntPtr pbc, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);
        [DllImport("shell32.dll")] public static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IntPtr ppv, out IntPtr pidlLast);
        [DllImport("shell32.dll")] public static extern void ILFree(IntPtr pidl);
        [DllImport("shell32.dll")] public static extern IntPtr ILFindLastID(IntPtr pidl);

        // null when the path doesn't exist (or isn't a shell item)
        public static IShellItem Item(string path)
        {
            IShellItem it; var g = IID_IShellItem;
            return SHCreateItemFromParsingName(path, IntPtr.Zero, ref g, out it) == 0 ? it : null;
        }
        public static string PathOf(IShellItem it)
        {
            if (it == null) return null;
            try { IntPtr p; it.GetDisplayName(SIGDN_FILESYSPATH, out p); try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); } }
            catch { return null; }
        }
        public static void Release(object o) { if (o != null && Marshal.IsComObject(o)) try { Marshal.ReleaseComObject(o); } catch { } }

        // ---- icons and thumbnails (IShellItemImageFactory), any thread with COM (the workers are STA)
        public const int SIIGBF_RESIZETOFIT = 0, SIIGBF_BIGGERSIZEOK = 1, SIIGBF_MEMORYONLY = 2, SIIGBF_ICONONLY = 4, SIIGBF_THUMBNAILONLY = 8, SIIGBF_INCACHEONLY = 0x10;
        // a thumbnail when the file has one, else its big icon
        public static BitmapSource Image(string path, int px, int flags)
        {
            var it = Item(path); if (it == null) return null;
            try
            {
                var f = it as IShellItemImageFactory; if (f == null) return null;
                IntPtr hb; bool icon = false;
                if (f.GetImage(new SIZE(px, px), (flags & ~SIIGBF_ICONONLY) | SIIGBF_THUMBNAILONLY, out hb) != 0 || hb == IntPtr.Zero)
                {
                    icon = true;
                    if (f.GetImage(new SIZE(px, px), (flags & ~SIIGBF_THUMBNAILONLY) | SIIGBF_ICONONLY, out hb) != 0 || hb == IntPtr.Zero) return null;
                }
                try { return FromHBitmap(hb, icon); } finally { Native.DeleteObject(hb); }
            }
            catch { return null; }
            finally { Release(it); }
        }

        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount; public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant; }
        [StructLayout(LayoutKind.Sequential)] struct DIBSECTION { public BITMAP dsBm; public BITMAPINFOHEADER dsBmih; public uint f0, f1, f2; public IntPtr dshSection; public uint dsOffset; }
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, ref DIBSECTION ds);

        // 32-bit DIB sections keep their alpha (Imaging.CreateBitmapSourceFromHBitmap would drop it). The image factory hands out
        // thumbnails top-down but icons bottom-up, both with a positive height in the header (seen in the tests' real renders),
        // so the caller says which it asked for.
        public static BitmapSource FromHBitmap(IntPtr hb) { return FromHBitmap(hb, false); }
        public static BitmapSource FromHBitmap(IntPtr hb, bool bottomUp)
        {
            var ds = new DIBSECTION();
            if (GetObject(hb, Marshal.SizeOf(typeof(DIBSECTION)), ref ds) != 0 && ds.dsBm.bmBitsPixel == 32 && ds.dsBm.bmBits != IntPtr.Zero)
            {
                int w = ds.dsBm.bmWidth, h = ds.dsBm.bmHeight, stride = ds.dsBm.bmWidthBytes;
                var buf = new byte[stride * h]; Marshal.Copy(ds.dsBm.bmBits, buf, 0, buf.Length);
                if (bottomUp && ds.dsBmih.biHeight > 0)
                {
                    var row = new byte[stride];
                    for (int y = 0; y < h / 2; y++)
                    {
                        Buffer.BlockCopy(buf, y * stride, row, 0, stride);
                        Buffer.BlockCopy(buf, (h - 1 - y) * stride, buf, y * stride, stride);
                        Buffer.BlockCopy(row, 0, buf, (h - 1 - y) * stride, stride);
                    }
                }
                bool alpha = false; for (int i = 3; i < buf.Length; i += 4) if (buf[i] != 0) { alpha = true; break; }
                var b = BitmapSource.Create(w, h, 96, 96, alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, buf, stride); b.Freeze(); return b;
            }
            var s = Imaging.CreateBitmapSourceFromHBitmap(hb, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s.Freeze(); return s;
        }

        // ---- properties for the preview pane (IShellItem2 - read only)
        public static readonly PROPERTYKEY PK_Duration = new PROPERTYKEY("64440490-4C8B-11D1-8B70-080036B11A03", 3);    // System.Media.Duration (100 ns)
        public static readonly PROPERTYKEY PK_ImageDims = new PROPERTYKEY("6444048F-4C8B-11D1-8B70-080036B11A03", 13);  // System.Image.Dimensions
        public static readonly PROPERTYKEY PK_FrameWidth = new PROPERTYKEY("64440491-4C8B-11D1-8B70-080036B11A03", 3);  // System.Video.FrameWidth
        public static readonly PROPERTYKEY PK_FrameHeight = new PROPERTYKEY("64440491-4C8B-11D1-8B70-080036B11A03", 4); // System.Video.FrameHeight
        public static readonly PROPERTYKEY PK_Artist = new PROPERTYKEY("56A3372E-CE9C-11D2-9F0E-006097C686F6", 2);     // System.Music.Artist (vector) - read as string
        public static readonly PROPERTYKEY PK_Title = new PROPERTYKEY("F29F85E0-4FF9-1068-AB91-08002B27B3D9", 2);      // System.Title
        public static readonly PROPERTYKEY PK_BitRate = new PROPERTYKEY("64440490-4C8B-11D1-8B70-080036B11A03", 4);    // System.Audio.EncodingBitrate
        public static readonly PROPERTYKEY PK_Pages = new PROPERTYKEY("F29F85E0-4FF9-1068-AB91-08002B27B3D9", 14);     // System.Document.PageCount
        public static List<KeyValuePair<string, string>> MediaInfo(string path)
        {
            var r = new List<KeyValuePair<string, string>>();
            var it = Item(path) as IShellItem2; if (it == null) return r;
            try
            {
                string s; ulong u; uint a, b; var k = PK_Title;
                if (it.GetString(ref k, out s) == 0 && !string.IsNullOrWhiteSpace(s)) r.Add(new KeyValuePair<string, string>("Title", s));
                k = PK_Artist; if (it.GetString(ref k, out s) == 0 && !string.IsNullOrWhiteSpace(s)) r.Add(new KeyValuePair<string, string>("Artist", s));
                k = PK_Duration; if (it.GetUInt64(ref k, out u) == 0 && u > 0) { var t = TimeSpan.FromTicks((long)u); r.Add(new KeyValuePair<string, string>("Length", t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss"))); }
                k = PK_ImageDims; if (it.GetString(ref k, out s) == 0 && !string.IsNullOrWhiteSpace(s)) r.Add(new KeyValuePair<string, string>("Dimensions", s.Replace("‪", "").Replace("‬", "")));
                else
                {
                    k = PK_FrameWidth; var k2 = PK_FrameHeight;
                    if (it.GetUInt32(ref k, out a) == 0 && it.GetUInt32(ref k2, out b) == 0 && a > 0) r.Add(new KeyValuePair<string, string>("Frame", a + " x " + b));
                }
                k = PK_BitRate; if (it.GetUInt32(ref k, out a) == 0 && a > 0) r.Add(new KeyValuePair<string, string>("Bit rate", (a / 1000) + " kbps"));
                k = PK_Pages; int n; if (it.GetInt32(ref k, out n) == 0 && n > 0) r.Add(new KeyValuePair<string, string>("Pages", n.ToString()));
            }
            catch { }
            finally { Release(it); }
            return r;
        }

        // ---- PIDLs: the items of one folder as (parent IShellFolder, child ids) for GetUIObjectOf (menus, data objects)
        public sealed class Pidls : IDisposable
        {
            public IShellFolder Parent; public IntPtr[] Children; readonly List<IntPtr> full = new List<IntPtr>();
            public static Pidls Of(IList<string> paths)
            {
                var p = new Pidls();
                try
                {
                    var kids = new List<IntPtr>();
                    foreach (var path in paths)
                    {
                        IntPtr pidl; uint o;
                        if (SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out o) != 0 || pidl == IntPtr.Zero) continue;
                        p.full.Add(pidl);
                        if (p.Parent == null)
                        {
                            IntPtr ppv, last; var g = IID_IShellFolder;
                            if (SHBindToParent(pidl, ref g, out ppv, out last) != 0) continue;
                            p.Parent = (IShellFolder)Marshal.GetObjectForIUnknown(ppv); Marshal.Release(ppv);
                        }
                        kids.Add(ILFindLastID(pidl));
                    }
                    p.Children = kids.ToArray();
                    if (p.Parent == null || p.Children.Length == 0) { p.Dispose(); return null; }
                    return p;
                }
                catch { p.Dispose(); return null; }
            }
            public void Dispose()
            {
                foreach (var x in full) ILFree(x); full.Clear();
                Release(Parent); Parent = null;
            }
        }
        // a folder's own IShellFolder (for its background menu)
        public static IShellFolder Folder(string path)
        {
            IntPtr pidl; uint o;
            if (SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out o) != 0) return null;
            try
            {
                IntPtr ppv, last; var g = IID_IShellFolder;
                if (SHBindToParent(pidl, ref g, out ppv, out last) != 0) return null;
                var parent = (IShellFolder)Marshal.GetObjectForIUnknown(ppv); Marshal.Release(ppv);
                try { IntPtr f; parent.BindToObject(last, IntPtr.Zero, ref g, out f); var sf = (IShellFolder)Marshal.GetObjectForIUnknown(f); Marshal.Release(f); return sf; }
                catch { return null; }
                finally { Release(parent); }
            }
            catch { return null; }
            finally { ILFree(pidl); }
        }

        // the shell's data object for some items (drag and drop out to Explorer and other apps): CF_HDROP, Shell IDList Array, ...
        public static System.Runtime.InteropServices.ComTypes.IDataObject DataObject(IList<string> paths, IntPtr hwnd)
        {
            using (var p = Pidls.Of(paths))
            {
                if (p == null) return null;
                try
                {
                    IntPtr ppv; var g = IID_IDataObject;
                    p.Parent.GetUIObjectOf(hwnd, (uint)p.Children.Length, p.Children, ref g, IntPtr.Zero, out ppv);
                    var o = Marshal.GetObjectForIUnknown(ppv); Marshal.Release(ppv);
                    return o as System.Runtime.InteropServices.ComTypes.IDataObject;
                }
                catch { return null; }
            }
        }
    }
}
