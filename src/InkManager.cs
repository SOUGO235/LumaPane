using System;

namespace LumaPane
{
    internal sealed partial class BackdropManager
    {
        internal event Action<string> TextPermissionLost;
        private readonly DeepSeekTone deepSeekTone = new DeepSeekTone();

        private void SyncDeepSeekTone()
        {
            var p = settings.Profiles["deepseek"];
            if (!IsPaused && p.UseInk && !p.ProtectText)
                foreach (var b in bindings.Values)
                    if (b.Target.App == "deepseek" && b.CanShow && b.InkVisible && b.Mode != 2 && b.Window.Presented)
                    {
                        deepSeekTone.Set(p.TextColor);
                        return;
                    }
            deepSeekTone.Set(null);
        }

        internal bool CheckTextPermission(string app)
        {
            if (!PluginApi.Host(app) || !settings.Profiles[app].TextAllowed) return false;
            if (!settings.ObserveTextDenial(app)) return true;
            StopText(app);
            if (TextPermissionLost != null) TextPermissionLost(app);
            return false;
        }

        internal void StopText(string app)
        {
            if (app == "deepseek") deepSeekTone.Set(null);
            foreach (var b in bindings.Values)
                if (b.Target.App == app)
                {
                    b.InkFailure = null;
                    b.Window.StopInk();
                }
        }

        private bool GpuText(Binding b, Profile p)
        {
            return p.UseInk && b.InkVisible &&
                !(b.Target.App == "deepseek" && !p.ProtectText && deepSeekTone.Connected);
        }

        private bool NeedsReading(Binding b, Profile p)
        {
            return !p.UseBase && !p.PageOnly && !p.PageLayer && PluginApi.Host(b.Target.App) &&
                (p.HasFade || GpuText(b, p));
        }

        // A failed or occluded reading layer must leave the ordinary DWM
        // wallpaper usable. The source lease remains with the coordinator.
        private void SyncText(Binding b, Profile p, bool frameOnly = false)
        {
            bool tint = GpuText(b, p);
            if (!b.CanShow || !NeedsReading(b, p) || b.Mode == 2 || !b.Window.Presented ||
                (tint && (b.Source.GpuFailed || b.Source.Light == null || !b.Source.Light.Ready)))
            {
                if (b.Window.HasReading) b.Window.StopInk();
                b.InkFailure = b.Source.GpuFailed && p.UseInk ? (int?)Environment.TickCount : null;
                return;
            }
            if (b.InkFailure.HasValue && unchecked((uint)(Environment.TickCount - b.InkFailure.Value)) < 15000u)
                return;
            try
            {
                if (frameOnly)
                {
                    if (tint) b.Window.RefreshInk(b.Target, p, b.Source.Light);
                    return;
                }
                if (tint && !b.Window.HasInk && !CheckTextPermission(b.Target.App)) return;
                b.Window.SyncInk(b.Target, p, tint ? b.Source.Light : null, gpu);
                if (b.Window.HasInk) WantsFastBase = true;
                b.InkFailure = null;
            }
            catch (Exception)
            {
                b.InkFailure = Environment.TickCount;
                b.Window.StopInk();
                Warning = "暂时无法为此窗口应用阅读效果，已保留原壁纸。请检查窗口状态后重新选色。";
            }
        }

        // Runs on the owner dispatcher. Only refresh the existing foreground
        // view. Never enumerate windows, advance the wallpaper, or acquire a
        // new target in response to an asynchronous capture notification.
        private void RefreshClient(Binding b)
        {
            if (disposed || IsPaused || !b.CanShow || b.Mode < 0) return;
            var p = settings.Profiles[b.Target.App];
            if (!p.Enabled || p.Hidden || !p.HasText) return;
            if (b.Mode != 2)
            {
                if (b.InkVisible && b.Window.HasInk) SyncText(b, p, true);
                return;
            }
            if (!p.UseBase || b.Blocked || !b.Window.Presented) return;
            try { b.Window.Sync(p.BaseStrength, p.Fit, p.FocusOnly); }
            catch (Exception ex)
            {
                b.Blocked = true;
                b.Detach();
                Warning = "窗口合成暂不可用 · " + ex.Message;
            }
        }

        internal void RefreshText(string app)
        {
            bool active = false;
            foreach (var b in bindings.Values)
                if (b.Target.App == app)
                {
                    b.InkFailure = null;
                    if (b.Window.HasInk) active = true;
                }
            if (!settings.Profiles[app].UseInk || IsPaused)
            {
                StopText(app);
                Reconcile();
            }
            else if (active && CheckTextPermission(app)) Sync();
            else Reconcile(); // Resolve visibility before first capture.
        }

        // Report only a live result. Windows can still require the border
        // for another app's capture session on the same window.
        internal bool? BorderStatus(string app)
        {
            bool? accepted = null;
            foreach (var b in bindings.Values)
            {
                if (b.Target.App != app || !b.CanShow || b.Mode < 0 || !b.Window.Presented ||
                    (b.Mode != 2 && !b.Window.InkShown)) continue;
                if (!b.Window.BorderlessApplied) return false;
                accepted = true;
            }
            return accepted;
        }

        internal string TextStatus(string app)
        {
            if (!PluginApi.Host(app)) return "permission";
            var p = settings.Profiles[app];
            if (!p.TextAllowed) return "permission";
            if (!p.HasText) return "default";
            if (!p.Enabled) return "waiting";
            if (IsPaused || p.Hidden) return "paused";
            if (app == "deepseek" && !p.ProtectText && deepSeekTone.Applied) return "native";
            bool failed = false;
            foreach (var b in bindings.Values)
            {
                if (b.Target.App != app) continue;
                if (b.Window.InkShown) return "active";
                if (b.InkFailure.HasValue) failed = true;
            }
            return failed ? "unavailable" : "waiting";
        }
    }
}
