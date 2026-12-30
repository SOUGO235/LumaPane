using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumaPane
{
    public sealed partial class Overlay
    {
        // Unlike the wallpaper, ink covers the complete client, even in
        // contain mode. Preserve a single target -> wallpaper -> ink chain.
        private sealed class InkLayer
        {
            internal readonly Surface Popup;
            internal readonly Profile Profile;
            internal readonly LightLayer Wallpaper;
            private LightSwap fade;
            private ReadingStyle previous;
            private LightDevice shadeDevice;
            internal readonly object Identity;
            internal InkView View;
            internal Rectangle Client, Clip;
            internal int Diameter;
            internal bool Shown;

            internal InkLayer(Overlay owner, object identity, Profile profile, LightLayer wallpaper)
            {
                Profile = profile;
                Wallpaper = wallpaper;
                Identity = identity;
                Popup = new Surface(owner);
            }

            internal void DrawFade(Rectangle client, Size image, LightDevice gpu)
            {
                var style = new ReadingStyle(Profile, new Rectangle(Point.Empty, client.Size), image, 0);
                if (previous.Matches(style)) return;
                if (fade == null)
                {
                    gpu.Acquire();
                    shadeDevice = gpu;
                    fade = new LightSwap(Popup.Handle, gpu.Device, client.Width, client.Height);
                }
                else if (previous.View.Size != client.Size) fade.Resize(client.Width, client.Height);
                shadeDevice.Painter.PaintFade(fade.RenderTargetView, style);
                fade.Present();
                previous = style;
            }

            internal void Close()
            {
                try
                {
                    if (View != null) View.Dispose();
                    if (fade != null) fade.Dispose();
                }
                finally { if (shadeDevice != null) shadeDevice.Release(); }
            }

            internal void Hide()
            {
                Shown = false;
                if (IsWindowVisible(Popup.Handle))
                    SetWindowPos(Popup.Handle, IntPtr.Zero, 0, 0, 0, 0, NoActivation | NoGeometry | NoZOrder | HideWindow);
            }
        }

        private InkLayer ink;

        internal bool HasInk { get { return ink != null && ink.View != null; } }
        internal bool HasReading { get { return ink != null; } }
        internal bool InkShown { get { return HasInk && ReadingShown; } }
        internal bool BorderlessApplied { get { return backdrop != null ? backdrop.BorderlessApplied : HasInk && ink.View.BorderlessApplied; } }
        internal bool ReadingShown
        {
            get
            {
                return ink != null && ink.Shown && IsWindowVisible(ink.Popup.Handle) &&
                    GetWindow(target, 3) == Handle && GetWindow(Handle, 3) == ink.Popup.Handle;
            }
        }
        internal IntPtr Anchor { get { return ReadingShown ? ink.Popup.Handle : Handle; } }

        // The regular coordinator owns focus, visibility and subscription
        // lifetime. A notification can never create a new capture session.
        internal void FollowClient(Action refresh)
        {
            if (disposed) return;
            if (GetForegroundWindow() != target) refresh = null;
            if (HasInk) ink.View.Listen(refresh);
            else if (backdrop != null) backdrop.Listen(refresh);
        }

        // Do not reposition HWNDs or create layers on the frame callback.
        // Let the next geometry tick handle any move, resize or focus change.
        internal void RefreshInk(object identity, Profile profile, LightLayer wallpaper)
        {
            if (disposed || syncing || !InkShown || ink.Identity != identity ||
                ink.Profile != profile || ink.Wallpaper != wallpaper) return;
            Rectangle client, frame;
            if (TargetState(target, profile.FocusOnly, out client, out frame).Length != 0)
            {
                StopInk();
                return;
            }
            Rectangle relative = frame;
            relative.Offset(-client.X, -client.Y);
            var current = ink;
            if (current == null || current.View == null) return;
            if (client == current.Client && relative == current.Clip && current.View.Draw(client, frame, wallpaper)) return;
            if (ink != current) return;
            current.Hide();
            CoverThumbnail(false);
        }

        // A second predecessor is valid only if both popups are ours and the
        // first one belongs to this exact target. Never jump over a dialog.
        internal static bool IsAnchor(IntPtr target, IntPtr candidate)
        {
            if (candidate == IntPtr.Zero || target == IntPtr.Zero) return false;
            IntPtr first = GetWindow(target, 3);
            if (first == candidate) return true;
            if (first == IntPtr.Zero || GetWindow(first, 3) != candidate) return false;
            var wallpaper = NativeWindow.FromHandle(first) as Surface;
            return wallpaper != null && wallpaper.Owner.target == target &&
                wallpaper.Owner.Handle == first && wallpaper.Owner.Anchor == candidate;
        }

        internal void SyncInk(TargetWindow window, Profile profile, LightLayer wallpaper, LightDevice gpu)
        {
            if (window == null || window.Handle != target || !PluginApi.Host(window.App) ||
                window.Thread != targetThread || window.Pid != targetPid)
            {
                StopInk();
                return;
            }
            SyncInkCore(window, profile, wallpaper, gpu);
        }

#if LUMAPANE_TESTS
        internal void SyncInk(Form chart, Profile profile, LightLayer wallpaper)
        {
            if (chart == null || chart.IsDisposed || !chart.IsHandleCreated || chart.Handle != target ||
                Control.FromHandle(target) != chart) throw new ArgumentException("Expected an in-process calibration window.");
            SyncInkCore(chart, profile, profile.UseInk ? wallpaper : null, wallpaper.Gpu);
        }
#endif

        private void SyncInkCore(object identity, Profile profile, LightLayer wallpaper, LightDevice gpu)
        {
            bool tint = wallpaper != null;
            Rectangle client, frame;
            if (disposed || profile == null || !profile.Enabled || profile.Hidden || profile.UseBase ||
                profile.PageLayer || profile.PageOnly || (tint ? !profile.UseInk : !profile.HasFade) ||
                (tint && !wallpaper.Ready) || backdrop != null ||
                thumbnail == IntPtr.Zero || !Presented || !Matches(target, targetThread, targetPid) ||
                GetWindow(target, 3) != Handle || TargetState(target, profile.FocusOnly, out client, out frame).Length != 0)
            {
                StopInk();
                return;
            }
            try
            {
                if (ink != null && (ink.Identity != identity || ink.Profile != profile || ink.Wallpaper != wallpaper || HasInk != tint)) StopInk();
                if (ink == null)
                {
                    ink = new InkLayer(this, identity, profile, wallpaper);
                    IntPtr hwnd = ink.Popup.Handle;
                    if (!SetLayeredWindowAttributes(hwnd, 0, 255, 2))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    if (tint)
                    {
#if LUMAPANE_TESTS
                        if (identity is Form) ink.View = new InkView(hwnd, (Form)identity, profile, wallpaper.Gpu);
                        else
#endif
                            ink.View = new InkView(hwnd, (TargetWindow)identity, profile, wallpaper.Gpu);
                    }
                }
                if (!tint) ink.DrawFade(client, lastSource.Size, gpu);
                else if (!ink.View.Draw(client, frame, wallpaper))
                {
                    ink.Hide();
                    CoverThumbnail(false);
                    return;
                }
                if ((tint && !profile.UseInk) || !PlaceInk(client, frame)) StopInk();
                else CoverThumbnail(tint);
            }
            catch
            {
                StopInk();
                throw; // The coordinator can back off without replacing the wallpaper.
            }
        }

        // Location hooks may move a previously drawn layer. They cannot start
        // capture or process a new frame outside the coordinator's consent check.
        private void FollowInk(Rectangle client, Rectangle frame)
        {
            if (ink == null) return;
            if ((HasInk ? !ink.Profile.UseInk : !ink.Profile.HasFade) || !Presented) { StopInk(); return; }
            if (!ink.Shown) return;
            Rectangle relative = frame;
            relative.Offset(-client.X, -client.Y);
            if (client.Size != ink.Client.Size || relative != ink.Clip) { ink.Hide(); CoverThumbnail(false); return; }
            if (client == ink.Client && GetWindow(Handle, 3) == ink.Popup.Handle) return;
            try { if (!PlaceInk(client, frame)) StopInk(); }
            catch (Win32Exception) { StopInk(); }
        }

        private bool PlaceInk(Rectangle client, Rectangle frame)
        {
            IntPtr hwnd = ink.Popup.Handle;
            if (hwnd == IntPtr.Zero || GetWindow(target, 3) != Handle || IsTopmost(hwnd)) return false;
            IntPtr previous = GetWindow(Handle, 3);
            if (IsTopmost(previous)) previous = IntPtr.Zero;
            Rect actual;
            bool move = client != ink.Client || !GetWindowRect(hwnd, out actual) || actual.ToRectangle() != client;
            bool show = !ink.Shown || !IsWindowVisible(hwnd);
            frame.Offset(-client.X, -client.Y);
            if (!ClipCorners(hwnd, frame, lastDiameter, ref ink.Clip, ref ink.Diameter))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (move || show || previous != hwnd)
            {
                int flags = NoActivation | (show ? ShowWindow : 0) | (move ? 0 : NoGeometry) |
                    (previous == hwnd ? NoZOrder : 0);
                if (!SetWindowPos(hwnd, previous, client.Left, client.Top, client.Width, client.Height, flags))
                    return false;
                if (IsTopmost(hwnd) || GetWindow(target, 3) != Handle || GetWindow(Handle, 3) != hwnd)
                    return false;
            }
            ink.Client = client;
            ink.Shown = true;
            return true;
        }

        internal void StopInk()
        {
            var current = ink;
            if (current == null) return;
            ink = null;
            current.Hide();
            try { current.Close(); }
            catch (COMException) { /* A lost device must not hide the ordinary wallpaper. */ }
            finally
            {
                current.Popup.DestroyHandle();
                CoverThumbnail(false);
            }
        }
    }
}
