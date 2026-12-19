// Hallow Files 1.9 - "On Gloam": a small badge on video files and release folders saying whether they're already in Gloam's Jellyfin
// library. A release name ("Tulsa.King.S04E08.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", "The Tunnel (2011) [1080p] [BluRay]") is
// parsed into a title plus a year or SxxEyy and a resolution; Jellyfin's REST API (Authorization header, listed as an administrator) is asked for movies by name
// and year, series by name, then the series' episodes (ParentIndexNumber / IndexNumber). Names match without caring about
// punctuation, case, accents or "and" / "&" ("Georgie.and.Mandys.First.Marriage" = "Georgie & Mandy's First Marriage").
// Off until set up (Settings > Gloam). Asked per folder in one batch on a background thread once the folder is listed - never while it
// lists - and the answers are kept for 10 minutes (Settings > Check again now forgets them). Server unreachable or the key refused: no
// badges, no popups, just one quiet line in Settings. The API key is stored with Windows' DPAPI (this Windows user only), shown masked,
// never put in a URL, a log, status.json or a crash report. Tests use a fake Jellyfin on 127.0.0.1 (test mode refuses any other host);
// --snap uses made-up answers and never opens a connection.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowFiles
{
    public enum ReleaseKind { None, Movie, Episode, Season, Title }

    // what a release name says: a title and a year (movie), a season / episode (series), or only a title (a scene-style show folder)
    public sealed class ReleaseInfo
    {
        public ReleaseKind Kind; public string Title; public int Year;   // 0 = no year
        public int Season = -1, Episode = -1, EpisodeEnd = -1;         // EpisodeEnd: S01E01-E02 (-1 = one episode)
        public int Resolution;                                         // 2160 / 1080 / 720 / 576 / 480; 0 = not in the name
        public string Key { get { return GloamNames.Key(Title); } }
        public string SE { get { return "S" + Season.ToString("00") + (Episode >= 0 ? "E" + Episode.ToString("00") + (EpisodeEnd > Episode ? "-E" + EpisodeEnd.ToString("00") : "") : ""); } }
        // what the tooltip calls it: "Tulsa King S04E08", "The Tunnel (2011)", "Tulsa King S04"
        public string Label
        {
            get
            {
                switch (Kind)
                {
                    case ReleaseKind.Movie: return Title + (Year > 0 ? " (" + Year + ")" : "");
                    case ReleaseKind.Episode: case ReleaseKind.Season: return Title + " " + SE;
                    default: return Title;
                }
            }
        }
        public override string ToString() { return Kind + ": " + Label + (Resolution > 0 ? " " + Resolution + "p" : ""); }
    }

    public static class ReleaseName
    {
        static readonly Regex Ep = new Regex(@"(?<![a-z0-9])s(\d{1,2})[ ._-]?e(\d{1,3})(?:[ ._-]?-?[ ._-]?e(\d{1,3}))?(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex EpX = new Regex(@"(?<![a-z0-9])(\d{1,2})x(\d{2,3})(?![a-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex SeasonOnly = new Regex(@"(?<![a-z0-9])(?:s(\d{1,2})|season[ ._-]?(\d{1,2}))(?![a-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Res = new Regex(@"(?<![a-z0-9])(2160|1080|720|576|480)[pi](?![a-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Uhd = new Regex(@"(?<![a-z0-9])(4k|uhd)(?![a-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Tok = new Regex(@"[^ ._\[\]\(\)\{\}]+", RegexOptions.CultureInvariant);
        static readonly Regex Lead = new Regex(@"^\s*(?:(?:\[[^\]]*\]|\{[^}]*\}|\([^)]*\))\s*[-_.]?\s*|(?:www\.)?[a-z0-9-]+\.(?:com|org|net|to|cc|me|io|xyz|se|ws|tv)\s+-\s+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex TrailYear = new Regex(@"^(.*?)[\s._\-]*[\(\[]?((?:19|20)\d\d)[\)\]]?$", RegexOptions.CultureInvariant);
        static readonly HashSet<string> Junk = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "4k", "uhd", "bluray", "blu-ray", "bdrip", "brrip", "bdremux", "remux", "web", "webrip", "web-dl", "webdl", "web-rip", "hdtv", "pdtv", "hdrip", "dvdrip", "dvd", "dvdscr", "dvd5", "dvd9",
            "x264", "x265", "h264", "h265", "h.264", "h.265", "hevc", "avc", "xvid", "divx", "10bit", "8bit", "hdr", "hdr10", "hdr10plus", "dv", "dovi", "sdr",
            "aac", "aac2", "ac3", "eac3", "dts", "dts-hd", "ddp", "ddp2", "ddp5", "dd2", "dd5", "dd+", "atmos", "truehd", "flac", "opus", "mp3",
            "proper", "repack", "rerip", "extended", "unrated", "remastered", "internal", "limited", "imax", "uncut", "directors", "theatrical",
            "amzn", "nf", "dsnp", "hmax", "atvp", "hulu", "pcok", "pmtp", "stan", "itunes", "yts", "yify", "rarbg", "eztv", "eztvx", "multi", "dual", "subbed", "dubbed", "hc", "hdcam", "camrip", "telesync", "complete" };
        static readonly HashSet<string> VideoExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".mov", ".avi", ".wmv", ".webm", ".m4v", ".mpg", ".mpeg", ".ts", ".m2ts", ".mts", ".vob", ".divx", ".flv", ".ogm", ".iso" };
        public static bool IsVideo(string ext) { return ext != null && VideoExt.Contains(ext); }
        static bool IsJunk(string t)
        {
            if (Junk.Contains(t) || Regex.IsMatch(t, @"^\d{3,4}[pi]$", RegexOptions.IgnoreCase)) return true;
            if (Regex.IsMatch(t, @"^(ddp|dd|aac|ac3|eac3|dts|truehd)\d", RegexOptions.IgnoreCase)) return true;
            int d = t.IndexOf('-'); if (d > 0) { var a = t.Substring(0, d); if (Junk.Contains(a) || Regex.IsMatch(a, @"^\d{3,4}[pi]$", RegexOptions.IgnoreCase)) return true; }
            return false;
        }
        static bool IsYear(string t) { int y; return t.Length == 4 && int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out y) && y >= 1900 && y <= DateTime.Now.Year + 1; }

        // a file name (a video's: other files give null) or a folder name -> what it is; null = not a release (no badge)
        public static ReleaseInfo Parse(string name, bool isDir)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var s = name.Trim();
            if (!isDir)
            {
                int dot = s.LastIndexOf('.'); if (dot <= 0) return null;
                if (!IsVideo(s.Substring(dot))) return null;
                s = s.Substring(0, dot);
            }
            if (Regex.IsMatch(s, @"(?<![a-z])sample$", RegexOptions.IgnoreCase) && !isDir) return null;   // "...-sample.mkv"
            for (int i = 0; i < 3; i++) { var m0 = Lead.Match(s); if (!m0.Success || m0.Length >= s.Length) break; s = s.Substring(m0.Length); }
            var r = new ReleaseInfo();
            var rm = Res.Match(s); if (rm.Success) r.Resolution = int.Parse(rm.Groups[1].Value, CultureInfo.InvariantCulture); else if (Uhd.IsMatch(s)) r.Resolution = 2160;

            // series: S04E08 (S01E01-E02), 4x08, or a season pack (S04 / Season 4)
            var em = Ep.Match(s); Match xm = em.Success ? null : EpX.Match(s);
            if (xm != null && xm.Success && xm.Index == 0) xm = null;
            if (em.Success || (xm != null && xm.Success))
            {
                var m = em.Success ? em : xm;
                if (m.Index == 0) return null;
                r.Kind = ReleaseKind.Episode;
                r.Season = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); r.Episode = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                if (em.Success && m.Groups[3].Success) { int e2 = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture); if (e2 > r.Episode) r.EpisodeEnd = e2; }
                return SeriesTitle(r, s.Substring(0, m.Index)) ? r : null;
            }
            var toks = Tok.Matches(s).Cast<Match>().ToList();
            if (toks.Count == 0) return null;
            int junk = -1; for (int i = 1; i < toks.Count; i++) if (IsJunk(toks[i].Value)) { junk = i; break; }
            int end = junk < 0 ? toks.Count : junk;
            // a season pack: "Tulsa.King.S04.1080p", "Show Name Season 2"
            var sm = SeasonOnly.Match(s);
            if (sm.Success && sm.Index > 0 && (junk < 0 || sm.Index < toks[junk].Index))
            {
                r.Kind = ReleaseKind.Season; r.Season = int.Parse(sm.Groups[1].Success ? sm.Groups[1].Value : sm.Groups[2].Value, CultureInfo.InvariantCulture);
                return SeriesTitle(r, s.Substring(0, sm.Index)) ? r : null;
            }
            // a movie: the last year after the first word and before the tags ("1917.2019", "Blade.Runner.2049.2017.1080p")
            int yi = -1; for (int i = 1; i < end; i++) if (IsYear(toks[i].Value)) yi = i;
            if (yi < 0 && junk > 0 && junk < toks.Count && IsYear(toks[junk - 1].Value) && junk - 1 > 0) yi = junk - 1;
            if (yi > 0)
            {
                r.Kind = ReleaseKind.Movie; r.Year = int.Parse(toks[yi].Value, CultureInfo.InvariantCulture);
                r.Title = CleanTitle(s.Substring(0, toks[yi].Index));
                return string.IsNullOrEmpty(r.Title) || GloamNames.Key(r.Title).Length == 0 ? null : r;
            }
            // only a title: a scene-style name ("Georgie.and.Mandys.First.Marriage") or a title followed by release tags
            bool scene = s.IndexOf(' ') < 0 && s.Split('.').Count(p => p.Length > 0) >= 3;
            if (junk > 0 || scene)
            {
                r.Kind = ReleaseKind.Title;
                r.Title = CleanTitle(junk > 0 ? s.Substring(0, toks[junk].Index) : s);
                return string.IsNullOrEmpty(r.Title) || GloamNames.Key(r.Title).Length == 0 ? null : r;
            }
            return null;
        }
        static bool SeriesTitle(ReleaseInfo r, string before)
        {
            var t = CleanTitle(before);
            var ym = TrailYear.Match(t);
            if (ym.Success && ym.Groups[1].Value.Trim().Length > 0) { r.Year = int.Parse(ym.Groups[2].Value, CultureInfo.InvariantCulture); t = CleanTitle(ym.Groups[1].Value); }
            r.Title = t;
            return !string.IsNullOrEmpty(t) && GloamNames.Key(t).Length > 0;
        }
        // "Tulsa.King." -> "Tulsa King"; "12.12.12." -> "12.12.12" (a dot between two digits stays); "Show Name - " -> "Show Name"
        public static string CleanTitle(string t)
        {
            if (t == null) return null;
            t = t.Trim();
            if (t.IndexOf(' ') < 0)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < t.Length; i++)
                {
                    char ch = t[i];
                    if (ch == '.' && i > 0 && i + 1 < t.Length && char.IsDigit(t[i - 1]) && char.IsDigit(t[i + 1])) sb.Append('.');
                    else if (ch == '.' || ch == '_') sb.Append(' ');
                    else sb.Append(ch);
                }
                t = sb.ToString();
                // "S.W.A.T." stays an acronym (single letters that had dots between them)
                t = Regex.Replace(t, @"(?<![A-Za-z0-9])([A-Za-z])( [A-Za-z])+(?![A-Za-z0-9])", m => m.Value.Replace(" ", "."));
            }
            else t = t.Replace('_', ' ');
            t = Regex.Replace(t, @"[\s\-\(\[\{:,]+$", "");
            t = Regex.Replace(t, @"^[\s\-\)\]\}]+", "");
            t = Regex.Replace(t, @"\s{2,}", " ").Trim();
            return t;
        }
    }

    // names compared without case, accents, punctuation, apostrophes, "and" / "&", or a leading "The"
    public static class GloamNames
    {
        public static string Key(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            var n = t.Normalize(NormalizationForm.FormD); var sb = new StringBuilder(n.Length);
            foreach (var ch in n) if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            var s = sb.ToString().ToLowerInvariant().Replace("&", " and ");
            s = Regex.Replace(s, @"['’‘`´]", "");
            s = Regex.Replace(s, @"[^a-z0-9]+", " ");
            var words = s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w != "and").ToList();
            if (words.Count > 1 && words[0] == "the") words.RemoveAt(0);
            return string.Join(" ", words);
        }
        // The library's name, also without a "(2005)" / "(US)" at the end: "Doctor Who (2005)" matches "Doctor.Who.2005.S01E01" and "Doctor.Who.S01E01"
        public static IEnumerable<string> Keys(string embyName)
        {
            var k = Key(embyName); yield return k;
            var m = Regex.Match(embyName ?? "", @"^(.*?)\s*\((?:(?:19|20)\d\d|[A-Za-z]{2})\)\s*$");
            if (m.Success) { var k2 = Key(m.Groups[1].Value); if (k2.Length > 0 && k2 != k) yield return k2; }
        }
        public static bool Same(string releaseTitle, string embyName) { var k = Key(releaseTitle); return k.Length > 0 && Keys(embyName).Contains(k); }
        // a picture's size -> its "p": widths first (a 1920x800 film is 1080p), then heights
        public static int Resolution(int width, int height)
        {
            int w = width >= 3200 ? 2160 : width >= 1800 ? 1080 : width >= 1200 ? 720 : width >= 1000 ? 576 : width > 0 ? 480 : 0;
            int h = height >= 1600 ? 2160 : height >= 900 ? 1080 : height >= 650 ? 720 : height >= 540 ? 576 : height > 0 ? 480 : 0;
            return Math.Max(w, h);
        }
    }

    // ---------------- Jellyfin's REST API (only what the badges need). 1.9 was written for Emby, which Gloam used until
    // November 2026; 1.9.1: Jellyfin's address (no "/emby"), its Authorization header, and the library listed as an
    // administrator - without a user Jellyfin leaves some folders out (370 of Gloam's movies were missing that way).
    public sealed class LibraryItem
    {
        public string Id, Name, Type, SeriesId; public int Year, Season = -1, Episode = -1, EpisodeEnd = -1, Width, Height;
        public int Resolution { get { return GloamNames.Resolution(Width, Height); } }
    }
    public sealed class GloamUnreachable : Exception { public readonly bool KeyRefused; public GloamUnreachable(string msg, bool keyRefused) : base(msg) { KeyRefused = keyRefused; } }

    public sealed class JellyfinClient
    {
        public static Func<string, string> FakeGet;   // --snap: made-up answers (no connection is ever opened)
        public static int TimeoutMs = 5000;
        public readonly string Base; readonly string key;
        public JellyfinClient(string server, string apiKey) { Base = NormalizeServer(server); key = apiKey; }
        // what you type -> "http://host:8096" (no trailing slash; "/web/index.html", "/web/#/home" and an old "/emby" are fine); null = not an address
        public static string NormalizeServer(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim();
            if (!Regex.IsMatch(s, @"^[a-z][a-z0-9+.-]*://", RegexOptions.IgnoreCase)) s = "http://" + s;
            Uri u; if (!Uri.TryCreate(s, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https") || string.IsNullOrEmpty(u.Host)) return null;
            var path = u.AbsolutePath.TrimEnd('/');
            var webAt = path.IndexOf("/web", StringComparison.OrdinalIgnoreCase); if (webAt >= 0 && (path.Length == webAt + 4 || path[webAt + 4] == '/')) path = path.Substring(0, webAt);
            if (path.EndsWith("/emby", StringComparison.OrdinalIgnoreCase)) path = path.Substring(0, path.Length - 5);
            return u.Scheme + "://" + u.Authority + path;
        }
        // tests: only this PC (the fake Jellyfin) - the real Gloam can never be reached from a test run
        public static bool Allowed(string normalized)
        {
            if (normalized == null) return false;
            if (!Paths.TestMode) return true;
            Uri u; if (!Uri.TryCreate(normalized, UriKind.Absolute, out u)) return false;
            return u.IsLoopback;
        }
        public string Get(string pathAndQuery)
        {
            if (Snap.On) { var f = FakeGet; if (f == null) throw new GloamUnreachable("no server (snapshot)", false); var r = f(pathAndQuery); if (r == null) throw new GloamUnreachable("no answer", false); return r; }
            if (Base == null) throw new GloamUnreachable("no server address", false);
            if (string.IsNullOrEmpty(key)) throw new GloamUnreachable("no API key", true);
            if (!Allowed(Base)) throw new GloamUnreachable("test mode: only a server on this PC", false);
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(Base + pathAndQuery);
                req.Method = "GET"; req.Timeout = TimeoutMs; req.ReadWriteTimeout = TimeoutMs; req.Accept = "application/json";
                req.UserAgent = "HallowFiles/" + Program.Version; req.Headers["Authorization"] = "MediaBrowser Client=\"Hallow Files\", Version=\"" + Program.Version + "\", Token=\"" + key + "\""; req.AllowAutoRedirect = true; req.KeepAlive = true;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var st = resp.GetResponseStream())
                using (var rd = new StreamReader(st, Encoding.UTF8)) return rd.ReadToEnd();
            }
            catch (WebException e)
            {
                var hr = e.Response as HttpWebResponse; int code = hr == null ? 0 : (int)hr.StatusCode;
                if (hr != null) try { hr.Close(); } catch { }
                if (code == 401 || code == 403) throw new GloamUnreachable("Jellyfin didn't accept the API key", true);
                if (code > 0) throw new GloamUnreachable("Jellyfin answered " + code, false);
                throw new GloamUnreachable(e.Status == WebExceptionStatus.Timeout ? "no answer in time" : "can't connect", false);
            }
            catch (GloamUnreachable) { throw; }
            catch (Exception) { throw new GloamUnreachable("can't connect", false); }
        }
        static Dictionary<string, object> Obj(string json) { return new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(json); }
        // "Connected to <server name> (Jellyfin 10.11...)"
        public string Test()
        {
            var d = Obj(Get("/System/Info"));
            var name = S(d, "ServerName"); var ver = S(d, "Version");
            return "Connected to " + (string.IsNullOrEmpty(name) ? "Jellyfin" : name) + (string.IsNullOrEmpty(ver) ? "" : " (Jellyfin " + ver + ")");
        }
        const string Fields = "&Fields=MediaSources,MediaStreams";   // ProductionYear, Width / Height, ParentIndexNumber / IndexNumber come by default
        // the administrator the library is listed as (asked once per client; an API key may list the users)
        string user;
        string As()
        {
            if (user == null)
            {
                var all = new JavaScriptSerializer().Deserialize<System.Collections.ArrayList>(Get("/Users")) ?? new System.Collections.ArrayList();
                string first = null;
                foreach (var o in all)
                {
                    var u = o as Dictionary<string, object>; if (u == null) continue;
                    var id = S(u, "Id"); if (string.IsNullOrEmpty(id)) continue;
                    object po; var p = u.TryGetValue("Policy", out po) ? po as Dictionary<string, object> : null;
                    bool admin = p != null && p.ContainsKey("IsAdministrator") && Equals(p["IsAdministrator"], true), off = p != null && p.ContainsKey("IsDisabled") && Equals(p["IsDisabled"], true);
                    if (off) continue;
                    if (admin) { first = id; break; }
                    if (first == null) first = id;
                }
                if (first == null) throw new GloamUnreachable("Jellyfin has no user to list the library as", false);
                user = first;
            }
            return "&UserId=" + Uri.EscapeDataString(user);
        }
        public List<LibraryItem> Search(string type, string term, int year)
        {
            var q = "/Items?Recursive=true&IncludeItemTypes=" + type + "&SearchTerm=" + Uri.EscapeDataString(term) + "&Limit=100" + Fields + As();
            if (year > 0) q += "&Years=" + (year - 1) + "," + year + "," + (year + 1);
            return Items(Get(q));
        }
        public List<LibraryItem> Episodes(string seriesId)
        {
            return Items(Get("/Items?ParentId=" + Uri.EscapeDataString(seriesId) + "&Recursive=true&IncludeItemTypes=Episode&Limit=5000" + Fields + As()));
        }
        public static List<LibraryItem> Items(string json)
        {
            var r = new List<LibraryItem>();
            var d = Obj(json); object il; if (!d.TryGetValue("Items", out il) || !(il is System.Collections.ArrayList)) return r;
            foreach (var o in (System.Collections.ArrayList)il)
            {
                var t = o as Dictionary<string, object>; if (t == null) continue;
                var it = new LibraryItem { Id = S(t, "Id"), Name = S(t, "Name"), Type = S(t, "Type"), SeriesId = S(t, "SeriesId"), Year = I(t, "ProductionYear", 0), Season = I(t, "ParentIndexNumber", -1), Episode = I(t, "IndexNumber", -1), EpisodeEnd = I(t, "IndexNumberEnd", -1), Width = I(t, "Width", 0), Height = I(t, "Height", 0) };
                Video(t, it);
                object ms; if (t.TryGetValue("MediaSources", out ms) && ms is System.Collections.ArrayList) foreach (var src in (System.Collections.ArrayList)ms) { var sd = src as Dictionary<string, object>; if (sd != null) Video(sd, it); }
                if (it.Id != null) r.Add(it);
            }
            return r;
        }
        // the biggest video stream it lists
        static void Video(Dictionary<string, object> d, LibraryItem it)
        {
            object st; if (!d.TryGetValue("MediaStreams", out st) || !(st is System.Collections.ArrayList)) return;
            foreach (var o in (System.Collections.ArrayList)st)
            {
                var m = o as Dictionary<string, object>; if (m == null || !string.Equals(S(m, "Type"), "Video", StringComparison.OrdinalIgnoreCase)) continue;
                int w = I(m, "Width", 0), h = I(m, "Height", 0);
                if (GloamNames.Resolution(w, h) > it.Resolution) { it.Width = w; it.Height = h; }
            }
        }
        static string S(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null; }
        static int I(Dictionary<string, object> d, string k, int def) { object v; try { return d.TryGetValue(k, out v) && v != null ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : def; } catch { return def; } }
    }

    // ---------------- what a badge says
    public enum GloamState { On, NotYet, Lower }
    public sealed class GloamMatch
    {
        public GloamState State; public string Label; public int GloamRes, FileRes, Episodes;
        public List<string> Asked;   // 1.10: the cached answers this badge came from (asked again while it is not On)
        public string Text { get { return State == GloamState.On ? "On Gloam" : State == GloamState.Lower ? "On Gloam in lower quality" : "Not on Gloam yet"; } }
        // "Tulsa King S04E08 - on Gloam (1080p)"
        public string Tip
        {
            get
            {
                switch (State)
                {
                    case GloamState.On: return Label + " - on Gloam" + (Episodes > 0 ? " (" + Fmt.Count(Episodes, "episode") + (GloamRes > 0 ? ", " + GloamRes + "p" : "") + ")" : GloamRes > 0 ? " (" + GloamRes + "p)" : "");
                    case GloamState.Lower: return Label + " - on Gloam in lower quality (" + GloamRes + "p; this one is " + FileRes + "p)";
                    default: return Label + " - not on Gloam yet";
                }
            }
        }
        public string Short { get { return State == GloamState.Lower ? GloamRes + "p" : ""; } }
        public static bool Same(GloamMatch a, GloamMatch b) { if (a == null || b == null) return a == b; return a.State == b.State && a.Label == b.Label && a.GloamRes == b.GloamRes && a.FileRes == b.FileRes && a.Episodes == b.Episodes; }

        // the Gloam mark: a small crescent (filled = on Gloam, amber = lower quality, an outline = not yet)
        static Geometry mark;
        public static Geometry Mark
        {
            get
            {
                if (mark == null)
                {
                    var g = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Point(6, 6), 6, 6), new EllipseGeometry(new Point(9.4, 3.4), 5, 5));
                    mark = g.GetFlattenedPathGeometry(); mark.Freeze();
                }
                return mark;
            }
        }
        public Brush Fill { get { return State == GloamState.On ? Pal.B("#A98BE0") : State == GloamState.Lower ? Pal.B("#E0A030") : Brushes.Transparent; } }
        public Brush Stroke { get { return State == GloamState.NotYet ? Pal.B("#8F88A0") : null; } }
        public Brush TextBrush { get { return Pal.B("#FFB060"); } }
    }

    // ---------------- the lookups: one batch per folder, the answers kept for a while
    public sealed class GloamLookup
    {
        public static int CacheMinutes = 10;
        public static Func<DateTime> Now = () => DateTime.UtcNow;   // tests
        readonly Dictionary<string, KeyValuePair<DateTime, List<LibraryItem>>> cache = new Dictionary<string, KeyValuePair<DateTime, List<LibraryItem>>>();
        public int Requests;   // tests: how many times Jellyfin was asked
        public void Forget() { lock (cache) cache.Clear(); }
        public void Forget(IEnumerable<string> keys) { if (keys == null) return; lock (cache) foreach (var k in keys) cache.Remove(k); }   // 1.10
        [ThreadStatic] static List<string> touched;
        List<LibraryItem> Cached(string k, Func<List<LibraryItem>> ask)
        {
            if (touched != null && !touched.Contains(k)) touched.Add(k);
            lock (cache) { KeyValuePair<DateTime, List<LibraryItem>> v; if (cache.TryGetValue(k, out v) && v.Key > Now()) return v.Value; }
            Interlocked.Increment(ref Requests);
            var got = ask();
            lock (cache) cache[k] = new KeyValuePair<DateTime, List<LibraryItem>>(Now().AddMinutes(CacheMinutes), got);
            return got;
        }
        // name search: the title as it is, then (punctuation, "and" / "&") its longest word - names are compared here, not by Jellyfin
        List<LibraryItem> Find(JellyfinClient cl, string type, string title, int year)
        {
            var key = GloamNames.Key(title);
            Func<List<LibraryItem>, List<LibraryItem>> mine = l => l.Where(i => GloamNames.Keys(i.Name).Contains(key)).ToList();
            var term = title.Trim();
            var hits = mine(Cached("s|" + type + "|" + term.ToLowerInvariant() + "|" + year, () => cl.Search(type, term, year)));
            if (hits.Count > 0) return hits;
            var word = key.Split(' ').Where(w => w.Length >= 3 && w != "the").OrderByDescending(w => w.Length).FirstOrDefault();
            if (word == null || word == term.ToLowerInvariant()) return hits;
            return mine(Cached("s|" + type + "|" + word + "|" + year, () => cl.Search(type, word, year)));
        }
        static LibraryItem PickYear(List<LibraryItem> l, int year)
        {
            if (l.Count == 0) return null;
            if (year <= 0) return l.OrderByDescending(i => i.Resolution).First();
            var exact = l.Where(i => i.Year == year).OrderByDescending(i => i.Resolution).FirstOrDefault(); if (exact != null) return exact;
            return l.Where(i => i.Year == 0 || Math.Abs(i.Year - year) <= 1).OrderByDescending(i => i.Resolution).FirstOrDefault();
        }
        LibraryItem Series(JellyfinClient cl, ReleaseInfo r)
        {
            var l = Find(cl, "Series", r.Title, 0);
            if (l.Count == 0) return null;
            if (r.Year > 0) { var y = l.FirstOrDefault(i => i.Year == r.Year || Regex.IsMatch(i.Name ?? "", "\\(" + r.Year + "\\)")); if (y != null) return y; }
            return l[0];
        }
        List<LibraryItem> Episodes(JellyfinClient cl, LibraryItem series) { return Cached("e|" + series.Id, () => cl.Episodes(series.Id)); }
        static GloamMatch Verdict(ReleaseInfo r, int gloamRes, int episodes)
        {
            var m = new GloamMatch { Label = r.Label, GloamRes = gloamRes, FileRes = r.Resolution, Episodes = episodes, State = GloamState.On };
            if (gloamRes > 0 && r.Resolution > 0 && gloamRes < r.Resolution) m.State = GloamState.Lower;
            return m;
        }
        // one release -> its badge (throws GloamUnreachable when Jellyfin can't be asked)
        public GloamMatch Match(JellyfinClient cl, ReleaseInfo r)
        {
            var keep = touched; touched = new List<string>();
            try { var g = MatchCore(cl, r); if (g != null) g.Asked = touched; return g; }
            finally { touched = keep; }
        }
        GloamMatch MatchCore(JellyfinClient cl, ReleaseInfo r)
        {
            switch (r.Kind)
            {
                case ReleaseKind.Movie:
                {
                    var mv = PickYear(Find(cl, "Movie", r.Title, r.Year), r.Year);
                    return mv == null ? new GloamMatch { Label = r.Label, FileRes = r.Resolution, State = GloamState.NotYet } : Verdict(r, mv.Resolution, 0);
                }
                case ReleaseKind.Episode: case ReleaseKind.Season:
                {
                    var se = Series(cl, r);
                    if (se == null) return new GloamMatch { Label = r.Label, FileRes = r.Resolution, State = GloamState.NotYet };
                    var eps = Episodes(cl, se).Where(e => e.Season == r.Season).ToList();
                    if (r.Kind == ReleaseKind.Season)
                        return eps.Count == 0 ? new GloamMatch { Label = r.Label, FileRes = r.Resolution, State = GloamState.NotYet } : Verdict(r, eps.Max(e => e.Resolution), eps.Count);
                    var ep = eps.Where(e => e.Episode == r.Episode || (e.EpisodeEnd >= r.Episode && e.Episode <= r.Episode)).OrderByDescending(e => e.Resolution).FirstOrDefault();
                    return ep == null ? new GloamMatch { Label = r.Label, FileRes = r.Resolution, State = GloamState.NotYet } : Verdict(r, ep.Resolution, 0);
                }
                case ReleaseKind.Title:
                {
                    var se = Find(cl, "Series", r.Title, 0).FirstOrDefault();
                    if (se != null) return Verdict(r, 0, 0);
                    var mv = PickYear(Find(cl, "Movie", r.Title, 0), 0);
                    return mv == null ? new GloamMatch { Label = r.Label, FileRes = r.Resolution, State = GloamState.NotYet } : Verdict(r, mv.Resolution, 0);
                }
            }
            return null;
        }
    }

    // ---------------- the API key: Windows' DPAPI, this Windows user only (settings.json only ever has the encrypted bytes)
    public static class GloamSecret
    {
        static readonly byte[] Salt = Encoding.UTF8.GetBytes("HallowFiles.Gloam.v1");
        public static string Protect(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            return "dpapi:" + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key), Salt, DataProtectionScope.CurrentUser));
        }
        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored) || !stored.StartsWith("dpapi:")) return null;
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored.Substring(6)), Salt, DataProtectionScope.CurrentUser)); }
            catch { return null; }
        }
    }

    // ---------------- puts the badges on the shown folders' video files and release folders
    public class GloamWatch
    {
        readonly Controller c; readonly Dispatcher ui;
        public readonly GloamLookup Lookup = new GloamLookup();
        int busy; bool again; public int Passes;   // tests
        public string Status { get; private set; }
        public event Action StatusChanged;
        DateTime failedUntil = DateTime.MinValue; public static int RetrySeconds = 20;   // 1.10: was 60
        // 1.10: live - while a folder with badges is on screen, anything not On Gloam yet is asked again every LiveSeconds (a fresh
        // upload shows up within about half a minute), and the first seconds after start are checked often (the window can still be
        // opening when the folder finishes listing, which used to leave a restarted Files with no badges at all)
        public static int LiveSeconds = 30, StartSeconds = 3, StartTicks = 8;
        readonly DispatcherTimer live; int ticks; public int LivePasses;   // tests
        public Action<string> Arrived;   // 1.10: "Tulsa King S04E10 is on Gloam now" (the controller flashes it)
        readonly Dictionary<FolderModel, List<FileEntry>> badged = new Dictionary<FolderModel, List<FileEntry>>();
        readonly DispatcherTimer soon;
        public static int MaxPerFolder = 4000;   // a huge folder: the first this many video files / folders get badges
        public GloamWatch(Controller c, Dispatcher ui)
        {
            this.c = c; this.ui = ui;
            soon = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(1.5) };
            soon.Tick += (s, e) => { soon.Stop(); Kick(); };
            live = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(StartSeconds) };
            live.Tick += (s, e) => { if (++ticks == StartTicks) live.Interval = TimeSpan.FromSeconds(LiveSeconds); Live(); };
            if (!Snap.On) live.Start();
        }
        public bool SetUp { get { return JellyfinClient.NormalizeServer(c.S.GloamServer) != null && !string.IsNullOrEmpty(c.S.GloamKey); } }
        public bool Enabled { get { return c.S.GloamOn && SetUp; } }
        public bool Busy { get { return busy == 1; } }
        JellyfinClient Client() { return new JellyfinClient(c.S.GloamServer, GloamSecret.Unprotect(c.S.GloamKey)); }
        public void Say(string s) { if (s == Status) return; Status = s; var h = StatusChanged; if (h != null) h(); }

        IEnumerable<FolderModel> Shown()
        {
            foreach (var w in c.AllWindows()) foreach (var p in w.Panes) if (p.Active != null && p.Active.Model != null && (p.IsVisible || (Snap.On && p.Visibility == Visibility.Visible))) { var m = p.Active.Model; if (m.Kind == "fs" && !m.Loading) yield return m; }
        }
        // something new appeared in a shown folder: ask a little later (a download can add files one after another)
        public void KickSoon() { if (!Enabled) return; soon.Stop(); soon.Start(); }
        // Settings > Check again now: forget the answers and ask again
        public void Refresh() { Lookup.Forget(); failedUntil = DateTime.MinValue; Kick(); }
        // 1.10: one live pass - forget the answers behind every badge that is not On Gloam (so those are asked again), then badge as usual
        public void Live()
        {
            if (!Enabled || Busy) return;
            LivePasses++;
            foreach (var l in badged.Values) foreach (var e in l) if (e.Gloam != null && e.Gloam.State != GloamState.On) Lookup.Forget(e.Gloam.Asked);
            Kick();
        }
        public void Kick()
        {
            if (!Enabled) { Clear(); if (!c.S.GloamOn) Say(null); return; }
            if (DateTime.UtcNow < failedUntil) return;   // unreachable a moment ago: no badges, and no asking again for a minute
            var models = Shown().ToList();
            foreach (var m in badged.Keys.ToList()) if (!models.Contains(m)) { foreach (var e in badged[m]) e.SetGloam(null); badged.Remove(m); }
            var work = new List<KeyValuePair<FolderModel, FileEntry>>();
            foreach (var m in models)
            {
                int n = 0;
                foreach (var e in m.All) { if (e.Virtual || !(e.IsDir || ReleaseName.IsVideo(e.Ext))) continue; work.Add(new KeyValuePair<FolderModel, FileEntry>(m, e)); if (++n >= MaxPerFolder) break; }
            }
            if (work.Count == 0) return;
            if (Interlocked.Exchange(ref busy, 1) == 1) { again = true; return; }
            Passes++;
            var names = work.Select(kv => new KeyValuePair<string, bool>(kv.Value.Name, kv.Value.IsDir)).ToList();
            var cl = Client();
            Action run = () =>
            {
                var res = new GloamMatch[names.Count]; string fail = null; bool refused = false;
                try
                {
                    // parse here, not on the UI thread; the same release asked once (a folder of one show = one series + one episode list)
                    var parsed = names.Select(nm => ReleaseName.Parse(nm.Key, nm.Value)).ToList();
                    var done = new Dictionary<string, GloamMatch>();
                    for (int i = 0; i < parsed.Count; i++)
                    {
                        var r = parsed[i]; if (r == null) continue;
                        var k = r.Kind + "|" + r.Key + "|" + r.Year + "|" + r.Season + "|" + r.Episode + "|" + r.Resolution;
                        GloamMatch g; if (!done.TryGetValue(k, out g)) { g = Lookup.Match(cl, r); done[k] = g; }
                        if (g != null) res[i] = new GloamMatch { State = g.State, Label = r.Label, GloamRes = g.GloamRes, FileRes = r.Resolution, Episodes = g.Episodes, Asked = g.Asked };
                    }
                }
                catch (GloamUnreachable e) { fail = e.Message; refused = e.KeyRefused; }
                catch (Exception) { fail = "Jellyfin's answer couldn't be read"; }
                Action apply = () =>
                {
                    Interlocked.Exchange(ref busy, 0);
                    if (fail != null)
                    {
                        if (refused) Clear();   // 1.10: a slow or sleeping server keeps the badges you had (asked again shortly); a refused key clears them
                        failedUntil = DateTime.UtcNow.AddSeconds(RetrySeconds);
                        Say((refused ? "Jellyfin didn't accept the API key" : "Can't reach the Jellyfin server (" + fail + ")") + " - " + (refused ? "no badges for now" : "trying again in a moment") + ". Last tried " + DateTime.Now.ToString("t", CultureInfo.CurrentCulture) + ".");
                    }
                    else if (Enabled)
                    {
                        Say("Connected - badges are on. Last checked " + DateTime.Now.ToString("t", CultureInfo.CurrentCulture) + ".");
                        var now = new Dictionary<FolderModel, List<FileEntry>>(); var arrived = new List<string>();
                        for (int i = 0; i < work.Count; i++)
                        {
                            var m = work[i].Key; var e = work[i].Value;
                            if (e.Gloam != null && e.Gloam.State == GloamState.NotYet && res[i] != null && res[i].State != GloamState.NotYet) arrived.Add(res[i].Label);
                            e.SetGloam(res[i]);
                            if (res[i] != null) { List<FileEntry> l; if (!now.TryGetValue(m, out l)) now[m] = l = new List<FileEntry>(); l.Add(e); }
                        }
                        foreach (var m in work.Select(kv => kv.Key).Distinct())
                        {
                            List<FileEntry> before; if (badged.TryGetValue(m, out before)) { List<FileEntry> l; var keep = new HashSet<FileEntry>(now.TryGetValue(m, out l) ? l : new List<FileEntry>()); foreach (var e in before) if (!keep.Contains(e)) e.SetGloam(null); }
                            List<FileEntry> nl; if (now.TryGetValue(m, out nl)) badged[m] = nl; else badged.Remove(m);
                        }
                        arrived = arrived.Distinct().ToList();
                        if (arrived.Count > 0 && Arrived != null) Arrived(arrived.Count == 1 ? arrived[0] + " is on Gloam now" : arrived.Count + " of your files are on Gloam now");
                    }
                    if (again) { again = false; Kick(); }
                };
                if (Snap.On) apply(); else ui.BeginInvoke(apply);
            };
            if (Snap.On) run();   // --snap: made-up answers, at once
            else ThreadPool.QueueUserWorkItem(_ => run());
        }
        public void Clear()
        {
            foreach (var kv in badged) foreach (var e in kv.Value) e.SetGloam(null);
            badged.Clear();
        }
        public void Stop() { soon.Stop(); live.Stop(); }
        // Settings > Test connection (off the UI thread; the answer goes in the quiet status line)
        public void Test(string server, string key, Action<bool, string> done)
        {
            var cl = new JellyfinClient(server, key);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = false; string msg;
                if (cl.Base == null) msg = "That isn't a server address - try http://192.168.1.20:8096";
                else if (string.IsNullOrEmpty(key)) msg = "Add the API key first";
                else
                {
                    try { msg = cl.Test(); ok = true; }
                    catch (GloamUnreachable e) { msg = e.KeyRefused ? "Jellyfin didn't accept the API key" : "Can't reach the Jellyfin server (" + e.Message + ")"; }
                    catch (Exception) { msg = "Jellyfin's answer couldn't be read - is this a Jellyfin server?"; }
                }
                ui.BeginInvoke(new Action(() => { if (ok) failedUntil = DateTime.MinValue; done(ok, msg); }));
            });
        }
    }

    // ---------------- the badge's properties on a list entry
    public sealed partial class FileEntry
    {
        public GloamMatch Gloam;
        public void SetGloam(GloamMatch g)
        {
            bool same = GloamMatch.Same(Gloam, g); Gloam = g; if (same) return;
            foreach (var p in new[] { "GloamVis", "GloamGeo", "GloamFill", "GloamStroke", "GloamTip", "GloamText", "GloamShort", "GloamShortGap", "GloamTextBrush" }) Raise(p);
        }
        public Visibility GloamVis { get { return Gloam == null ? Visibility.Collapsed : Visibility.Visible; } }
        public Geometry GloamGeo { get { return Gloam == null ? null : GloamMatch.Mark; } }
        public Brush GloamFill { get { return Gloam == null ? null : Gloam.Fill; } }
        public Brush GloamStroke { get { return Gloam == null ? null : Gloam.Stroke; } }
        public string GloamTip { get { return Gloam == null ? null : Gloam.Tip; } }
        public string GloamText { get { return Gloam == null ? null : Gloam.Text; } }
        public string GloamShort { get { return Gloam == null ? "" : Gloam.Short; } }
        public Thickness GloamShortGap { get { return Gloam == null || Gloam.Short.Length == 0 ? new Thickness(0) : new Thickness(3, 0, 0, 0); } }
        public Brush GloamTextBrush { get { return Gloam == null ? null : Gloam.TextBrush; } }
    }
}
