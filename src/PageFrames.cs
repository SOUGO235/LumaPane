using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace LumaPane
{
    // One capture/encode thread per wallpaper, independent of each page's
    // acknowledgement time. Only the latest wallpaper packet can be waiting.
    internal sealed class PageFrames : IDisposable
    {
        private sealed class Source
        {
            private readonly EngineWindow window;
            private readonly AutoResetEvent control = new AutoResetEvent(false);
            private readonly HashSet<PageFrames> users = new HashSet<PageFrames>();
            private readonly Thread worker;
            private byte[] latest;
            private int length;
#if LUMAPANE_TESTS
            private long generation;
#endif
            private bool ended;
            private int requested;
            internal Source(EngineWindow live)
            {
                window=live;
                worker=new Thread(Run) { IsBackground=true, Name="LumaPane wallpaper encoder" };
                worker.SetApartmentState(ApartmentState.MTA);
            }
            internal void Subscribe(PageFrames peer)
            {
                lock (this)
                {
                    if (ended) throw new InvalidOperationException("壁纸帧已停止。");
                    users.Add(peer);
                    if (length!=0) peer.available.Set();
                    if (users.Count==1)
                    {
                        requested=peer.rate;
                        try { worker.Start(); }
                        catch { users.Clear(); control.Dispose(); throw; }
                    }
                    else Retune();
                }
            }
            internal void Retune()
            {
                int fastest=0;
                foreach (var p in users) fastest=Math.Max(fastest,p.rate);
                if (requested==fastest) return;
                requested=fastest;
                if (!ended) control.Set();
            }
            internal bool Remove(PageFrames peer)
            {
                lock (this)
                {
                    users.Remove(peer);
                    Retune();
                    return users.Count==0;
                }
            }
            internal void Join() { worker.Join(1100); }
            internal ArraySegment<byte> Read(PageFrames peer)
            {
                lock (this)
                {
                    if (ended) throw new InvalidOperationException("壁纸采集已停止。");
                    if (length==0 || !peer.available.WaitOne(0)) return default(ArraySegment<byte>);
                    peer.available.Reset();
#if LUMAPANE_TESTS
                    peer.Received=generation;
#endif
                    Ensure(ref peer.copy,length);
                    Buffer.BlockCopy(latest,0,peer.copy,0,length);
                    return new ArraySegment<byte>(peer.copy,0,length);
                }
            }

            private void Run()
            {
                try
                {
                    int fps;
                    lock (this) fps=requested;
                    if (fps==0) return;
                    using (var pacer=new FramePacer(control))
                    using (var encoder=new EngineJpeg(window, Hint(fps)))
                    {
                        while (true)
                        {
                            int next;
                            lock (this) next=requested;
                            if (next==0) return;
                            if (next!=fps) { fps=next; encoder.SetRate(Hint(fps)); }
                            pacer.Begin(fps);
                            var bytes=encoder.Read();
                            if (bytes.Count>0)
                            {
                                long now=Stopwatch.GetTimestamp();
                                lock (this)
                                {
                                    length=bytes.Count;
#if LUMAPANE_TESTS
                                    generation++;
#endif
                                    Ensure(ref latest,length);
                                    Buffer.BlockCopy(bytes.Array,bytes.Offset,latest,0,length);
                                    foreach (var p in users) p.Signal(fps,now);
                                }
                            }
                            else if (!window.Alive) return;
                            pacer.Wait(bytes.Count==0);
                        }
                    }
                }
                catch (Exception) { /* Wake every consumer to detach and retry individually. */ }
                finally
                {
                    lock (this)
                    {
                        ended=true;
                        if (latest!=null) Array.Clear(latest,0,latest.Length);
                        length=0;
                        foreach (var p in users) p.available.Set();
                        control.Dispose();
                    }
                }
            }
            // A small margin keeps an asynchronous capture tick from missing
            // the next encode deadline. Unconsumed frames stay on the GPU.
            private static int Hint(int fps) { return fps*3/2; }
        }

        private static readonly Dictionary<EngineWindow,Source> Pool=new Dictionary<EngineWindow,Source>();
        private readonly EngineWindow window;
        private readonly Source shared;
        private readonly int thread=Thread.CurrentThread.ManagedThreadId;
        private readonly ManualResetEvent available=new ManualResetEvent(false);
        private WaitHandle[] events;
        private bool closed;
        private int rate;
        private long due;
        private byte[] copy;
#if LUMAPANE_TESTS
        internal long Received;
        internal bool SharesStream(PageFrames peer) { return ReferenceEquals(shared,peer.shared); }
#endif

        internal PageFrames(EngineWindow live,int fps=30)
        {
            if (live==null || !live.Alive) throw new InvalidOperationException("壁纸窗口已关闭。");
            window=live;
            rate=Profile.ValidFps(fps)?fps:30;
            lock (Pool)
            {
                bool fresh=!Pool.TryGetValue(window,out shared);
                if (fresh) shared=new Source(window);
                try { shared.Subscribe(this); }
                catch { available.Dispose(); throw; }
                if (fresh) Pool.Add(window,shared);
            }
        }

        private static void Ensure(ref byte[] buffer, int length)
        {
            if (buffer==null || buffer.Length<length) buffer=new byte[(length+65535)&~65535];
        }

        private void Signal(int sourceRate,long now)
        {
            long step=Stopwatch.Frequency/rate;
            if (rate<sourceRate && due>now+Stopwatch.Frequency/(2*sourceRate)) return;
            if (due==0 || now-due>step) due=now;
            due+=step;
            available.Set();
        }

        internal void SetRate(int fps)
        {
            Check();
            if (!Profile.ValidFps(fps) || fps==rate) return;
            lock (shared) { rate=fps; due=0; shared.Retune(); }
        }

        private void Check()
        {
            if (closed || thread!=Thread.CurrentThread.ManagedThreadId) throw new InvalidOperationException();
        }

        internal ArraySegment<byte> Next()
        {
            Check();
            return shared.Read(this);
        }

        internal void Wait(WaitHandle changed,int timeout)
        {
            Check();
            if (events==null || !ReferenceEquals(events[0],changed)) events=new WaitHandle[] { changed,available };
            WaitHandle.WaitAny(events,timeout);
        }

        public void Dispose()
        {
            if (closed) return;
            Check();
            closed=true;
            bool last;
            lock (Pool)
            {
                last=shared.Remove(this);
                if (last) Pool.Remove(window);
            }
            available.Dispose();
            if (copy!=null) Array.Clear(copy,0,copy.Length);
            if (last) shared.Join();
        }
    }
}
