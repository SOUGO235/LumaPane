using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace LumaPane
{
    // TypedEventHandler<Direct3D11CaptureFramePool, object>. A WinRT delegate
    // has the three IUnknown slots followed by Invoke (no IInspectable slots).
    [ComVisible(true), Guid("51A947F7-79CF-5A3E-A3A5-1289CFA6DFE8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IFrameArrived
    {
        [PreserveSig] int Invoke(IntPtr sender, IntPtr args);
    }

    [ComVisible(true), Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAgileObject { }

    // The free-threaded pool only posts a wake-up. No HWND, COM pointer,
    // permission, frame or D3D context crosses to the callback thread.
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    internal sealed class FrameNotice : IFrameArrived, IAgileObject
    {
        private readonly Dispatcher owner;
        private readonly Action dispatch;
        private Action refresh;
        private int pending; // 0 idle, 1 queued or another frame, 2 drawing

        internal FrameNotice(Action refresh)
        {
            owner = Dispatcher.CurrentDispatcher;
            this.refresh = refresh;
            dispatch = Deliver;
        }

        public int Invoke(IntPtr sender, IntPtr args)
        {
            if (Volatile.Read(ref refresh) != null && Interlocked.Exchange(ref pending, 1) == 0) Post();
            return 0;
        }

        private void Post()
        {
            try { owner.BeginInvoke(DispatcherPriority.Background, dispatch); }
            catch (InvalidOperationException) { Stop(); }
        }

        private void Deliver()
        {
            // Keep the queue closed through a nested message loop. A frame
            // arriving during Present marks one follow-up for after it returns.
            Interlocked.Exchange(ref pending, 2);
            try
            {
                var action = Volatile.Read(ref refresh);
                if (action != null) action();
            }
            finally
            {
                if (Interlocked.CompareExchange(ref pending, 0, 2) == 1 && refresh != null) Post();
            }
        }

        internal void Stop() { Interlocked.Exchange(ref refresh, null); }
    }
}
