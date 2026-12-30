using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace LumaPane
{
    // Times are monotonic seconds. The saved width is a ceiling, never replaced
    // by the temporary tier. A short spike or a game alone cannot force a reload.
    internal sealed class RenderBudget
    {
        internal int Limit { get; private set; }
        internal int Width { get; private set; }
        private int hot, cool;
        private double last = -1, lastChange = -1000, lastRaise = -1000;
        private double coolSince, hotSince, retryUp, retryChange;
        private int backoff;

        internal RenderBudget(int limit)
        {
            Width = Limit = Preferences.NormalizeResolution(limit);
        }

        internal void BreakSeries()
        {
            hot = cool = 0;
            last = -1;
        }

        internal void Restore(int workingWidth, double seconds)
        {
            if (workingWidth > Limit || !Preferences.ValidResolution(workingWidth))
                throw new ArgumentOutOfRangeException("workingWidth");
            Width = workingWidth;
            // A renderer failed to open after an automatic switch. Give it
            // one rollback and do not keep reloading a bad tier every poll.
            retryChange = seconds + 120;
            BreakSeries();
        }

        internal static string Label(int width)
        {
            return width == 3840 ? "4K" : (width * 9 / 16) + "p";
        }

        private int NextUp()
        {
            return Math.Min(Limit, Width == 1280 ? 1920 : Width == 1920 ? 2560 : 3840);
        }

        internal bool Observe(double seconds, int total, int engine)
        {
            if (seconds < 0 || Double.IsNaN(seconds) || Double.IsInfinity(seconds) ||
                total < 0 || total > 100 || engine < 0 || engine > total)
            {
                BreakSeries();
                return false;
            }
            if (seconds < retryChange) return false;
            if (last >= 0 && (seconds < last || seconds - last > 8)) BreakSeries();
            if (last >= 0 && seconds - last < 1.5) return false;
            last = seconds;
            bool busy = total >= 84 && engine >= 18 || total >= 75 && engine >= 50;
            if (busy && Width > 1280)
            {
                cool = 0;
                if (hot++ == 0) hotSince = seconds;
                if (hot < 3 || seconds - hotSince < 4 || seconds - lastChange < 10) return false;
                // If a recovery was too optimistic, increase the quiet period
                // before trying again rather than cycling between two tiers.
                if (seconds - lastRaise < 40) backoff = Math.Min(4, backoff + 1);
                else if (seconds - lastRaise > 180) backoff = 0;
                retryUp = seconds + 45 * (1 << backoff);
                Width = Width == 3840 ? (total >= 93 && engine >= 40 ? 1920 : 2560) :
                    Width == 2560 ? 1920 : 1280;
                lastChange = seconds;
                BreakSeries();
                return true;
            }

            hot = 0;
            int next = NextUp();
            // Predict the cost of the higher tier from its pixel ratio. An
            // encoder or a busy desktop can keep a cheap wallpaper from scaling
            // linearly, so reserve headroom for both the desktop and the app.
            double ratio = (double)next / Width;
            if (next == Width || total > 52 || engine > 30 ||
                (total - engine) + engine * ratio * ratio > 78)
            {
                cool = 0;
                return false;
            }
            if (cool++ == 0) coolSince = seconds;
            if (cool < 10 || seconds - coolSince < 30 || seconds < retryUp ||
                seconds - lastChange < 45) return false;
            Width = next;
            lastRaise = lastChange = seconds;
            BreakSeries();
            return true;
        }
    }

    // Reconcile calls Tick on its slow poll. Driver initialization and PDH
    // never run on the UI thread. Only one collection can be in flight.
    internal sealed class AdaptiveQuality : IDisposable
    {
        private struct Reading
        {
            internal int Total, Engine;
            internal double Timestamp;
            internal bool Valid;
        }

        private RenderBudget budget;
        private GpuLoadProbe probe;
        private Task<Reading> work;
        private int enginePid;
        private double due, inactive = -1;
        private long engineBirth;
        private bool discard, disposed;
        internal bool ChangedTier { get; private set; }
        internal int Width { get { return budget.Width; } }
        internal bool Available { get; private set; }

        private static double Now { get { return (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency; } }

        internal AdaptiveQuality(int limit) { budget = new RenderBudget(limit); }

        private void Suspend()
        {
            var retired = probe;
            if (retired != null) Task.Run(() => retired.Dispose());
            probe = null;
            discard = work != null;
            budget.BreakSeries();
            Available = false;
            due = 0;
        }

        private void Reset(int limit, int pid, long birth)
        {
            Suspend();
            enginePid = pid;
            engineBirth = birth;
            budget = new RenderBudget(limit);
            inactive = -1;
        }

        internal void Restore(int width)
        {
            Suspend();
            budget.Restore(width, Now);
        }

        internal int Tick(int limit, int pid, bool automatic, bool playing, bool settled, long birth = 0)
        {
            ChangedTier = false;
            if (disposed) return limit;
            double now = Now;
            if (!automatic || limit <= 1280) pid = 0;
            if (pid == 0) birth = 0;
            if (limit != budget.Limit || pid != enginePid || birth != engineBirth) Reset(limit, pid, birth);
            if (pid <= 0 || !playing)
            {
                Suspend();
                if (inactive < 0) inactive = now;
                // A short task switch retains a useful lower tier.
                if (budget.Width != limit && now - inactive >= 45) Reset(limit, pid, birth);
                return budget.Width;
            }
            if (inactive >= 0 && now - inactive >= 45) Reset(limit, pid, birth);
            inactive = -1;
            if (!settled)
            {
                // Do not count an interval spanning old and new renderers.
                Suspend();
                return budget.Width;
            }

            if (work != null)
            {
                if (!work.IsCompleted)
                {
                    if (now - due > 5) { Available = false; budget.BreakSeries(); }
                    return budget.Width;
                }
                var done = work;
                work = null;
                if (done.IsFaulted) GC.KeepAlive(done.Exception);
                if (!discard && done.Status == TaskStatus.RanToCompletion && done.Result.Valid &&
                    now - done.Result.Timestamp < 6)
                {
                    var sample = done.Result;
                    Available = true;
                    if (budget.Observe(sample.Timestamp, sample.Total, sample.Engine))
                    {
                        ChangedTier = true;
                        Suspend();
                        return budget.Width;
                    }
                }
                else
                {
                    // Missing data is not evidence of headroom. Retain the
                    // current tier until valid readings support a recovery.
                    Available = false;
                    budget.BreakSeries();
                }
                discard = false;
            }
            if (now >= due)
            {
                var sampler = probe ?? (probe = new GpuLoadProbe());
                due = now + 2.5;
                work = Task.Run(() =>
                {
                    var r = new Reading();
                    r.Valid = sampler.Sample(pid, out r.Total, out r.Engine);
                    r.Timestamp = Now;
                    return r;
                });
            }
            return budget.Width;
        }

        public void Dispose()
        {
            disposed = true;
            Suspend();
        }
    }
}
