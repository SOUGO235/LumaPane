using System;
using System.Diagnostics;

namespace LumaPane.Tests
{
    internal static class BasePacingTests
    {
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        // Drive independent windows with the same virtual dispatcher. No
        // capture handle, desktop session, GPU or real-time waits are used.
        private static void Shared(long interval, int ticksPerSecond, bool jitter)
        {
            long second = Stopwatch.Frequency;
            var normal = new BaseView.Cadence();
            var fast = new BaseView.Cadence();
            int regularCount = 0, fastCount = 0;
            for (long i = 0; i * interval < ticksPerSecond * 10L; i++)
            {
                long now = i * interval * second / ticksPerSecond;
                if (jitter && i % 3 == 1) now += second / 1000;
                if (normal.TryPoll(now, 30, false)) regularCount++;
                if (fast.TryPoll(now, 60, false)) fastCount++;
                Check(!normal.TryPoll(now, 30, false) && !fast.TryPoll(now, 60, false),
                    "A second callback at the same tick duplicated a base frame.");
            }
            Check(regularCount >= 299 && regularCount <= 300, "Normal window cadence: " + regularCount);
            Check(fastCount >= 599 && fastCount <= 600, "Fast window cadence: " + fastCount);
        }

        internal static void Run()
        {
            Shared(1, 60, false);
            Shared(1, 60, true);
            Shared(16, 1000, false);
            Shared(1, 144, true);
            Shared(1, 1000, false);

            long second = Stopwatch.Frequency;
            foreach (int fps in new[] { 30, 60 })
            {
                var schedule = new BaseView.Cadence();
                Check(schedule.TryPoll(0, fps, false), "First frame was delayed.");
                for (int i = 1; i <= fps * 60; ++i)
                {
                    long next = i * second / fps;
                    Check(!schedule.TryPoll(next - 1, fps, false), "A frame arrived before its deadline.");
                    Check(schedule.TryPoll(next, fps, false), "Fractional frame time drifted.");
                }
                long restart = 120 * second;
                Check(schedule.TryPoll(restart, fps, false), "A resumed window waited for a stale deadline.");
                Check(!schedule.TryPoll(restart + second / fps - 1, fps, false), "Idle time banked extra draws.");
                Check(schedule.TryPoll(restart + second / fps, fps, false), "Resume cadence failed.");
                Check(schedule.TryPoll(restart + second / fps, fps, true), "Layout invalidation was throttled.");
                int nextRate = fps == 60 ? 30 : 60;
                Check(schedule.TryPoll(restart + second / fps, nextRate, false), "Rate change was delayed.");
                Check(!schedule.TryPoll(restart + second / fps + 1, nextRate, false), "Rate change duplicated a frame.");
            }
        }
    }
}
