using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumaPane
{
    // Call from one thread, using the renderer's BGRA-capable D3D11 device.
    // The caller must verify the named wallpaper source or explicitly opted-in
    // client before creating or using a session. Client frames stay on the GPU.
    internal sealed class WallpaperFrames : IDisposable
    {
        private const int Bgra8Unorm = 87;
        private static readonly Guid Item = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        private static readonly Guid DxgiDevice = new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
        private static readonly Guid SurfaceAccess = new Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
        private static readonly Guid Texture2D = new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C");
        private static readonly Guid Closable = new Guid("30D5A829-7FA4-4026-83BB-D75BAE4EA99E");
        private static readonly Guid Border = new Guid("F2CDD966-22AE-5EA1-9596-3A289344C3BE");
        private bool borderRequested;
        internal bool BorderlessApplied { get; private set; }
        private static readonly Guid Cursor = new Guid("2C39AE40-7D2E-5044-804E-8B6799D4CF9E");
        private static readonly Guid RateLimit = new Guid("67C0EA62-1F85-5061-925A-239BE0AC09CB");
        private readonly int thread = Thread.CurrentThread.ManagedThreadId;
        private readonly IntPtr maskWindow;
        private int sourceRate;
        private FrameNotice notice;
        private long token;
        private bool notificationUnavailable;
        private long lastClientFrame;
        private Size size, requested;
        private int lastChange;
        private bool settling;
        private IntPtr device, item, pool, session, context, texture, nativeDevice;
        private bool suspended;
        private bool initialized, disposed;
        private GetObject next;
        private GetSize itemSize;
        private ResizePool recreate;
        private CopyTexture copy;

        internal WallpaperFrames(IntPtr hwnd, IntPtr d3d11Device, int width, int height, int rate = 30)
        {
            if (width <= 0 || height <= 0) throw new ArgumentException("Expected positive dimensions.");
            if (rate < 1 || rate > 120) throw new ArgumentOutOfRangeException("rate");
            sourceRate = rate;
            size = new Size { Width = width, Height = height };
            Start(hwnd, d3d11Device);
        }

        private WallpaperFrames(IntPtr hwnd, IntPtr d3d11Device, int rate, bool borderless)
        {
            if (rate != 30 && rate != 60) throw new ArgumentOutOfRangeException("rate");
            maskWindow = hwnd;
            borderRequested = borderless;
            sourceRate = rate;
            Start(hwnd, d3d11Device);
        }

        internal static WallpaperFrames ForMask(IntPtr handle, IntPtr device, int rate = 60, bool borderless = false)
        {
            return new WallpaperFrames(handle, device, rate, borderless);
        }

        internal bool IsMask { get { return maskWindow != IntPtr.Zero; } }

        // Empty while hidden or settling after successive resize requests.
        // Only a nonzero texture result makes a newly sized frame drawable.
        internal System.Drawing.Size FrameSize
        {
            get { return disposed || suspended || settling ? System.Drawing.Size.Empty : new System.Drawing.Size(size.Width, size.Height); }
        }

        private void Start(IntPtr hwnd, IntPtr d3d11Device)
        {
            if (hwnd == IntPtr.Zero || d3d11Device == IntPtr.Zero)
                throw new ArgumentException("Expected a verified HWND and a D3D11 device.");
            Check(RoInitialize(Thread.CurrentThread.GetApartmentState() == ApartmentState.STA ? 0 : 1));
            initialized = true;
            try { Open(hwnd, d3d11Device); }
            catch { Dispose(); throw; }
        }

        private void Open(IntPtr hwnd, IntPtr d3d11Device)
        {
            IntPtr factory = IntPtr.Zero, dxgi = IntPtr.Zero, options = IntPtr.Zero;
            try
            {
                factory = Factory("GraphicsCaptureItem", "3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
                Guid iid = Item;
                Check(Method<ForWindow>(factory, 3)(factory, hwnd, ref iid, out item));
                Release(ref factory);

                if (maskWindow != IntPtr.Zero)
                {
                    Size bounds;
                    itemSize = Method<GetSize>(item, 7);
                    Check(itemSize(item, out bounds));
                    if (bounds.Width <= 0 || bounds.Height <= 0)
                        throw new InvalidOperationException("Window has no drawable area.");
                    size = requested = bounds;
                    lastChange = unchecked(Environment.TickCount - 100);
                }
                Marshal.AddRef(d3d11Device);
                nativeDevice = d3d11Device;
                dxgi = Query(d3d11Device, DxgiDevice);
                Check(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out device));
                Method<GetContext>(d3d11Device, 40)(d3d11Device, out context);
                copy = Method<CopyTexture>(context, 47);
                factory = Factory("Direct3D11CaptureFramePool", "589B103F-6BBC-5DF5-A991-02E28B3B66D5");
                Check(Method<NewPool>(factory, 6)(factory, device, Bgra8Unorm, 2, size, out pool));
                if (maskWindow != IntPtr.Zero) recreate = Method<ResizePool>(pool, 6);
                next = Method<GetObject>(pool, 7);
                Check(Method<NewSession>(pool, 10)(pool, item, out session));
                // Never start with a cursor in the wallpaper. Older systems without
                // IGraphicsCaptureSession2 fall back to the existing DWM path.
                options = Query(session, Cursor);
                Check(Method<SetFlag>(options, 7)(options, 0));
                Release(ref options);

                // IGraphicsCaptureSession5 is optional. Keep the default interval
                // if Windows has no setter or rejects this per-session hint.
                HintRate(sourceRate);
                if (borderRequested) ApplyBorder();
                Check(Method<Simple>(session, 6)(session));
            }
            finally
            {
                Release(ref factory); Release(ref dxgi); Release(ref options);
            }
        }

        // Only the desktop UI may opt a client into this request. No change
        // to OS privacy policy and no permission prompts from the render loop.
        internal void SetBorderless(bool enabled)
        {
            if (disposed || !IsMask || enabled == borderRequested) return;
            VerifyThread();
            borderRequested = enabled;
            ApplyBorder();
        }

        private void ApplyBorder()
        {
            BorderlessApplied = false;
            IntPtr options = IntPtr.Zero;
            Guid iid = Border;
            try
            {
                if (Marshal.QueryInterface(session, ref iid, out options) < 0) return;
                bool hide = borderRequested && BorderAllowed();
                byte required;
                if (Method<SetFlag>(options, 7)(options, (byte)(hide ? 0 : 1)) >= 0 &&
                    Method<GetFlag>(options, 6)(options, out required) >= 0)
                    BorderlessApplied = hide && required == 0;
            }
            finally { Release(ref options); }
        }

        // AppCapability.CheckAccess is read-only. Desktop builds without this
        // capability continue to show the system border, even if opted in.
        private static bool BorderAllowed()
        {
            const string type = "Windows.Security.Authorization.AppCapabilityAccess.AppCapability";
            const string capability = "graphicsCaptureWithoutBorder";
            var iid = new Guid("7C353E2A-46EE-44E5-AF3D-6AD3FC49BD22");
            IntPtr key = IntPtr.Zero, name = IntPtr.Zero, factory = IntPtr.Zero, app = IntPtr.Zero;
            try
            {
                int status;
                return WindowsCreateString(type, type.Length, out key) >= 0 &&
                    RoGetActivationFactory(key, ref iid, out factory) >= 0 &&
                    WindowsCreateString(capability, capability.Length, out name) >= 0 &&
                    Method<CreateCapability>(factory, 8)(factory, name, out app) >= 0 &&
                    Method<CheckCapability>(app, 9)(app, out status) >= 0 && status == 4; // Allowed
            }
            finally
            {
                Release(ref app); Release(ref factory);
                if (name != IntPtr.Zero) WindowsDeleteString(name);
                if (key != IntPtr.Zero) WindowsDeleteString(key);
            }
        }

        // Only already-authorized client views can follow the free-threaded
        // pool. Never accelerate the shared wallpaper or the page encoder.
        internal bool Following { get { return notice != null; } }

        // Prefer the next client frame to an extra wallpaper-only present
        // within 8 ms of a client update. With no new input, the regular
        // coordinator will still present the wallpaper on its next tick.
        internal bool RecentClientFrame
        {
            get { return Following && System.Diagnostics.Stopwatch.GetTimestamp() - lastClientFrame <
                System.Diagnostics.Stopwatch.Frequency / 125; }
        }

        internal bool Listen(Action refresh, int fallback = 60)
        {
            VerifyThread();
            if (disposed || !IsMask) return false;
            if (refresh == null)
            {
                Unlisten();
                SetMaskRate(fallback);
                return false;
            }
            if (Following || notificationUnavailable) return Following;
            var sink = new FrameNotice(refresh);
            IntPtr listener = IntPtr.Zero;
            try
            {
                listener = Marshal.GetComInterfaceForObject(sink, typeof(IFrameArrived));
                if (Method<Subscribe>(pool, 8)(pool, listener, out token) < 0) return false;
                notice = sink;
                // No additional interval on top of the compositor's cadence.
                // The dispatcher drains only the newest complete frame.
                HintRate(0);
                return true;
            }
            catch (COMException) { return Following; }
            catch (ArgumentException) { return false; }
            catch (InvalidCastException) { return false; }
            catch (NotSupportedException) { return false; }
            finally
            {
                if (notice == null)
                {
                    notificationUnavailable = true;
                    sink.Stop(); // Remain on the regular polling path.
                }
                Release(ref listener);
            }
        }

        private void Unlisten()
        {
            if (notice == null) return;
            notice.Stop(); // Invalidate any queued work before closing the pool.
            notice = null;
            if (Method<Unsubscribe>(pool, 9)(pool, token) < 0) notificationUnavailable = true;
        }

        internal void SetWallpaperRate(int fps)
        {
            VerifyThread();
            if (disposed || maskWindow != IntPtr.Zero || fps < 1 || fps > 120 || fps == sourceRate) return;
            HintRate(fps);
        }

        internal void SetMaskRate(int fps)
        {
            VerifyThread();
            if (disposed || maskWindow == IntPtr.Zero || (fps != 30 && fps != 60) || fps == sourceRate) return;
            HintRate(fps);
        }

        private void HintRate(int fps)
        {
            sourceRate = fps;
            IntPtr hint = IntPtr.Zero;
            var iid = RateLimit;
            try
            {
                if (Marshal.QueryInterface(session, ref iid, out hint) >= 0)
                    Method<SetInterval>(hint, 7)(hint, new Duration { Ticks = fps == 0 ? 0 : 10000000L / fps });
            }
            finally { Release(ref hint); }
        }

        private void EnsureTexture()
        {
            if (texture != IntPtr.Zero) return;
            var desc = new TextureDesc { Width = size.Width, Height = size.Height, MipLevels = 1, ArraySize = 1,
                Format = Bgra8Unorm, Samples = 1, BindFlags = 8 }; // D3D11_BIND_SHADER_RESOURCE
            Check(Method<NewTexture>(nativeDevice, 5)(nativeDevice, ref desc, IntPtr.Zero, out texture));
        }

        private void Resize(Size bounds)
        {
            // The caller has released any outstanding frame before Recreate.
            Release(ref texture);
            Check(recreate(pool, device, Bgra8Unorm, 2, bounds));
            size = requested = bounds;
            suspended = settling = false;
        }

        // A drag can generate a different size every frame. Recreating a pool
        // for each intermediate size queues resources much faster than WGC
        // retires them. A single resize remains immediate.
        private bool PendingResize(Size bounds)
        {
            int now = Environment.TickCount;
            if (bounds.Width != requested.Width || bounds.Height != requested.Height)
            {
                settling = !suspended && unchecked((uint)(now - lastChange)) < 90;
                if (settling) Release(ref texture);
                requested = bounds;
                lastChange = now;
            }
            if (settling && unchecked((uint)(now - lastChange)) < 32) return true;
            settling = false;
            if (!suspended && size.Width == bounds.Width && size.Height == bounds.Height) return false;
            Resize(bounds);
            return true;
        }

        private void SuspendMask()
        {
            if (suspended) return;
            // Drop both full-size pool buffers and the last mask texture. Keep the
            // existing capture item and session for the eventual restore.
            Resize(new Size { Width = 1, Height = 1 });
            suspended = true;
        }

        // The exported reference survives Close(frame). Release it after use.
        // Pixels are updated in place on the next successful poll of this instance.
        internal IntPtr TryGetTexture()
        {
            VerifyThread();
            if (disposed) return IntPtr.Zero;
            if (maskWindow != IntPtr.Zero)
            {
                if (IsIconic(maskWindow) || !IsWindowVisible(maskWindow))
                {
                    SuspendMask();
                    return IntPtr.Zero;
                }
                Size bounds;
                Check(itemSize(item, out bounds));
                if (bounds.Width <= 0 || bounds.Height <= 0) { SuspendMask(); return IntPtr.Zero; }
                if (PendingResize(bounds)) return IntPtr.Zero;
            }
            if (!CopyLatest(null)) return IntPtr.Zero;
            if (Following) lastClientFrame = System.Diagnostics.Stopwatch.GetTimestamp();
            Marshal.AddRef(texture);
            return texture;
        }

        // Only the encoder that created this wallpaper session can supply
        // its destination. There is no generic HWND-to-staging interface.
        internal bool TryCopyToPage(EngineJpeg encoder)
        {
            VerifyThread();
            return !disposed && !IsMask && encoder != null && CopyLatest(encoder);
        }

        private bool CopyLatest(EngineJpeg encoder)
        {
            IntPtr frame = IntPtr.Zero, newer = IntPtr.Zero;
            IntPtr surface = IntPtr.Zero, access = IntPtr.Zero, source = IntPtr.Zero;
            try
            {
                Check(next(pool, out frame));
                if (frame == IntPtr.Zero) return false;
                // Our two-buffer pool delivers whole frames. Keep the first
                // checked out while probing once more, so a busy producer
                // cannot keep this UI-thread poll running. Copy only the latest.
                Check(next(pool, out newer));
                if (newer != IntPtr.Zero)
                {
                    Close(ref frame);
                    frame = newer;
                    newer = IntPtr.Zero;
                }
                Size actual;
                Check(Method<GetSize>(frame, 8)(frame, out actual));
                if (actual.Width != size.Width || actual.Height != size.Height) return false;
                Check(Method<GetObject>(frame, 6)(frame, out surface));
                access = Query(surface, SurfaceAccess);
                Guid iid = Texture2D;
                Check(Method<GetInterface>(access, 3)(access, ref iid, out source));
                IntPtr destination;
                if (encoder == null)
                {
                    // Allocate only on paths that retain a texture for shaders.
                    EnsureTexture();
                    destination = texture;
                }
                else
                {
                    destination = encoder.DirectTarget(this);
                    if (destination == IntPtr.Zero) return false;
                }
                copy(context, destination, source);
                return true;
            }
            finally
            {
                Release(ref source); Release(ref access); Release(ref surface);
                Close(ref newer); Close(ref frame);
            }
        }

        private void VerifyThread()
        {
            if (Thread.CurrentThread.ManagedThreadId != thread)
                throw new InvalidOperationException("Use the wallpaper renderer thread.");
        }

        public void Dispose()
        {
            if (disposed) return;
            VerifyThread();
            disposed = true;
            Unlisten();
            Close(ref session); Close(ref pool);
            Release(ref item); Release(ref texture); Release(ref context); Close(ref device); Release(ref nativeDevice);
            if (initialized) { initialized = false; RoUninitialize(); }
        }

        private static IntPtr Factory(string name, string guid)
        {
            string id = "Windows.Graphics.Capture." + name;
            IntPtr key, value;
            Guid iid = new Guid(guid);
            Check(WindowsCreateString(id, id.Length, out key));
            try
            {
                Check(RoGetActivationFactory(key, ref iid, out value));
                return value;
            }
            finally { WindowsDeleteString(key); }
        }

        private static T Method<T>(IntPtr pointer, int slot) where T : class
        {
            IntPtr address = Marshal.ReadIntPtr(Marshal.ReadIntPtr(pointer), slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        private static IntPtr Query(IntPtr obj, Guid iid)
        {
            IntPtr value;
            Check(Marshal.QueryInterface(obj, ref iid, out value));
            return value;
        }

        private static void Check(int hr)
        {
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        }

        private static void Release(ref IntPtr obj)
        {
            if (obj == IntPtr.Zero) return;
            IntPtr tmp = obj;
            obj = IntPtr.Zero;
            Marshal.Release(tmp);
        }

        private static void Close(ref IntPtr obj)
        {
            if (obj == IntPtr.Zero) return;
            IntPtr closable = IntPtr.Zero;
            Guid iid = Closable;
            try
            {
                if (Marshal.QueryInterface(obj, ref iid, out closable) >= 0)
                    Method<Simple>(closable, 6)(closable);
            }
            finally { Release(ref closable); Release(ref obj); }
        }

        [StructLayout(LayoutKind.Sequential)] private struct Duration { internal long Ticks; }
        [StructLayout(LayoutKind.Sequential)] private struct Size { internal int Width, Height; }
        [StructLayout(LayoutKind.Sequential)] private struct TextureDesc
        {
            internal int Width, Height, MipLevels, ArraySize, Format, Samples, Quality;
            internal int Usage, BindFlags, CpuAccess, MiscFlags;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int Simple(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ForWindow(IntPtr self, IntPtr hwnd, ref Guid iid, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ResizePool(IntPtr self, IntPtr device, int format, int count, Size size);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NewPool(IntPtr self, IntPtr device, int format, int count, Size size, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int Subscribe(IntPtr self, IntPtr listener, out long token);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int Unsubscribe(IntPtr self, long token);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NewSession(IntPtr self, IntPtr item, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateCapability(IntPtr self, IntPtr name, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CheckCapability(IntPtr self, out int status);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetFlag(IntPtr self, out byte value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SetFlag(IntPtr self, byte value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SetInterval(IntPtr self, Duration value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetObject(IntPtr self, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetSize(IntPtr self, out Size size);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetInterface(IntPtr self, ref Guid iid, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void GetContext(IntPtr self, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NewTexture(IntPtr self, ref TextureDesc desc, IntPtr initial, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void CopyTexture(IntPtr self, IntPtr destination, IntPtr source);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("combase.dll")] private static extern int RoInitialize(int mode);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("combase.dll")] private static extern void RoUninitialize();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("combase.dll")] private static extern int RoGetActivationFactory(IntPtr name, ref Guid iid, out IntPtr value);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("combase.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int WindowsCreateString(string value, int length, out IntPtr handle);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("combase.dll")] private static extern int WindowsDeleteString(IntPtr handle);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("d3d11.dll")] private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr value);
    }
}
