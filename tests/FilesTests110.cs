// Hallow Files 1.10 tests: live "On Gloam" badges, against the same FAKE Jellyfin on 127.0.0.1 as the 1.9 tests (never the real
// Gloam server, never a real key). A file that reaches Gloam flips to On Gloam by itself, a window that opens after its folder has
// listed (Files restarting) still gets its badges, and a slow server keeps the badges you had and asks again.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace HallowFiles.Tests
{
    public static partial class Run
    {
        static void Live110(FakeJellyfin19 emby)
        {
            int keepStart = GloamWatch.StartSeconds, keepLive = GloamWatch.LiveSeconds, keepTicks = GloamWatch.StartTicks, keepTimeout = JellyfinClient.TimeoutMs;
            int asked = 0; var keepAnswer = Ask.Answer; Ask.Answer = q => { asked++; return false; };
            FakeJellyfin19.E9Arrived = false;
            var dir = Sub("v110 downloads");
            const string e8 = "Tulsa.King.S04E08.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", e9 = "Tulsa.King.S04E09.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv";
            foreach (var f in new[] { e8, e9, "notes.txt" }) File.WriteAllText(Path.Combine(dir, f), "x");

            // 1. the window shows up after the folder has listed (how a restarted Files opens): badges still come, by themselves
            GloamWatch.StartSeconds = 1; GloamWatch.StartTicks = 4; GloamWatch.LiveSeconds = 2;
            var c = Gloam19Controller(emby); emby.Reset();
            var arrivals = new List<string>(); c.Gloam.Arrived = t => arrivals.Add(t);
            var w = TestWindow(c, dir, false); var p = w.Panes[0];
            try
            {
                Func<string, FileEntry> E = n => p.Active.Model.Find(n);
                Ok(!p.Active.Model.Loading && E(e8) != null && E(e8).Gloam == null, "1.10 restart: listed while the window was still hidden, no badge yet");
                w.Show(); WaitFor(() => w.IsLoaded, 5000);
                bool came = WaitFor(() => E(e8).Gloam != null && E(e9).Gloam != null, 8000);
                Ok(came && E(e8).Gloam.State == GloamState.On && E(e9).Gloam.State == GloamState.NotYet, "1.10 restart: once the window is on screen the badges come by themselves (no click, no folder change)");

                // 2. live: S04E09 lands on Gloam -> its badge turns On by itself within a live pass, and a short notice says so
                int livePasses = c.Gloam.LivePasses;
                FakeJellyfin19.E9Arrived = true;
                bool flipped = WaitFor(() => E(e9).Gloam != null && E(e9).Gloam.State == GloamState.On, 10000);
                Ok(flipped && c.Gloam.LivePasses > livePasses, "1.10 live: the new upload turns On Gloam by itself (" + (c.Gloam.LivePasses - livePasses) + " live passes)");
                Ok(arrivals.Count == 1 && arrivals[0] == "Tulsa King S04E09 is on Gloam now", "1.10 live: one notice: " + string.Join(" | ", arrivals));
                Ok(E(e8).Gloam.State == GloamState.On && E("notes.txt").Gloam == null, "1.10 live: the other badges are unchanged, notes.txt still has none");

                // 3. live passes stay cheap: with everything On Gloam, nothing more is asked (the 10-minute cache answers)
                WaitFor(() => !c.Gloam.Busy, 5000); emby.Reset(); int before = c.Gloam.LivePasses;
                WaitFor(() => c.Gloam.LivePasses >= before + 2 && !c.Gloam.Busy, 10000);
                Ok(c.Gloam.LivePasses >= before + 2 && emby.Seen.Count == 0, "1.10 live: two passes with everything On Gloam asked Jellyfin " + emby.Seen.Count + " times (0 expected)");

                // 4. a Not-yet badge is asked again on each pass, and only its own lookups (the episode list), not the whole library
                FakeJellyfin19.E9Arrived = false; c.Gloam.Refresh(); WaitFor(() => !c.Gloam.Busy && E(e9).Gloam != null && E(e9).Gloam.State == GloamState.NotYet, 8000);
                emby.Reset(); before = c.Gloam.LivePasses;
                WaitFor(() => c.Gloam.LivePasses >= before + 1 && !c.Gloam.Busy, 10000);
                Ok(emby.Count("ParentId=s1") >= 1 && emby.Count("SearchTerm=Tulsa King") <= 1 && emby.Seen.Count <= 2, "1.10 live: a not-yet badge re-asks just its own lookups (" + emby.Seen.Count + " requests)");

                // 5. a slow / sleeping server: the badges you had stay, the line says it is trying again, and it does
                JellyfinClient.TimeoutMs = 300; emby.DelayMs = 1500; c.Gloam.Refresh();
                WaitFor(() => c.Gloam.Status != null && c.Gloam.Status.StartsWith("Can't reach"), 10000); DoEvents();
                Ok(c.Gloam.Status != null && c.Gloam.Status.Contains("trying again in a moment"), "1.10 slow server: the quiet line: " + c.Gloam.Status);
                Ok(E(e8).Gloam != null && E(e8).Gloam.State == GloamState.On && E(e9).Gloam != null, "1.10 slow server: the badges you had stay on the files");
                emby.DelayMs = 0; JellyfinClient.TimeoutMs = keepTimeout; FakeJellyfin19.E9Arrived = true;
                Ok(GloamWatch.RetrySeconds <= 20, "1.10 slow server: asked again after " + GloamWatch.RetrySeconds + " s (was 60)");
                Ok(asked == 0, "1.10: no dialog at all");
            }
            finally { emby.DelayMs = 0; JellyfinClient.TimeoutMs = keepTimeout; FakeJellyfin19.E9Arrived = false; Close(w); c.Gloam.Stop(); Ask.Answer = keepAnswer; GloamWatch.StartSeconds = keepStart; GloamWatch.LiveSeconds = keepLive; GloamWatch.StartTicks = keepTicks; }

            // 6. a refused key still clears the badges (they can't be trusted), as in 1.9
            var c2 = Gloam19Controller(emby); var w2 = TestWindow(c2, dir, true); var p2 = w2.Panes[0];
            try
            {
                WaitFor(() => p2.Active.Model.Find(e8).Gloam != null, 8000);
                emby.Token = "a-different-made-up-key"; c2.Gloam.Refresh(); WaitFor(() => c2.Gloam.Status != null && c2.Gloam.Status.StartsWith("Jellyfin didn't accept"), 8000); DoEvents();
                Ok(p2.Active.Model.Find(e8).Gloam == null && c2.Gloam.Status.Contains("no badges for now"), "1.10 refused key: badges cleared: " + c2.Gloam.Status);
            }
            finally { emby.Token = Key19; Close(w2); c2.Gloam.Stop(); }
        }
    }
}
