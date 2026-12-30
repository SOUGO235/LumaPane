using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumaPane
{
    /// <summary>
    /// Mirrors the wallpaper HWND. Only separately authorized BaseView or
    /// InkView instances use a client mask. All calls belong on the UI thread.
    /// </summary>
    public sealed partial class Overlay : IDisposable
    {
        private const int ExTopmost = 8;
        private const int NoActivation = 0x10 | 0x200; // SWP_NOACTIVATE | SWP_NOOWNERZORDER
        private const int NoGeometry = 1 | 2;
        private const int NoZOrder = 4;
        private const int ShowWindow = 0x40, HideWindow = 0x80;
        private const int LocationChange = 0x800B, SyncMessage = 0x8000 + 91;
        private readonly IntPtr target, source;
        private readonly uint targetThread, targetPid, sourceThread, sourcePid;
        private readonly Surface surface;
        private BaseView backdrop;
        private OverlayRegions lastRegions;
        private RegionTiles regionTiles;
        internal int BaseFrames { get { return backdrop == null ? 0 : backdrop.Draws; } }
        internal void UseBase(BaseView view)
        {
            if (view == null) throw new ArgumentNullException("view");
            if (disposed || thumbnail != IntPtr.Zero || regionTiles != null || backdrop != null || HasInk)
            {
                if (view != backdrop) view.Dispose();
                throw new InvalidOperationException("Cannot reuse an active overlay.");
            }
            backdrop = view;
        }
        private readonly WinEventProc onMove;
        private IntPtr moveHook, lifeHook, cloakHook, thumbnail;
        private bool disposed, pending, syncing;
        private int lastStrength;
        private string lastFit;
        private bool lastActiveOnly;
        private Rectangle lastSource, lastCrop, lastFrame, lastPosition;
        private int lastDiameter, lastAlpha = -1;

        public IntPtr Handle { get { return surface.Handle; } }
        public bool Visible { get { return !disposed && IsWindowVisible(Handle); } }

        // A cloaked window still has WS_VISIBLE. In contain mode the entire
        // image may also be off-screen while the target has a visible margin.
        // Keep Visible for show/hide operations and use Presented for status.
        internal bool Presented
        {
            get
            {
                Rect bounds;
                return !disposed && (thumbnail != IntPtr.Zero || backdrop != null && lastAlpha > 0) && WindowState(Handle).Length == 0 &&
                    GetWindowRect(Handle, out bounds) && MonitorFromRect(ref bounds, 0) != IntPtr.Zero;
            }
        }

        // An ordinary overlay can switch to per-tile alpha without replacing its HWND.
        public Overlay(IntPtr target, IntPtr source)
        {
            if (target == IntPtr.Zero || source == IntPtr.Zero || target == source)
                throw new ArgumentException("Expected distinct target and wallpaper windows.");
            this.target = target;
            this.source = source;
            targetThread = GetWindowThreadProcessId(target, out targetPid);
            sourceThread = GetWindowThreadProcessId(source, out sourcePid);
            surface = new Surface(this);
            // Out-of-context notification on this message loop. No code runs
            // inside the target. The caller's timer also works without a hook.
            if (targetThread != 0 && targetPid != 0)
            {
                onMove = OnLocationChanged;
                moveHook = SetWinEventHook(LocationChange, LocationChange, IntPtr.Zero,
                    onMove, targetPid, targetThread, 0);
                // Destroy, show, hide and virtual desktop cloak/uncloak. Keep
                // the same per-process and per-thread scope as location events.
                lifeHook = SetWinEventHook(0x8001, 0x8003, IntPtr.Zero, onMove, targetPid, targetThread, 0);
                cloakHook = SetWinEventHook(0x8017, 0x8018, IntPtr.Zero, onMove, targetPid, targetThread, 0);
            }
        }

        private void OnLocationChanged(IntPtr hook, uint ev, IntPtr hwnd, int obj,
                                       int child, uint thread, uint time)
        {
            if (disposed || pending || lastStrength == 0 || hwnd != target || obj != 0 || child != 0)
                return;
            pending = PostMessage(Handle, SyncMessage, IntPtr.Zero, IntPtr.Zero);
        }

        public void Sync(int strength, string fit, bool activeOnly)
        {
            SyncCore(strength, fit, activeOnly, default(OverlayRegions));
        }

        internal void SyncRegions(Profile profile, bool enhanced)
        {
            if (disposed || syncing) return;
            if (profile == null) throw new ArgumentNullException("profile");
            if (backdrop != null) throw new InvalidOperationException("Cannot tile a client mask.");
            var regions = new OverlayRegions(profile, enhanced);
            SyncCore(regions.Peak, profile.Fit, profile.FocusOnly, regions);
        }

        private void SyncCore(int strength, string fit, bool activeOnly, OverlayRegions regions)
        {
            if (disposed || syncing) return;
            syncing = true;
            try
            {
                lastStrength = Math.Max(0, Math.Min(100, strength));
                lastFit = fit;
                lastActiveOnly = activeOnly;
                lastRegions = regions;
                Rectangle client, image, frame;
                if (lastStrength == 0 || !Matches(target, targetThread, targetPid) ||
                    TargetState(target, activeOnly, out client, out frame).Length != 0 ||
                    !Usable(source, sourceThread, sourcePid) || !GetClientBounds(source, out image))
                {
                    Suspend();
                    return;
                }

                Rectangle position, crop;
                Layout(client, image.Size, fit, out position, out crop);
                // A contain margin can hide every nonzero area. Do not create
                // and discard a thumbnail on every tracking tick in that case.
                if (regions.Split && regionTiles == null && !regions.Intersects(client, position))
                {
                    Suspend();
                    return;
                }
                Place(position, frame, image, crop, (lastStrength * 255 + 50) / 100, client);
                FollowInk(client, frame);
            }
            catch
            {
                Suspend();
                // Either endpoint may have gone away during this update.
                if (Usable(target, targetThread, targetPid) && Usable(source, sourceThread, sourcePid))
                    throw;
            }
            finally { syncing = false; }
        }

        // The coordinator checks the same visibility rules before allocating an
        // engine window. Sources themselves are deliberately parked off-screen.
        internal static string HiddenReason(IntPtr target, bool activeOnly)
        {
            Rectangle client, frame;
            return TargetState(target, activeOnly, out client, out frame);
        }

        private static string TargetState(IntPtr hwnd, bool activeOnly, out Rectangle client,
                                          out Rectangle frame)
        {
            client = frame = Rectangle.Empty;
            string reason = WindowState(hwnd);
            if (reason.Length != 0) return reason;
            if (IsTopmost(hwnd)) return "窗口已置顶";
            if (activeOnly && GetForegroundWindow() != hwnd) return "等待应用回到前台";
            if (!GetClientBounds(hwnd, out client)) return "窗口已隐藏";
            Rect bounds;
            frame = DwmGetWindowAttribute(hwnd, 9, out bounds, 16) == 0
                ? bounds.ToRectangle() : client;
            client.Intersect(frame); // Exclude the invisible resize border.
            if (client.Width <= 0 || client.Height <= 0) return "窗口已隐藏";
            // MonitorFromWindow also considers a non-client border. Only the
            // drawable area should keep an off-screen renderer alive.
            Rect drawable = new Rect(client);
            return MonitorFromRect(ref drawable, 0) == IntPtr.Zero ? "窗口在屏幕外" : String.Empty;
        }

        private static string WindowState(IntPtr hwnd)
        {
            if (!IsWindowVisible(hwnd)) return IsWindow(hwnd) ? "窗口已隐藏" : "窗口已关闭";
            if (IsIconic(hwnd)) return "窗口已最小化";
            int cloaked;
            if (DwmGetWindowAttribute(hwnd, 14, out cloaked, 4) != 0) return "桌面合成暂不可用";
            return cloaked != 0 ? "窗口不在当前桌面" : String.Empty;
        }

        private static bool Matches(IntPtr hwnd, uint thread, uint pid)
        {
            uint currentPid;
            return thread != 0 && GetWindowThreadProcessId(hwnd, out currentPid) == thread &&
                   currentPid == pid;
        }

        private static bool Usable(IntPtr hwnd, uint thread, uint pid)
        {
            return Matches(hwnd, thread, pid) && WindowState(hwnd).Length == 0;
        }

        private static bool IsTopmost(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && (GetWindowLong(hwnd, -20) & ExTopmost) != 0;
        }

        private static bool GetClientBounds(IntPtr hwnd, out Rectangle result)
        {
            result = Rectangle.Empty;
            Rect rect;
            Point origin = Point.Empty;
            if (!GetClientRect(hwnd, out rect) || !ClientToScreen(hwnd, ref origin) ||
                rect.Right <= 0 || rect.Bottom <= 0) return false;
            result = new Rectangle(origin.X, origin.Y, rect.Right, rect.Bottom);
            return true;
        }

        // In contain mode the HWND itself is smaller. The unused margins are
        // entirely untouched even at full opacity.
        internal static void Layout(Rectangle client, Size sourceSize, string fit,
                                    out Rectangle position, out Rectangle crop)
        {
            position = client;
            crop = new Rectangle(Point.Empty, sourceSize);
            int w = client.Width, h = client.Height;
            int sw = sourceSize.Width, sh = sourceSize.Height;
            bool wider = (long)sw * h > (long)w * sh;
            if (String.Equals(fit, "stretch", StringComparison.OrdinalIgnoreCase)) return;
            if (String.Equals(fit, "contain", StringComparison.OrdinalIgnoreCase))
            {
                int width = wider ? w : Scale(sw, h, sh);
                int height = wider ? Scale(sh, w, sw) : h;
                position = new Rectangle(client.Left + (w - width) / 2,
                    client.Top + (h - height) / 2, width, height);
            }
            else
            {
                int width = wider ? Scale(sh, w, h) : sw;
                int height = wider ? sh : Scale(sw, h, w);
                crop = new Rectangle((sw - width) / 2, (sh - height) / 2, width, height);
            }
        }

        private static int Scale(int value, int numerator, int denominator)
        {
            return Math.Max(1, (int)(((long)value * numerator + denominator / 2) / denominator));
        }

        private void Place(Rectangle position, Rectangle frame, Rectangle image, Rectangle crop, int alpha, Rectangle client)
        {
            IntPtr hwnd = Handle;
            bool initial = backdrop != null ? lastAlpha < 0 : thumbnail == IntPtr.Zero;
            bool switching = lastRegions.Split != (regionTiles != null);
            if (initial || switching) SetAlpha(0);
            if (initial && backdrop == null)
                CheckDwm("DwmRegisterThumbnail", DwmRegisterThumbnail(hwnd, source, out thumbnail));
            // Insert immediately above the target. A topmost predecessor must
            // never promote this popup to the global topmost band.
            IntPtr previous = GetWindow(target, 3); // GW_HWNDPREV
            if (IsTopmost(previous)) previous = IntPtr.Zero;
            // Monitor and DPI changes can move only the popup. The cached
            // target rectangle is insufficient to detect that displacement.
            Rect actual;
            bool move = initial || position != lastPosition || !GetWindowRect(hwnd, out actual) ||
                        actual.ToRectangle() != position;
            bool show = !Visible;
            if (move || show || previous != hwnd)
            {
                int flags = NoActivation | (show ? ShowWindow : 0) |
                    (move ? 0 : NoGeometry) | (previous == hwnd ? NoZOrder : 0);
                if (!SetWindowPos(hwnd, previous, position.X, position.Y, position.Width,
                                  position.Height, flags))
                {
                    Suspend();
                    return; // A transient predecessor may have just closed.
                }
                if (IsTopmost(hwnd))
                {
                    SetWindowPos(hwnd, new IntPtr(-2), 0, 0, 0, 0, NoActivation | NoGeometry | HideWindow);
                    Suspend();
                    return;
                }
                // Dialogs and other applications can enter the z-order while
                // SetWindowPos is in progress. Fail closed until the next sync.
                if (GetWindow(target, 3) != hwnd)
                {
                    Suspend();
                    return;
                }
            }

            if (backdrop != null)
            {
                var current = backdrop.ForDisplay(target);
                if (current == null) { Suspend(); return; }
                backdrop = current;
                if (!backdrop.Draw(position, frame, crop, client)) alpha = 0;
            }
            frame.Offset(-position.X, -position.Y);
            int diameter = CornerDiameter();
            ClipCorners(Handle, frame, diameter, ref lastFrame, ref lastDiameter);
            // Moving a source, including moving it off-screen, can invalidate
            // DWM's client-area mapping even if its dimensions are unchanged.
            bool remap = switching || move || show || image != lastSource || crop != lastCrop;
            if (lastRegions.Split)
            {
                if (regionTiles == null) regionTiles = new RegionTiles();
                if (!regionTiles.Apply(this, lastRegions, client, position, crop, remap)) { Suspend(); return; }
                alpha = 255; // Opacity is already applied once to each DWM thumbnail.
            }
            else if (backdrop == null && remap)
            {
                ReleaseTiles();
                var props = new ThumbnailProperties
                {
                    Flags = 1 | 2 | 4 | 8 | 16,
                    Destination = new Rect(new Rectangle(Point.Empty, position.Size)),
                    Source = new Rect(crop),
                    Opacity = 255, Visible = 1, ClientOnly = 1
                };
                CheckDwm("DwmUpdateThumbnailProperties", DwmUpdateThumbnailProperties(thumbnail, ref props));
            }
            if (lastAlpha != alpha) SetAlpha(alpha);
            lastSource = image;
            lastPosition = position;
            lastCrop = crop;
        }

        // Preserve DWM as a ready fallback. Never show a second wallpaper
        // through a transparent fade or a contain-mode margin.
        private bool covered;
        private void CoverThumbnail(bool hide)
        {
            if (covered == hide) return;
            covered = hide;
            if (lastAlpha >= 0 && thumbnail != IntPtr.Zero) SetAlpha(lastAlpha);
        }

        private void SetAlpha(int value)
        {
            if (!SetLayeredWindowAttributes(Handle, 0, (byte)(covered ? 0 : value), 2))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            lastAlpha = value;
        }

        private int CornerDiameter()
        {
            int preference;
            if (IsZoomed(target) || DwmGetWindowAttribute(target, 33, out preference, 4) != 0 ||
                preference == 1 || (preference == 0 && (GetWindowLong(target, -16) & 0xC40000) == 0))
                return 0;
            int dpi = (int)GetDpiForWindow(target);
            return Scale(preference == 3 ? 8 : 16, dpi > 0 ? dpi : 96, 96);
        }

        private static bool ClipCorners(IntPtr hwnd, Rectangle frame, int diameter,
            ref Rectangle lastFrame, ref int lastDiameter)
        {
            if (frame == lastFrame && diameter == lastDiameter) return true;
            if (diameter != 0 || lastDiameter != 0)
            {
                IntPtr region = diameter == 0 ? IntPtr.Zero :
                    CreateRoundRectRgn(frame.Left, frame.Top, frame.Right + 1, frame.Bottom + 1,
                        diameter, diameter);
                if (diameter != 0 && region == IntPtr.Zero) return false;
                // SetWindowRgn takes ownership only on success.
                if (SetWindowRgn(hwnd, region, true) == 0)
                {
                    if (region != IntPtr.Zero) DeleteObject(region);
                    return false;
                }
            }
            lastFrame = frame;
            lastDiameter = diameter;
            return true;
        }

        private static void CheckDwm(string function, int result)
        {
            if (result < 0)
                throw new InvalidOperationException(function + " failed (0x" + result.ToString("X8") + ").");
        }

        public void Hide()
        {
            lastStrength = 0;
            if (!disposed) Suspend();
        }

        private void Suspend()
        {
            StopInk();
            if (backdrop != null)
            {
                lastAlpha = -1;
                backdrop.Hide();
            }
            if (Visible)
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, NoActivation | NoGeometry | NoZOrder | HideWindow);
            ReleaseTiles();
            if (thumbnail != IntPtr.Zero)
            {
                DwmUnregisterThumbnail(thumbnail);
                thumbnail = IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            Hide();
            disposed = true;
            if (moveHook != IntPtr.Zero) UnhookWinEvent(moveHook);
            if (lifeHook != IntPtr.Zero) UnhookWinEvent(lifeHook);
            if (cloakHook != IntPtr.Zero) UnhookWinEvent(cloakHook);
            moveHook = lifeHook = cloakHook = IntPtr.Zero;
            backdrop = null;
            surface.DestroyHandle();
        }

        private sealed class Surface : NativeWindow
        {
            private readonly Overlay owner;
            internal Overlay Owner { get { return owner; } }

            internal Surface(Overlay owner)
            {
                this.owner = owner;
                CreateHandle(new CreateParams
                {
                    Style = unchecked((int)0x80000000), // WS_POPUP
                    // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_TRANSPARENT
                    // WS_EX_NOREDIRECTIONBITMAP keeps translucent thumbnails and
                    // GPU highlights from being flattened onto a black backing.
                    ExStyle = 0x082800A0, Width = 1, Height = 1
                });
                int on = 1;
                DwmSetWindowAttribute(Handle, 3, ref on, 4); // Disable show/hide transitions.
                DwmSetWindowAttribute(Handle, 12, ref on, 4); // Exclude this helper from Peek.
            }

            protected override void WndProc(ref Message message)
            {
                switch (message.Msg)
                {
                    case 0x84: message.Result = new IntPtr(-1); return; // HTTRANSPARENT
                    case 0x21: message.Result = new IntPtr(3); return;  // MA_NOACTIVATE
                    case SyncMessage:
                        if (owner.surface != this) return;
                        owner.pending = false;
                        if (owner.lastStrength > 0)
                        {
                            try { owner.SyncCore(owner.lastStrength, owner.lastFit, owner.lastActiveOnly, owner.lastRegions); }
                            catch (InvalidOperationException) { } // Timer will retry and report.
                            catch (Win32Exception) { }
                        }
                        return;
                }
                base.WndProc(ref message);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
            public Rect(Rectangle r) { Left = r.Left; Top = r.Top; Right = r.Right; Bottom = r.Bottom; }
            public Rectangle ToRectangle() { return Rectangle.FromLTRB(Left, Top, Right, Bottom); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ThumbnailProperties
        {
            public int Flags;
            public Rect Destination, Source;
            public byte Opacity;
            public int Visible, ClientOnly;
        }

        private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj,
                                           int child, uint thread, uint time);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last,
            IntPtr module, WinEventProc handler, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref Rect rect, uint flags);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, int key, byte alpha, int flags);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
            int x, int y, int width, int height, int flags);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top,
            int right, int bottom, int width, int height);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int key, out Rect value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int key, out int value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int key, ref int value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr id);
        [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr id, ref ThumbnailProperties props);
        [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr id);
    }
}
