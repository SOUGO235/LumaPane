using System;
using System.Windows;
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
            bool same = Equals(Appearance.Get(p, mode, field), value) && !(field == "textColor" && p.ThemeText);
            if (same && field != "textColor") return;
            bool wasHidden = p.Hidden;
            Appearance.Set(p, mode, field, value);
            if (mode == "surface")
            {
                if (!isolated && p.PageLayer && p.Enabled && !settings.Paused) manager.TunePage(target);
                Changed();
            }
            else if (mode == "overlay" && (field == "textColor" || field == "protectText"))
            {
                if (!same) Changed();
                if (!isolated) manager.RefreshText(target);
            }
            else RefreshBase(p, wasHidden != p.Hidden);
            RefreshAppearanceHost(target, mode);
        }

        private void RefreshAppearanceHost(string target, string mode)
        {
            if (Window != null && AppId == target)
            {
                bool prior = suppress;
                suppress = true;
                try
                {
                    if (previewMode == 0) ShowZonePreview(mode);
                    Get<Slider>("OpacityControl").Value = Profile.Strength;
                    DisplayBase();
                }
                finally { suppress = prior; }
                DrawPreview();
                Indicate();
            }
            if (dock != null) dock.RefreshAppearance();
        }

        internal string TextStatus(string target)
        {
            return manager.TextStatus(target);
        }

        private void TextPermissionLost(string app)
        {
            playRequest++;
            if (Window != null && app == AppId) { RefreshTextStatus(); DrawPreview(); }
            if (dock != null) dock.RefreshAppearance();
            Notify(LabelFor(app) + " 的普通模式文字着色授权已撤销或无法核实，已停止着色。", 9000);
        }

        // Only explicit companion and drawer clicks reach this code. Plugin
        // commands can set a color, but cannot request or create a grant.
        private bool requestingInk;
        internal bool SetTextPermission(string target, bool allow, Func<bool> current = null)
        {
            if (disposed || quitting || requestingInk || !PluginApi.Host(target)) return false;
            var p = settings.Profiles[target];
            string mode = Appearance.Mode(p);
            if (allow == p.TextAllowed) return true;
            if (allow)
            {
                if (isolated || mode != "overlay") return false;
                string oldColor = p.TextColor, oldProject = p.Project, app = AppId;
                int ticket = playRequest;
                bool enabled = p.Enabled, automatic = p.ThemeText;
                requestingInk = true;
                try
                {
                    string question = "允许在普通模式和浅色增强中为 " + LabelFor(target) + " 的文字着色？\n\n" +
                        (target == "deepseek" ? "关闭自动对比度时，已连接的 DeepSeek 插件会直接同步标签文字颜色。开启自动对比度或未连接时使用本机 GPU。\n\n" : "") +
                        "选择自定义字色或开启自动增强，并显示壁纸时，LumaPane 会通过 Windows 单窗口捕获，在本机显卡上处理该客户端当前和以后打开的主窗口画面。不会读取对话文本、保存或上传画面。\n\n" +
                        "合成整帧后显示，可能有轻微延迟、影响相似图标并增加显卡负载。Windows 可能显示捕获边框。恢复默认色可停止处理。\n\n" +
                        "仅记住此客户端的普通文字着色授权。可随时在「客户端文字颜色」中撤销，壁纸打底授权保持不变。";
                    if (MessageBox.Show(Window, question, "普通模式文字着色 · " + LabelFor(target),
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                        return false;
                    if (disposed || quitting || app != AppId || ticket != playRequest || p != settings.Profiles[target] ||
                        p.Project != oldProject || enabled != p.Enabled || oldColor != p.TextColor || automatic != p.ThemeText || p.TextAllowed ||
                        mode != Appearance.Mode(p) || (current != null && !current())) return false;
                    settings.GrantText(target);
                }
                catch (Exception ex) { Notify("未能允许文字着色 · " + ex.Message); return false; }
                finally { requestingInk = false; }
            }
            else
            {
                playRequest++;
                settings.RevokeText(target);
                manager.StopText(target);
            }
            if (!isolated)
            {
                dirty = true;
                Save();
                if (allow && p.TextAllowed) manager.RefreshText(target);
                if (!allow && settings.TextRevocationAtRisk)
                    MessageBox.Show(Window, "文字着色已停止，撤销记录暂时无法保存。请检查本地设置文件，程序会重试。",
                        "文字着色授权", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            RefreshAppearanceHost(target, mode);
            return p.TextAllowed == allow;
        }

        internal bool SetLocalTextColor(string target, string mode, string value, Func<bool> current = null)
        {
            if (disposed || quitting || requestingInk || !PluginApi.Host(target) || !Appearance.ValidColor(value) ||
                mode != Appearance.Mode(settings.Profiles[target]) || (current != null && !current())) return false;
            if (mode == "overlay" && value.Length != 0 && !settings.Profiles[target].TextAllowed &&
                !SetTextPermission(target, true, current)) return false;
            if (disposed || quitting || (current != null && !current())) return false;
            SetAppearance(target, mode, "textColor", value);
            return true;
        }
    }
}
