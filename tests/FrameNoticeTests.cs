using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace LumaPane.Tests
{
    internal static class FrameNoticeTests
    {
        private static void Drain(Dispatcher owner)
        {
            var frame = new DispatcherFrame();
            owner.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }

        internal static void Run()
        {
            var owner = Dispatcher.CurrentDispatcher;
            int draws = 0;
            FrameNotice notice = null;
            notice = new FrameNotice(() =>
            {
                owner.VerifyAccess();
                // The final frame can arrive while the previous one is presenting.
                if (++draws != 1) return;
                notice.Invoke(IntPtr.Zero, IntPtr.Zero);
                Drain(owner);
                if (draws != 1) throw new InvalidOperationException("Reentrant presentation.");
            });

            IntPtr handler = Marshal.GetComInterfaceForObject(notice, typeof(IFrameArrived));
            IntPtr agile = IntPtr.Zero;
            try
            {
                Guid iid = typeof(IAgileObject).GUID;
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(handler, ref iid, out agile));
            }
            finally
            {
                if (agile != IntPtr.Zero) Marshal.Release(agile);
                Marshal.Release(handler);
            }

            var burst = new Thread(() =>
            {
                for (int i = 0; i < 5000; ++i) notice.Invoke(IntPtr.Zero, IntPtr.Zero);
            }) { IsBackground = true };
            burst.Start();
            if (!burst.Join(4000) || draws != 0) throw new InvalidOperationException("Synchronous capture callback.");
            Drain(owner);
            // A nested pump may have already consumed the outer exit marker.
            Drain(owner);
            if (draws != 2) throw new InvalidOperationException("Frame backlog or missing last frame.");

            notice.Invoke(IntPtr.Zero, IntPtr.Zero);
            notice.Stop();
            notice.Invoke(IntPtr.Zero, IntPtr.Zero);
            Drain(owner);
            if (draws != 2) throw new InvalidOperationException("Late delivery after revocation.");
        }
    }
}
