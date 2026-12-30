using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumaPane
{
    // Dispatcher-owned. All enabled projects share one GPU device and shader.
    // The last project releases them even if the tray application stays open.
    internal sealed class LightDevice
    {
        internal IntPtr Device;
        private IntPtr context;
        internal LightPainter Painter;
        internal int Users { get; private set; }

        internal void Acquire()
        {
            if (Users == 0)
            {
                try
                {
                    Device = LightSwap.CreateDevice(out context);
                    Painter = new LightPainter(Device, context);
                }
                catch { Close(); throw; }
            }
            Users++;
        }

        internal void Release()
        {
            if (--Users == 0) Close();
        }

        private void Close()
        {
            if (Painter != null) Painter.Dispose();
            Painter = null;
            if (context != IntPtr.Zero) Marshal.Release(context);
            if (Device != IntPtr.Zero) Marshal.Release(Device);
            Device = context = IntPtr.Zero;
        }
    }

    // A single premultiplied intermediate per project. DWM supplies the
    // independent crop, strength, clipping and positioning for each consumer.
    // No client or display capture handle is accepted by this constructor.
    internal sealed class LightLayer : NativeWindow, IDisposable
    {
        private LightDevice gpu;
        private LightSwap output;
        private WallpaperFrames input;
        private readonly Size size;
        private readonly Stopwatch timer = Stopwatch.StartNew();
        private long received, polled = -50;
        private bool highRate;
        internal int Frames { get; private set; }
        private IntPtr texture;
        private int painted;
        internal bool Ready { get { return texture != IntPtr.Zero; } }
        internal IntPtr Texture { get { return texture; } }
        internal LightDevice Gpu { get { return gpu; } }
        internal Size SurfaceSize { get { return size; } }

        internal LightLayer(LightDevice shared, EngineWindow live, StillWindow still)
        {
            if ((live == null) == (still == null)) throw new ArgumentException("Expected one wallpaper.");
            try
            {
                if (live != null)
                {
                    Rectangle rect;
                    if (!live.Alive || !GetClientRect(live.Handle, out rect))
                        throw new InvalidOperationException("壁纸窗口已关闭。");
                    size = rect.Size; // Win32 client origin is always (0, 0).
                }
                else size = still.Original.Size;
                if (size.Width < 1 || size.Height < 1 || size.Width > 4096 || size.Height > 4096)
                    throw new ArgumentException("壁纸尺寸超出增强范围。");
                shared.Acquire();
                gpu = shared;
                if (live != null)
                {
                    // Recheck the exact engine PID, window class and random
                    // per-launch name immediately before and after opening.
                    if (!live.Alive) throw new InvalidOperationException("壁纸已切换。");
                    input = new WallpaperFrames(live.Handle, gpu.Device, size.Width, size.Height);
                    if (!live.Alive) throw new InvalidOperationException("壁纸已切换。");
                }
                if (still != null) { texture = gpu.Painter.Upload(still.Original); Frames = 1; }
                timer.Restart();
            }
            catch { Dispose(); throw; }
        }

#if LUMAPANE_TESTS
        internal LightLayer(LightDevice shared, Bitmap chart)
        {
            shared.Acquire();
            gpu = shared;
            size = chart.Size;
            try { texture = gpu.Painter.Upload(chart); Frames = 1; }
            catch { Dispose(); throw; }
        }
#endif

        private void CreateSurface()
        {
            int x, y;
            EngineWindow.Parking(out x, out y);
            CreateHandle(new CreateParams {
                Style = unchecked((int)0x80000000), ExStyle = 0x082800A0,
                X = x, Y = y, Width = size.Width, Height = size.Height
            });
            int yes = 1;
            DwmSetWindowAttribute(Handle, 3, ref yes, 4);
            DwmSetWindowAttribute(Handle, 12, ref yes, 4);
            if (!SetLayeredWindowAttributes(Handle, 0, 255, 2) ||
                !SetWindowPos(Handle, new IntPtr(1), x, y, size.Width, size.Height, 0x250))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            output = new LightSwap(Handle, gpu.Device, size.Width, size.Height);
        }

        internal void Advance(bool fast = false)
        {
            if (input == null || gpu == null) return;
            if (fast!=highRate)
            {
                input.SetWallpaperRate(fast ? 90 : 30);
                highRate=fast;
            }
            long now = timer.ElapsedMilliseconds;
            if (now - polled < (fast ? 8 : 24)) return;
            polled = now;
            IntPtr image = input.TryGetTexture();
            if (image != IntPtr.Zero)
            {
                if (texture != IntPtr.Zero) Marshal.Release(texture);
                texture = image;
                Frames++;
                received = now;
            }
            else if (!Ready && now - received > 2200)
                throw new TimeoutException("未收到新的壁纸帧，已恢复普通模式。");
        }

        internal void Enhance()
        {
            if (!Ready || painted == Frames) return;
            if (output == null) CreateSurface();
            gpu.Painter.Paint(texture, output.RenderTargetView, Rectangle.Empty, size, size, 1f);
            output.Present();
            painted = Frames;
        }

        internal void DropSurface()
        {
            if (output != null) output.Dispose();
            output = null;
            if (Handle != IntPtr.Zero) DestroyHandle();
            painted = 0;
        }

        public void Dispose()
        {
            DropSurface();
            if (texture != IntPtr.Zero) Marshal.Release(texture);
            texture = IntPtr.Zero;
            if (input != null) input.Dispose();
            input = null;
            if (gpu != null) gpu.Release();
            gpu = null;
        }

        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out Rectangle rect);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr h, IntPtr after,
            int x, int y, int w, int height, int flags);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SetLayeredWindowAttributes(
            IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int bytes);
    }
}
