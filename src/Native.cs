// Hallow Files - Win32 calls: fast directory listing (FindFirstFileEx basic + large fetch), known folders, free space,
// file-type names and small icons (SHGetFileInfo), Explorer's Properties sheet, popup menus, DPI and a few helpers.
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace HallowFiles
{
    public static class Native
    {
        public const uint AttrReadOnly = 0x1, AttrHidden = 0x2, AttrSystem = 0x4, AttrDirectory = 0x10, AttrArchive = 0x20, AttrNormal = 0x80,
            AttrReparse = 0x400, AttrCompressed = 0x800, AttrOffline = 0x1000, AttrEncrypted = 0x4000, AttrRecallOnOpen = 0x40000,
            AttrPinned = 0x80000, AttrUnpinned = 0x100000, AttrRecallOnDataAccess = 0x400000;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct FindData
        {
            public uint Attributes;
            public uint CreatedLow, CreatedHigh, AccessedLow, AccessedHigh, WrittenLow, WrittenHigh;
            public uint SizeHigh, SizeLow, Reserved0, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string ShortName;
        }
        public const int FindExInfoBasic = 1, FindExSearchNameMatch = 0, FindFirstExLargeFetch = 2;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindFirstFileEx(string name, int infoLevel, out FindData data, int searchOp, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool FindNextFile(IntPtr h, out FindData data);
        [DllImport("kernel32.dll")] public static extern bool FindClose(IntPtr h);
        public static readonly IntPtr Invalid = new IntPtr(-1);

        // "\\?\" for long paths (FindFirstFileEx and friends refuse anything past MAX_PATH without it)
        public static string Long(string path)
        {
            if (path == null || path.Length < 240 || path.StartsWith(@"\\?\")) return path;
            return path.StartsWith(@"\\") ? @"\\?\UNC\" + path.Substring(2) : @"\\?\" + path;
        }

        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
        public static string KnownFolder(Guid id)
        {
            IntPtr p;
            if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out p) != 0) return null;
            try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool GetDiskFreeSpaceEx(string dir, out ulong freeToCaller, out ulong total, out ulong totalFree);

        // ---- SHGetFileInfo: friendly type names ("Text Document") and small icons
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon; public int iIcon; public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }
        public const uint SHGFI_ICON = 0x100, SHGFI_TYPENAME = 0x400, SHGFI_SMALLICON = 0x1, SHGFI_LARGEICON = 0x0, SHGFI_USEFILEATTRIBUTES = 0x10, SHGFI_SYSICONINDEX = 0x4000, SHGFI_ADDOVERLAYS = 0x20;
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO info, uint size, uint flags);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);

        // Explorer's own Properties sheet (Alt+Enter)
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern bool SHObjectProperties(IntPtr hwnd, uint type, string name, string page);
        public const uint SHOP_FILEPATH = 2;

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] public static extern int StrCmpLogicalW(string a, string b);

        // ---- popup menus (the real shell context menu is a Win32 menu)
        [DllImport("user32.dll")] public static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] public static extern bool DestroyMenu(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool InsertMenu(IntPtr h, uint pos, uint flags, UIntPtr id, string text);
        [DllImport("user32.dll")] public static extern int GetMenuItemCount(IntPtr h);
        [DllImport("user32.dll")] public static extern int TrackPopupMenuEx(IntPtr h, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        public const uint MF_BYPOSITION = 0x400, MF_STRING = 0, MF_SEPARATOR = 0x800, MF_POPUP = 0x10, TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x2;

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
        public static bool ShiftDown { get { return GetKeyState(0x10) < 0; } }
        public static bool CtrlDown { get { return GetKeyState(0x11) < 0; } }

        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);

        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] public static extern bool SetThreadPriority(IntPtr h, int p);
        public const int THREAD_MODE_BACKGROUND_BEGIN = 0x10000, THREAD_MODE_BACKGROUND_END = 0x20000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr ShellExecute(IntPtr hwnd, string verb, string file, string args, string dir, int show);

        public static DateTime FromFileTime(long ft) { try { return ft <= 0 ? DateTime.MinValue : DateTime.FromFileTimeUtc(ft).ToLocalTime(); } catch { return DateTime.MinValue; } }
    }
}
