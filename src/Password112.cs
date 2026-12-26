// Hallow Files 1.12 - password-protected archives (7z, rar, zip and anything else 7-Zip can unlock). Hallow asks in its own dialog, says
// when the password was wrong and lets you try again; Cancel leaves nothing behind (everything is unpacked in staging first).
// THE PASSWORD: never saved, logged, put in history or shown in a message. It's handed to 7-Zip through standard input - 7z.exe asks
// "Enter password" there when it isn't given -p, tested with 7-Zip 26.01 - so it's never on a command line other programs can read.
// "-sccUTF-8" makes 7-Zip read it as UTF-8 (letters like umlauts work; very old 7-Zip versions may only take plain ASCII ones).
// It's kept in memory only while the archive is open in a tab or being unpacked, then wiped.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace HallowFiles
{
    // an archive (or the files wanted from it) needs a password: none was given yet, or the one given was wrong
    public class PasswordNeededException : IOException
    {
        public readonly string Archive; public readonly bool Wrong;
        public PasswordNeededException(string archive, bool wrong) : base(wrong ? "That password didn't open it." : "It's protected with a password.") { Archive = archive; Wrong = wrong; }
    }

    public static class ArchivePassword
    {
        // archive path -> the password as UTF-8, in memory only
        static readonly Dictionary<string, byte[]> known = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, int> held = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public static bool Any { get { lock (known) return known.Count > 0; } }
        public static bool Has(string archive) { lock (known) return archive != null && known.ContainsKey(archive); }
        // a copy for one 7-Zip run (the caller wipes it), or null
        public static byte[] Take(string archive) { lock (known) { byte[] b; return archive != null && known.TryGetValue(archive, out b) ? (byte[])b.Clone() : null; } }
        public static void Set(string archive, SecureString s) { Put(archive, Bytes(s)); }
        public static void Set(string archive, string s) { Put(archive, Encoding.UTF8.GetBytes(s ?? "")); }   // tests
        static void Put(string archive, byte[] b) { lock (known) { Forget(archive); if (b.Length > 0) known[archive] = b; } }
        public static void Forget(string archive)
        {
            lock (known)
            {
                byte[] b; if (archive == null || !known.TryGetValue(archive, out b)) return;
                Wipe(b); known.Remove(archive);
            }
            SevenZip.ForgetLocked(archive);   // names that were only readable with it
        }
        // an archive that's being unpacked keeps its password until it's done, whatever happens to the tabs
        public static void Hold(string archive) { lock (known) { int n; held.TryGetValue(archive, out n); held[archive] = n + 1; } }
        public static void Release(string archive) { lock (known) { int n; if (!held.TryGetValue(archive, out n)) return; if (n <= 1) held.Remove(archive); else held[archive] = n - 1; } }
        // forgets every password except those of the archives that are open (or being unpacked)
        public static void KeepOnly(ICollection<string> open)
        {
            List<string> gone; lock (known) gone = known.Keys.Where(k => !held.ContainsKey(k) && !open.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
            foreach (var k in gone) Forget(k);
        }
        public static void Wipe(byte[] b) { if (b != null) Array.Clear(b, 0, b.Length); }
        static byte[] Bytes(SecureString s)
        {
            if (s == null || s.Length == 0) return new byte[0];
            var p = Marshal.SecureStringToGlobalAllocUnicode(s); var ch = new char[s.Length];
            try { Marshal.Copy(p, ch, 0, ch.Length); return Encoding.UTF8.GetBytes(ch); }
            finally { Array.Clear(ch, 0, ch.Length); Marshal.ZeroFreeGlobalAllocUnicode(p); }
        }

        // ---- the dialog. true = a password was typed and is ready to try; false = Cancel
        public static bool AskFor(Window owner, string archive, bool wrong)
        {
            var a = Dialog(archive, wrong);
            bool ok = Ask.Show(a, owner);
            var box = (PasswordBox)a.Field; ok = ok && box.SecurePassword.Length > 0;
            if (ok) using (var s = box.SecurePassword) Set(archive, s);
            box.Clear();
            return ok;
        }
        public static Ask Dialog(string archive, bool wrong)
        {
            var box = new PasswordBox { Style = Ui.St("SecretField"), Margin = new Thickness(0, 12, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(box, "Password");
            var a = new Ask(wrong ? "That password didn't work" : "Password needed", (wrong ? "\"" + Path.GetFileName(archive) + "\" didn't open with it. Check capital letters and the keyboard language, then try again."
                : "\"" + Path.GetFileName(archive) + "\" is protected with a password."), "Unlock", "Cancel", false, box);
            a.Verb.IsEnabled = false;
            box.PasswordChanged += (s, e) => a.Verb.IsEnabled = box.SecurePassword.Length > 0;
            a.AddNote("Hallow Files keeps the password only while this archive is open. It's never saved.");
            return a;
        }

        // throws when one of these files inside an archive needs a password that hasn't been given
        public static void CheckNeeded(IEnumerable<FileEntry> items)
        {
            foreach (var e in items)
            {
                if (e.IsDir || e.ZipEntry == null) continue;
                var arc = ZipPath.ArchiveOf(e.Folder); if (arc == null || Has(arc)) continue;
                if (ZipBrowse.Entries(arc).Any(x => x.Encrypted && string.Equals(x.Path, e.ZipEntry, StringComparison.OrdinalIgnoreCase))) throw new PasswordNeededException(arc, false);
            }
        }

        // ---- encrypted entries in a .zip (System.IO.Compression can list them but not read them): bit 0 of the entry's flags
        static readonly FieldInfo flags = typeof(System.IO.Compression.ZipArchiveEntry).GetField("_generalPurposeBitFlag", BindingFlags.Instance | BindingFlags.NonPublic);
        public static bool Locked(System.IO.Compression.ZipArchiveEntry e)
        {
            try { return flags != null && (Convert.ToInt32(flags.GetValue(e)) & 1) != 0; } catch { return false; }
        }
    }

    public partial class Controller
    {
        // a tab moved on, closed, or an archive was unpacked: passwords of archives that aren't open any more are wiped
        public void ForgetPasswords()
        {
            if (!ArchivePassword.Any) return;
            var open = new List<string>();
            foreach (var w in AllWindows()) foreach (var p in w.Panes) foreach (var t in p.Tabs) { var a = t.Loc.Path == null ? null : ZipPath.ArchiveOf(t.Loc.Path); if (a != null) open.Add(a); }
            ArchivePassword.KeepOnly(open);
        }
        // one thing that reads an archive, off the UI thread; asks for the password and tries again as often as needed.
        // done (UI thread): the result, or null with a message - or null, null when the person cancelled the password
        public void WithArchive<T>(string archive, Window owner, Func<T> work, Action<T, string> done) where T : class
        {
            ArchivePassword.Hold(archive);
            var th = new System.Threading.Thread(() =>
            {
                T r = null; string err = null; PasswordNeededException pw = null;
                try { r = work(); } catch (PasswordNeededException x) { pw = x; } catch (Exception x) { err = x.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    bool again = pw != null && ArchivePassword.AskFor(owner, pw.Archive, pw.Wrong);
                    if (again) WithArchive(archive, owner, work, done);
                    ArchivePassword.Release(archive);
                    if (!again) { try { done(r, err); } finally { ForgetPasswords(); } }
                }));
            }) { IsBackground = true, Name = "archive" };
            th.SetApartmentState(System.Threading.ApartmentState.STA); th.Start();
        }
        // the same for the UI thread (copy and drag need the files now). null = cancelled
        public T WithArchiveNow<T>(Window owner, Func<T> work) where T : class
        {
            while (true)
            {
                try { return work(); }
                catch (PasswordNeededException x) { if (!ArchivePassword.AskFor(owner, x.Archive, x.Wrong)) return null; }
            }
        }
    }
}
