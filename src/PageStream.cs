using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace LumaPane
{
    // The two page workers may request the same cover at the same time.
    // Keep only its final JPEG while they use it. Do not cache failures.
    internal sealed class PageCover
    {
        private readonly CatalogCover cover;
        private readonly object gate = new object();
        private volatile byte[] packet;
        internal bool HasPacket { get { return packet != null; } }

        internal PageCover(CatalogCover item) { cover = item; }

        internal ArraySegment<byte> Read()
        {
            lock (gate)
            {
                try
                {
                    if (packet == null)
                    {
                        // Only locally decoded pixels enter the page. Never
                        // forward a file URL, original bytes or metadata.
                        using (var bitmap = Pictures.ToBitmap(cover.Read(true)))
                        using (var jpeg = new PageJpeg())
                        using (var output = new MemoryStream(128 * 1024))
                        {
                            jpeg.Encode(bitmap, output);
                            cover.Verify();
                            packet = output.ToArray();
                        }
                    }
                    else cover.Verify();
                    return new ArraySegment<byte>(packet);
                }
                catch
                {
                    packet = null;
                    throw;
                }
            }
        }
    }

    // One stream per explicitly started client, one frame in flight. The
    // background worker never reads the client: it accepts only an EngineWindow
    // from our renderer pool or the cover of a locally catalogued wallpaper.
    internal sealed class PageStream : IDisposable
    {
        private readonly Thread worker;
        private readonly object signalGate = new object();
        private readonly AutoResetEvent changed = new AutoResetEvent(false);
        private readonly CodexStyle style;
        private volatile Request pending;
        private const int NoShell = 1, Visible = 2, Hidden = 3;
        private const int HiddenProbeMs = 500;
        private volatile bool stopping, ended, drawn;
        private volatile int layout;
        private volatile string problem;
        private int sent;
        private int tenthsPerSecond;
        private long sampleStart;
        private int sampleFrames, sampleRate;
        internal readonly string App;
        internal int Pid { get { return style.Pid; } }
        internal bool Active { get { return !stopping && !ended && style.Alive; } }
        internal bool Presented { get { return Active && layout==Visible && drawn && pending != null; } }
        internal bool Ready { get { int state=layout; return Active && (state==Visible || state==Hidden); } }
        internal bool PageHidden { get { return Active && layout==Hidden; } }
        internal int Frames { get { return Volatile.Read(ref sent); } }
        internal string Activity
        {
            get
            {
                int rate = Volatile.Read(ref tenthsPerSecond);
                return rate == 0 ? "页面分层 · 动态壁纸" :
                    "动态分层 · " + (rate / 10.0).ToString("0.0") + " 帧/秒";
            }
        }
        internal string Status { get { return problem; } }

        // Count only acknowledged canvas draws. No screen sampling, event
        // stream, disk trace or additional call into the client is necessary.
        private void Measure(long now, int rate, bool reset)
        {
            int count=Frames;
            if (reset || sampleRate!=rate || now-sampleStart>=2000)
            {
                int value=reset || sampleRate!=rate ? 0 :
                    (int)Math.Round((count-sampleFrames)*10000.0/Math.Max(1, now-sampleStart));
                Volatile.Write(ref tenthsPerSecond,value);
                sampleStart=now;
                sampleFrames=count;
                sampleRate=rate;
            }
        }

        private sealed class Request
        {
            internal EngineWindow Window;
            internal Wallpaper Project;
            internal SurfaceLook Look;
            internal int Fps;
            internal PageCover Cover;
            internal bool SameSource(Request next)
            {
                return next != null && next.Window == Window && next.Cover == Cover &&
                    Project.Revision == next.Project.Revision &&
                    String.Equals(Project.Project, next.Project.Project, StringComparison.OrdinalIgnoreCase);
            }
        }

        private PageStream(string app, CodexStyle view)
        {
            App = app;
            style = view;
            worker = new Thread(Run) { IsBackground = true, Name = "LumaPane page backdrop" };
            try
            {
                worker.SetApartmentState(ApartmentState.MTA);
                worker.Start();
            }
            catch { changed.Dispose(); throw; }
        }

        internal static PageStream Connect(string app, CodexPipe owned, Func<bool> cancel)
        {
            var view = new CodexStyle(owned, app);
            try
            {
                if (!view.Attach(cancel, 24000) || cancel())
                    throw new InvalidOperationException("未连接到受支持的主界面。请检查客户端版本。");
                return new PageStream(app,view);
            }
            catch { view.Dispose(); throw; }
        }

        internal void Update(Wallpaper project, EngineWindow live, Profile p, PageCover cover)
        {
            bool sourceReady = p.Still ? cover != null && live == null : cover == null && live != null;
            if (!Active || project == null || !p.PageLayer || !p.Enabled || !sourceReady)
            {
                Hide();
                return;
            }
            var next = new Request { Window=live, Project=project, Look=new SurfaceLook(p), Fps=p.PageFps, Cover=cover };
            lock (signalGate)
            {
                if (stopping || ended) return;
                var current = pending;
                if (current != null && current.SameSource(next) && current.Look.Key==next.Look.Key && current.Fps==next.Fps) return;
                pending = next;
                changed.Set();
            }
        }

        internal void Retune(Profile profile)
        {
            var p=pending;
            if (p!=null) Update(p.Project,p.Window,profile,p.Cover);
        }

        internal void Hide()
        {
            lock (signalGate)
            {
                if (stopping || ended || pending == null) return;
                pending=null;
                changed.Set();
            }
        }

        private static void Release(ref PageFrames encoder, ref Request source)
        {
            var current=encoder;
            encoder=null;
            source=null;
            if (current!=null) current.Dispose();
        }

        private bool Reconnect(ref PageFrames encoder, ref Request source)
        {
            // Other subscribers can continue at their own frame caps while
            // this page is waiting for a replacement document.
            Release(ref encoder, ref source);
            layout=0;
            style.Detach();
            drawn = false;
            return !stopping && style.Alive && style.Attach(() => stopping, 9000);
        }

        private void Run()
        {
            PageFrames encoder = null;
            Request source = null;
            var timer=Stopwatch.StartNew();
            long ping=0, nextCheck=0, opened=0;
            int failures=0;
            try
            {
                while (Active)
                {
                    if (pending==null && source!=null)
                    {
                        Release(ref encoder, ref source);
                        if (drawn) style.Hide();
                        drawn=false;
                    }
                    if (layout==0 || timer.ElapsedMilliseconds>=nextCheck)
                    {
                        layout=style.LayoutState();
                        if (layout==0)
                        {
                            if (++failures>3 || !Reconnect(ref encoder, ref source)) break;
                            continue;
                        }
                        nextCheck=timer.ElapsedMilliseconds+(layout==Hidden ? HiddenProbeMs : 1200);
                    }
                    // Visibility is independent of the host's current request.
                    // Keep probing after it releases the last wallpaper source.
                    var req = layout==Visible ? pending : null;
                    if (req == null)
                    {
                        Release(ref encoder, ref source);
                        if (drawn) style.Hide();
                        drawn=false;
                        problem=null;
                        failures=0;
                        changed.WaitOne((int)Math.Max(0L,nextCheck-timer.ElapsedMilliseconds));
                        continue;
                    }
                    long start=timer.ElapsedMilliseconds;
                    try
                    {
                        bool switching = source==null || !source.SameSource(req);
                        if (switching)
                        {
                            Release(ref encoder, ref source);
                            if (drawn) style.Hide();
                            drawn=false;
                            if (req.Window!=null) encoder=new PageFrames(req.Window,req.Fps);
                            opened=timer.ElapsedMilliseconds;
                            source=req;
                        }

                        if (encoder!=null) encoder.SetRate(req.Fps);
                        bool lost = !style.Configure(req.Look);
                        if (!lost)
                        {
                            var jpeg = default(ArraySegment<byte>);
                            if (encoder != null) jpeg=encoder.Next();
                            else if (!drawn) jpeg=req.Cover.Read();
                            // Another page may have rejected this shared revision
                            // while reattaching. Do not renew a stale canvas.
                            else if (!req.Cover.HasPacket) throw new InvalidDataException();

                            // A slider edit can arrive while decoding a large
                            // cover. Reuse these pixels for the same source;
                            // the pending edit wakes the next Configure call.
                            if (stopping || (req!=pending && !req.SameSource(pending))) continue;
                            if (jpeg.Count>0)
                            {
                                if (!style.Present(jpeg,encoder!=null))
                                {
                                    // A page can disappear during JPEG decode. A skipped
                                    // frame does not count as a draw or a broken session.
                                    layout=style.LayoutState();
                                    if (layout==Hidden || layout==NoShell)
                                    {
                                        nextCheck=timer.ElapsedMilliseconds+HiddenProbeMs;
                                        continue;
                                    }
                                    lost=true;
                                }
                                else if (stopping || !req.SameSource(pending))
                                {
                                    Release(ref encoder, ref source);
                                    style.Hide();
                                    drawn=false;
                                    continue;
                                }
                                else
                                {
                                    drawn=true;
                                    Interlocked.Increment(ref sent);
                                    ping=start;
                                    problem=null;
                                    failures=0;
                                }
                            }
                            // A dormant engine can legitimately leave an already
                            // drawn scene unchanged. Only retry a missing first frame.
                            else if (!drawn && encoder!=null && start-opened>5500)
                                throw new TimeoutException("Wallpaper frame unavailable.");
                            else if (drawn && start-ping>2800)
                            {
                                if (style.Renew()!=2) lost=true;
                                ping=start;
                            }
                        }
                        if (lost)
                        {
                            if (++failures>3 || !Reconnect(ref encoder, ref source)) break;
                            continue;
                        }
                        if (encoder!=null) Measure(timer.ElapsedMilliseconds,req.Fps,switching);
                        // Frame arrival, retuning, pause and shutdown all wake this
                        // consumer. Slow pages discard stale frames automatically.
                        if (encoder==null) changed.WaitOne(1600);
                        else encoder.Wait(changed,800);
                    }
                    catch (Exception)
                    {
                        if (!Active) break;
                        Release(ref encoder, ref source);
                        if (drawn) style.Hide();
                        drawn=false;
                        problem=req.Cover==null ? "无法显示此壁纸，可改用静态封面" : "无法读取静态封面，请刷新壁纸库";
                        changed.WaitOne(1800);
                    }
                }
            }
            catch (Exception) { problem="分层连接中断"; }
            finally
            {
                try { if (encoder!=null) encoder.Dispose(); }
                finally
                {
                    try { style.Dispose(); }
                    finally
                    {
                        // Only this worker waits on changed. Close it after the
                        // last wait even when the caller's bounded join expired.
                        lock (signalGate)
                        {
                            drawn=false;
                            pending=null;
                            ended=true;
                            changed.Dispose();
                        }
                    }
                }
            }
        }

        public void Dispose()
        {
            lock (signalGate)
            {
                if (stopping || ended) return;
                stopping=true;
                pending=null;
                changed.Set();
            }
            // A stalled renderer cannot trap the UI. A page-side timeout
            // removes the decoration if a synchronous shutdown was impossible.
            worker.Join(1700);
        }
    }
}
