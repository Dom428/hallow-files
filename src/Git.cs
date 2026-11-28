// Hallow Files 1.3 - a Git column in folders that are inside a Git working tree: Hallow looks upward for ".git", then runs
//   git --no-optional-locks status --porcelain=v1 -z --untracked-files=normal -- <this folder>
// with git.exe from PATH - read only (--no-optional-locks: git doesn't even refresh its index file), below normal priority, off the
// UI thread, with a 5-second limit - and shows M / A / D / R / ?? / U badges. A folder's badge sums up what changed inside it.
// It refreshes (debounced) when the folder's watcher sees changes. Without git.exe on PATH the column never appears.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace HallowFiles
{
    public static class GitStatus
    {
        static string exe; static bool looked;
        // HALLOW_FILES_GIT: a git.exe to use, or "none" to act as if git isn't installed (tests)
        public static string Exe
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("HALLOW_FILES_GIT");
                if (!string.IsNullOrEmpty(env)) return env.Equals("none", StringComparison.OrdinalIgnoreCase) || !File.Exists(env) ? null : env;
                if (Snap.On) return null;
                if (!looked) { exe = FindOnPath(); looked = true; }
                return exe;
            }
        }
        public static bool Available { get { return Exe != null || FakeRoot != null; } }
        public static string FakeRoot;   // --snap: a made-up repository
        static string FindOnPath()
        {
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try { var t = d.Trim().Trim('"'); if (t.Length == 0) continue; var p = Path.Combine(t, "git.exe"); if (File.Exists(p)) return p; } catch { }
            }
            return null;
        }

        // the working tree a folder belongs to (the folder holding ".git" - a folder, or a file for worktrees / submodules); null = none.
        // Local drives only: network shares and virtual folders (zips, phones) are never searched.
        public static string RepoRoot(string folder)
        {
            if (FakeRoot != null) return folder != null && folder.StartsWith(FakeRoot, StringComparison.OrdinalIgnoreCase) ? FakeRoot : null;
            if (string.IsNullOrEmpty(folder) || folder.StartsWith(@"\\") || MtpPath.Is(folder) || folder.Length < 3 || folder[1] != ':') return null;
            try
            {
                var d = folder.TrimEnd('\\');
                for (int i = 0; i < 64 && !string.IsNullOrEmpty(d); i++)
                {
                    var g = Path.Combine(d.Length == 2 ? d + "\\" : d, ".git");
                    if (Directory.Exists(g) || File.Exists(g)) return d.Length == 2 ? d + "\\" : d;
                    d = Path.GetDirectoryName(d.Length == 2 ? d + "\\" : d); if (d != null) d = d.TrimEnd('\\');
                }
            }
            catch { }
            return null;
        }
        // "dir\sub" of folder under root ("" = the root itself), with "/" as git writes it
        public static string Rel(string root, string folder)
        {
            var r = root.TrimEnd('\\'); var f = folder.TrimEnd('\\');
            if (f.Length <= r.Length) return "";
            return f.Substring(r.Length).TrimStart('\\').Replace('\\', '/');
        }

        // porcelain v1 with -z: "XY path\0", renames / copies "XY new\0old\0". Returns path -> XY.
        public static Dictionary<string, string> Parse(string z)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(z)) return d;
            var parts = z.Split('\0');
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i]; if (p.Length < 4 || p[2] != ' ') continue;
                var xy = p.Substring(0, 2); var path = p.Substring(3);
                d[path] = xy;
                if (xy[0] == 'R' || xy[0] == 'C') i++;   // the old name follows
            }
            return d;
        }
        // XY -> the badge shown: U (conflict), A, D, R, M, ?? (untracked); null = nothing to show (ignored)
        public static string Badge(string xy)
        {
            if (string.IsNullOrEmpty(xy) || xy.Length < 2) return null;
            if (xy == "??") return "??";
            if (xy == "!!") return null;
            char x = xy[0], y = xy[1];
            if (x == 'U' || y == 'U' || xy == "AA" || xy == "DD") return "U";
            if (x == 'R') return "R";
            if (x == 'A' || x == 'C') return y == 'D' ? "D" : "A";
            if (x == 'D' || y == 'D') return "D";
            if (x == 'M' || y == 'M' || x == 'T' || y == 'T') return "M";
            return null;
        }
        // the badges for the items directly in a folder (rel = the folder relative to the root, "" = the root); a subfolder gets
        // one badge for everything inside it (U if anything conflicts, ?? if everything is new, A if everything was added, else M)
        public static Dictionary<string, string> ForFolder(Dictionary<string, string> all, string rel)
        {
            var prefix = string.IsNullOrEmpty(rel) ? "" : rel.TrimEnd('/') + "/";
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var inside = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in all)
            {
                if (!kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var rest = kv.Key.Substring(prefix.Length); if (rest.Length == 0) continue;
                var b = Badge(kv.Value); if (b == null) continue;
                int s = rest.IndexOf('/');
                if (s < 0) { files[rest] = b; continue; }
                var child = rest.Substring(0, s); List<string> l;
                if (!inside.TryGetValue(child, out l)) inside[child] = l = new List<string>();
                l.Add(b);
            }
            foreach (var kv in inside)
            {
                var l = kv.Value;
                files[kv.Key] = l.Contains("U") ? "U" : l.All(x => x == "??") ? "??" : l.All(x => x == "A") ? "A" : "M";
            }
            return files;
        }

        public static Func<string, string, Dictionary<string, string>> FakeStatus;   // --snap
        // runs git (read only) for one folder; null + error when it can't
        public static Dictionary<string, string> Run(string root, string folder, int timeoutMs, out string error)
        {
            error = null;
            if (FakeStatus != null) return FakeStatus(root, folder);
            var x = Exe; if (x == null) { error = "git isn't installed"; return null; }
            var rel = Rel(root, folder);
            var args = "--no-optional-locks -c core.quotepath=off status --porcelain=v1 -z --untracked-files=normal -- " + (rel.Length == 0 ? "." : "\"" + rel + "\"");
            var psi = new ProcessStartInfo(x, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = root, StandardOutputEncoding = new UTF8Encoding(false) };
            psi.EnvironmentVariables["GIT_OPTIONAL_LOCKS"] = "0";
            psi.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
            try
            {
                using (var p = Process.Start(psi))
                {
                    try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                    try { p.StandardInput.Close(); } catch { }
                    var outTask = p.StandardOutput.ReadToEndAsync(); var errTask = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); p.WaitForExit(2000); } catch { } error = "git took too long"; return null; }
                    p.WaitForExit();
                    if (p.ExitCode != 0) { error = (errTask.Result ?? "").Trim(); if (error.Length == 0) error = "git stopped with code " + p.ExitCode; return null; }
                    return ForFolder(Parse(outTask.Result), rel);
                }
            }
            catch (Exception e) { error = e.Message; return null; }
        }
        public static System.Windows.Media.Brush Brush(string badge)
        {
            switch (badge)
            {
                case "M": return Pal.B("#F0A030"); case "A": return Pal.B("#5BC88A"); case "D": case "U": return Pal.B("#E05A64");
                case "R": return Pal.B("#5BA8F0"); case "??": return Pal.B("#9AA7C0"); default: return Pal.B("#9AA7C0");
            }
        }
        public static string Text(string badge)
        {
            switch (badge)
            {
                case "M": return "Modified"; case "A": return "Added (staged)"; case "D": return "Deleted"; case "R": return "Renamed"; case "??": return "Not tracked by Git (new)"; case "U": return "Merge conflict";
                default: return "";
            }
        }
    }
}
