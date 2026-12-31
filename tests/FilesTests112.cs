// Hallow Files 1.12 tests, part 1: password-protected archives. A FAKE 7z.exe (this test program itself, started with
// HALLOW_FAKE_7Z_LOG set) writes down its command line, so the tests can prove the password never gets there. When a real 7z.exe is
// around (installed, or named in HALLOW_TEST_7Z) the same things run against it, on archives made here in the test folder. All
// passwords are made up. Part 2 (two-way sync) is in FilesTests112s.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static void New112()
        {
            Ok(Program.Version == "1.14.1" && FileVersionInfo.GetVersionInfo(typeof(Controller).Assembly.Location).FileVersion == "1.14.1.0", "1.12: version 1.14.1 (file version 1.14.1.0)");
            PasswordKeeping112();
            PasswordDialog112();
            FakeArchives112();
            RealArchives112();
            Sync112();
        }

        // ---------------- the stand-in 7z.exe. An "archive" is a text file: FAKE7Z / pw=... / names=1 / path|encrypted|text
        static int Fake7z(string[] args)
        {
            var log = Environment.GetEnvironmentVariable("HALLOW_FAKE_7Z_LOG");
            File.AppendAllText(log, "ARGS " + string.Join(" ", args) + "\n");
            var o = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true }; var er = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
            int dd = Array.IndexOf(args, "--"); var arc = args[dd + 1]; var lines = File.ReadAllLines(arc);
            o.WriteLine("\r\n7-Zip (fake)\r\n");
            if (lines.Length == 0 || lines[0] != "FAKE7Z") { er.WriteLine("ERROR: " + arc + "\r\nCannot open the file as archive"); return 2; }
            var pw = lines.First(l => l.StartsWith("pw=")).Substring(3); bool names = lines.Contains("names=1");
            string got = null;
            Func<bool> ask = () => { if (got == null) { o.WriteLine("Enter password (will not be echoed):"); var ms = new MemoryStream(); Console.OpenStandardInput().CopyTo(ms); got = Encoding.UTF8.GetString(ms.ToArray()); } return got.Length > 0; };
            if (names) { if (!ask()) { er.WriteLine("\r\nBreak signaled"); return 255; } if (got != pw + "\n") { er.WriteLine("ERROR: " + arc + "\r\nCannot open encrypted archive. Wrong password?"); return 2; } }
            var items = lines.Where(l => l.Contains("|")).Select(l => l.Split('|')).ToList();
            if (args[0] == "l")
            {
                o.WriteLine("----------");
                foreach (var i in items) o.WriteLine("Path = " + i[0] + "\r\nSize = " + i[2].Length + "\r\nModified = 2026-12-01 10:00:00\r\nAttributes = A\r\nEncrypted = " + (i[1] == "1" ? "+" : "-") + "\r\n");
                return 0;
            }
            var outDir = args.First(a => a.StartsWith("-o")).Substring(2); var want = File.ReadAllLines(args.Take(dd).First(a => a.StartsWith("-i@")).Substring(3));
            int rc = 0;
            foreach (var i in items.Where(x => want.Contains(x[0], StringComparer.OrdinalIgnoreCase)))
            {
                var to = Path.Combine(outDir, i[0]); Directory.CreateDirectory(Path.GetDirectoryName(to));
                if (i[1] == "1") { if (!ask()) { er.WriteLine("\r\nBreak signaled"); return 255; } if (got != pw + "\n") { File.WriteAllText(to, ""); er.WriteLine("ERROR: Data Error in encrypted file. Wrong password? : " + i[0]); rc = 2; continue; } }
                File.WriteAllText(to, i[2]);
            }
            return rc;
        }

        static string PwOf(Ask a) { return ((PasswordBox)a.Field).Password; }
        // answers the password dialog with these, in order ("" / nothing left = Cancel); what it said is written down
        static Func<Ask, bool> Answers112(List<string> said, params string[] pws)
        {
            var q = new Queue<string>(pws);
            return a => { said.Add(a.Heading); if (a.Field == null || q.Count == 0) return false; var p = q.Dequeue(); ((PasswordBox)a.Field).Password = p; return p.Length > 0; };
        }

        static void PasswordKeeping112()
        {
            ArchivePassword.Set(@"C:\made up\a.7z", "one"); ArchivePassword.Set(@"C:\made up\b.7z", "two");
            var mine = ArchivePassword.Take(@"c:\MADE up\a.7z");
            Ok(mine != null && Encoding.UTF8.GetString(mine) == "one" && ArchivePassword.Take(@"C:\made up\c.7z") == null, "1.12 password: kept per archive (names in any case)");
            ArchivePassword.Wipe(mine);
            Ok(mine.All(b => b == 0) && Encoding.UTF8.GetString(ArchivePassword.Take(@"C:\made up\a.7z")) == "one", "1.12 password: a run gets its own copy and wipes it");
            ArchivePassword.Hold(@"C:\made up\b.7z"); ArchivePassword.KeepOnly(new List<string>());
            Ok(!ArchivePassword.Has(@"C:\made up\a.7z") && ArchivePassword.Has(@"C:\made up\b.7z"), "1.12 password: forgotten when the archive isn't open - but not while it's being unpacked");
            ArchivePassword.Release(@"C:\made up\b.7z"); ArchivePassword.KeepOnly(new List<string>());
            Ok(!ArchivePassword.Any, "1.12 password: and then it's gone too");
            Ok(new PasswordNeededException("x.7z", true).Message.IndexOf("x.7z") < 0, "1.12 password: the message names neither the archive nor the password");
        }

        static void PasswordDialog112()
        {
            var a = ArchivePassword.Dialog(@"C:\made up\taxes.7z", false); var box = (PasswordBox)a.Field;
            Ok(a.Heading == "Password needed" && a.Text.Contains("taxes.7z") && !a.Verb.IsEnabled && a.Cancel != null, "1.12 dialog: says which archive; Unlock waits until something is typed");
            box.Password = "x"; Ok(a.Verb.IsEnabled, "1.12 dialog: something typed: Unlock is ready");
            Ok(a.Press(Key.Escape) && !a.Result, "1.12 dialog: Esc = Cancel");
            var b = ArchivePassword.Dialog(@"C:\made up\taxes.7z", true);
            Ok(b.Heading == "That password didn't work" && b.Text.Contains("try again"), "1.12 dialog: a wrong password is said clearly");
            var keep = Ask.Answer; Ask.Answer = x => true;
            try { Ok(!ArchivePassword.AskFor(null, @"C:\made up\taxes.7z", false) && !ArchivePassword.Any, "1.12 dialog: nothing typed = nothing kept"); } finally { Ask.Answer = keep; }
        }

        static void FakeArchives112()
        {
            var d = Sub("v112 fake"); var log = Path.Combine(d, "7z.log"); File.WriteAllText(log, "");
            var keep = Ask.Answer; var said = new List<string>();
            Environment.SetEnvironmentVariable("HALLOW_FAKE_7Z_LOG", log); Environment.SetEnvironmentVariable("HALLOW_FILES_7Z", typeof(Run).Assembly.Location);
            try
            {
                const string pw = "Gr\u00fc\u00df \"q\" 9\u20ac";
                Func<string, bool, string> make = (n, names) => { var f = Path.Combine(d, n); File.WriteAllText(f, "FAKE7Z\npw=" + pw + "\n" + (names ? "names=1\n" : "") + "open.txt|0|for everyone\nsecret.txt|1|for me\nsub\\deep.txt|1|deeper\n"); return f; };
                Archives112("fake", make("names.7z", true), make("some.rar", false), pw, d);
                var all = File.ReadAllText(log);
                Ok(all.Contains("ARGS l -slt") && all.Contains("ARGS x ") && !all.Contains("Gr\u00fc") && !all.Contains("wrong one") && !all.Contains(" -p"), "1.12: no password and no -p on any 7-Zip command line (" + all.Split('\n').Length + " runs)");
                // Windows in UTF-8 mode: .NET would put a byte order mark in front of what it sends
                var fld = typeof(Console).GetField("_inputEncoding", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic); var was = fld.GetValue(null);
                fld.SetValue(null, new UTF8Encoding(true));
                try { var arc = make("mark.7z", true); ArchivePassword.Set(arc, pw); Ok(SevenZip.List(arc).Count == 3, "1.12: no byte order mark sneaks in front of the password"); ArchivePassword.Forget(arc); } finally { fld.SetValue(null, was); }
                // damaged = no password question
                var bad = Path.Combine(d, "bad.7z"); File.WriteAllText(bad, "junk"); string err = null; try { SevenZip.List(bad); } catch (PasswordNeededException) { err = "password"; } catch (IOException x) { err = x.Message; }
                Ok(err != null && err != "password", "1.12: a damaged archive is an error, not a password question: " + (err ?? "").Replace(d, "..."));
            }
            finally { Ask.Answer = keep; Environment.SetEnvironmentVariable("HALLOW_FAKE_7Z_LOG", null); Environment.SetEnvironmentVariable("HALLOW_FILES_7Z", null); ArchivePassword.KeepOnly(new List<string>()); }
            // without 7-Zip: an encrypted zip says so instead of writing scrambled files
            Environment.SetEnvironmentVariable("HALLOW_FILES_7Z", "none");
            try
            {
                var z = LockedZip112(Path.Combine(d, "locked.zip")); var o = Path.Combine(TempArea.New("stage"), "o"); Directory.CreateDirectory(o); string err = null;
                Ok(ZipBrowse.Entries(z).Single(x => x.Path == "a.txt").Encrypted && !ZipBrowse.Entries(z).Single(x => x.Path == "b.txt").Encrypted, "1.12 zip: which files are protected is read from the zip");
                try { ZipBrowse.Extract(z, new[] { "a.txt" }, o, CancellationToken.None, null); } catch (IOException x) { err = x.Message; }
                Ok(err != null && err.Contains("7-Zip") && Directory.GetFiles(o).Length == 0, "1.12 zip: protected and no 7-Zip: says so, writes nothing");
                Ok(ZipBrowse.Extract(z, new[] { "b.txt" }, o, CancellationToken.None, null).Count == 1, "1.12 zip: the files without a password still come out");
                Ok((ZipEdit.Check(z, ZipBrowse.Entries(z), new ZipChange { Delete = { "b.txt" } }) ?? "").Contains("password"), "1.12 zip: a zip with protected files isn't rewritten");
            }
            finally { Environment.SetEnvironmentVariable("HALLOW_FILES_7Z", null); }
        }
        // a made-up zip whose first entry says it's encrypted (bit 0 of the flags in both headers)
        static string LockedZip112(string f)
        {
            using (var z = ZipFile.Open(f, ZipArchiveMode.Create)) foreach (var n in new[] { "a.txt", "b.txt" }) using (var s = new StreamWriter(z.CreateEntry(n, CompressionLevel.NoCompression).Open())) s.Write("text of " + n);
            var b = File.ReadAllBytes(f); b[6] |= 1;
            for (int i = 0; i + 4 < b.Length; i++) if (b[i] == 0x50 && b[i + 1] == 0x4B && b[i + 2] == 1 && b[i + 3] == 2) { b[i + 8] |= 1; break; }
            File.WriteAllBytes(f, b); return f;
        }

        // the same story for the fake and the real 7-Zip: "names" has encrypted names, "some" one open file and two protected ones
        static void Archives112(string who, string names, string some, string pw, string d)
        {
            var tag = "1.12 " + who + ": "; var said = new List<string>(); var c = new Controller(false, null); c.Ops.Engine = new ShellFileOps();
            Func<int> stages = () => { var s = Path.Combine(TempArea.Root, "stage"); return Directory.Exists(s) ? Directory.GetDirectories(s).Length : 0; };
            // the window: asks, wrong, asks again, right
            Ask.Answer = Answers112(said, "wrong one", pw);
            var w = TestWindow(c, d, false); var p = w.Panes[0];
            try
            {
                p.Navigate(names); WaitFor(() => p.Active.Model != null && !p.Active.Model.Loading && !p.Active.Model.NeedsPassword && p.Active.Model.View.Count > 0, 20000);
                Ok(said.SequenceEqual(new[] { "Password needed", "That password didn't work" }) && p.Active.Model.Find("secret.txt") != null && p.Active.Model.Find("sub") != null, tag + "encrypted names: asked, told it was wrong, asked again, then listed");
                string tmp = ZipBrowse.ToTemp(p.Active.Model.Find("secret.txt"));
                Ok(File.ReadAllText(tmp) == "for me" && said.Count == 2, tag + "a file opens without asking again while the archive is open");
                p.Navigate(names + "\\sub"); WaitFor(() => !p.Active.Model.Loading, 10000);
                Ok(ArchivePassword.Has(names) && p.Active.Model.Find("deep.txt") != null, tag + "still known in a folder of the archive");
                p.Navigate(d); DoEvents();
                Ok(!ArchivePassword.Any, tag + "leaving the archive wipes the password");
                PasswordNeededException pn = null; try { SevenZip.List(names); } catch (PasswordNeededException x) { pn = x; }
                Ok(pn != null && !pn.Wrong, tag + "and the names it showed aren't kept either");
                // Cancel
                said.Clear(); Ask.Answer = Answers112(said);
                p.Navigate(names); WaitFor(() => said.Count > 0, 20000); DoEvents(); DoEvents();
                Ok(said.Count == 1 && p.Active.Model.NeedsPassword && p.Active.Model.View.Count == 0, tag + "Cancel: the archive stays locked, asked once");
                p.Navigate(d); DoEvents();
            }
            finally { Close(w); }
            // Extract all: wrong twice, then right
            OpResult r = null; var o = Path.Combine(d, "out " + who); Directory.CreateDirectory(o); said.Clear();
            Ask.Answer = Answers112(said, "wrong one", "wrong one", pw); int st = stages();
            c.ExtractZip(some, null, o, "all", IntPtr.Zero, x => r = x); WaitFor(() => r != null, 60000);
            Ok(r != null && r.Ok && said.Count == 3 && File.ReadAllText(Path.Combine(o, @"all\secret.txt")) == "for me" && File.ReadAllText(Path.Combine(o, @"all\open.txt")) == "for everyone" && File.ReadAllText(Path.Combine(o, @"all\sub\deep.txt")) == "deeper", tag + "Extract all with some protected files: two wrong tries, then everything comes out");
            Ok(!ArchivePassword.Any, tag + "an archive that was only unpacked keeps no password");
            // Cancel after a wrong one: nothing half-extracted, no staging left
            r = null; said.Clear(); Ask.Answer = Answers112(said, "wrong one");
            c.ExtractZip(some, null, o, "cancelled", IntPtr.Zero, x => r = x); WaitFor(() => r != null, 60000);
            Ok(r != null && r.Cancelled && said.Count == 2 && !Directory.Exists(Path.Combine(o, "cancelled")), tag + "Cancel after a wrong password leaves nothing half-extracted");
            WaitFor(() => stages() <= st, 5000); Ok(stages() <= st, tag + "and no staging folder");
            // only the open file: no question at all
            r = null; said.Clear(); Ask.Answer = Answers112(said);
            c.ExtractZip(some, new[] { "open.txt" }, o, null, IntPtr.Zero, x => r = x); WaitFor(() => r != null, 60000);
            Ok(r != null && r.Ok && said.Count == 0 && File.ReadAllText(Path.Combine(o, "open.txt")) == "for everyone", tag + "a file without a password doesn't ask");
            // the preview's note
            var pv = new PreviewPane(c); FileEntry sec = ZipBrowse.List(some).First(x => x.Name == "secret.txt"); pv.Show(sec); WaitFor(() => pv.Body is StackPanel, 20000);
            Ok(pv.Body is StackPanel && said.Count == 0, tag + "the preview shows a note with a button, never a dialog by itself");
            // nothing about the password in what Hallow writes
            c.S.Save(); c.WriteStatus(true);
            bool leak = Directory.GetFiles(Dir, "*.json").Any(f => { var t = File.ReadAllText(f); return t.Contains("wrong one") || t.Contains(pw); });
            Ok(!leak, tag + "no password in settings, session or status files");
        }

        static void RealArchives112()
        {
            var exe = Environment.GetEnvironmentVariable("HALLOW_TEST_7Z"); if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) exe = SevenZip.Exe;
            if (exe == null) { report.Add("1.12: no 7z.exe on this PC (or in HALLOW_TEST_7Z): passwords were tested on the fake one only."); return; }
            var keep = Ask.Answer; Environment.SetEnvironmentVariable("HALLOW_FILES_7Z", exe);
            try
            {
                var d = Sub("v112 real"); var src = Path.Combine(d, "src"); Directory.CreateDirectory(Path.Combine(src, "sub"));
                File.WriteAllText(Path.Combine(src, "open.txt"), "for everyone"); File.WriteAllText(Path.Combine(src, "secret.txt"), "for me"); File.WriteAllText(Path.Combine(src, @"sub\deep.txt"), "deeper");
                const string pw = "Gr\u00fc\u00df 9\u20ac";
                // (made-up test password; -p on the command line is only how the test makes its archives)
                Action<string, string, string[]> add = (arc, extra, what) => { var psi = new ProcessStartInfo(exe, "a -y -bd " + extra + " -- \"" + arc + "\" " + string.Join(" ", what)) { WorkingDirectory = src, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }; using (var pr = Process.Start(psi)) { pr.StandardOutput.ReadToEnd(); pr.WaitForExit(); } };
                var names = Path.Combine(d, "names.7z"); add(names, "-mhe=on \"-p" + pw + "\"", new[] { "open.txt", "secret.txt", "sub" });
                var some = Path.Combine(d, "some.7z"); add(some, "\"-p" + pw + "\"", new[] { "secret.txt", "sub" }); add(some, "", new[] { "open.txt" });
                Archives112("7-Zip", names, some, pw, d);
                foreach (var kind in new[] { "AES256", "ZipCrypto" })
                {
                    var z = Path.Combine(d, kind + ".zip"); add(z, "-tzip -mem=" + kind + " -pplain1", new[] { "secret.txt", "sub" }); add(z, "-tzip", new[] { "open.txt" });
                    var said = new List<string>(); OpResult r = null; var c = new Controller(false, null); c.Ops.Engine = new ShellFileOps(); var o = Path.Combine(d, "zip " + kind); Directory.CreateDirectory(o);
                    Ask.Answer = Answers112(said, "wrong one", "plain1");
                    c.ExtractZip(z, null, o, null, IntPtr.Zero, x => r = x); WaitFor(() => r != null, 60000);
                    Ok(r != null && r.Ok && said.Count == 2 && File.ReadAllText(Path.Combine(o, "secret.txt")) == "for me" && File.ReadAllText(Path.Combine(o, @"sub\deep.txt")) == "deeper" && File.ReadAllText(Path.Combine(o, "open.txt")) == "for everyone", "1.12 7-Zip: a " + kind + " zip: wrong, then right");
                }
                // .tar.gz / .tgz in one step
                var tar = Path.Combine(d, "photos.tar"); add(tar, "-ttar", new[] { "open.txt", "sub" }); var tgz = Path.Combine(d, "photos.tar.gz"); add(tgz, "-tgzip", new[] { "\"" + tar + "\"" }); File.Delete(tar);
                var c2 = new Controller(false, null); c2.Ops.Engine = new ShellFileOps(); var w = TestWindow(c2, d, false); var p = w.Panes[0];
                WaitFor(() => p.Active.Model != null && !p.Active.Model.Loading, 10000);
                w.Open(p, new List<FileEntry> { p.Active.Model.Find("photos.tar.gz") }, false); WaitFor(() => p.Kind == "zip" && p.Active.Model != null && !p.Active.Model.Loading, 20000);
                Ok(p.Kind == "zip" && p.Active.Model.Find("open.txt") != null && p.Active.Model.Find("sub") != null, "1.12 .tar.gz: opens straight to the files inside");
                p.GoUp(); DoEvents(); Ok(string.Equals(p.CurrentFolder, d, StringComparison.OrdinalIgnoreCase), "1.12 .tar.gz: up = the folder it's in");
                Close(w);
                OpResult r2 = null; c2.ExtractZip(tgz, null, d, SevenZip.BareName(tgz), IntPtr.Zero, x => r2 = x); WaitFor(() => r2 != null, 60000);
                Ok(r2 != null && r2.Ok && File.ReadAllText(Path.Combine(d, @"photos\sub\deep.txt")) == "deeper" && !File.Exists(Path.Combine(d, @"photos\photos.tar")), "1.12 .tar.gz: Extract all gives the files, not the .tar");
                var small = TempArea.New("stage"); Ok(SevenZip.InnerTar(tgz, small, 10, CancellationToken.None) == null && Directory.GetFiles(small).Length == 0, "1.12 .tar.gz: too big for one step: opens as before, nothing left behind"); TempArea.Remove(small);
            }
            finally { Ask.Answer = keep; Environment.SetEnvironmentVariable("HALLOW_FILES_7Z", null); ArchivePassword.KeepOnly(new List<string>()); }
        }
    }
}
