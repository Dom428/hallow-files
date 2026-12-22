// Hallow Files - right-click: the REAL Windows shell context menu (the folder's IShellFolder.GetUIObjectOf(IID_IContextMenu) for
// items, CreateViewObject for the folder background), so "Open with", "Send to", 7-Zip, Git, antivirus scans and every other shell
// extension are there, with Hallow's own items on top (Copy path, Open in Terminal, Open in Hallow Find, Calculate folder size...).
// Submenus that draw themselves ("Open with", "Send to", "New") get their WM_INITMENUPOPUP / WM_DRAWITEM / WM_MEASUREITEM /
// WM_MENUCHAR through IContextMenu2 / IContextMenu3. "rename" is done in the list itself (like Explorer); everything else is
// invoked through the shell. 1.11: Hallow's own short menu (Files111.cs) comes first, like Windows 11's; its "Show more options" (and Shift+right-click, Shift+F10) opens this full menu.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace HallowFiles
{
    public class MenuAction
    {
        public string Label; public Action Run; public bool Separator;
        public List<MenuAction> Children; public bool Checked;   // 1.2: a submenu (Tags), check marks
        public string Icon, Keys, Id; public bool Top;          // 1.11: the compact menu (an icon, the shortcut, a name for tests, the icon row at the top)
        public MenuAction(string label, Action run) { Label = label; Run = run; }
        public static MenuAction Sep() { return new MenuAction(null, null) { Separator = true }; }
    }

    public static class ShellMenu
    {
        const uint First = 1, Last = 0x6FFF, HallowBase = 0x7000;
        const uint CMF_NORMAL = 0, CMF_EXPLORE = 0x4, CMF_CANRENAME = 0x10, CMF_EXTENDEDVERBS = 0x100;
        const uint CMIC_MASK_UNICODE = 0x4000, CMIC_MASK_PTINVOKE = 0x20000000, CMIC_MASK_SHIFT_DOWN = 0x10000000, CMIC_MASK_CONTROL_DOWN = 0x40000000, CMIC_MASK_ASYNCOK = 0x100000;
        const int WM_INITMENUPOPUP = 0x117, WM_DRAWITEM = 0x2B, WM_MEASUREITEM = 0x2C, WM_MENUCHAR = 0x120;
        static IContextMenu2 cm2; static IContextMenu3 cm3;
        public static Native.POINT? NextAt;   // 1.11: where the next full menu opens (the compact menu's spot), once

        // builds the shell's menu: items (all in one folder) or, with no items, the folder's background menu
        static IContextMenu Build(IntPtr hwnd, string folder, IList<string> items, out Shell.Pidls pidls, out IShellFolder bg)
        {
            pidls = null; bg = null; IntPtr ppv; var g = Shell.IID_IContextMenu;
            try
            {
                if (items != null && items.Count > 0)
                {
                    pidls = Shell.Pidls.Of(items); if (pidls == null) return null;
                    pidls.Parent.GetUIObjectOf(hwnd, (uint)pidls.Children.Length, pidls.Children, ref g, IntPtr.Zero, out ppv);
                }
                else
                {
                    bg = Shell.Folder(folder); if (bg == null) return null;
                    bg.CreateViewObject(hwnd, ref g, out ppv);
                }
                var o = Marshal.GetObjectForIUnknown(ppv); Marshal.Release(ppv);
                return o as IContextMenu;
            }
            catch { return null; }
        }

        // tests: builds the menu for items and returns how many entries it has (no verb is ever invoked)
        public static int CountItems(string folder, IList<string> items)
        {
            Shell.Pidls p; IShellFolder bg;
            var cm = Build(IntPtr.Zero, folder, items, out p, out bg); if (cm == null) { if (p != null) p.Dispose(); return -1; }
            var h = Native.CreatePopupMenu();
            try { cm.QueryContextMenu(h, 0, First, Last, CMF_EXPLORE); return Native.GetMenuItemCount(h); }
            finally { Native.DestroyMenu(h); Shell.Release(cm); Shell.Release(bg); if (p != null) p.Dispose(); }
        }

        // shows the menu at the mouse; onVerb gets first say on a shell verb ("rename", "delete"...) - true = handled
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMenuString(IntPtr h, uint item, StringBuilder s, int max, uint flags);
        [DllImport("user32.dll")] static extern int GetMenuItemID(IntPtr h, int pos);
        // the shell's own top-level entries whose text matches (the cloud provider's "Always keep on this device" / "Free up space")
        public static List<KeyValuePair<uint, string>> FindEntries(IntPtr h, Func<string, bool> match)
        {
            var r = new List<KeyValuePair<uint, string>>(); int n = Native.GetMenuItemCount(h);
            for (int i = 0; i < n; i++)
            {
                int id = GetMenuItemID(h, i); if (id <= 0) continue;
                var sb = new StringBuilder(256); if (GetMenuString(h, (uint)i, sb, sb.Capacity, Native.MF_BYPOSITION) <= 0) continue;
                if (match(sb.ToString())) r.Add(new KeyValuePair<uint, string>((uint)id, sb.ToString()));
            }
            return r;
        }
        public static void Show(Window owner, string folder, IList<string> items, List<MenuAction> extra, Func<string, bool> onVerb) { Show(owner, folder, items, extra, onVerb, null); }
        // promote: shell entries (by their text) that also go at the very top, ahead of Hallow's own items
        public static void Show(Window owner, string folder, IList<string> items, List<MenuAction> extra, Func<string, bool> onVerb, Func<string, bool> promote)
        {
            var hwnd = new WindowInteropHelper(owner).Handle;
            Shell.Pidls p = null; IShellFolder bg = null; IContextMenu cm = null; var h = Native.CreatePopupMenu();
            var src = HwndSource.FromHwnd(hwnd); HwndSourceHook hook = Hook;
            try
            {
                cm = Build(hwnd, folder, items, out p, out bg);
                if (cm != null)
                {
                    cm2 = cm as IContextMenu2; cm3 = cm as IContextMenu3;
                    cm.QueryContextMenu(h, 0, First, Last, CMF_EXPLORE | CMF_CANRENAME | (Native.ShiftDown ? CMF_EXTENDEDVERBS : 0));
                }
                // Hallow's items on top (after any promoted shell entries)
                uint pos = 0;
                if (cm != null && promote != null)
                {
                    var found = FindEntries(h, promote);
                    foreach (var kv in found) Native.InsertMenu(h, pos++, Native.MF_BYPOSITION | Native.MF_STRING, new UIntPtr(kv.Key), kv.Value);
                    if (found.Count > 0 && extra.Count > 0) Native.InsertMenu(h, pos++, Native.MF_BYPOSITION | Native.MF_SEPARATOR, UIntPtr.Zero, null);
                }
                var flat = new List<MenuAction>();   // command id - HallowBase -> the item (submenu entries too)
                for (int i = 0; i < extra.Count; i++)
                {
                    var a = extra[i];
                    if (a.Separator) { Native.InsertMenu(h, pos++, Native.MF_BYPOSITION | Native.MF_SEPARATOR, UIntPtr.Zero, null); continue; }
                    if (a.Children != null)
                    {
                        var sub = Native.CreatePopupMenu(); uint sp = 0;
                        foreach (var ch in a.Children)
                        {
                            if (ch.Separator) { Native.InsertMenu(sub, sp++, Native.MF_BYPOSITION | Native.MF_SEPARATOR, UIntPtr.Zero, null); continue; }
                            Native.InsertMenu(sub, sp++, Native.MF_BYPOSITION | Native.MF_STRING | (ch.Checked ? 0x8u /* MF_CHECKED */ : 0u) | (ch.Run == null ? 0x1u : 0u), new UIntPtr(HallowBase + (uint)flat.Count), ch.Label);
                            flat.Add(ch);
                        }
                        Native.InsertMenu(h, pos++, Native.MF_BYPOSITION | Native.MF_STRING | 0x10 /* MF_POPUP */, new UIntPtr((ulong)sub.ToInt64()), a.Label);
                        continue;
                    }
                    Native.InsertMenu(h, pos++, Native.MF_BYPOSITION | Native.MF_STRING | (a.Checked ? 0x8u : 0u) | (a.Run == null ? 0x1u /* MF_GRAYED */ : 0u), new UIntPtr(HallowBase + (uint)flat.Count), a.Label);
                    flat.Add(a);
                }
                if (cm != null && extra.Count > 0 && Native.GetMenuItemCount(h) > pos) Native.InsertMenu(h, pos, Native.MF_BYPOSITION | Native.MF_SEPARATOR, UIntPtr.Zero, null);
                Native.POINT pt; if (NextAt.HasValue) { pt = NextAt.Value; NextAt = null; } else Native.GetCursorPos(out pt);   // 1.11: "Show more options" opens where the short menu was
                if (src != null) src.AddHook(hook);
                int cmd;
                try { cmd = Native.TrackPopupMenuEx(h, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON, pt.X, pt.Y, hwnd, IntPtr.Zero); }
                finally { if (src != null) src.RemoveHook(hook); }
                if (cmd <= 0) return;
                if (cmd >= HallowBase) { int k = cmd - (int)HallowBase; if (k < flat.Count && flat[k].Run != null) flat[k].Run(); return; }
                if (cm == null) return;
                var verb = Verb(cm, (uint)cmd - First);
                if (verb != null && onVerb != null && onVerb(verb.ToLowerInvariant())) return;
                Invoke(cm, hwnd, folder, new IntPtr(cmd - (int)First), IntPtr.Zero, pt);
            }
            catch (Exception e) { if (onVerb != null) onVerb("error:" + e.Message); }
            finally { cm2 = null; cm3 = null; Native.DestroyMenu(h); Shell.Release(cm); Shell.Release(bg); if (p != null) p.Dispose(); }
        }

        // runs one verb by name ("paste", "properties", "openas") on items or the folder background, without showing the menu
        public static bool InvokeVerb(Window owner, string folder, IList<string> items, string verb)
        {
            var hwnd = owner == null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;
            Shell.Pidls p = null; IShellFolder bg = null; IContextMenu cm = null; var h = Native.CreatePopupMenu();
            IntPtr a = Marshal.StringToHGlobalAnsi(verb), w = Marshal.StringToHGlobalUni(verb);
            try
            {
                cm = Build(hwnd, folder, items, out p, out bg); if (cm == null) return false;
                cm.QueryContextMenu(h, 0, First, Last, CMF_NORMAL);
                Native.POINT pt; Native.GetCursorPos(out pt);
                return Invoke(cm, hwnd, folder, a, w, pt) == 0;
            }
            catch { return false; }
            finally { Marshal.FreeHGlobal(a); Marshal.FreeHGlobal(w); Native.DestroyMenu(h); Shell.Release(cm); Shell.Release(bg); if (p != null) p.Dispose(); }
        }

        static int Invoke(IContextMenu cm, IntPtr hwnd, string folder, IntPtr verbA, IntPtr verbW, Native.POINT pt)
        {
            var ci = new CMINVOKECOMMANDINFOEX();
            ci.cbSize = Marshal.SizeOf(typeof(CMINVOKECOMMANDINFOEX));
            ci.fMask = CMIC_MASK_UNICODE | CMIC_MASK_PTINVOKE | (Native.CtrlDown ? CMIC_MASK_CONTROL_DOWN : 0) | (Native.ShiftDown ? CMIC_MASK_SHIFT_DOWN : 0);
            ci.hwnd = hwnd; ci.lpVerb = verbA; ci.lpVerbW = verbW == IntPtr.Zero ? verbA : verbW; ci.nShow = 1; ci.ptInvoke = pt;
            ci.lpDirectoryW = folder; ci.lpDirectory = null;
            return cm.InvokeCommand(ref ci);
        }

        static string Verb(IContextMenu cm, uint id)
        {
            try { var sb = new StringBuilder(256); return cm.GetCommandString(new UIntPtr(id), 4 /* GCS_VERBW */, IntPtr.Zero, sb, sb.Capacity) == 0 ? sb.ToString() : null; }
            catch { return null; }
        }

        static IntPtr Hook(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg != WM_INITMENUPOPUP && msg != WM_DRAWITEM && msg != WM_MEASUREITEM && msg != WM_MENUCHAR) return IntPtr.Zero;
            try
            {
                if (cm3 != null) { IntPtr r; if (cm3.HandleMenuMsg2((uint)msg, wp, lp, out r) == 0) { handled = true; return r; } }
                else if (cm2 != null && msg != WM_MENUCHAR) { if (cm2.HandleMenuMsg((uint)msg, wp, lp) == 0) { handled = true; return IntPtr.Zero; } }
            }
            catch { }
            return IntPtr.Zero;
        }
    }
}
