// Hallow Files 1.3 - .7z / .rar / .tar / .gz (and .tgz, .bz2, .xz) browsed like folders, read only, through 7-Zip's own 7z.exe
// when 7-Zip is installed (found from its registry entries - only read - or its usual install folders; nothing is downloaded or
// bundled). Listing runs "7z l -slt" and reads the technical listing; opening a file extracts just that file to Hallow's temp
// folder; "Extract all / here / selection" extracts into staging (a private work folder) and then copies with the same
// IFileOperation copy as zips. Hallow never writes into an archive. Without 7-Zip these archives open with their own app and the
// preview pane says how to browse them.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace HallowFiles
{
    public class ArcEntry { public string Path; public bool IsDir, Encrypted; public long Size; public long Modified; }   // Path with "/"; Modified FILETIME UTC; Encrypted = 1.12, needs the password

    public static class SevenZip
    {
        public static readonly string[] Exts = { ".7z", ".rar", ".tar", ".gz", ".tgz", ".bz2", ".tbz2", ".xz", ".txz" };
        public static bool IsArchiveName(string name) { var x = Path.GetExtension(name ?? "").ToLowerInvariant(); return Exts.Contains(x); }
        // 1.12: a .tar packed once more (.tar.gz, .tgz, ...): opened in one step
        static readonly string[] TarExts = { ".tar.gz", ".tgz", ".tar.bz2", ".tbz2", ".tar.xz", ".txz" };
        // "photos.tar.gz" -> "photos": the folder "Extract all" makes
        public static string BareName(string file) { var b = Path.GetFileNameWithoutExtension(file); return b.EndsWith(".tar", StringComparison.OrdinalIgnoreCase) && b.Length > 4 ? b.Substring(0, b.Length - 4) : b; }
        public static bool IsTarball(string name) { return name != null && TarExts.Any(x => name.EndsWith(x, StringComparison.OrdinalIgnoreCase)); }

        static string exe; static bool looked;
        // HALLOW_FILES_7Z: a 7z.exe to use (tests), or "none" to act as if 7-Zip isn't installed
        public static string Exe
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("HALLOW_FILES_7Z");
                if (!string.IsNullOrEmpty(env)) return env.Equals("none", StringComparison.OrdinalIgnoreCase) || !File.Exists(env) ? null : env;
                if (Snap.On) return null;
                if (!looked) { exe = Find(); looked = true; }
                return exe;
            }
        }
        public static bool Available { get { return Exe != null; } }
        public static void Forget() { looked = false; exe = null; }
        // 7-Zip's own registry values (read only), its App Paths entry, then the usual install folders
        static string Find()
        {
            var cands = new List<string>();
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using (var b = RegistryKey.OpenBaseKey(hive == Registry.CurrentUser ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, view))
                        {
                            using (var k = b.OpenSubKey(@"SOFTWARE\7-Zip")) if (k != null) foreach (var v in new[] { "Path64", "Path" }) { var p = k.GetValue(v) as string; if (!string.IsNullOrEmpty(p)) cands.Add(System.IO.Path.Combine(p, "7z.exe")); }
                            using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\7zFM.exe")) if (k != null) { var p = k.GetValue("Path") as string; if (!string.IsNullOrEmpty(p)) cands.Add(System.IO.Path.Combine(p, "7z.exe")); var d = k.GetValue("") as string; if (!string.IsNullOrEmpty(d)) cands.Add(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(d.Trim('"')) ?? "", "7z.exe")); }
                        }
                    }
                    catch { }
                }
            foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)") })
                if (!string.IsNullOrEmpty(pf)) cands.Add(System.IO.Path.Combine(pf, "7-Zip", "7z.exe"));
            return cands.FirstOrDefault(c => { try { return File.Exists(c); } catch { return false; } });
        }

        // ---- "7z l -slt": the technical listing (blocks of "Key = Value" lines after a "----------" line)
        public static List<ArcEntry> Parse(string slt, out string error)
        {
            error = null; var list = new List<ArcEntry>();
            if (slt == null) { error = "The archive engine gave no listing."; return list; }
            var lines = slt.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int i = 0; while (i < lines.Length && lines[i].Trim() != "----------") i++;
            if (i >= lines.Length)
            {
                var err = lines.FirstOrDefault(l => l.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase) || l.IndexOf("Can not open", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("Wrong password", StringComparison.OrdinalIgnoreCase) >= 0);
                error = err != null ? err.Trim() : "Couldn't list this archive.";
                return list;
            }
            Dictionary<string, string> cur = null;
            Action flush = () =>
            {
                if (cur == null || !cur.ContainsKey("Path")) { cur = null; return; }
                var e = new ArcEntry { Path = cur["Path"].Replace('\\', '/').TrimStart('/') };
                string v;
                e.IsDir = (cur.TryGetValue("Folder", out v) && v.Trim() == "+") || (cur.TryGetValue("Attributes", out v) && v.Trim().StartsWith("D"));
                if (cur.TryGetValue("Size", out v)) { long n; if (long.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) e.Size = n; }
                if (cur.TryGetValue("Modified", out v)) e.Modified = Time(v);
                e.Encrypted = !e.IsDir && cur.TryGetValue("Encrypted", out v) && v.Trim() == "+";   // 1.12
                if (e.IsDir && !e.Path.EndsWith("/")) e.Path += "/";
                if (e.Path.Length > 0 && e.Path != "/") list.Add(e);
                cur = null;
            };
            for (i++; i < lines.Length; i++)
            {
                var l = lines[i];
                if (l.Trim().Length == 0) { flush(); continue; }
                int eq = l.IndexOf(" = ", StringComparison.Ordinal); string key, val;
                if (eq > 0) { key = l.Substring(0, eq).Trim(); val = l.Substring(eq + 3); }
                else if (l.TrimEnd().EndsWith(" =")) { key = l.TrimEnd().Substring(0, l.TrimEnd().Length - 2).Trim(); val = ""; }
                else continue;   // "Errors:" / warnings
                if (cur == null) cur = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (key == "Path" && cur.ContainsKey("Path")) { flush(); cur = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
                cur[key] = val;
            }
            flush();
            return list;
        }
        // "2026-11-28 10:15:30" (optionally ".1234567"), local time as 7-Zip prints it
        public static long Time(string s)
        {
            s = (s ?? "").Trim(); if (s.Length < 19) return 0;
            DateTime d;
            if (!DateTime.TryParseExact(s.Substring(0, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out d)) return 0;
            try { return d.ToUniversalTime().ToFileTimeUtc(); } catch { return 0; }
        }

        // the listing of an archive (kept for the last few archives, keyed by size and date, so moving between folders is instant)
        static readonly Dictionary<string, KeyValuePair<string, List<ArcEntry>>> cache = new Dictionary<string, KeyValuePair<string, List<ArcEntry>>>(StringComparer.OrdinalIgnoreCase);
        static readonly List<string> cacheOrder = new List<string>();
        public static Func<string, List<ArcEntry>> FakeList;   // --snap
        public static List<ArcEntry> List(string archive)
        {
            if (FakeList != null) return FakeList(archive);
            var stamp = Stamp(archive);
            lock (cache) { KeyValuePair<string, List<ArcEntry>> hit; if (cache.TryGetValue(archive, out hit) && hit.Key == stamp) return hit.Value; }
            var x = Exe; if (x == null) throw new IOException("7-Zip isn't installed - Hallow Files uses it to look inside ." + Path.GetExtension(archive).TrimStart('.') + " files.");
            // 1.12: no -p: 7-Zip asks on standard input when even the file names are encrypted (nothing there = it stops)
            var pw = ArchivePassword.Take(archive); ToolResult r;
            try { r = Run(x, new[] { "l", "-slt", "-sccUTF-8", "-y", "--", archive }, 60000, CancellationToken.None, pw, null); } finally { ArchivePassword.Wipe(pw); }
            string perr; var list = Parse(r.Out, out perr);
            if (perr != null && list.Count == 0)
            {
                if (r.Asked || r.WrongPassword) { ArchivePassword.Forget(archive); throw new PasswordNeededException(archive, pw != null); }
                throw new IOException(perr + (r.Error != null ? " " + r.Error : ""));
            }
            list = list.Where(e => ZipPath.SafeName(e.Path)).ToList();
            lock (cache)
            {
                cache[archive] = new KeyValuePair<string, List<ArcEntry>>(stamp, list); cacheOrder.Remove(archive); cacheOrder.Add(archive);
                if (r.Asked) lockedNames.Add(archive); else lockedNames.Remove(archive);
                while (cacheOrder.Count > 4) { cache.Remove(cacheOrder[0]); lockedNames.Remove(cacheOrder[0]); cacheOrder.RemoveAt(0); }
            }
            return list;
        }
        // 1.12: archives whose names needed the password; when it's forgotten the listing goes too
        static readonly HashSet<string> lockedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static void ForgetLocked(string archive) { lock (cache) if (lockedNames.Remove(archive)) { cache.Remove(archive); cacheOrder.Remove(archive); } }
        static string Stamp(string f) { try { var i = new FileInfo(f); return i.Length + "|" + i.LastWriteTimeUtc.Ticks; } catch { return ""; } }

        // extracts the given entries ("a/b.txt", folders "a/") into dest, each as a top-level item named after its last part;
        // null = everything (the archive's own top-level items). 7-Zip writes into a private work folder inside dest first.
        public static List<string> Extract(string archive, IList<string> entries, string dest, CancellationToken stop, Action<long> bytes)
        {
            var x = Exe; if (x == null) throw new IOException("7-Zip isn't installed.");
            var all = List(archive);
            var work = Path.Combine(dest, "~7z-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(work);
            var tops = new List<string>();
            try
            {
                var wants = entries ?? TopEntries(archive);
                // the exact files to take (folders expand to everything inside them): a list file, no wildcards (-spd)
                var files = new List<string>();
                foreach (var w in wants)
                {
                    var ww = w.Replace('\\', '/');
                    if (ww.EndsWith("/")) files.AddRange(all.Where(e => e.Path.StartsWith(ww, StringComparison.OrdinalIgnoreCase)).Select(e => e.Path.TrimEnd('/')));
                    else files.Add(ww);
                }
                var listFile = Path.Combine(work, "~list.txt");
                File.WriteAllText(listFile, string.Join("\n", files.Distinct(StringComparer.OrdinalIgnoreCase).Select(f => f.Replace('/', '\\'))), new UTF8Encoding(false));
                var outDir = Path.Combine(work, "out"); Directory.CreateDirectory(outDir);
                // (1.12: the list goes in as -i@file: after "--" 7-Zip takes "@file" for a file's name and unpacks nothing)
                // 1.12: encrypted files need the password; a wrong one stops the run and nothing leaves the work folder
                bool names; lock (cache) names = lockedNames.Contains(archive);
                var want = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
                bool locked = names || all.Any(e => e.Encrypted && want.Contains(e.Path.TrimEnd('/')));
                var pw = locked ? ArchivePassword.Take(archive) : null;
                if (locked && pw == null) throw new PasswordNeededException(archive, false);
                ToolResult run;
                try { run = Run(x, new[] { "x", "-y", "-bd", "-sccUTF-8", "-scsUTF-8", "-spd", "-o" + outDir, "-i@" + listFile, "--", archive }, -1, stop, pw, () => { if (bytes != null) bytes(SizeOf(outDir)); }); }
                finally { ArchivePassword.Wipe(pw); }
                if (stop.IsCancellationRequested) return tops;
                if (run.WrongPassword || (run.Asked && pw == null)) { ArchivePassword.Forget(archive); throw new PasswordNeededException(archive, pw != null); }
                var err = run.Error;
                if (locked && err != null) throw new IOException(err);
                foreach (var w in wants)
                {
                    var rel = w.Replace('/', '\\').TrimEnd('\\'); if (!ZipPath.SafeName(w)) continue;
                    var src = Path.Combine(outDir, rel); var top = Path.Combine(dest, Path.GetFileName(rel));
                    if (!InsideOf(src, outDir)) continue;
                    if (File.Exists(src)) { if (!File.Exists(top) && !Directory.Exists(top)) File.Move(src, top); }
                    else if (Directory.Exists(src)) { if (!File.Exists(top) && !Directory.Exists(top)) Directory.Move(src, top); }
                    else if (w.EndsWith("/")) Directory.CreateDirectory(top);   // an empty folder
                    if (File.Exists(top) || Directory.Exists(top)) tops.Add(top);
                }
                if (tops.Count == 0 && err != null) throw new IOException(err);
            }
            finally { TempArea.Remove(work); }
            return tops;
        }
        // 1.12: the .tar inside a .tar.gz, unpacked into dir (Hallow's temp area) - null when there isn't exactly one .tar in it, or it
        // grows past max bytes (the size a .gz states can't be trusted). fromTar remembers which file a temp .tar came out of.
        public static string InnerTar(string archive, string dir, long max, CancellationToken stop)
        {
            var l = List(archive).Where(e => !e.IsDir).ToList();
            if (l.Count != 1 || !l[0].Path.EndsWith(".tar", StringComparison.OrdinalIgnoreCase) || l[0].Path.IndexOf('/') >= 0 || l[0].Size > max) return null;
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                var got = Extract(archive, new[] { l[0].Path }, dir, cts.Token, b => { if (b > max) cts.Cancel(); });
                if (got.Count != 1 || cts.IsCancellationRequested || new FileInfo(got[0]).Length > max) { foreach (var g in got) try { File.Delete(g); } catch { } return null; }
                lock (fromTar) fromTar[got[0]] = archive;
                return got[0];
            }
        }
        static readonly Dictionary<string, string> fromTar = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static string OriginOf(string tar) { string o; lock (fromTar) return tar != null && fromTar.TryGetValue(tar, out o) ? o : null; }
        public static List<string> TopEntries(string archive)
        {
            var tops = new List<string>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in List(archive)) { int s = e.Path.IndexOf('/'); var t = s < 0 ? e.Path : e.Path.Substring(0, s + 1); if (seen.Add(t)) tops.Add(t); }
            return tops;
        }
        static bool InsideOf(string p, string root) { try { var r = Path.GetFullPath(root).TrimEnd('\\') + "\\"; return Path.GetFullPath(p).StartsWith(r, StringComparison.OrdinalIgnoreCase); } catch { return false; } }
        static long SizeOf(string dir) { long n = 0; try { foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories)) n += f.Length; } catch { } return n; }

        // 1.12: one 7-Zip run. Asked = it wanted a password; WrongPassword = the one it got didn't work (or the encrypted data is damaged)
        public class ToolResult { public string Out = "", Error; public bool Asked, WrongPassword; }
        static readonly System.Text.RegularExpressions.Regex wrongPw = new System.Text.RegularExpressions.Regex(@"Wrong password\??( :|\s*$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        public static string RunTool(string exePath, string[] args, int timeoutMs, CancellationToken stop, out string error, Action tick = null)
        {
            var r = Run(exePath, args, timeoutMs, stop, null, tick); error = r.Error; return r.Out;
        }
        // Process opens standard input with Console.InputEncoding and, when Windows runs in UTF-8, writes a byte order mark there first -
        // 7-Zip would take it for the start of the password. An encoding without the mark is put in its place.
        static void NoMark()
        {
            try
            {
                if (Console.InputEncoding.GetPreamble().Length == 0) return;
                var f = typeof(Console).GetField("_inputEncoding", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                if (f != null) f.SetValue(null, new UTF8Encoding(false));
            }
            catch { }
        }
        // runs 7z.exe hidden, below normal priority; stdout as UTF-8. timeoutMs < 0 = until done or stopped (then it's ended).
        // password (UTF-8, or null) goes to standard input as one line, then that closes - so 7-Zip never waits for more
        public static ToolResult Run(string exePath, string[] args, int timeoutMs, CancellationToken stop, byte[] password, Action tick)
        {
            var res = new ToolResult(); string error = null; bool wrong = false;
            NoMark();
            var psi = new ProcessStartInfo(exePath, string.Join(" ", args.Select(Quote))) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            using (var p = Process.Start(psi))
            {
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                try { if (password != null) { var si = p.StandardInput.BaseStream; si.Write(password, 0, password.Length); si.WriteByte(10); si.Flush(); } } catch (IOException) { }   // it ended without asking
                try { p.StandardInput.Close(); } catch { }
                var outText = new StringBuilder(); var errText = new StringBuilder();
                p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (outText) outText.AppendLine(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (errText) { errText.AppendLine(e.Data); if (wrongPw.IsMatch(e.Data)) wrong = true; } };
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                var sw = Stopwatch.StartNew();
                while (!p.WaitForExit(200))
                {
                    if (tick != null) tick();
                    if (wrong) { try { p.Kill(); p.WaitForExit(3000); } catch { } break; }   // 1.12: no point in going through the rest
                    if (stop.IsCancellationRequested || (timeoutMs >= 0 && sw.ElapsedMilliseconds > timeoutMs))
                    {
                        try { p.Kill(); p.WaitForExit(3000); } catch { }
                        error = stop.IsCancellationRequested ? "Stopped." : "The archive engine took too long.";
                        break;
                    }
                }
                try { p.WaitForExit(); } catch { }
                var e2 = errText.ToString().Trim();
                if (error == null && p.HasExited && p.ExitCode != 0) error = e2.Length > 0 ? e2.Split('\n').First(l => l.Trim().Length > 0).Trim() : "The archive engine stopped with code " + p.ExitCode + ".";
                res.Out = outText.ToString(); res.Error = error;
                var lines = res.Out.Split('\n');
                res.Asked = lines.Any(l => l.StartsWith("Enter password", StringComparison.OrdinalIgnoreCase));
                res.WrongPassword = wrong || lines.Any(l => l.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase) && wrongPw.IsMatch(l));
                return res;
            }
        }
        static string Quote(string a) { if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a; return "\"" + a.Replace("\"", "\\\"") + "\""; }
    }
}
