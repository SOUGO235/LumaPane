using System;
using System.Diagnostics;
using System.Threading;

namespace LumaPane.Tests
{
    // Exercise the real producer, timer, per-page events and disposal path.
    // Only the GPU encoder is replaced, with one reused, offset packet.
    internal static class PageBackpressureTests
    {
        private sealed class Feed
        {
            private readonly byte[] buffer=new byte[3];
            private int count;
            internal int Reads { get { return Volatile.Read(ref count); } }
            internal ArraySegment<byte> Read()
            {
                buffer[1]=(byte)Interlocked.Increment(ref count);
                return new ArraySegment<byte>(buffer,1,1);
            }
        }

        private static void Require(bool ok,string why)
        {
            if (!ok) throw new InvalidOperationException("Page backpressure: "+why);
        }

        private static ArraySegment<byte> Take(PageFrames peer,WaitHandle cancel)
        {
            long previous=peer.Received;
            peer.Wait(cancel,2500);
            var packet=peer.Next();
            Require(peer.Received>previous && packet.Count==1 && packet.Array[packet.Offset]==(byte)peer.Received,
                "missing, stale or overwritten packet");
            return packet;
        }

        private static void Park(PageFrames peer,Feed feed,int expected)
        {
            Require(SpinWait.SpinUntil(()=>feed.Reads>=expected && peer.Waiting,2500),
                "producer did not sleep with all slots full");
            Require(feed.Reads==expected,"read beyond the last free slot");
        }

        private static void Single(WaitHandle cancel)
        {
            var feed=new Feed();
            var peer=new PageFrames(60,feed.Read);
            using (peer)
            {
                Park(peer,feed,1);
                foreach (int fps in new[] { 15,24,30,45,60,1000 }) peer.SetRate(fps);
                Thread.Sleep(80);
                Require(feed.Reads==1,"a stalled page kept encoding during a rate switch");
                Take(peer,cancel);
                Park(peer,feed,2);
                Take(peer,cancel);
                Park(peer,feed,3);
            }
            peer.Dispose();
            Require(!peer.Running,"last detach failed to wake the sleeping producer");
        }

        private static void Shared(WaitHandle cancel)
        {
            var feed=new Feed();
            using (var slow=new PageFrames(15,feed.Read))
            {
                using (var fast=new PageFrames(60,null,slow))
                {
                    Park(slow,feed,1);
                    // A full 60 Hz slot must not drive intermediate JPEGs while
                    // the only ready page wants 15 Hz. Allow a late first take.
                    var clock=Stopwatch.StartNew();
                    for (int i=1;i<=5;++i)
                    {
                        Take(slow,cancel);
                        Require(slow.Received==i,"encoded for a blocked faster page");
                    }
                    Require(clock.ElapsedMilliseconds>=120,"consumer wake bypassed the lower cap");
                    Park(fast,feed,6);
                    var held=Take(slow,cancel);
                    byte saved=held.Array[held.Offset];
                    for (int i=0;i<7;++i) Take(fast,cancel);
                    Require(held.Array[held.Offset]==saved,"fast page overwrote a slower page's packet");
                    Take(slow,cancel);
                    Require(slow.Received>=fast.Received,"slow page replayed queued packets");
                    fast.SetRate(15);
                    slow.SetRate(45);
                    Take(slow,cancel);
                }
                Take(slow,cancel);
                using (var late=new PageFrames(24,null,slow))
                {
                    Take(late,cancel);
                    Require(late.Received>=slow.Received,"late join replayed old data");
                }
            }
        }

        private static void SwitchDuringRead(WaitHandle cancel)
        {
            var feed=new Feed();
            using (var entered=new ManualResetEvent(false))
            using (var resume=new ManualResetEvent(false))
            using (var first=new PageFrames(15,delegate {
                entered.Set();
                if (!resume.WaitOne(3000)) throw new TimeoutException();
                return feed.Read();
            }))
            {
                Require(entered.WaitOne(2500),"first read did not start");
                using (var other=new PageFrames(60,null,first))
                using (var replacement=new PageFrames(30,new Feed().Read))
                {
                    first.Dispose();
                    Require(!other.SharesStream(replacement),"different sources crossed");
                    Take(replacement,cancel);
                    resume.Set();
                    Take(other,cancel);
                    Park(other,feed,2);
                }
                Require(!first.Running,"detached source left its worker running");
            }
        }

        private static void Failure(WaitHandle cancel)
        {
            var feed=new Feed();
            int attempts=0;
            using (var first=new PageFrames(60,delegate {
                if (++attempts==1) return default(ArraySegment<byte>);
                if (attempts==2) return feed.Read();
                throw new InvalidOperationException("synthetic encoder failure");
            }))
            using (var other=new PageFrames(15,null,first))
            {
                Park(first,feed,1);
                Take(first,cancel);
                Require(SpinWait.SpinUntil(()=>!first.Running,2500),"failed encoder did not stop");
                foreach (var peer in new[] { first,other })
                {
                    bool failed=false;
                    try { peer.Next(); }
                    catch (InvalidOperationException) { failed=true; }
                    Require(failed,"stale packet survived source failure");
                }
            }
        }

        internal static void Run()
        {
            using (var cancel=new ManualResetEvent(false))
            {
                Single(cancel);
                Shared(cancel);
                SwitchDuringRead(cancel);
                Failure(cancel);
            }
        }
    }
}
