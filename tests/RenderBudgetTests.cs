using System;

namespace LumaPane.Tests
{
    internal static class RenderBudgetTests
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception("Render budget: " + message);
        }

        internal static void Run()
        {
            var b = new RenderBudget(3840);
            for (int t = 0; t < 80; t += 3)
                Require(!b.Observe(t, 99, 4), "a game alone should never lower the tier");
            Require(!b.Observe(81, 98, 70) && !b.Observe(84, 97, 50) && !b.Observe(87, 26, 7),
                "short bursts must not restart playback");
            Require(!b.Observe(90, 99, 59) && !b.Observe(91, 99, 59) && !b.Observe(92, 99, 59),
                "multiple callbacks cannot synthesize sustained pressure");
            Require(b.Observe(95, 98, 68) && b.Width == 1920 && b.Limit == 3840,
                "severe pressure lowers 4K without overwriting the ceiling");
            for (int t = 98; t < 140; t += 3)
                Require(!b.Observe(t, 27, 12), "no immediate bounce");
            Require(b.Observe(140, 27, 12) && b.Width == 2560, "single-step recovery");
            for (int t = 143; t <= 209; t += 3)
                Require(!b.Observe(t, 49, 27), "predicted load is too high to recover 4K");
            for (int t = 212; t < 242; t += 3)
                Require(!b.Observe(t, 20, 5), "wait for sustained spare capacity");
            Require(b.Observe(242, 20, 5) && b.Width == 3840, "recover the selected 4K tier");
            for (int t = 245; t <= 251; t += 3)
                Require(!b.Observe(t, 88, 32), "cooldown after raising the tier");
            Require(b.Observe(254, 88, 32) && b.Width == 2560, "moderate pressure drops one tier");
            for (int t = 257; t < 344; t += 3)
                Require(!b.Observe(t, 3, 1), "backoff after an unsuccessful recovery");
            Require(b.Observe(344, 3, 1) && b.Width == 3840, "a later recovery is allowed");

            foreach (int limit in new[] { 1280, 1920, 2560, 3840 })
            {
                b = new RenderBudget(limit);
                for (int t = 0; t <= 90; t += 3) b.Observe(t, 90, 42);
                Require(b.Width == 1280 && b.Limit == limit, "minimum sustainable tier");
                for (int t = 93; t <= 300; t += 3)
                {
                    b.Observe(t, 20, 9);
                    Require(b.Width <= limit && Preferences.ValidResolution(b.Width), "stay within the user limit");
                }
                Require(b.Width == limit, "fully recovered");
            }

            b = new RenderBudget(3840);
            b.Observe(0, 99, 81);
            b.Observe(3, 99, 81);
            Require(!b.Observe(6, 40, 95) && !b.Observe(9, 98, 78) &&
                !b.Observe(12, 98, 78) && !b.Observe(60, 98, 78), "invalid samples and gaps reset streaks");
            b.BreakSeries();
            Require(!b.Observe(63, 98, 78) && !b.Observe(66, 98, 78), "a suspended source starts a fresh series");
            Require(b.Observe(69, 98, 78) && b.Width == 1920, "new pressure must still be detected");
            b.Restore(3840, 71);
            for (int t = 72; t < 191; t += 3)
                Require(!b.Observe(t, 99, 76) && b.Width == 3840, "failed opening must not trigger a reload loop");
            for (int t = 192; t <= 198; t += 3) b.Observe(t, 99, 76);
            Require(b.Width == 1920, "automatic recovery from the renderer cooldown");
            b = new RenderBudget(3840);
            for (int t = 0; t <= 6; t += 3) b.Observe(t, 91, 69);
            Require(b.Width == 2560, "sustained heavy live scene steps down");
            for (int t = 9; t <= 54; t += 3) b.Observe(t, 46 + t / 3 % 3, 22);
            Require(b.Width == 3840, "allow recovery with stable spare capacity at 46-48 percent");
            using (var q = new AdaptiveQuality(3840))
            {
                Require(q.Tick(2560, 0, true, false, true) == 2560 &&
                    q.Tick(3840, 42, false, true, true) == 3840 &&
                    q.Tick(1280, 42, true, true, true) == 1280 && !q.Available,
                    "manual controls, absent engine and minimum tier do not require the driver");
            }

            var warm = new BackdropManager.WarmSource("project|3840", 10);
            Require(warm.Retain("project|3840", 6009) && !warm.Retain("project|3840", 6010) &&
                !warm.Retain("project|1920", 11) && !warm.Retain("another|3840", 11),
                "grace applies only to an existing matching source");
            warm = new BackdropManager.WarmSource("same", Int32.MaxValue - 100);
            Require(warm.Retain("same", Int32.MinValue + 100) && !warm.Retain("same", Int32.MinValue + 6200),
                "grace survives TickCount overflow");
        }
    }
}
