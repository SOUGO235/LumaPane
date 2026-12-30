using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumaPane
{
    // Live frames and static covers share the private page transport. Keep its
    // existing packet ceiling even for high-entropy 4K projects. An oversize
    // frame can trade JPEG quality for bytes, never pixels for bytes.
    internal sealed class PageJpeg : IDisposable
    {
        internal const int MaxBytes = 3 * 1024 * 1024;
        private static readonly long[] Levels = { 75, 35, 12, 1 };
        private readonly ImageCodecInfo codec;
        private readonly EncoderParameters options;
        private int level, small;

        internal PageJpeg()
        {
            foreach (var encoder in ImageCodecInfo.GetImageEncoders())
                if (encoder.FormatID == ImageFormat.Jpeg.Guid && (encoder.Flags & ImageCodecFlags.Builtin) != 0)
                { codec = encoder; break; }
            if (codec == null) throw new NotSupportedException("系统 JPEG 编码器不可用。");
            options = new EncoderParameters(1);
            Select(0);
        }

        private void Select(int index)
        {
            var old = options.Param[0];
            options.Param[0] = new EncoderParameter(Encoder.Quality, Levels[index]);
            if (old != null) old.Dispose();
            level = index;
            small = 0;
        }

        internal ArraySegment<byte> Encode(Bitmap image, MemoryStream buffer)
        {
            while (true)
            {
                buffer.SetLength(0);
                image.Save(buffer, codec, options);
                int count = checked((int)buffer.Length);
                if (count <= MaxBytes)
                {
                    // Keep the successful quality on noisy scenes. Return to
                    // finer detail after sustained headroom without retrying
                    // the expensive first encode on every subsequent frame.
                    if (level > 0)
                    {
                        if (count > MaxBytes / 3) small = 0;
                        else if (++small >= 24) Select(level - 1);
                    }
                    if (buffer.Capacity > 2 * MaxBytes) buffer.Capacity = MaxBytes;
                    return new ArraySegment<byte>(buffer.GetBuffer(), 0, count);
                }
                if (level + 1 == Levels.Length) throw new InvalidDataException("分层壁纸帧超过传输上限。");
                Select(level + 1);
            }
        }

        public void Dispose() { options.Dispose(); }
    }

    // Owns its GPU and WGC objects on a dedicated worker. The caller retains
    // the EngineWindow. No other window, capture session or texture is accepted.
    internal sealed class EngineJpeg : IDisposable
    {
        private const int Bgra8 = 87;
        private readonly Size size;
        private readonly EngineWindow engine;
        private readonly IntPtr window;
        private readonly int owner = Thread.CurrentThread.ManagedThreadId;
        private readonly MemoryStream output;
        private readonly PageJpeg jpeg;
        private WallpaperFrames frames;
        private IntPtr device, context, staging, scaled, target, bitmap, bound;
        private CopyResource copy;
        private MapTexture map;
        private UnmapTexture unmap;
        private BeginDraw begin;
        private DrawBitmap draw;
        private EndDraw end;
        private bool disposed;

        internal static Size OutputSize(Size input)
        {
            if (!Preferences.ValidResolution(input.Width) ||
                input.Height != input.Width * 9 / 16) return Size.Empty;
            // Preserve the low-cost page stream at ordinary resolutions. An
            // explicitly selected UHD renderer bypasses the scaler entirely.
            return input.Width == 3840 ? input : new Size(1280, 720);
        }

        internal EngineJpeg(EngineWindow engine, int rate = 60)
        {
            if (engine == null) throw new ArgumentNullException("engine");
            this.engine = engine;
            window = engine.Handle;
            string prefix;
            using (var process = Process.GetCurrentProcess())
                prefix = "LumaPane-" + process.Id.ToString(CultureInfo.InvariantCulture) + "-";
            Guid launch;
            Rectangle area;
            if (engine.Name == null || !engine.Name.StartsWith(prefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(engine.Name.Substring(prefix.Length), "N", out launch) || launch == Guid.Empty ||
                !Current || !GetClientRect(window, out area))
                throw new InvalidOperationException("未找到本次启动的专属壁纸窗口。");
            size = OutputSize(area.Size);
            if (size.IsEmpty) throw new InvalidOperationException("壁纸窗口尺寸不受支持。");

            try
            {
                jpeg = new PageJpeg();
                output = new MemoryStream(size.Width == 3840 ? 512 * 1024 : 128 * 1024);
                device = LightSwap.CreateDevice(out context);
                copy = Method<CopyResource>(context, 47);
                map = Method<MapTexture>(context, 14);
                unmap = Method<UnmapTexture>(context, 15);
                staging = CreateTexture(true);
                if (area.Size != size) CreateScaler();
                if (!Current) throw new InvalidOperationException("壁纸窗口已切换。");
                frames = new WallpaperFrames(window, device, area.Width, area.Height, rate);
                if (!Current) throw new InvalidOperationException("壁纸窗口已切换。");
            }
            catch { Dispose(); throw; }
        }

        // EngineWindow.Alive also verifies the exact WE PID, pop-out class and random name.
        private bool Current { get { return window != IntPtr.Zero && window == engine.Handle && engine.Alive; } }

        internal static bool CanStageDirect(bool owned, bool mask, bool scaling, Size capture, Size output)
        {
            return owned && !mask && !scaling && !output.IsEmpty && capture == output && OutputSize(capture) == output;
        }

        // Borrowed only for CopyResource on this worker. This encoder created
        // its private capture from a verified pop-out and owns the destination.
        // Never let a mask, a different source or a resized frame use it.
        internal IntPtr DirectTarget(WallpaperFrames capture)
        {
            VerifyThread();
            if (disposed || capture == null || !CanStageDirect(capture == frames, capture.IsMask,
                target != IntPtr.Zero, capture.FrameSize, size)) return IntPtr.Zero;
            return Current ? staging : IntPtr.Zero;
        }

        internal void SetRate(int fps)
        {
            VerifyThread();
            if (!disposed && Current) frames.SetWallpaperRate(fps);
        }

        // The borrowed bytes are valid until the next call or release.
        // The encoder and the primary consumer share the same memory.
        internal ArraySegment<byte> Read()
        {
            if (disposed) return default(ArraySegment<byte>);
            VerifyThread();
            if (!Current) { Dispose(); return default(ArraySegment<byte>); }
            IntPtr frame = IntPtr.Zero;
            try
            {
                bool ready;
                if (target == IntPtr.Zero) ready = frames.TryCopyToPage(this);
                else
                {
                    frame = frames.TryGetTexture();
                    ready = frame != IntPtr.Zero;
                }
                if (!Current) { Dispose(); return default(ArraySegment<byte>); }
                if (!ready) return default(ArraySegment<byte>);
                if (target != IntPtr.Zero)
                {
                    Scale(frame);
                    copy(context, staging, scaled);
                }
                Mapped data;
                Check(map(context, staging, 0, 1, 0, out data)); // D3D11_MAP_READ
                ArraySegment<byte> packet;
                try
                {
                    if (data.Pointer == IntPtr.Zero || data.Pitch < size.Width * 4)
                        throw new InvalidOperationException("壁纸帧格式无效。");
                    // Borrow D3D's rows until Unmap. The built-in JPEG encoder
                    // consumes BGRX directly, with no intermediate pixel array.
                    using (var image = new Bitmap(size.Width, size.Height, data.Pitch, PixelFormat.Format32bppRgb, data.Pointer))
                        packet = jpeg.Encode(image, output);
                }
                finally { unmap(context, staging, 0); }
                if (!Current) { Dispose(); return default(ArraySegment<byte>); }
                return packet;
            }
            catch (COMException)
            {
                if (Current) throw;
                Dispose();
                return default(ArraySegment<byte>);
            }
            finally { Release(ref frame); }
        }

        private IntPtr CreateTexture(bool readback)
        {
            var desc = new TextureDesc {
                Width = size.Width, Height = size.Height, Mips = 1, ArraySize = 1, Format = Bgra8, Samples = 1,
                Usage = readback ? 3 : 0, Bind = readback ? 0 : 0x28, Cpu = readback ? 0x20000 : 0
            };
            IntPtr result;
            Check(Method<NewTexture>(device, 5)(device, ref desc, IntPtr.Zero, out result));
            return result;
        }

        private static IntPtr Surface(IntPtr texture)
        {
            var iid = new Guid("cafcb56c-6ac3-4889-bf47-9e23bbd260ec");
            IntPtr result;
            Check(Marshal.QueryInterface(texture, ref iid, out result));
            return result;
        }

        private void CreateScaler()
        {
            IntPtr factory = IntPtr.Zero, surface = IntPtr.Zero;
            try
            {
                var iid = new Guid("06152247-6f50-465a-9245-118bfd3b6007");
                Check(D2D1CreateFactory(0, ref iid, IntPtr.Zero, out factory));
                scaled = CreateTexture(false);
                surface = Surface(scaled);
                var props = new TargetProps { Type = 2, Pixels = PixelProps.Default };
                Check(Method<NewTarget>(factory, 15)(factory, surface, ref props, out target));
                begin = Method<BeginDraw>(target, 48);
                draw = Method<DrawBitmap>(target, 26);
                end = Method<EndDraw>(target, 49);
            }
            finally { Release(ref surface); Release(ref factory); }
        }

        private void Scale(IntPtr frame)
        {
            // WallpaperFrames owns a fixed-size texture refreshed in place.
            if (bitmap == IntPtr.Zero || bound != frame)
            {
                Release(ref bitmap);
                IntPtr surface = Surface(frame);
                try
                {
                    var iid = new Guid("cafcb56c-6ac3-4889-bf47-9e23bbd260ec");
                    var pixels = PixelProps.Default;
                    Check(Method<SharedBitmap>(target, 6)(target, ref iid, surface, ref pixels, out bitmap));
                    bound = frame; // identity only, the shared bitmap retains the resource
                }
                finally { Release(ref surface); }
            }
            var destination = new FloatRect { Right = size.Width, Bottom = size.Height };
            begin(target);
            draw(target, bitmap, ref destination, 1f, 1, IntPtr.Zero); // bilinear
            Check(end(target, IntPtr.Zero, IntPtr.Zero));
        }

        private void VerifyThread()
        {
            if (owner != Thread.CurrentThread.ManagedThreadId)
                throw new InvalidOperationException("请在创建编码器的工作线程中调用。");
        }

        public void Dispose()
        {
            if (disposed) return;
            VerifyThread();
            disposed = true;
            Release(ref bitmap); Release(ref target); Release(ref scaled); Release(ref staging);
            try { if (frames != null) frames.Dispose(); }
            finally
            {
                frames = null;
                Release(ref context); Release(ref device);
                if (jpeg != null) jpeg.Dispose();
                if (output != null)
                {
                    Array.Clear(output.GetBuffer(), 0, output.Capacity);
                    output.Dispose();
                }
            }
        }

        private static T Method<T>(IntPtr obj, int slot) where T : class
        {
            IntPtr address = Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
        }

        private static void Check(int result)
        {
            if (result < 0) Marshal.ThrowExceptionForHR(result);
        }

        private static void Release(ref IntPtr obj)
        {
            if (obj != IntPtr.Zero) Marshal.Release(obj);
            obj = IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)] private struct TextureDesc
        {
            internal int Width, Height, Mips, ArraySize, Format, Samples, Quality, Usage, Bind, Cpu, Misc;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Mapped { internal IntPtr Pointer; internal int Pitch, Depth; }
        [StructLayout(LayoutKind.Sequential)] private struct FloatRect { internal float Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct PixelProps
        {
            internal int Format, Alpha;
            internal float DpiX, DpiY;
            internal static PixelProps Default
            {
                get { return new PixelProps { Format = Bgra8, Alpha = 3, DpiX = 96, DpiY = 96 }; }
            }
        }
        [StructLayout(LayoutKind.Sequential)] private struct TargetProps
        {
            internal int Type;
            internal PixelProps Pixels;
            internal int Usage, MinLevel;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NewTexture(IntPtr self, ref TextureDesc desc, IntPtr initial, out IntPtr texture);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void CopyResource(IntPtr self, IntPtr destination, IntPtr source);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int MapTexture(IntPtr self, IntPtr resource, int index, int mode, int flags, out Mapped data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void UnmapTexture(IntPtr self, IntPtr resource, int index);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NewTarget(IntPtr self, IntPtr surface, ref TargetProps props, out IntPtr target);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SharedBitmap(IntPtr self, ref Guid iid, IntPtr data, ref PixelProps props, out IntPtr bitmap);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void BeginDraw(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void DrawBitmap(IntPtr self, IntPtr bitmap, ref FloatRect destination, float opacity, int interpolation, IntPtr source);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EndDraw(IntPtr self, IntPtr tag1, IntPtr tag2);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("d2d1.dll", ExactSpelling = true)]
        private static extern int D2D1CreateFactory(int type, ref Guid iid, IntPtr options, out IntPtr factory);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out Rectangle rect);
    }
}
