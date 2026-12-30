using System;
using System.Threading;
using System.Windows.Threading;

namespace LumaPane
{
    // Running only while a visible live GPU background requests 60 Hz.
    // Native capture, GPU work and overlay geometry remain on the UI thread.
    internal sealed class BasePulse : IDisposable
    {
        private readonly Dispatcher ui;
        private readonly Action tick;
        private readonly AutoResetEvent interrupt=new AutoResetEvent(false);
        private readonly Thread worker;
        private int pending;
        private volatile bool stopped;

        internal BasePulse(Dispatcher dispatcher,Action render)
        {
            ui=dispatcher;
            tick=() =>
            {
                try { if (!stopped) render(); }
                finally { Interlocked.Exchange(ref pending,0); }
            };
            worker=new Thread(Run) { Name="LumaPane background cadence", IsBackground=true };
            worker.Start();
        }

        private void Run()
        {
            using (var pacer=new FramePacer(interrupt))
            {
                while (!stopped)
                {
                    pacer.Begin(60);
                    if (!ui.HasShutdownStarted && Interlocked.Exchange(ref pending,1)==0)
                    {
                        // A slow dispatcher can have at most one draw queued.
                        try { ui.BeginInvoke(DispatcherPriority.Background,tick); }
                        catch (InvalidOperationException) { break; }
                    }
                    pacer.Wait(false);
                }
            }
        }

        public void Dispose()
        {
            if (stopped) return;
            stopped=true;
            interrupt.Set();
            if (worker.Join(250)) interrupt.Dispose();
        }
    }
}
