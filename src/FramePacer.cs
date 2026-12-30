using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace LumaPane
{
    // Each live page source owns a one-shot timer. The whole process (and
    // other applications) keep their existing clock and power settings.
    internal sealed class FramePacer : WaitHandle
    {
        private readonly WaitHandle[] handles;
        private readonly WaitHandle wake;
        private Schedule schedule;
        private bool precise;

        internal FramePacer(WaitHandle interrupt)
        {
            wake=interrupt;
            try
            {
                var timer=CreateWaitableTimerExW(IntPtr.Zero, null, 2 /* HIGH_RESOLUTION */, 0x100002);
                if (timer!=null && !timer.IsInvalid)
                {
                    SafeWaitHandle=timer;
                    handles=new WaitHandle[] { interrupt, this };
                    precise=true;
                }
                else if (timer!=null) timer.Dispose();
            }
            catch (EntryPointNotFoundException) { }
        }

        // Keep deadlines and idle detection on the same monotonic clock.
        // The waitable timer can be interrupted even during the longer idle wait.
        internal struct Schedule
        {
            private long due, missingSince;
            private int rate, empty;
            private bool primed;

            internal void Reset() { due=missingSince=0; }

            internal void Begin(int fps,long now)
            {
                if (rate!=fps) Reset();
                long step=Stopwatch.Frequency/fps;
                if (due==0 || now-due>step)
                {
                    due=now;
                    empty=0;
                }
                // Short retries still belong to the original deadline.
                else if (empty!=0 && now<due) return;
                rate=fps;
                due+=step;
            }

            internal long Delay(bool missing,long now)
            {
                long delay=due-now;
                if (!missing)
                {
                    primed=true;
                    empty=0;
                    missingSince=0;
                    return delay;
                }
                // Keep first-frame latency and slow live sources unchanged.
                // After a quarter second of silence, poll at 20 Hz until
                // delivery resumes. Rebase each time to avoid a catch-up burst.
                if (primed)
                {
                    if (missingSince==0) missingSince=now;
                    else if (now-missingSince>=Stopwatch.Frequency/4)
                    {
                        due=0;
                        return Stopwatch.Frequency/20;
                    }
                }
                if (empty<5) empty++;
                long retry=Stopwatch.Frequency*(empty==1 ? 2 : empty<4 ? 4 : 10)/1000;
                return Math.Min(retry,Math.Max(delay,Stopwatch.Frequency/1000));
            }
        }

        internal void Begin(int fps) { schedule.Begin(fps,Stopwatch.GetTimestamp()); }

        internal void Wait(bool missing)
        {
            long delay=schedule.Delay(missing,Stopwatch.GetTimestamp());
            if (delay<=0) return;
            long ticks=-Math.Max(1L,delay*10000000L/Stopwatch.Frequency);
            if (precise && SetWaitableTimer(SafeWaitHandle,ref ticks,0,IntPtr.Zero,IntPtr.Zero,false))
            {
                if (WaitAny(handles)==0) schedule.Reset();
            }
            else
            {
                precise=false;
                if (wake.WaitOne((int)Math.Max(1,delay*1000/Stopwatch.Frequency))) schedule.Reset();
            }
        }

        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        private static extern SafeWaitHandle CreateWaitableTimerExW(IntPtr attributes, string name, uint flags, uint access);
        [DllImport("kernel32.dll")]
        private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long time, int period, IntPtr callback, IntPtr arg, bool resume);
    }
}
