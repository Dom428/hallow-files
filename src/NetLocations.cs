// Hallow Files 1.7 - network locations you add to the sidebar: a shared folder on another PC or a NAS (\\server\share\...) or a
// mapped drive (Z:). Hallow keeps only the path and a name in settings.json - never a user name or password. When a share needs
// signing in, "Connect" hands it to Windows (WNetAddConnection2 with CONNECT_INTERACTIVE | CONNECT_PROMPT): Windows shows its own
// credential prompt and remembers the password only if you tick its own box (Credential Manager). "Map network drive" opens
// Windows' own Map Network Drive window (WNetConnectionDialog). Nothing on the network is scanned or browsed for; a location is
// only looked at when you open it (and once after adding, on a worker thread, to say whether it answers).
// FTP / SFTP are not offered: SFTP needs an SSH library (a new dependency); .NET's FtpWebRequest is plain-text FTP (passwords sent
// unencrypted), deprecated by Microsoft, and would mean Hallow storing passwords itself. Windows' own "Add a network location"
// wizard can still make FTP shortcuts - they open in Explorer.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowFiles
{
    public static class NetLocations
    {
        static readonly Regex Unc = new Regex(@"^\\\\(?<server>[^\\/:*?""<>|@\s]+)\\(?<share>[^\\/:*?""<>|]+)(?<rest>(\\[^\\/:*?""<>|]+)*)\\?$");
        static readonly Regex Drive = new Regex(@"^[A-Za-z]:\\?$");
        public static Func<string, bool> IsNetworkDrive = d => { try { return new DriveInfo(d.Substring(0, 1)).DriveType == DriveType.Network; } catch { return false; } };   // tests set it

        // what you typed -> a path: quotes and spaces trimmed, "/" -> "\", smb://server/share -> \\server\share, "Z:" -> "Z:\"
        public static string Normalize(string input)
        {
            var s = (input ?? "").Trim().Trim('"').Trim();
            if (s.StartsWith("smb://", StringComparison.OrdinalIgnoreCase)) s = "\\\\" + s.Substring(6);
            if (s.StartsWith("//")) s = "\\\\" + s.Substring(2);
            if (s.StartsWith("\\\\")) s = "\\\\" + s.Substring(2).Replace('/', '\\').TrimEnd('\\');
            if (Drive.IsMatch(s)) s = char.ToUpperInvariant(s[0]) + ":\\";
            return s;
        }
        // null = fine; else why not, in words (live: also ask Windows whether a drive letter is a network drive)
        public static string Check(string input) { return Check(input, true); }
        public static string Check(string input, bool live)
        {
            var raw = (input ?? "").Trim();
            if (raw.Length == 0) return "Type a shared folder, like \\\\server\\share, or a mapped drive like Z:.";
            var low = raw.ToLowerInvariant();
            if (low.StartsWith("ftp://") || low.StartsWith("ftps://") || low.StartsWith("sftp://") || low.StartsWith("ssh://"))
                return "FTP and SFTP aren't supported - Hallow Files opens Windows shares (SMB) and mapped drives. Windows' own \"Add a network location\" can make an FTP shortcut that opens in Explorer.";
            if (low.StartsWith("http://") || low.StartsWith("https://") || low.StartsWith("webdav")) return "Web addresses (WebDAV) aren't supported - map them as a drive in Windows first, then add the drive.";
            var s = Normalize(raw);
            if (s.StartsWith(@"\\?\") || s.StartsWith(@"\\.\")) return "That's a device path, not a network share.";
            if (Drive.IsMatch(s)) return !live || IsNetworkDrive(s) ? null : s.Substring(0, 2) + " isn't a network drive here - add shares as \\\\server\\share, or map one first.";
            if (!s.StartsWith("\\\\")) return "Network folders start with two backslashes: \\\\server\\share.";
            var host = s.Substring(2).Split('\\')[0];
            if (host.Contains("@")) return "Leave the user name out - Windows asks for it when it connects.";
            if (s.Substring(2).IndexOf('\\') < 0) return "Add the share name too: \\\\" + host + "\\share (Hallow Files doesn't browse the network for shares).";
            if (s.Length > 240) return "That path is too long.";
            if (!Unc.IsMatch(s)) return "That isn't a valid network path - use \\\\server\\share\\folder (no * ? \" < > | or :).";
            return null;
        }
        // "share on server" (or the deepest folder's name), "Z:" for a drive
        public static string DefaultName(string path)
        {
            var s = Normalize(path);
            if (Drive.IsMatch(s)) return s.Substring(0, 2);
            var parts = s.TrimStart('\\').Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3) return parts[parts.Length - 1] + " on " + parts[0];
            if (parts.Length == 2) return parts[1] + " on " + parts[0];
            return s;
        }

        // is it there? on a worker thread, given up after `ms` (null = no answer in time). Never called by tests or --snap.
        public static void Reachable(string path, int ms, Action<bool?> done)
        {
            bool? result = null; var gate = new object(); bool reported = false;
            Action<bool?> report = v => { lock (gate) { if (reported) return; reported = true; } done(v); };
            var t = new Thread(() => { bool ok; try { ok = Directory.Exists(path); } catch { ok = false; } result = ok; report(ok); }) { IsBackground = true, Name = "net check" };
            t.Start();
            new Thread(() => { Thread.Sleep(ms); report(result); }) { IsBackground = true, Name = "net check timeout" }.Start();
        }

        // ---- Windows' own dialogs (mpr.dll); never in test mode or --snap
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        class NETRESOURCE { public int dwScope, dwType = 1 /* RESOURCETYPE_DISK */, dwDisplayType, dwUsage; public string lpLocalName, lpRemoteName, lpComment, lpProvider; }
        [DllImport("mpr.dll", CharSet = CharSet.Unicode)] static extern int WNetAddConnection3(IntPtr hwnd, NETRESOURCE nr, string password, string user, int flags);
        [DllImport("mpr.dll")] static extern int WNetConnectionDialog(IntPtr hwnd, int type);
        const int CONNECT_INTERACTIVE = 0x08, CONNECT_PROMPT = 0x10;
        // asks Windows to connect to the share; Windows shows its own sign-in prompt if it needs one. null = connected, "" = you cancelled
        public static string Connect(IntPtr hwnd, string path)
        {
            if (Paths.TestMode || Snap.On) return "Not in test mode.";
            var s = Normalize(path); if (Drive.IsMatch(s)) return Directory.Exists(s) ? null : "Windows couldn't reach " + s.Substring(0, 2) + " - reconnect it in Explorer.";
            var parts = s.TrimStart('\\').Split('\\'); var share = "\\\\" + parts[0] + "\\" + parts[1];
            int r = WNetAddConnection3(hwnd, new NETRESOURCE { lpRemoteName = share }, null, null, CONNECT_INTERACTIVE | CONNECT_PROMPT);
            if (r == 0 || r == 85 /* ERROR_ALREADY_ASSIGNED */ || r == 1219 /* already connected with other credentials */) return null;
            if (r == 1223) return "";   // ERROR_CANCELLED
            return "Windows couldn't connect to " + share + " (error " + r + ").";
        }
        // Windows' Map Network Drive window; true = a drive was mapped
        public static bool MapDriveDialog(IntPtr hwnd)
        {
            if (Paths.TestMode || Snap.On) return false;
            try { return WNetConnectionDialog(hwnd, 1) == 0; } catch { return false; }
        }
    }

    // "Add a network location": the path, a name for the sidebar, Add (the one accent) / Cancel, and Windows' Map Network Drive
    public class NetPlaceDialog : Window
    {
        readonly Controller c;
        public readonly TextBox PathBox = new TextBox(), NameBox = new TextBox();
        readonly TextBlock note = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 8, 0, 0) };
        public string Error, Added;
        public NetPlaceDialog(Controller controller, Window owner)
        {
            c = controller;
            Title = "Add a network location - Hallow Files"; Width = 540; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            if (owner != null && owner.IsLoaded) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var sp = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var ic = Icons.Make("network-wired", 18, Ui.Res("Muted")); ic.Margin = new Thickness(0, 2, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); head.Children.Add(ic);
            head.Children.Add(Ui.Heading("Add a network location"));
            sp.Children.Add(head);
            sp.Children.Add(Ui.Small("A shared folder on another PC or a NAS, or a mapped drive. Hallow Files keeps only the path and the name - if the share needs a password, Windows asks for it and remembers it only if you tick its box."));
            var l1 = Ui.Label("Shared folder"); l1.Margin = new Thickness(0, 16, 0, 6); sp.Children.Add(l1);
            PathBox.Style = Ui.St("Field"); PathBox.Height = 32; PathBox.ToolTip = "\\\\server\\share, \\\\office-pc\\photos\\2026 or Z:"; sp.Children.Add(PathBox);
            sp.Children.Add(new TextBlock { Text = "Like \\\\nas\\photos  or  \\\\office-pc\\share\\folder  or  Z:", Foreground = Ui.Res("Muted"), FontSize = 11.5, Margin = new Thickness(2, 4, 0, 0) });
            var l2 = Ui.Label("Name in the sidebar (optional)"); l2.Margin = new Thickness(0, 14, 0, 6); sp.Children.Add(l2);
            NameBox.Style = Ui.St("Field"); NameBox.Height = 32; sp.Children.Add(NameBox);
            note.Visibility = Visibility.Collapsed; sp.Children.Add(note);
            PathBox.TextChanged += (s, e) => { if (note.Visibility == Visibility.Visible) Validate(false); };
            var foot = new DockPanel { Margin = new Thickness(0, 18, 0, 0) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(btns, Dock.Right);
            var add = new Button { Content = "Add", Style = Ui.St("Accent"), Padding = new Thickness(18, 6, 18, 6), IsDefault = true }; add.Click += (s, e) => { if (TryAdd()) DialogResult = true; };
            var cancel = new Button { Content = "Cancel", Style = Ui.St("Btn"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
            btns.Children.Add(add); btns.Children.Add(cancel); foot.Children.Add(btns);
            var map = Ui.Ghost("hard-drive", "Map network drive...", "Windows' own Map Network Drive window (the drive then shows in the sidebar by itself)", () => { c.MapNetworkDrive(Owner); });
            map.HorizontalAlignment = HorizontalAlignment.Left; map.Margin = new Thickness(-10, 0, 0, 0); foot.Children.Add(map);
            sp.Children.Add(foot);
            Content = sp;
            Loaded += (s, e) => PathBox.Focus();
        }
        // shows why the path can't be used (or clears it)
        public bool Validate(bool show)
        {
            Error = NetLocations.Check(PathBox.Text);
            if (Error == null) { note.Visibility = Visibility.Collapsed; return true; }
            if (show || note.Visibility == Visibility.Visible) { note.Text = Error; note.Foreground = Pal.B("#E05A64"); note.Visibility = Visibility.Visible; }
            return false;
        }
        // tests and Add: checks, then keeps it (settings.json); false = the note says why
        public bool TryAdd()
        {
            if (!Validate(true)) return false;
            var err = c.AddNetPlace(PathBox.Text, NameBox.Text);
            if (err != null) { Error = err; note.Text = err; note.Foreground = Pal.B("#E05A64"); note.Visibility = Visibility.Visible; return false; }
            Added = NetLocations.Normalize(PathBox.Text);
            return true;
        }
        public void ShowNote(string text, bool error) { note.Text = text; note.Foreground = error ? Pal.B("#E05A64") : Ui.Res("Muted"); note.Visibility = Visibility.Visible; }
    }
}
