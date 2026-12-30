using System;
using System.Windows.Controls;

namespace LumaPane
{
    internal sealed partial class Shell
    {
        // Runs on the dispatcher for all three entry points. No grants, mode
        // changes, wallpaper switches or library reloads on a slider change.
        internal void SetAppearance(string target, string mode, string field, object value)
        {
            Profile p;
            if (disposed || quitting || !PluginApi.Host(target) || !settings.Profiles.TryGetValue(target, out p) ||
                !Appearance.Editable(p, mode, field, value))
                throw new InvalidOperationException("当前客户端或分区已变化，请刷新面板。");
            if (field == "textColor") value = Appearance.Color((string)value);
            if (Equals(Appearance.Get(p, mode, field), value)) return;
            bool wasHidden = p.Hidden;
            Appearance.Set(p, mode, field, value);
            if (mode == "surface")
            {
                if (!isolated && p.PageLayer && p.Enabled && !settings.Paused) manager.TunePage(target);
                Changed();
            }
            else if (mode == "overlay" && field == "textColor") Changed();
            else RefreshBase(p, wasHidden != p.Hidden);
            if (Window != null && AppId == target)
            {
                bool prior = suppress;
                suppress = true;
                try
                {
                    if (previewMode == 0) ShowZonePreview(mode);
                    Get<Slider>("OpacityControl").Value = p.Strength;
                    DisplayBase();
                }
                finally { suppress = prior; }
                DrawPreview();
                Indicate();
            }
            if (dock != null) dock.RefreshAppearance();
        }
    }
}
