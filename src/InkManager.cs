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
            if (!IsPaused && p.UseInk)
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

        // The text layer never requests, resizes or advances wallpaper frames.
        // Its failure must not change the original compositor or another window.
        private void SyncText(Binding b, Profile p)
        {
            if ((b.Target.App == "deepseek" && deepSeekTone.Connected) ||
                !p.UseInk || !b.CanShow || !b.InkVisible || b.Mode == 2 || !b.Window.Presented)
            {
                if (b.Window.HasInk) b.Window.StopInk();
                b.InkFailure = null;
                return;
            }
            if (b.InkFailure.HasValue && unchecked((uint)(Environment.TickCount - b.InkFailure.Value)) < 15000u)
                return;
            try
            {
                if (!b.Window.HasInk && !CheckTextPermission(b.Target.App)) return;
                b.Window.SyncInk(b.Target, p, gpu);
                b.InkFailure = null;
            }
            catch (Exception)
            {
                b.InkFailure = Environment.TickCount;
                b.Window.StopInk();
                Warning = "暂时无法在此窗口给文字着色，已保留原壁纸。请检查窗口状态后重新选色。";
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
            if (!settings.Profiles[app].UseInk || IsPaused) StopText(app);
            else if (active && CheckTextPermission(app)) Sync();
            else Reconcile(); // Resolve visibility before first capture.
        }

        internal string TextStatus(string app)
        {
            if (!PluginApi.Host(app)) return "permission";
            var p = settings.Profiles[app];
            if (!p.TextAllowed) return "permission";
            if (String.IsNullOrEmpty(p.TextColor)) return "default";
            if (!p.Enabled) return "waiting";
            if (IsPaused || p.Hidden) return "paused";
            if (app == "deepseek" && deepSeekTone.Applied) return "native";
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
