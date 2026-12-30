using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace LumaPane
{
    // Only the GPU sees the selected client's surface. The output contains
    // wallpaper colors, optional user-selected ink and a coverage mask. No
    // desktop capture, CPU staging, OCR, image encoding or transport is involved.
    internal sealed class BaseView : IDisposable
    {
        private readonly IntPtr destination;
        private readonly TargetWindow target;
        private readonly Profile profile;
        private readonly LightLayer layer;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private Cadence cadence;
        private WallpaperFrames mask;
        private LightSwap output;
        private IntPtr retained;
        private Size imageSize, viewSize;
        private Size expected;
        private Rectangle lastWallpaper, lastClient;
        private BaseRegionLayout lastRegions;
        private ReadingStyle lastStyle;
        private readonly LightPainter.InkMap strokes = new LightPainter.InkMap();
        internal bool BorderlessApplied { get { return mask != null && mask.BorderlessApplied; } }
        private string parsedColor;
        private int textArgb;
        private bool dark;
        private int lastFrame, lastSoftness;
        private long waiting;
        internal int Draws { get; private set; }

        // This clock belongs to a single destination, not the shared wallpaper.
        // Use absolute deadlines so a 16 ms dispatcher does not turn 30 Hz into
        // one frame every three callbacks. Do not accumulate work while idle.
        internal struct Cadence
        {
            private long due, remainder;
            private int rate;

            internal bool TryPoll(long now, int fps, bool invalidate)
            {
                long step = Stopwatch.Frequency / fps;
                if (invalidate || fps != rate || now - due >= step * 2)
                {
                    rate = fps;
                    due = now;
                    remainder = 0;
                }
                if (now < due) return false;
                long period = Stopwatch.Frequency + remainder;
                due += period / fps;
                remainder = period % fps;
                // A late pulse cannot authorize an immediate catch-up draw.
                if (due <= now) due = now + step / 2;
                return true;
            }
        }

        private int MaskRate { get { return profile.FastBase ? 60 : 30; } }

        internal void Listen(Action refresh)
        {
            if (mask != null) mask.Listen(refresh, MaskRate);
        }

        internal BaseView(IntPtr hwnd, TargetWindow window, Profile permission, LightLayer source)
        {
            if (hwnd == IntPtr.Zero || source == null || permission == null ||
                !permission.Enabled || !permission.UseBase || permission.Hidden ||
                window == null || !PluginApi.Host(window.App) || !Targets.CanMask(window))
                throw new InvalidOperationException("未授权此客户端，或窗口身份未通过验证。");
            destination = hwnd;
            target = window;
            profile = permission;
            layer = source;
            mask = WallpaperFrames.ForMask(window.Handle, layer.Gpu.Device, MaskRate, profile.Borderless);
            if (!Targets.Alive(window) || !permission.Enabled || !permission.UseBase || permission.Hidden)
            {
                Dispose();
                throw new InvalidOperationException("目标已关闭或授权已撤销。");
            }
        }

#if LUMAPANE_TESTS
        // Test builds alone may supply a synthetic light/dark color chart.
        internal BaseView(IntPtr hwnd, System.Windows.Forms.Form chart, Profile mode, LightLayer source)
        {
            int pid;
            if (GetWindowThreadProcessId(chart.Handle, out pid) == 0 || pid != Process.GetCurrentProcess().Id)
                throw new InvalidOperationException("Expected an in-process calibration fixture.");
            destination = hwnd;
            profile = mode;
            layer = source;
            mask = WallpaperFrames.ForMask(chart.Handle, layer.Gpu.Device, MaskRate, profile.Borderless);
        }
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
#endif

        private void DropTexture()
        {
            if (retained != IntPtr.Zero) Marshal.Release(retained);
            retained = IntPtr.Zero;
            imageSize = Size.Empty;
        }

        internal void Hide()
        {
            // A session is already capturing before its first frame. Close it
            // immediately, even if no texture or swap chain has arrived yet.
            Dispose();
        }

        internal BaseView ForDisplay(IntPtr hwnd)
        {
            if (!profile.UseBase || profile.Hidden || layer.Gpu == null || !layer.Ready ||
                (target != null && (!profile.Enabled || target.Handle != hwnd))) return null;
            if (mask != null) return this;

            // A suspended view retains only its binding. Reuse the constructor's
            // full identity and permission checks before starting a new session.
            BaseView next;
#if LUMAPANE_TESTS
            if (target == null)
            {
                var chart = System.Windows.Forms.Control.FromHandle(hwnd) as System.Windows.Forms.Form;
                if (chart == null || chart.IsDisposed) return null;
                next = new BaseView(destination, chart, profile, layer);
            }
            else
#endif
                next = new BaseView(destination, target, profile, layer);
            next.Draws = Draws;
            return next;
        }

        internal bool Draw(Rectangle position, Rectangle frame, Rectangle imageCrop, Rectangle client = default(Rectangle))
        {
            if (mask == null || !profile.UseBase || profile.Hidden || layer.Gpu == null || !layer.Ready ||
                (target != null && (!profile.Enabled || !Targets.Alive(target)))) return false;
            mask.SetBorderless(profile.Borderless);
            if (expected != frame.Size)
            {
                DropTexture();
                expected = frame.Size;
                waiting = clock.ElapsedMilliseconds;
            }
            if (position.Width <= 0 || position.Height <= 0 || !frame.Contains(position)) return false;
            var clientCrop = new Rectangle(position.X - frame.X, position.Y - frame.Y, position.Width, position.Height);
            if (parsedColor != profile.RenderColor)
            {
                string hex = Appearance.Color(profile.RenderColor);
                textArgb = String.IsNullOrEmpty(hex) ? 0 :
                    unchecked((int)0xff000000) | Convert.ToInt32(hex.Substring(1), 16);
                parsedColor = profile.RenderColor;
            }
            BaseRegionLayout regions = default(BaseRegionLayout);
            if (profile.BaseRegions)
            {
                // Overlay supplies the full client before contain-mode fitting.
                // Compare frame-relative coordinates so moving a window alone
                // does not invalidate its output.
                if (!frame.Contains(client) || !client.Contains(position)) return false;
                client.Offset(-frame.X, -frame.Y);
                regions = new BaseRegionLayout(client, profile.PanelOpacity, profile.RegionSide,
                    profile.RegionTop, profile.RegionBottom, profile.SidePercent, profile.TopPercent, profile.BottomPercent,
                    profile.RegionFooter, profile.RegionTools, profile.FooterPercent, profile.InputWidth,
                    profile.ToolsPercent, textArgb);
            }
            else if (textArgb != 0 || profile.HasFade)
            {
                // DWM now leaves the tint at full strength. Apply the original
                // panel opacity only to the wallpaper, with all edges disabled.
                regions = new BaseRegionLayout(clientCrop, profile.PanelOpacity, 100, 100, 100,
                    0, 0, 0, textArgb: textArgb);
            }
            var style = textArgb != 0 || profile.HasFade
                ? new ReadingStyle(profile, regions, clientCrop, layer.SurfaceSize, imageCrop)
                : default(ReadingStyle);
            bool reusable = output != null && retained != IntPtr.Zero && imageSize == frame.Size &&
                mask.FrameSize == imageSize && viewSize == position.Size && lastClient == clientCrop &&
                lastWallpaper == imageCrop && dark == profile.DarkBase && lastSoftness == profile.Softness &&
                lastRegions.Matches(regions) && lastStyle.Matches(style);
            if (!mask.Following)
            {
                int fps = MaskRate;
                mask.SetMaskRate(fps);
                // Untinted backgrounds and inactive clients keep their own
                // deadline even when they share a faster wallpaper source.
                if (!cadence.TryPoll(clock.ElapsedTicks, fps, !reusable)) return true;
            }
            IntPtr texture = mask.TryGetTexture();
            bool changed = texture != IntPtr.Zero;
            if (changed)
            {
                DropTexture();
                retained = texture;
                imageSize = mask.FrameSize;
            }
            // Never stretch an old character mask over a resized or restored
            // window. WGC maps to the DWM frame, not invisible resize margins.
            if (retained == IntPtr.Zero || imageSize != frame.Size || mask.FrameSize != imageSize)
            {
                DropTexture();
                if (clock.ElapsedMilliseconds - waiting > 3500)
                    throw new TimeoutException("无法对齐客户端底色，壁纸已隐藏。");
                return false;
            }
            waiting = clock.ElapsedMilliseconds;
            if (!changed && reusable && (lastFrame == layer.Frames || mask.RecentClientFrame)) return true;
            if (output == null)
                output = new LightSwap(destination, layer.Gpu.Device, position.Width, position.Height);
            else if (viewSize != position.Size) output.Resize(position.Width, position.Height);
            if (textArgb == 0 && lastRegions.TextArgb != 0) strokes.Dispose();
            if (style.Enabled)
                layer.Gpu.Painter.PaintReading(layer.Texture, retained, imageSize, output.RenderTargetView, style,
                    strokes, changed || lastClient != clientCrop);
            else
                layer.Gpu.Painter.PaintBase(layer.Texture, retained, output.RenderTargetView,
                    imageCrop, layer.SurfaceSize, clientCrop, imageSize, position.Size, 1f, profile.DarkBase,
                    profile.Softness, regions);
            lastStyle = style;
            output.Present();
            viewSize = position.Size;
            lastClient = clientCrop;
            lastWallpaper = imageCrop;
            dark = profile.DarkBase;
            lastFrame = layer.Frames;
            lastSoftness = profile.Softness;
            lastRegions = regions;
            Draws++;
            return true;
        }

        public void Dispose()
        {
            strokes.Dispose();
            DropTexture();
            if (mask != null) mask.Dispose();
            mask = null;
            if (output != null) output.Dispose();
            output = null;
        }
    }
}
