using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace LumaPane
{
    // Wallpaper-only fades do not create an InkView. This path requires
    // the existing client-specific permission before every acquisition.
    internal sealed class InkView : IDisposable
    {
        private readonly IntPtr destination, source;
        private readonly TargetWindow target;
        private readonly Profile profile;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private LightDevice gpu;
        private WallpaperFrames capture;
        private LightSwap output;
        private IntPtr texture;
        private Size expected;
        private Rectangle painted;
        private string color;
        private int argb;
        private long waiting;
        private int lastWallpaper;
        private ReadingStyle lastStyle;
        private readonly LightPainter.InkMap strokes = new LightPainter.InkMap();
        internal bool BorderlessApplied { get { return capture != null && capture.BorderlessApplied; } }

        internal InkView(IntPtr destination, TargetWindow window, Profile profile, LightDevice shared)
        {
            this.destination = destination;
            this.profile = profile;
            target = window;
            if (target == null || !Allowed() || !PluginApi.Host(target.App) || !Targets.CanMask(target))
                throw new InvalidOperationException("未授权文字着色，或客户端身份未通过验证。");
            source = target.Handle;
            Start(shared);
        }

#if LUMAPANE_TESTS
        private readonly System.Windows.Forms.Form fixture;
        internal int Polls { get; private set; }
        internal int Draws { get; private set; }
        internal int ClientFrames { get; private set; }

        internal InkView(IntPtr destination, System.Windows.Forms.Form window, Profile profile, LightDevice shared)
        {
            this.destination = destination;
            this.profile = profile;
            fixture = window;
            if (fixture == null || fixture.IsDisposed || !fixture.IsHandleCreated || !Local(fixture.Handle))
                throw new InvalidOperationException("Expected an in-process calibration fixture.");
            source = fixture.Handle;
            Start(shared);
        }
#endif

        private static bool Local(IntPtr hwnd)
        {
            uint pid;
            return hwnd != IntPtr.Zero && GetWindowThreadProcessId(hwnd, out pid) != 0 && pid == GetCurrentProcessId();
        }

        private bool Allowed()
        {
            return profile != null && profile.Enabled && profile.UseInk && !profile.Hidden;
        }

        private bool Alive()
        {
#if LUMAPANE_TESTS
            if (fixture != null)
                return !fixture.IsDisposed && fixture.IsHandleCreated && fixture.Handle == source && Local(source);
#endif
            return target != null && target.Handle == source && PluginApi.Host(target.App) && Targets.Alive(target);
        }

        private void Verify()
        {
            // Overlay validates focus and geometry. Full Z-order checks belong
            // to the manager's slow poll, never to this capture loop.
            int cloaked;
            if (!Allowed() || !Alive() || !Local(destination) || !IsWindowVisible(source) || IsIconic(source) ||
                DwmGetWindowAttribute(source, 14, out cloaked, 4) != 0 || cloaked != 0)
                throw new InvalidOperationException("客户端不可见、身份已变更或文字着色已停止。");
        }

        private void Start(LightDevice shared)
        {
            if (shared == null || source == destination || !Local(destination))
                throw new InvalidOperationException("文字着色需要独立的本地窗口。");
            Verify();
            if (Overlay.HiddenReason(source, profile.FocusOnly).Length != 0)
                throw new InvalidOperationException("客户端当前不可见。");
            try
            {
                shared.Acquire();
                gpu = shared;
                Verify();
                capture = WallpaperFrames.ForMask(source, gpu.Device, 60, profile.Borderless);
                Verify();
            }
            catch { Dispose(); throw; }
        }

        internal bool Listen(Action refresh) { return capture != null && capture.Listen(refresh); }

        internal bool Draw(Rectangle client, Rectangle frame, LightLayer wallpaper)
        {
            if (capture == null) throw new ObjectDisposedException("InkView");
            try
            {
                Verify();
                if (wallpaper == null || !wallpaper.Ready || wallpaper.Gpu != gpu)
                    throw new InvalidOperationException("壁纸帧不可用。");
                capture.SetBorderless(profile.Borderless);
                if (client.Width <= 0 || client.Height <= 0 || !frame.Contains(client))
                    throw new InvalidOperationException("客户端文字区域无法对齐。");
                // Coordinates supplied by Overlay are absolute. Screen motion
                // alone leaves the crop and its existing front buffer valid.
                client.Offset(-frame.X, -frame.Y);
                if (expected != frame.Size)
                {
                    DropTexture();
                    strokes.Dispose();
                    expected = frame.Size;
                    waiting = clock.ElapsedMilliseconds;
                }

                // A notification and the wallpaper pulse may coincide. Pull
                // at most one latest frame and skip unchanged output below.
#if LUMAPANE_TESTS
                ++Polls;
#endif
                IntPtr next = capture.TryGetTexture();
                bool fresh = next != IntPtr.Zero;
                if (fresh)
                {
                    DropTexture();
                    texture = next;
#if LUMAPANE_TESTS
                    ++ClientFrames;
#endif
                }
                // Resize can temporarily suspend WGC. Never reuse a texture
                // with a different frame size or stretch its glyphs to fit.
                if (texture == IntPtr.Zero || capture.FrameSize != expected)
                {
                    DropTexture();
                    if (clock.ElapsedMilliseconds - waiting > 3500)
                        throw new TimeoutException("未收到尺寸匹配的客户端帧，已停止文字着色。");
                    return false;
                }
                waiting = clock.ElapsedMilliseconds;
                if (color != profile.RenderColor)
                {
                    string hex = Appearance.Color(profile.RenderColor);
                    if (hex.Length == 0) throw new InvalidOperationException("文字颜色无效。");
                    argb = unchecked((int)0xff000000) | Convert.ToInt32(hex.Substring(1), 16);
                    color = profile.RenderColor;
                }
                var style = new ReadingStyle(profile, client, wallpaper.SurfaceSize, argb);
                if (!fresh && lastStyle.Matches(style) &&
                    (lastWallpaper == wallpaper.Frames || capture.RecentClientFrame)) return true;
                if (output == null) output = new LightSwap(destination, gpu.Device, client.Width, client.Height);
                else if (painted.Size != client.Size) output.Resize(client.Width, client.Height);
                gpu.Painter.PaintReading(wallpaper.Texture, texture, expected, output.RenderTargetView,
                    style, strokes, fresh || painted != client);
                Verify();
                output.Present();
                painted = client;
                lastWallpaper = wallpaper.Frames;
                lastStyle = style;
#if LUMAPANE_TESTS
                ++Draws;
#endif
                return true;
            }
            catch { Dispose(); throw; }
        }

        private void DropTexture()
        {
            if (texture != IntPtr.Zero) Marshal.Release(texture);
            texture = IntPtr.Zero;
        }

        public void Dispose()
        {
            var oldCapture = capture;
            var oldOutput = output;
            var device = gpu;
            capture = null;
            output = null;
            gpu = null;
            try
            {
                if (oldOutput != null) oldOutput.Dispose();
            }
            finally
            {
                try
                {
                    strokes.Dispose();
                    DropTexture();
                    if (oldCapture != null) oldCapture.Dispose();
                }
                finally { if (device != null) device.Release(); }
            }
        }

        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int id, out int value, int bytes);
    }
}
