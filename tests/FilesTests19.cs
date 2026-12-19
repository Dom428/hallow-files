// Hallow Files 1.9 tests: "On Gloam" badges. Release-name parsing on many real-world names, name matching without punctuation / "and" /
// "&" / accents, resolutions, the server address, the API key with DPAPI (never in settings.json in plain text, never in status.json),
// and the lookups against a FAKE Jellyfin: an HttpListener on 127.0.0.1 in this test run with a made-up library and a made-up key. The real
// Gloam / Jellyfin server is never contacted (test mode refuses any host but this PC) and no real API key is used.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        const string Key19 = "made-up-test-key-0123456789abcdef";
        static void New19()
        {
            GloamWatch.StartSeconds = 3600; GloamWatch.LiveSeconds = 3600;   // 1.10: the live re-checks stay out of the 1.9 tests (Live110 turns them on)
            Parser19();
            Names19();
            Secret19();
            using (var emby = new FakeJellyfin19())
            {
                Client19(emby);
                Lookup19(emby);
                Window19(emby);
                Settings19(emby);
                Live110(emby);   // tests\FilesTests110.cs
            }
            Unreachable19();
        }

        // ---------------- release names
        static void P19(string name, bool dir, ReleaseKind kind, string title, int year, int season, int episode, int res)
        {
            var r = ReleaseName.Parse(name, dir);
            bool ok = kind == ReleaseKind.None ? r == null
                : r != null && r.Kind == kind && r.Title == title && r.Year == year && r.Season == season && r.Episode == episode && r.Resolution == res;
            Ok(ok, "1.9 parse: " + name + " -> " + (r == null ? "not a release" : r.ToString() + (r.Year > 0 && r.Kind != ReleaseKind.Movie ? " (" + r.Year + ")" : "")));
        }
        static void Parser19()
        {
            var E = ReleaseKind.Episode; var M = ReleaseKind.Movie; var S = ReleaseKind.Season; var T = ReleaseKind.Title; var N = ReleaseKind.None;
            // the examples from the request
            P19("Tulsa.King.S04E08.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", false, E, "Tulsa King", 0, 4, 8, 1080);
            P19("The Tunnel (2011) [1080p] [BluRay] [5.1] [YTS.MX]", true, M, "The Tunnel", 2011, -1, -1, 1080);
            P19("Ghostland.2018.1080p.BluRay.x265-RARBG", true, M, "Ghostland", 2018, -1, -1, 1080);
            P19("12.12.12.S01E04.720p.WEB.x264-GRP.mkv", false, E, "12.12.12", 0, 1, 4, 720);
            P19("Georgie.and.Mandys.First.Marriage", true, T, "Georgie and Mandys First Marriage", 0, -1, -1, 0);
            // series episodes
            P19("The.Last.of.Us.S02E07.2160p.MAX.WEB-DL.DDP5.1.Atmos.DV.HDR.H.265-FLUX.mkv", false, E, "The Last of Us", 0, 2, 7, 2160);
            P19("Doctor.Who.2005.S01E01.Rose.1080p.BluRay.x264.mkv", false, E, "Doctor Who", 2005, 1, 1, 1080);
            P19("Shogun.2024.S01E01.Anjin.1080p.DSNP.WEB-DL.DDP5.1.H.264-NTb.mkv", false, E, "Shogun", 2024, 1, 1, 1080);
            P19("The Office (US) - S05E14 - Lecture Circuit (1) [1080p].mkv", false, E, "The Office (US)", 0, 5, 14, 1080);
            P19("Severance S02E10 Cold Harbor 1080p ATVP WEB-DL DDP5 1 Atmos H 264-FLUX.mkv", false, E, "Severance", 0, 2, 10, 1080);
            P19("the.bear.s03e01.1080p.web.h264-successfulcrab.mkv", false, E, "the bear", 0, 3, 1, 1080);
            P19("Seinfeld.4x08.The.Pez.Dispenser.avi", false, E, "Seinfeld", 0, 4, 8, 0);
            P19("Mr.Robot.S02E01.eps2.0_unm4sk-pt1.tc.1080p.mkv", false, E, "Mr Robot", 0, 2, 1, 1080);
            P19("[EZTV] Abbott.Elementary.S04E10.720p.HEVC.x265-MeGusta.mkv", false, E, "Abbott Elementary", 0, 4, 10, 720);
            P19("www.Torrenting.com - Slow.Horses.S04E06.1080p.WEB.H264-SuccessfulCrab.mkv", false, E, "Slow Horses", 0, 4, 6, 1080);
            P19("Only Murders in the Building - S04E03 - 720p WEB.mkv", false, E, "Only Murders in the Building", 0, 4, 3, 720);
            P19("S.W.A.T.2017.S08E01.1080p.WEB.h264-ETHEL.mkv", false, E, "S.W.A.T", 2017, 8, 1, 1080);
            P19("Georgie.and.Mandys.First.Marriage.S01E05.1080p.WEB.h264-ETHEL.mkv", false, E, "Georgie and Mandys First Marriage", 0, 1, 5, 1080);
            P19("Grey's.Anatomy.S21E07.720p.HDTV.x264-SYNCOPY.mkv", false, E, "Grey's Anatomy", 0, 21, 7, 720);
            P19("Taskmaster.S18E05.1080p.HEVC.x265-MeGusta.mp4", false, E, "Taskmaster", 0, 18, 5, 1080);
            P19("Tulsa.King.S04E08.1080p.HEVC.x265-MeGusta[EZTVx.to]", true, E, "Tulsa King", 0, 4, 8, 1080);   // a release folder of one episode
            var fr = ReleaseName.Parse("Friends.S01E01-E02.720p.BluRay.mkv", false);
            Ok(fr != null && fr.Season == 1 && fr.Episode == 1 && fr.EpisodeEnd == 2 && fr.Label == "Friends S01E01-E02", "1.9 parse: a double episode (S01E01-E02): " + (fr == null ? "null" : fr.Label));
            var fr2 = ReleaseName.Parse("Friends.S01E01E02.720p.mkv", false);
            Ok(fr2 != null && fr2.EpisodeEnd == 2, "1.9 parse: S01E01E02 too");
            // season packs
            P19("Tulsa.King.S04.1080p.WEB.h264-ETHEL", true, S, "Tulsa King", 0, 4, -1, 1080);
            P19("Breaking Bad Season 2 Complete 720p", true, S, "Breaking Bad", 0, 2, -1, 720);
            P19("The.Wire.S01-S05.Complete.1080p.BluRay", true, S, "The Wire", 0, 1, -1, 1080);
            // movies
            P19("1917.2019.1080p.BluRay.x264-SPARKS.mkv", false, M, "1917", 2019, -1, -1, 1080);
            P19("Blade.Runner.2049.2017.2160p.UHD.BluRay.x265.mkv", false, M, "Blade Runner 2049", 2017, -1, -1, 2160);
            P19("2001.A.Space.Odyssey.1968.1080p.BluRay.mkv", false, M, "2001 A Space Odyssey", 1968, -1, -1, 1080);
            P19("Dune.Part.Two.2024.1080p.WEBRip.x265.10bit.AAC5.1-[YTS.MX].mp4", false, M, "Dune Part Two", 2024, -1, -1, 1080);
            P19("Spider-Man.No.Way.Home.2021.720p.BluRay.mkv", false, M, "Spider-Man No Way Home", 2021, -1, -1, 720);
            P19("Amélie (2001) 1080p.mkv", false, M, "Amélie", 2001, -1, -1, 1080);
            P19("Oppenheimer (2023) [2160p] [4K] [WEB] [5.1] [YTS.MX]", true, M, "Oppenheimer", 2023, -1, -1, 2160);
            P19("Godzilla.Minus.One.2023.JAPANESE.1080p.BluRay.x264.mkv", false, M, "Godzilla Minus One", 2023, -1, -1, 1080);
            P19("The.Batman.2022.4K.HDR.DV.mkv", false, M, "The Batman", 2022, -1, -1, 2160);
            P19("Se7en.1995.REMASTERED.1080p.BluRay.mkv", false, M, "Se7en", 1995, -1, -1, 1080);
            P19("Nosferatu (2024).mkv", false, M, "Nosferatu", 2024, -1, -1, 0);
            P19("Mission.Impossible.Dead.Reckoning.Part.One.2023.1080p.WEB-DL.mkv", false, M, "Mission Impossible Dead Reckoning Part One", 2023, -1, -1, 1080);
            P19("Ocean's.Eleven.2001.720p.mkv", false, M, "Ocean's Eleven", 2001, -1, -1, 720);
            P19("Alien.Romulus.2024.2160p.WEB-DL.DDP5.1.Atmos.DV.HDR.H.265-FLUX", true, M, "Alien Romulus", 2024, -1, -1, 2160);
            // only a title (a scene-style show folder, or a title with release tags)
            P19("The.Penguin.Complete.1080p.WEB", true, T, "The Penguin", 0, -1, -1, 1080);
            // not releases: no badge
            P19("Lisbon photos", true, N, null, 0, -1, -1, 0);
            P19("2025 taxes", true, N, null, 0, -1, -1, 0);
            P19("Made Up Show", true, N, null, 0, -1, -1, 0);
            P19("Season 1", true, N, null, 0, -1, -1, 0);
            P19("notes.txt", false, N, null, 0, -1, -1, 0);
            P19("Tulsa.King.S04E08.1080p.nfo", false, N, null, 0, -1, -1, 0);   // not a video
            P19("clip.mp4", false, N, null, 0, -1, -1, 0);
            P19("family.video.mp4", false, N, null, 0, -1, -1, 0);
            P19("song.flac", false, N, null, 0, -1, -1, 0);
            P19("Ghostland.2018.1080p-sample.mkv", false, N, null, 0, -1, -1, 0);
            P19("S01E01.mkv", false, N, null, 0, -1, -1, 0);
            P19("", true, N, null, 0, -1, -1, 0);
            // labels the tooltip uses
            Ok(ReleaseName.Parse("Tulsa.King.S04E08.1080p.mkv", false).Label == "Tulsa King S04E08" && ReleaseName.Parse("Ghostland.2018.1080p.BluRay", true).Label == "Ghostland (2018)" && ReleaseName.Parse("Tulsa.King.S04.1080p", true).Label == "Tulsa King S04", "1.9: labels - Tulsa King S04E08, Ghostland (2018), Tulsa King S04");
            // speed: a big folder's names are parsed off the UI thread, but parsing should still be quick
            var sw = Stopwatch.StartNew(); for (int i = 0; i < 20000; i++) ReleaseName.Parse("Some.Show.S0" + (i % 9 + 1) + "E" + (i % 90 + 10) + ".1080p.WEB.h264-GRP.mkv", false);
            Ok(sw.ElapsedMilliseconds < 4000, "1.9: 20,000 names parsed in " + sw.ElapsedMilliseconds + " ms");
        }

        static void Names19()
        {
            Ok(GloamNames.Same("Georgie and Mandys First Marriage", "Georgie & Mandy's First Marriage"), "1.9: \"Georgie.and.Mandys.First.Marriage\" = \"Georgie & Mandy's First Marriage\"");
            Ok(GloamNames.Same("12.12.12", "12.12.12") && GloamNames.Key("12.12.12") == "12 12 12", "1.9: 12.12.12 matches itself (punctuation ignored)");
            Ok(GloamNames.Same("Amelie", "Amélie") && GloamNames.Same("Amélie", "AMELIE"), "1.9: accents and case don't matter");
            Ok(GloamNames.Same("Mr Robot", "Mr. Robot") && GloamNames.Same("Spider-Man No Way Home", "Spider-Man: No Way Home") && GloamNames.Same("Grey's Anatomy", "Greys Anatomy"), "1.9: dots, colons, dashes and apostrophes don't matter");
            Ok(GloamNames.Same("Law and Order", "Law & Order") && GloamNames.Same("Law Order", "Law & Order"), "1.9: and / & don't matter");
            Ok(GloamNames.Same("Doctor Who", "Doctor Who (2005)") && GloamNames.Same("The Office (US)", "The Office (US)") && GloamNames.Same("Office US", "The Office (US)"), "1.9: the library's \"(2005)\" / \"(US)\" and a leading The");
            Ok(!GloamNames.Same("Tulsa King", "Tulsa") && !GloamNames.Same("Ghost", "Ghostland") && !GloamNames.Same("", ""), "1.9: a part of a name is not a match");
            Ok(GloamNames.Resolution(1920, 1080) == 1080 && GloamNames.Resolution(1920, 800) == 1080 && GloamNames.Resolution(3840, 1600) == 2160 && GloamNames.Resolution(1280, 720) == 720 && GloamNames.Resolution(720, 576) == 576 && GloamNames.Resolution(640, 480) == 480 && GloamNames.Resolution(0, 0) == 0, "1.9: resolutions (a 1920x800 film is 1080p, 3840x1600 is 2160p)");
            Ok(JellyfinClient.NormalizeServer("192.168.1.20:8096") == "http://192.168.1.20:8096" && JellyfinClient.NormalizeServer("http://192.168.1.20:8096/") == "http://192.168.1.20:8096"
                && JellyfinClient.NormalizeServer("http://192.168.1.20:8096/web/index.html") == "http://192.168.1.20:8096" && JellyfinClient.NormalizeServer("http://192.168.1.20:8096/web/#/home") == "http://192.168.1.20:8096"
                && JellyfinClient.NormalizeServer("https://media.example.test/jellyfin/web/") == "https://media.example.test/jellyfin" && JellyfinClient.NormalizeServer("http://192.168.1.20:8096/emby") == "http://192.168.1.20:8096"
                && JellyfinClient.NormalizeServer("localhost:8096") == "http://localhost:8096" && JellyfinClient.NormalizeServer("") == null && JellyfinClient.NormalizeServer("ftp://x") == null && JellyfinClient.NormalizeServer("http://") == null,
                "1.9.1: server addresses (no scheme, a trailing slash, a pasted /web/ page, a base path, an old 1.9 /emby)");
            Ok(Paths.TestMode && JellyfinClient.Allowed("http://127.0.0.1:1234") && JellyfinClient.Allowed("http://localhost:8096") && !JellyfinClient.Allowed("http://192.0.2.10:8096") && !JellyfinClient.Allowed("https://media.example.test"), "1.9: test mode only ever talks to this PC");
            var m = new GloamMatch { State = GloamState.On, Label = "Tulsa King S04E08", GloamRes = 1080, FileRes = 1080 };
            Ok(m.Tip == "Tulsa King S04E08 - on Gloam (1080p)" && m.Text == "On Gloam", "1.9: the tooltip: " + m.Tip);
            var lo = new GloamMatch { State = GloamState.Lower, Label = "Ghostland (2018)", GloamRes = 720, FileRes = 1080 };
            Ok(lo.Tip == "Ghostland (2018) - on Gloam in lower quality (720p; this one is 1080p)" && lo.Text == "On Gloam in lower quality" && lo.Short == "720p", "1.9: lower quality: " + lo.Tip);
            var no = new GloamMatch { State = GloamState.NotYet, Label = "Tulsa King S04E09" };
            Ok(no.Tip == "Tulsa King S04E09 - not on Gloam yet" && no.Text == "Not on Gloam yet", "1.9: not yet: " + no.Tip);
            Ok(new GloamMatch { State = GloamState.On, Label = "Tulsa King S04", Episodes = 8, GloamRes = 1080 }.Tip == "Tulsa King S04 - on Gloam (8 episodes, 1080p)", "1.9: a season pack says how many episodes");
            // the badge colours: readable marks in both looks (3:1 for a graphic)
            var keep = Look.IsLight;
            try
            {
                foreach (var light in new[] { false, true })
                {
                    Look.IsLight = light; Program.LoadTheme(Application.Current);
                    var bg = Look.H(((SolidColorBrush)Ui.Res("Bg")).Color);
                    var on = Look.H(((SolidColorBrush)new GloamMatch { State = GloamState.On }.Fill).Color); var lw = Look.H(((SolidColorBrush)new GloamMatch { State = GloamState.Lower }.Fill).Color);
                    var ny = Look.H(((SolidColorBrush)new GloamMatch { State = GloamState.NotYet }.Stroke).Color); var tx = Look.H(((SolidColorBrush)lo.TextBrush).Color);
                    Ok(Look.Contrast(on, bg) >= 3 && Look.Contrast(lw, bg) >= 3 && Look.Contrast(ny, bg) >= 3 && Look.Contrast(tx, bg) >= 4.5, "1.9: badge colours readable in " + (light ? "light" : "dark") + " (" + Math.Round(Look.Contrast(on, bg), 1) + " / " + Math.Round(Look.Contrast(lw, bg), 1) + " / " + Math.Round(Look.Contrast(ny, bg), 1) + ", text " + Math.Round(Look.Contrast(tx, bg), 1) + ")");
                }
            }
            finally { Look.IsLight = keep; Program.LoadTheme(Application.Current); }
        }

        static void Secret19()
        {
            var p = GloamSecret.Protect(Key19);
            Ok(p != null && p.StartsWith("dpapi:") && p.IndexOf(Key19, StringComparison.Ordinal) < 0 && GloamSecret.Unprotect(p) == Key19, "1.9: the API key round-trips through DPAPI and isn't readable in what's stored");
            Ok(GloamSecret.Unprotect("dpapi:bm90IGEga2V5") == null && GloamSecret.Unprotect(Key19) == null && GloamSecret.Unprotect(null) == null && GloamSecret.Protect("") == null, "1.9: a damaged or plain value gives no key (no error)");
            // settings.json: off by default (1.8 files have no Gloam), and the key only ever encrypted
            var f = Path.Combine(Paths.Dir, "settings.json"); var keepText = File.Exists(f) ? File.ReadAllText(f) : null;
            try
            {
                File.WriteAllText(f, "{\"ShowHidden\":true,\"ShowTorrents\":true}");
                var s = FilesSettings.Load(); s.Fix();
                Ok(!s.GloamOn && s.GloamServer == null && s.GloamKey == null, "1.9: a 1.8 settings.json loads with Gloam off and not set up");
                s.GloamServer = "http://127.0.0.1:9/"; s.GloamKey = GloamSecret.Protect(Key19); s.GloamOn = true; s.Save();
                var txt = File.ReadAllText(f);
                Ok(txt.IndexOf(Key19, StringComparison.Ordinal) < 0 && txt.Contains("dpapi:"), "1.9: settings.json has the key only encrypted");
                var s2 = FilesSettings.Load(); s2.Fix();
                Ok(s2.GloamOn && GloamSecret.Unprotect(s2.GloamKey) == Key19, "1.9: ...and it loads back");
            }
            finally { if (keepText != null) File.WriteAllText(f, keepText); else if (File.Exists(f)) File.Delete(f); }
        }

        // ---------------- a FAKE Jellyfin: Jellyfin's REST paths and fields, a made-up library, a made-up key (127.0.0.1 only)
        sealed class FakeJellyfin19 : IDisposable
        {
            readonly HttpListener http = new HttpListener(); readonly Thread t; public readonly int Port; public string Url { get { return "http://127.0.0.1:" + Port; } }
            public readonly List<string> Seen = new List<string>(); public int DelayMs; public string Token = Key19; public int Unauthorized, UsersAsked, WithoutUser; public bool SawKeyInUrl;
            public FakeJellyfin19()
            {
                var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); Port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
                http.Prefixes.Add("http://127.0.0.1:" + Port + "/"); http.Start();
                t = new Thread(() => { while (http.IsListening) { try { var ctx = http.GetContext(); ThreadPool.QueueUserWorkItem(_ => Serve(ctx)); } catch { break; } } }) { IsBackground = true }; t.Start();
            }
            public int Count(string part) { lock (Seen) return Seen.Count(s => s.Contains(part)); }
            public void Reset() { lock (Seen) Seen.Clear(); Unauthorized = 0; }
            void Serve(HttpListenerContext ctx)
            {
                var q = ctx.Request.Url.PathAndQuery; string body; int code = 200;
                if (q.IndexOf(Key19, StringComparison.OrdinalIgnoreCase) >= 0 || q.IndexOf("api_key", StringComparison.OrdinalIgnoreCase) >= 0) SawKeyInUrl = true;
                if (DelayMs > 0) Thread.Sleep(DelayMs);
                // Jellyfin's header: Authorization: MediaBrowser ..., Token="<key>"
                var auth = ctx.Request.Headers["Authorization"] ?? ""; var tk = Regex.Match(auth, "^MediaBrowser .*Token=\"([^\"]*)\"");
                if (!tk.Success || tk.Groups[1].Value != Token) { code = 401; body = "Access token is invalid or expired."; Interlocked.Increment(ref Unauthorized); }
                else if (q.Split('?')[0].Equals("/Users", StringComparison.OrdinalIgnoreCase)) { Interlocked.Increment(ref UsersAsked); body = "[{\"Id\":\"u-kid\",\"Policy\":{\"IsAdministrator\":false,\"IsDisabled\":false}},{\"Id\":\"u-old\",\"Policy\":{\"IsAdministrator\":true,\"IsDisabled\":true}},{\"Id\":\"u-admin\",\"Policy\":{\"IsAdministrator\":true,\"IsDisabled\":false}}]"; }
                else { lock (Seen) Seen.Add(Uri.UnescapeDataString(q)); if (q.StartsWith("/Items", StringComparison.OrdinalIgnoreCase) && Arg(q, "UserId") == null) Interlocked.Increment(ref WithoutUser); body = Answer(q, out code); }
                try
                {
                    var b = Encoding.UTF8.GetBytes(body); ctx.Response.StatusCode = code; ctx.Response.ContentType = code == 200 ? "application/json" : "text/plain";
                    ctx.Response.ContentLength64 = b.Length; ctx.Response.OutputStream.Write(b, 0, b.Length); ctx.Response.Close();
                }
                catch { }
            }
            sealed class It { public string Id, Name, Type, Series; public bool AdminOnly; public int Year, S = -1, E = -1, EEnd = -1, W, H; }
            public static volatile bool E9Arrived;   // 1.10
            static readonly List<It> Lib = MakeLib();
            static List<It> MakeLib()
            {
                var l = new List<It> {
                    new It { Id = "m1", Name = "The Tunnel", Type = "Movie", Year = 2011, W = 1920, H = 1080 },
                    new It { Id = "m2", Name = "The Tunnel", Type = "Movie", Year = 2019, W = 1280, H = 720 },
                    new It { Id = "m3", Name = "Ghostland", Type = "Movie", Year = 2018, W = 1280, H = 720 },
                    new It { Id = "m4", Name = "1917", Type = "Movie", Year = 2019, W = 3840, H = 1600 },
                    new It { Id = "m5", Name = "Blade Runner 2049", Type = "Movie", Year = 2017, W = 1920, H = 804 },
                    new It { Id = "m6", Name = "Amélie", Type = "Movie", Year = 2001, W = 1920, H = 1040 },
                    new It { Id = "m7", Name = "Dune: Part Two", Type = "Movie", Year = 2024, W = 1920, H = 800 },
                    new It { Id = "m8", Name = "A Christmas Story", Type = "Movie", Year = 1983, W = 1920, H = 1080, AdminOnly = true },   // a folder Jellyfin leaves out without a user
                    new It { Id = "s1", Name = "Tulsa King", Type = "Series", Year = 2022 },
                    new It { Id = "s2", Name = "12.12.12", Type = "Series", Year = 2023 },
                    new It { Id = "s3", Name = "Georgie & Mandy's First Marriage", Type = "Series", Year = 2024 },
                    new It { Id = "s4", Name = "Doctor Who (2005)", Type = "Series", Year = 2005 },
                    new It { Id = "s5", Name = "Doctor Who", Type = "Series", Year = 1963 },
                    new It { Id = "s6", Name = "The Office (US)", Type = "Series", Year = 2005 },
                    new It { Id = "s7", Name = "Friends", Type = "Series", Year = 1994 } };
                for (int i = 1; i <= 8; i++) l.Add(new It { Id = "s1e" + i, Name = "Episode " + i, Type = "Episode", Series = "s1", S = 4, E = i, W = i == 7 ? 1280 : 1920, H = i == 7 ? 720 : 1080 });
                l.Add(new It { Id = "s1e9", Name = "Episode 9", Type = "Episode", Series = "s1", S = 4, E = 9, W = 1920, H = 1080 });   // 1.10: hidden until E9Arrived
                for (int i = 1; i <= 3; i++) l.Add(new It { Id = "s1x" + i, Name = "Episode " + i, Type = "Episode", Series = "s1", S = 3, E = i, W = 1920, H = 1080 });
                for (int i = 1; i <= 6; i++) l.Add(new It { Id = "s2e" + i, Name = "Episode " + i, Type = "Episode", Series = "s2", S = 1, E = i, W = 1280, H = 720 });
                for (int i = 1; i <= 5; i++) l.Add(new It { Id = "s3e" + i, Name = "Episode " + i, Type = "Episode", Series = "s3", S = 1, E = i, W = 1920, H = 1080 });
                l.Add(new It { Id = "s4e1", Name = "Rose", Type = "Episode", Series = "s4", S = 1, E = 1, W = 720, H = 576 });
                l.Add(new It { Id = "s5e1", Name = "An Unearthly Child", Type = "Episode", Series = "s5", S = 1, E = 1, W = 640, H = 480 });
                l.Add(new It { Id = "s6e1", Name = "Lecture Circuit", Type = "Episode", Series = "s6", S = 5, E = 14, W = 1920, H = 1080 });
                l.Add(new It { Id = "s7e1", Name = "The One Where It All Began", Type = "Episode", Series = "s7", S = 1, E = 1, EEnd = 2, W = 1280, H = 720 });
                return l;
            }
            static string Arg(string q, string k) { var m = Regex.Match(q, "[?&]" + k + "=([^&]*)", RegexOptions.IgnoreCase); return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value.Replace("+", " ")) : null; }
            static string Fold(string t) { var n = t.Normalize(NormalizationForm.FormD); var sb = new StringBuilder(); foreach (var ch in n) if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(ch); return sb.ToString().ToLowerInvariant(); }
            static string Json(It i)
            {
                var sb = new StringBuilder("{\"Id\":\"" + i.Id + "\",\"Name\":" + Family.Json(i.Name) + ",\"Type\":\"" + i.Type + "\"");
                if (i.Year > 0) sb.Append(",\"ProductionYear\":" + i.Year);
                if (i.Series != null) sb.Append(",\"SeriesId\":\"" + i.Series + "\",\"ParentIndexNumber\":" + i.S + ",\"IndexNumber\":" + i.E + (i.EEnd > 0 ? ",\"IndexNumberEnd\":" + i.EEnd : ""));
                if (i.W > 0) sb.Append(",\"MediaSources\":[{\"Id\":\"ms" + i.Id + "\",\"MediaStreams\":[{\"Type\":\"Video\",\"Codec\":\"hevc\",\"Width\":" + i.W + ",\"Height\":" + i.H + "},{\"Type\":\"Audio\",\"Codec\":\"eac3\"}]}]");
                return sb.Append("}").ToString();
            }
            static string Answer(string q, out int code)
            {
                code = 200;
                var path = q.Split('?')[0];
                if (path.StartsWith("/emby/", StringComparison.OrdinalIgnoreCase)) { code = 404; return "not found"; }   // Jellyfin has no /emby paths
                if (path.Equals("/System/Info", StringComparison.OrdinalIgnoreCase)) return "{\"ServerName\":\"Fake Gloam\",\"Version\":\"10.11.0\",\"Id\":\"made-up\"}";
                if (!path.Equals("/Items", StringComparison.OrdinalIgnoreCase)) { code = 404; return "not found"; }
                IEnumerable<It> r = Lib.Where(i => i.Id != "s1e9" || E9Arrived);   // 1.10: S04E09 "arrives" on Gloam mid-test
                var user = Arg(q, "UserId"); if (user != "u-admin") r = r.Where(i => !i.AdminOnly);
                var types = Arg(q, "IncludeItemTypes"); if (types != null) r = r.Where(i => types.Split(',').Contains(i.Type));
                var parent = Arg(q, "ParentId"); if (parent != null) r = r.Where(i => i.Series == parent);
                var term = Arg(q, "SearchTerm"); if (term != null) r = r.Where(i => Fold(i.Name).Contains(Fold(term)));   // like Jellyfin: case and accents don't matter
                var years = Arg(q, "Years"); if (years != null) { var ys = years.Split(',').Select(int.Parse).ToList(); r = r.Where(i => ys.Contains(i.Year)); }
                var list = r.ToList();
                return "{\"Items\":[" + string.Join(",", list.Select(Json)) + "],\"TotalRecordCount\":" + list.Count + "}";
            }
            public void Dispose() { try { http.Stop(); http.Close(); } catch { } }
        }

        static void Client19(FakeJellyfin19 emby)
        {
            var cl = new JellyfinClient(emby.Url, Key19);
            Ok(cl.Base == emby.Url && cl.Test() == "Connected to Fake Gloam (Jellyfin 10.11.0)", "1.9.1: Test connection against the fake Jellyfin (no /emby): " + cl.Test());
            var mv = cl.Search("Movie", "The Tunnel", 2011);
            Ok(mv.Count == 1 && mv[0].Year == 2011 && mv[0].Resolution == 1080, "1.9: movies by name and year (the years either side asked too)");
            var se = cl.Search("Series", "Tulsa King", 0);
            Ok(se.Count == 1 && se[0].Id == "s1", "1.9: series by name");
            var eps = cl.Episodes("s1");
            Ok(eps.Count == 11 && eps.Any(e => e.Season == 4 && e.Episode == 8 && e.Resolution == 1080) && eps.Any(e => e.Season == 4 && e.Episode == 7 && e.Resolution == 720), "1.9: the series' episodes with ParentIndexNumber / IndexNumber and their video size");
            Ok(!emby.SawKeyInUrl, "1.9.1: the key goes in Jellyfin's Authorization header, never in the address");
            var hidden = cl.Search("Movie", "A Christmas Story", 1983);
            Ok(hidden.Count == 1 && hidden[0].Id == "m8" && emby.WithoutUser == 0 && emby.UsersAsked == 1, "1.9.1: listed as the (enabled) administrator, so a folder Jellyfin hides without a user is found; the users are asked once");
            bool refused = false; try { new JellyfinClient(emby.Url, "wrong-made-up-key").Test(); } catch (GloamUnreachable e) { refused = e.KeyRefused; }
            Ok(refused && emby.Unauthorized > 0, "1.9: a wrong key: Jellyfin says 401 -> \"didn't accept the API key\"");
            bool noKey = false; try { new JellyfinClient(emby.Url, null).Test(); } catch (GloamUnreachable e) { noKey = e.KeyRefused; }
            Ok(noKey, "1.9: no key: nothing is asked");
            bool blocked = false;
            try { new JellyfinClient("http://192.0.2.10:8096", Key19).Test(); } catch (GloamUnreachable e) { blocked = e.Message.Contains("test mode"); }
            Ok(blocked, "1.9: in test mode another host is refused before any connection");
        }

        static void Lookup19(FakeJellyfin19 emby)
        {
            var cl = new JellyfinClient(emby.Url, Key19);
            var lk = new GloamLookup();
            Func<string, bool, GloamMatch> m = (n, d) => lk.Match(cl, ReleaseName.Parse(n, d));
            Action<string, bool, GloamState, string> want = (n, d, st, tip) => { var g = m(n, d); Ok(g != null && g.State == st && (tip == null || g.Tip == tip), "1.9 lookup: " + n + " -> " + (g == null ? "null" : g.Tip)); };
            want("Tulsa.King.S04E08.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", false, GloamState.On, "Tulsa King S04E08 - on Gloam (1080p)");
            want("Tulsa.King.S04E07.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", false, GloamState.Lower, "Tulsa King S04E07 - on Gloam in lower quality (720p; this one is 1080p)");
            want("Tulsa.King.S04E09.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", false, GloamState.NotYet, "Tulsa King S04E09 - not on Gloam yet");
            want("Tulsa.King.S04E08.720p.WEB.mkv", false, GloamState.On, "Tulsa King S04E08 - on Gloam (1080p)");   // Gloam's is better: on
            want("Tulsa.King.S04.1080p.WEB.h264-ETHEL", true, GloamState.On, "Tulsa King S04 - on Gloam (8 episodes, 1080p)");
            want("Tulsa.King.S05.1080p.WEB.h264-ETHEL", true, GloamState.NotYet, null);
            want("The Tunnel (2011) [1080p] [BluRay] [5.1] [YTS.MX]", true, GloamState.On, "The Tunnel (2011) - on Gloam (1080p)");
            want("The.Tunnel.2019.1080p.WEB", true, GloamState.Lower, "The Tunnel (2019) - on Gloam in lower quality (720p; this one is 1080p)");   // the right year's copy
            want("The.Tunnel.2012.1080p.BluRay", true, GloamState.On, null);   // a year out (release vs Jellyfin's year)
            want("The.Tunnel.2005.1080p.BluRay", true, GloamState.NotYet, null);   // a different film of the same name
            want("Ghostland.2018.1080p.BluRay.x265-RARBG", true, GloamState.Lower, "Ghostland (2018) - on Gloam in lower quality (720p; this one is 1080p)");
            want("1917.2019.1080p.BluRay.x264-SPARKS.mkv", false, GloamState.On, "1917 (2019) - on Gloam (2160p)");
            want("Blade.Runner.2049.2017.2160p.UHD.BluRay.x265.mkv", false, GloamState.Lower, null);
            want("Amelie.2001.1080p.BluRay.mkv", false, GloamState.On, null);
            want("Dune.Part.Two.2024.1080p.WEBRip.x265.10bit.AAC5.1-[YTS.MX].mp4", false, GloamState.On, "Dune Part Two (2024) - on Gloam (1080p)");
            want("12.12.12.S01E04.720p.WEB.x264-GRP.mkv", false, GloamState.On, "12.12.12 S01E04 - on Gloam (720p)");
            want("Georgie.and.Mandys.First.Marriage", true, GloamState.On, "Georgie and Mandys First Marriage - on Gloam");
            want("Georgie.and.Mandys.First.Marriage.S01E05.1080p.WEB.h264-ETHEL.mkv", false, GloamState.On, null);
            want("Georgie.and.Mandys.First.Marriage.S01E06.1080p.WEB.h264-ETHEL.mkv", false, GloamState.NotYet, null);
            want("Doctor.Who.2005.S01E01.Rose.1080p.BluRay.x264.mkv", false, GloamState.Lower, "Doctor Who S01E01 - on Gloam in lower quality (576p; this one is 1080p)");   // the 2005 series, not 1963's
            want("The Office (US) - S05E14 - Lecture Circuit (1) [1080p].mkv", false, GloamState.On, null);
            want("Friends.S01E02.720p.BluRay.mkv", false, GloamState.On, null);   // inside a double episode
            want("Night.Sky.S01E05.1080p.mkv", false, GloamState.NotYet, "Night Sky S01E05 - not on Gloam yet");
            want("Made.Up.Film.2024.1080p.mkv", false, GloamState.NotYet, null);

            // one folder of one show = one series search + one episode list; then the cache
            var fresh = new GloamLookup(); emby.Reset();
            foreach (var n in new[] { "Tulsa.King.S04E07.1080p.mkv", "Tulsa.King.S04E08.1080p.mkv", "Tulsa.King.S04E09.1080p.mkv", "Tulsa.King.S04.1080p", "Tulsa.King.S03E01.1080p.mkv" }) fresh.Match(cl, ReleaseName.Parse(n, n.EndsWith(".mkv") ? false : true));
            Ok(emby.Seen.Count == 2 && emby.Count("IncludeItemTypes=Series") == 1 && emby.Count("ParentId=s1") == 1, "1.9: five Tulsa King releases = 2 requests (" + string.Join(" | ", emby.Seen) + ")");
            emby.Reset(); fresh.Match(cl, ReleaseName.Parse("Tulsa.King.S04E01.1080p.mkv", false));
            Ok(emby.Seen.Count == 0, "1.9: asked again within 10 minutes: from the cache");
            var keepNow = GloamLookup.Now;
            try
            {
                GloamLookup.Now = () => DateTime.UtcNow.AddMinutes(11);
                fresh.Match(cl, ReleaseName.Parse("Tulsa.King.S04E01.1080p.mkv", false));
                Ok(emby.Seen.Count == 2, "1.9: after 10 minutes: asked again");
            }
            finally { GloamLookup.Now = keepNow; }
            emby.Reset(); fresh.Forget(); fresh.Match(cl, ReleaseName.Parse("Tulsa.King.S04E01.1080p.mkv", false));
            Ok(emby.Seen.Count == 2, "1.9: Check again now forgets the answers");
            // the "and / &" fallback: Jellyfin's own search can't find "Georgie and Mandys", so the longest word is asked and names compared here
            emby.Reset(); new GloamLookup().Match(cl, ReleaseName.Parse("Georgie.and.Mandys.First.Marriage", true));
            Ok(emby.Seen.Any(s => s.Contains("SearchTerm=Georgie and Mandys First Marriage")) && emby.Seen.Any(s => s.Contains("SearchTerm=marriage")), "1.9: punctuation-insensitive search: the title, then its longest word");
        }

        static FrameworkElement FindTagged(DependencyObject d, string tag)
        {
            if (d == null) return null;
            var fe = d as FrameworkElement; if (fe != null && tag.Equals(fe.Tag)) return fe;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var r = FindTagged(VisualTreeHelper.GetChild(d, i), tag); if (r != null) return r; }
            return null;
        }
        static Controller Gloam19Controller(FakeJellyfin19 emby)
        {
            var c = new Controller(false, new FakeFileOps()); c.S.ShowTorrents = false;
            c.S.GloamServer = emby == null ? null : emby.Url; c.S.GloamKey = GloamSecret.Protect(Key19); c.S.GloamOn = true;
            return c;
        }
        static void Window19(FakeJellyfin19 emby)
        {
            var dir = Sub("v19 downloads");
            foreach (var d in new[] { "The Tunnel (2011) [1080p] [BluRay] [5.1] [YTS.MX]", "Ghostland.2018.1080p.BluRay.x265-RARBG", "Georgie.and.Mandys.First.Marriage", "Lisbon photos" }) Directory.CreateDirectory(Path.Combine(dir, d));
            foreach (var f in new[] { "Tulsa.King.S04E08.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", "Tulsa.King.S04E09.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", "notes.txt", "clip.mp4", "Night.Sky.S01E05.1080p.mkv" }) File.WriteAllText(Path.Combine(dir, f), "x");
            int asked = 0; var keepAnswer = Ask.Answer; Ask.Answer = q => { asked++; return false; };
            var c = Gloam19Controller(emby); emby.Reset();
            var w = TestWindow(c, dir, true); var p = w.Panes[0];
            try
            {
                Func<string, FileEntry> E = n => p.Active.Model.Find(n);
                WaitFor(() => E("Night.Sky.S01E05.1080p.mkv") != null && E("Night.Sky.S01E05.1080p.mkv").Gloam != null, 8000);
                var ep = E("Tulsa.King.S04E08.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv"); var nx = E("Tulsa.King.S04E09.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv");
                var tun = E("The Tunnel (2011) [1080p] [BluRay] [5.1] [YTS.MX]"); var gh = E("Ghostland.2018.1080p.BluRay.x265-RARBG"); var gm = E("Georgie.and.Mandys.First.Marriage");
                Ok(ep.Gloam != null && ep.GloamTip == "Tulsa King S04E08 - on Gloam (1080p)" && ep.GloamText == "On Gloam", "1.9 window: the episode is on Gloam: " + ep.GloamTip);
                Ok(nx.Gloam != null && nx.Gloam.State == GloamState.NotYet && nx.GloamText == "Not on Gloam yet", "1.9 window: the next episode: not on Gloam yet");
                Ok(tun.Gloam != null && tun.Gloam.State == GloamState.On && gm.Gloam != null && gm.Gloam.State == GloamState.On, "1.9 window: release folders get badges (The Tunnel, Georgie and Mandys First Marriage)");
                Ok(gh.Gloam != null && gh.Gloam.State == GloamState.Lower && gh.GloamShort == "720p", "1.9 window: Ghostland: on Gloam in lower quality (720p next to the mark)");
                Ok(E("notes.txt").Gloam == null && E("clip.mp4").Gloam == null && E("Lisbon photos").Gloam == null, "1.9 window: other files, a home video and a plain folder: no badge");
                // the badge in the list: visible, with its automation name and tooltip
                p.List.ScrollIntoView(ep); p.List.UpdateLayout(); DoEvents();
                var row = p.RowFor(ep); var badge = row == null ? null : FindTagged(row, "gloam-badge");
                Ok(badge != null && badge.IsVisible && AutomationProperties.GetName(badge) == "On Gloam" && (string)badge.ToolTip == "Tulsa King S04E08 - on Gloam (1080p)", "1.9 window: the badge is on the row, with the automation name \"On Gloam\" and the tooltip");
                var row2 = p.RowFor(E("notes.txt")); var b2 = row2 == null ? null : FindTagged(row2, "gloam-badge");
                Ok(b2 != null && !b2.IsVisible, "1.9 window: no badge shown on notes.txt");
                var row3 = p.RowFor(gh); var b3 = row3 == null ? null : FindTagged(row3, "gloam-badge");
                Ok(b3 != null && AutomationProperties.GetName(b3) == "On Gloam in lower quality", "1.9 window: the lower-quality badge's automation name");
                // batched: one series search + one episode list for both Tulsa King files
                Ok(emby.Count("SearchTerm=Tulsa King") == 1 && emby.Count("ParentId=s1") == 1, "1.9 window: one batch for the folder (" + emby.Seen.Count + " requests)");
                // the icons view has the badge too
                p.SetView("icons"); DoEvents(); p.List.ScrollIntoView(gh); p.List.UpdateLayout(); DoEvents();
                var tile = p.List.ItemContainerGenerator.ContainerFromItem(gh) as DependencyObject; var tb = tile == null ? null : FindTagged(tile, "gloam-badge");
                Ok(tb != null && tb.IsVisible && AutomationProperties.GetName(tb) == "On Gloam in lower quality", "1.9 window: the icons view shows the badge");
                p.SetView("details");
                // a new download appears: it gets a badge a moment later
                File.WriteAllText(Path.Combine(dir, "Tulsa.King.S04E07.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv"), "x");
                WaitFor(() => E("Tulsa.King.S04E07.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv") != null && E("Tulsa.King.S04E07.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv").Gloam != null, 8000);
                var e7 = E("Tulsa.King.S04E07.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv");
                Ok(e7 != null && e7.Gloam != null && e7.Gloam.State == GloamState.Lower, "1.9 window: a new file gets its badge (cached series, lower quality)");
                // nothing private leaves memory: status.json and settings.json
                c.WriteStatusNow(); var stj = File.ReadAllText(Path.Combine(Paths.Dir, "status.json"));
                Ok(stj.IndexOf("Tulsa", StringComparison.OrdinalIgnoreCase) < 0 && stj.IndexOf(Key19, StringComparison.Ordinal) < 0 && stj.IndexOf("127.0.0.1", StringComparison.Ordinal) < 0 && stj.IndexOf("Gloam", StringComparison.OrdinalIgnoreCase) < 0, "1.9: status.json has no Gloam names, server or key");
                c.S.Save(); var sj = File.ReadAllText(Path.Combine(Paths.Dir, "settings.json"));
                Ok(sj.IndexOf(Key19, StringComparison.Ordinal) < 0, "1.9: settings.json never has the key in plain text");
                // Check again now: asked again
                emby.Reset(); c.Gloam.Refresh(); WaitFor(() => emby.Seen.Count > 0 && !c.Gloam.Busy, 8000);
                Ok(emby.Seen.Count >= 2 && ep.Gloam != null, "1.9 window: Check again now asks Jellyfin again (" + emby.Seen.Count + " requests)");
                // off: badges go, nothing is asked
                c.SetGloamOn(false); DoEvents();
                Ok(ep.Gloam == null && gh.Gloam == null, "1.9 window: switched off: no badges");
                emby.Reset(); c.Gloam.Kick(); p.Refresh(); WaitFor(() => !p.Active.Model.Loading, 4000); Thread.Sleep(300); DoEvents();
                Ok(emby.Seen.Count == 0 && emby.Unauthorized == 0, "1.9 window: switched off: Jellyfin is never asked");
                c.SetGloamOn(true); WaitFor(() => p.Active.Model.Find("Night.Sky.S01E05.1080p.mkv").Gloam != null, 8000);
                Ok(p.Active.Model.Find("Night.Sky.S01E05.1080p.mkv").Gloam != null, "1.9 window: on again: the badges come back");
                // a slow Jellyfin never slows the listing
                emby.DelayMs = 1500; c.Gloam.Lookup.Forget();
                var sw = Stopwatch.StartNew(); p.Refresh(); WaitFor(() => !p.Active.Model.Loading, 4000); var listMs = sw.ElapsedMilliseconds;
                Ok(listMs < 1200 && p.Active.Model.Find("notes.txt") != null, "1.9 window: with Jellyfin taking 1.5 s per answer the folder still lists in " + listMs + " ms");
                var uiSw = Stopwatch.StartNew(); DoEvents(); Ok(uiSw.ElapsedMilliseconds < 500, "1.9 window: ...and the window stays responsive while Jellyfin is asked");
                WaitFor(() => !c.Gloam.Busy, 30000); emby.DelayMs = 0;
                Ok(asked == 0, "1.9 window: no dialog at all");
            }
            finally { emby.DelayMs = 0; Close(w); c.Gloam.Stop(); Ask.Answer = keepAnswer; }

            // search results get badges too
            var w2 = TestWindow(c, dir, true); var p2 = w2.Panes[0];
            try
            {
                p2.SearchAt(dir, "tulsa"); WaitFor(() => p2.Active.Model != null && p2.Active.Model.IsSearch && !p2.Active.Model.Loading, 8000); DoEvents();
                c.Gloam.Kick(); WaitFor(() => p2.Active.Model.All.Count(e => e.Gloam != null) >= 3, 8000);
                Ok(p2.Active.Model.All.Count(e => e.Gloam != null) >= 3, "1.9: search results get the badges too");
            }
            finally { Close(w2); }
        }

        static void Settings19(FakeJellyfin19 emby)
        {
            var c = new Controller(false, new FakeFileOps()); c.S.ShowTorrents = false; c.S.GloamOn = false; c.S.GloamServer = null; c.S.GloamKey = null;
            var sw = new SettingsWindow(c, null); sw.Go("gloam");
            try
            {
                Ok(!c.Gloam.SetUp && !sw.GloamSwitch.IsEnabled && sw.GloamSwitch.IsChecked != true, "1.9 settings: off and the switch can't turn on until set up");
                Ok(sw.GloamKeyBox is PasswordBox && AutomationProperties.GetName(sw.GloamKeyBox) == "Jellyfin API key" && AutomationProperties.GetName(sw.GloamServerBox) == "Jellyfin server address", "1.9 settings: the key is a masked field; both fields have names for screen readers");
                // Test connection with what's typed (nothing saved yet)
                sw.GloamServerBox.Text = emby.Url; sw.GloamKeyBox.Password = Key19;
                sw.GloamTest.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                WaitFor(() => sw.GloamStatusLine.Text.StartsWith("Connected"), 8000);
                Ok(sw.GloamStatusLine.Text == "Connected to Fake Gloam (Jellyfin 10.11.0)", "1.9 settings: Test connection: " + sw.GloamStatusLine.Text);
                Ok(!c.S.GloamOn && c.S.GloamKey == null, "1.9 settings: testing saves nothing");
                sw.GloamKeyBox.Password = "wrong-made-up-key"; sw.GloamTest.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                WaitFor(() => sw.GloamStatusLine.Text.Contains("API key"), 8000);
                Ok(sw.GloamStatusLine.Text == "Jellyfin didn't accept the API key", "1.9 settings: a wrong key, quietly: " + sw.GloamStatusLine.Text);
                // Save: the key is stored encrypted, the field is cleared, the switch can turn on
                sw.GloamKeyBox.Password = Key19; sw.GloamSave.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Ok(c.Gloam.SetUp && c.S.GloamKey.StartsWith("dpapi:") && GloamSecret.Unprotect(c.S.GloamKey) == Key19 && sw.GloamKeyBox.Password.Length == 0 && sw.GloamSwitch.IsEnabled && !c.S.GloamOn, "1.9 settings: Save stores the key with DPAPI, clears the field; badges stay off until switched on");
                c.SetGloamOn(true); Ok(c.S.GloamOn, "1.9 settings: switched on");
                // a bad address
                sw.Go("gloam"); sw.GloamServerBox.Text = "ftp://nope"; sw.GloamSave.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Ok(sw.GloamStatusLine.Text.StartsWith("That isn't a server address") && c.S.GloamServer == emby.Url, "1.9 settings: a bad address isn't saved");
                // the key is never written in a log or crash report (the data folder has no file with it)
                var crashDir = Path.Combine(Paths.Dir, "crashes");
                var leaks = Directory.GetFiles(Paths.Dir).Concat(Directory.Exists(crashDir) ? Directory.GetFiles(crashDir) : new string[0]).Where(f => { try { return new FileInfo(f).Length < 4 * 1024 * 1024 && File.ReadAllText(f).Contains(Key19); } catch { return false; } }).Select(Path.GetFileName).ToList();
                Ok(leaks.Count == 0, "1.9: no file in the data folder has the key (" + string.Join(", ", leaks) + ")");
            }
            finally { sw.Close(); c.Gloam.Stop(); }
        }

        static void Unreachable19()
        {
            // nothing listens on this port: no badges, no popup, one quiet line in Settings, and no asking again for a while
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
            var dir = Sub("v19 unreachable"); File.WriteAllText(Path.Combine(dir, "Tulsa.King.S04E08.1080p.mkv"), "x"); Directory.CreateDirectory(Path.Combine(dir, "Ghostland.2018.1080p.BluRay"));
            int asked = 0; var keepAnswer = Ask.Answer; Ask.Answer = q => { asked++; return false; };
            var c = Gloam19Controller(null); c.S.GloamServer = "http://127.0.0.1:" + port;
            var w = TestWindow(c, dir, true); var p = w.Panes[0];
            try
            {
                WaitFor(() => c.Gloam.Status != null, 10000); DoEvents();
                Ok(c.Gloam.Status != null && c.Gloam.Status.StartsWith("Can't reach the Jellyfin server"), "1.9 unreachable: one quiet status line: " + c.Gloam.Status);
                Ok(p.Active.Model.All.All(e => e.Gloam == null), "1.9 unreachable: no badges");
                Ok(asked == 0 && p.Active.Model.Error == null, "1.9 unreachable: no popup, no folder error");
                int passes = c.Gloam.Passes; c.Gloam.Kick(); p.Refresh(); WaitFor(() => !p.Active.Model.Loading, 4000); DoEvents();
                Ok(c.Gloam.Passes == passes, "1.9 unreachable: not asked again for a minute (opening folders stays quiet)");
                var sw = new SettingsWindow(c, null); sw.Go("gloam");
                Ok(sw.GloamStatusLine.Text.StartsWith("Can't reach the Jellyfin server"), "1.9 unreachable: Settings > Gloam shows the line");
                sw.Close();
            }
            finally { Close(w); c.Gloam.Stop(); Ask.Answer = keepAnswer; }
        }
    }
}
