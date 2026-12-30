using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Windows;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace LumaPane
{
    // The installed plugins have no open network port. Queries read local
    // metadata on demand. Mutations converge on one per-user UI/render worker.
    internal static class PluginApi
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly SecurityIdentifier Owner = OwnerId();
        private static readonly string PipeName = PipeAddress();

        private static SecurityIdentifier OwnerId()
        {
            using (var identity = WindowsIdentity.GetCurrent()) return identity.User;
        }

        private static string PipeAddress()
        {
            using (var process = Process.GetCurrentProcess())
                return "LumaPane.control.v2." + Owner.Value + "." + process.SessionId;
        }
        private static readonly object CacheLock = new object();
        private static Library cached;
        private static string cacheKey;
        private static DateTime cacheUntil;

        internal static Dictionary<string, object> Failure(string message)
        {
            return new Dictionary<string, object> { { "ok", false }, { "message", message } };
        }

        internal static JavaScriptSerializer Json()
        {
            return new JavaScriptSerializer { MaxJsonLength = 1024 * 1024, RecursionLimit = 18 };
        }

        internal static bool Host(string id) { return id == "claude" || id == "codex" || id == "antigravity" || id == "deepseek"; }

        // One bounded stdin request for Claude Code Mods. Redirected standard
        // handles also work with the Windows GUI subsystem, without a console.
        internal static int Run(string host)
        {
            if (!Host(host)) return 2;
            Dictionary<string, object> result;
            try
            {
                using (var input = new StreamReader(Console.OpenStandardInput(), Utf8, true, 2048))
                {
                    var buffer = new char[4097];
                    int count = input.ReadBlock(buffer, 0, buffer.Length);
                    if (count == 0 || count == buffer.Length) throw new InvalidDataException();
                    var request = Json().DeserializeObject(new string(buffer, 0, count)) as Dictionary<string, object>;
                    result = Invoke(host, request);
                }
            }
            catch (Exception) { result = Failure("无法读取插件请求。请更新 LumaPane 后重试。"); }
            try
            {
                using (var output = new StreamWriter(Console.OpenStandardOutput(), Utf8)) output.WriteLine(Json().Serialize(result));
                return 0;
            }
            catch (Exception) { return 1; }
        }

        internal static Dictionary<string, object> Invoke(string host, Dictionary<string, object> request)
        {
            try
            {
                if (!Host(host) || request == null) return Failure("不支持的客户端。");
                string error = PluginCatalog.Validate(host, request);
                if (!String.IsNullOrEmpty(error)) return Failure(error);
                var action = (string)request["action"];
                if (action == "status" || action == "library" || action == "palette")
                {
                    string warning;
                    var settings = Preferences.Load(Preferences.FileName, out warning);
                    var key = settings.EnginePath + "|" + String.Join("|", settings.Roots);
                    Library library;
                    lock (CacheLock)
                    {
                        if (key != cacheKey || cached == null || DateTime.UtcNow > cacheUntil)
                        {
                            cached = Library.Scan(settings.EnginePath, settings.Roots.ToArray());
                            cacheKey = key;
                            cacheUntil = DateTime.UtcNow.AddSeconds(5);
                        }
                        library = cached;
                    }
                    // Page-layer authority exists only in the running desktop
                    // host. Never infer it from settings, a command or a PID.
                    object proposed;
                    string target = request.TryGetValue("target",out proposed) ? proposed as string : host;
                    Dictionary<string, object> live = null;
                    bool running = Program.HasReceiver;
                    if (running && action != "palette")
                    {
                        try
                        {
                            live = Forward(host, new Dictionary<string, object> {
                                { "action", "status" }, { "target", target } }, true);
                            if (live == null || !live.ContainsKey("ok") || !Object.Equals(live["ok"], true))
                                return Failure("本机渲染服务正忙，请刷新面板重试。");
                        }
                        catch (Exception) { return Failure("本机渲染服务正忙，请刷新面板重试。"); }
                    }
                    var result = PluginCatalog.Query(host, request, settings, library);
                    if (action != "palette" && Object.Equals(result["ok"], true))
                    {
                        if (running && target == host) MergeLiveStatus(result, live);
                        if (!running)
                        {
                            // A read must never start the resident or write to the mixer.
                            result["playbackSupported"] = true;
                            result["resolution"] = settings.Resolution;
                            result["autoBalance"] = settings.AutoBalance;
                            result["qualityStatus"] = "显示已保存的画质设置，等待渲染服务";
                            result["muted"] = settings.Muted;
                            result["volume"] = settings.Muted ? 0 : settings.Volume > 0 ? settings.Volume : 100;
                            result["audioStatus"] = "显示已保存设置，首次调整后连接音频";
                            result["audioState"] = "pending";
                        }
                        else if (live != null && live.ContainsKey("playbackSupported") && Object.Equals(live["playbackSupported"], true))
                            foreach (string field in new[] { "playbackSupported", "volume", "muted", "audioStatus", "audioState",
                                "resolution", "autoBalance", "qualityStatus" })
                                if (live.ContainsKey(field)) result[field] = live[field];
                    }
                    return result;
                }
                return Forward(host, request);
            }
            catch (Exception) { return Failure("无法连接本机渲染服务。请从 LumaPane 中检查插件状态。"); }
        }

        // The resident can have unsaved slider edits, revoked permission, or
        // a different wallpaper. Use one coherent snapshot for those fields.
        // Keep local pagination, thumbnails and search results untouched.
        internal static void MergeLiveStatus(Dictionary<string, object> result, Dictionary<string, object> live)
        {
            result.Remove("appearance");
            result.Remove("overlayHidden");
            result.Remove("textAllowed");
            result.Remove("textStatus");
            if (live == null || !live.ContainsKey("active") || !live.ContainsKey("enabled")) return;
            bool same = Object.Equals(result["active"], live["active"]) && Object.Equals(result["enabled"], live["enabled"]);
            foreach (string key in new[] {
                "active", "enabled", "paused", "strength", "fit", "still", "focusOnly", "lightBoost",
                "baseMode", "panelOpacity", "baseRegions", "baseHidden", "darkBase", "baseAllowed",
                "regionSide", "regionTop", "regionBottom", "pageLayer", "pagePending", "shade", "area",
                "sidebar", "bubble", "composer", "topbar", "toolsOpacity", "blur", "fps", "overlayHidden"
            })
            {
                object value;
                if (live.TryGetValue(key, out value)) result[key] = value;
                else result.Remove(key);
            }
            if (same && live.ContainsKey("appearance"))
            {
                result["appearance"] = live["appearance"];
                if (live.ContainsKey("textAllowed") && live.ContainsKey("textStatus"))
                {
                    result["textAllowed"] = live["textAllowed"];
                    result["textStatus"] = live["textStatus"];
                }
            }
        }

        private static int OptionalOpacity(Dictionary<string, object> req, string name, int fallback)
        {
            object value;
            if (!req.TryGetValue(name, out value)) return fallback;
            if (!(value is int) || (int)value < 0 || (int)value > 100)
                throw new ArgumentException("分层不透明度必须是 0 至 100 的整数。");
            return (int)value;
        }

        internal static void SetLook(Profile p, Dictionary<string, object> req)
        {
            // Older panels and desktop replies shared one value for the bubble
            // and composer. Keep any other settings those versions omit.
            int bubble = (int)req["bubble"];
            int composer = OptionalOpacity(req, "composer", bubble);
            int topbar = OptionalOpacity(req, "topbar", p.Topbar);
            int toolsOpacity = OptionalOpacity(req, "toolsOpacity", p.ToolsOpacity);
            object fps;
            if (req.TryGetValue("fps", out fps) && (!(fps is int) || !Profile.ValidFps((int)fps)))
                throw new ArgumentException("页面帧率上限无效。");
            p.Shade = (int)req["shade"];
            p.Area = (int)req["area"];
            p.Sidebar = (int)req["sidebar"];
            p.Bubble = bubble;
            p.Composer = composer;
            p.Topbar = topbar;
            p.ToolsOpacity = toolsOpacity;
            p.Blur = (int)req["blur"];
            if (fps != null) p.PageFps = (int)fps;
        }

        // Called on the dispatcher for validated commands, and again after
        // the user accepts a web wallpaper. A page session can end meanwhile.
        internal static string AppearanceError(Profile profile, bool connected, Dictionary<string, object> request)
        {
            object action;
            if (request.TryGetValue("action", out action) && Object.Equals(action, "appearance"))
            {
                string mode = (string)request["appearanceMode"];
                if (connected != (mode == "surface") || (profile.PageOnly && !profile.PageLayer) ||
                    (mode == "surface" && !profile.PageLayer) ||
                    !Appearance.Editable(profile, mode, (string)request["field"], request["value"]))
                    return "当前授权、显示模式或分区已变化，请刷新后再调节。";
                return "";
            }
            if (request.ContainsKey("shade") && !connected)
                return "分层会话已结束，请刷新或在桌面版重新分层启动。";
            if (request.ContainsKey("baseMode") || request.ContainsKey("strength") || request.ContainsKey("lightBoost"))
            {
                if (connected) return "已启用页面分层，请先刷新面板。";
                if (profile.PageOnly) return "正在等待页面分层。请先刷新面板，或在桌面版选择「改用兼容模式」。";
            }
            if (request.ContainsKey("regionSide") && (!profile.BaseAllowed || !profile.BaseRegions))
                return "请确认已授权壁纸打底并开启「分区调节」，再刷新面板。";
            return "";
        }

        // Apply a validated snapshot on the UI thread. Check authorization
        // again because a native web confirmation may have yielded control.
        internal static void SetBaseLook(Profile p, Dictionary<string, object> request)
        {
            if (!p.BaseAllowed || p.PageLayer || p.PageOnly)
                throw new InvalidOperationException("壁纸打底权限或模式已变化，请刷新面板。");
            bool on = (bool)request["baseMode"], dark = (bool)request["darkBase"];
            bool regions = request.ContainsKey("regionSide");
            if (regions != request.ContainsKey("regionTop") || regions != request.ContainsKey("regionBottom") ||
                !request.ContainsKey("panelOpacity"))
                throw new ArgumentException("请完整提交分区底色。");
            if (regions && (!on || !p.BaseRegions))
                throw new InvalidOperationException("请先开启「分区调节」。");
            int main = OptionalOpacity(request, "panelOpacity", p.PanelOpacity);
            int side = OptionalOpacity(request, "regionSide", p.RegionSide);
            int top = OptionalOpacity(request, "regionTop", p.RegionTop);
            int bottom = OptionalOpacity(request, "regionBottom", p.RegionBottom);
            p.BaseMode = on;
            p.DarkBase = dark;
            p.PanelOpacity = main;
            if (!regions) return; // Old panels can still adjust the main area.
            p.RegionSide = side;
            p.RegionTop = top;
            p.RegionBottom = bottom;
        }

        internal static string BaseMessage(Profile profile)
        {
            if (!profile.UseBase) return "已关闭壁纸打底。";
            if (profile.Hidden) return "已显示原界面。";
            if (profile.BaseRegions) return "主区底色不透明度 " + profile.PanelOpacity + "%，侧栏 " +
                profile.RegionSide + "%，顶部栏 " + profile.RegionTop + "%，输入区 " + profile.RegionBottom +
                "%，底栏 " + profile.RegionFooter + "%" + (profile.ToolsPercent > 0 ? "，右栏 " + profile.RegionTools + "%" : "") + "。";
            return "界面底色不透明度 " + profile.PanelOpacity + "%。";
        }

        internal static string ColorMessage(Profile p, string state)
        {
            if (!p.HasText) return "已恢复客户端默认文字颜色。";
            string choice = p.ThemeText ? "自动增强文字对比度" : p.TextColor;
            if (Appearance.Mode(p) == "overlay")
            {
                if (!p.TextAllowed) return "已预选文字效果。请在桌面伴侣的「客户端文字颜色」中点「允许着色」。";
                if (state == "unavailable") return "暂时无法为窗口着色，请检查窗口后重新选色。";
                if (state == "waiting") return "已选择 " + choice + "，等待窗口就绪。";
                if (state == "paused") return "已保存文字颜色，恢复显示后生效。";
                return "已为当前客户端应用 " + choice + "。";
            }
            if (p.Hidden) return "已保存文字颜色，显示壁纸后生效。";
            return "已保存客户端文字颜色 " + choice + "。";
        }

        internal static bool CurrentSelection(Profile p, Wallpaper item, Wallpaper selected, string id)
        {
            return p.Enabled && item != null && selected != null && !String.IsNullOrEmpty(id) &&
                !String.IsNullOrEmpty(p.Project) &&
                String.Equals(p.Project, item.Project, StringComparison.OrdinalIgnoreCase) &&
                String.Equals(p.Project, selected.Project, StringComparison.OrdinalIgnoreCase) &&
                String.Equals(item.Revision, id, StringComparison.OrdinalIgnoreCase) &&
                String.Equals(selected.Revision, id, StringComparison.OrdinalIgnoreCase);
        }

        private static Dictionary<string, object> Forward(string host, Dictionary<string, object> request, bool existingOnly=false)
        {
            using (var client = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut,
                   PipeOptions.Asynchronous, TokenImpersonationLevel.Identification))
            {
                // A missing message window means a cold start. Avoid spending a
                // connection timeout waiting for a worker we still have to launch.
                if (Program.HasReceiver)
                {
                    // A previous audio request can still be awaiting mixer
                    // confirmation. A busy resident is not a cold start.
                    try { client.Connect(3200); }
                    catch (TimeoutException) { if (Program.HasReceiver) throw; }
                }
                if (!client.IsConnected)
                {
                    if (existingOnly) return null;
                    // Use the fixed program that is already executing, with no
                    // user-controlled command, project path or shell expression.
                    string file = Assembly.GetExecutingAssembly().Location;
                    using (Process.Start(new ProcessStartInfo(file, "--resident") {
                        WorkingDirectory = Path.GetDirectoryName(file),
                        UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden
                    })) { }
                    client.Connect(5800);
                }
                var message = Json().Serialize(new { host = host, request = request });
                Write(client, message);
                return Json().Deserialize<Dictionary<string, object>>(Read(client, 8192, 7500));
            }
        }

        private static void Write(Stream stream, string value)
        {
            byte[] bytes = Utf8.GetBytes(value);
            if (bytes.Length > 8192) throw new InvalidDataException();
            byte[] header = BitConverter.GetBytes(bytes.Length);
            stream.Write(header, 0, 4);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        private static byte[] Exact(Stream stream, int count, Stopwatch timer, int timeout)
        {
            var bytes = new byte[count];
            int pos = 0;
            while (pos < count)
            {
                var read = stream.ReadAsync(bytes, pos, count - pos);
                if (!read.Wait(Math.Max(1, timeout - (int)timer.ElapsedMilliseconds))) throw new TimeoutException();
                if (read.Result <= 0) throw new EndOfStreamException();
                pos += read.Result;
            }
            return bytes;
        }

        private static string Read(Stream stream, int limit, int timeout)
        {
            var timer = Stopwatch.StartNew();
            int count = BitConverter.ToInt32(Exact(stream, 4, timer, timeout), 0);
            if (count < 2 || count > limit) throw new InvalidDataException();
            return Utf8.GetString(Exact(stream, count, timer, timeout));
        }

        internal sealed class Endpoint : IDisposable
        {
            private readonly Dispatcher dispatch;
            private readonly Shell shell;
            private volatile bool disposed;
            private NamedPipeServerStream active;
            private readonly object gate = new object();

            internal Endpoint(Shell window)
            {
                shell = window;
                dispatch = window.Ui;
                new Thread(Listen) { IsBackground = true, Name = "LumaPane client requests" }.Start();
            }

            private NamedPipeServerStream Create()
            {
                var acl = new PipeSecurity();
                acl.SetAccessRuleProtection(true, false);
                acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                    PipeAccessRights.FullControl, AccessControlType.Deny));
                acl.AddAccessRule(new PipeAccessRule(Owner,
                    PipeAccessRights.FullControl, AccessControlType.Allow));
                return new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous, 12288, 12288, acl);
            }

            private void Listen()
            {
                while (!disposed)
                {
                    try
                    {
                        using (var channel = Create())
                        {
                            lock (gate)
                            {
                                if (disposed) return;
                                active = channel;
                            }
                            channel.WaitForConnection();
                            var msg = Json().DeserializeObject(Read(channel, 8192, 1800)) as Dictionary<string, object>;
                            var reply = Handle(msg);
                            Write(channel, Json().Serialize(reply));
                        }
                    }
                    catch (Exception) { if (!disposed) Thread.Sleep(80); }
                    finally { lock (gate) active = null; }
                }
            }

            private Dictionary<string, object> Handle(Dictionary<string, object> msg)
            {
                object rawHost, rawReq;
                if (msg == null || !msg.TryGetValue("host", out rawHost) || !msg.TryGetValue("request", out rawReq))
                    return Failure("请求格式不正确。");
                string host = rawHost as string;
                var request = rawReq as Dictionary<string, object>;
                if (!Host(host) || request == null || !String.IsNullOrEmpty(PluginCatalog.Validate(host, request)))
                    return Failure("无效的插件指令。");
                string action = (string)request["action"];
                if (action == "library" || action == "palette") return Failure("不支持的控制指令。");
                if (disposed || dispatch.HasShutdownStarted) return Failure("渲染服务正在退出。");
                var task = dispatch.InvokeAsync(() => shell.PluginRequest(host, request), DispatcherPriority.Normal);
                if (task.Wait(TimeSpan.FromMilliseconds(4400)) != DispatcherOperationStatus.Completed)
                {
                    task.Abort();
                    return Failure("渲染服务正忙，请稍后重试。");
                }
                // Only the pipe worker waits. UI events and mixer callbacks
                // keep running while a panel waits for its read-back.
                return task.Result.Wait(2450) ? task.Result.Result : Failure("音频确认超时，请刷新面板查看。");
            }

            public void Dispose()
            {
                disposed = true;
                lock (gate) if (active != null) active.Dispose();
            }
        }
    }

    internal sealed partial class Shell
    {
        private bool awaitingWeb;
        private int playRequest;
        private Dictionary<string,object> PanelStatus(string host, Dictionary<string,object> request)
        {
            var result = PluginCatalog.Query(host, request, settings, library);
            if (result.ContainsKey("textStatus")) result["textStatus"] = TextStatus(host);
            return result;
        }
        internal Dictionary<string, object> PluginCommand(string host, Dictionary<string, object> req)
        {
            if (disposed || isolated || quitting) return PluginApi.Failure("渲染服务已停止。");
            string action = (string)req["action"];
            string target = req.ContainsKey("target") ? (string)req["target"] : host;
            try
            {
                string message;
                if (target == host && (action == "status" || action == "appearance"))
                    manager.CheckTextPermission(target);
                if (target == host && settings.Profiles[target].BaseAllowed &&
                    (action == "status" || action == "appearance" || req.ContainsKey("baseMode")) &&
                    !manager.CheckPermission(target) && action != "status")
                    return PluginApi.Failure("壁纸打底授权已撤销，请刷新面板。");
                if (action == "status")
                {
                    if (target == host)
                    {
                        if (settings.Profiles[target].PageLayer && !manager.PageActive(target))
                            return PluginApi.Failure("分层会话已结束，请刷新面板。");
                        return PanelStatus(host, req);
                    }
                    return new Dictionary<string, object> { { "ok", true } };
                }
                string appearanceError = PluginApi.AppearanceError(settings.Profiles[target], manager.PageActive(target), req);
                if (appearanceError.Length != 0) return PluginApi.Failure(appearanceError);
                if (req.ContainsKey("baseMode") && (!PluginApi.Host(target) ||
                    !settings.Profiles[target].BaseAllowed))
                    return PluginApi.Failure("请在 LumaPane 桌面版打开壁纸打底，确认允许后再刷新。");
                if (action == "audio")
                {
                    if (req.ContainsKey("muted")) SetMuted((bool)req["muted"]);
                    else SetVolume((int)req["volume"]);
                    message = AudioStatus;
                }
                else if (action == "quality")
                {
                    SetResolution((int)req["resolution"]);
                    message = (settings.AutoBalance ? "已设画质上限 " : "已固定分辨率 ") +
                        settings.Resolution + " × " + (settings.Resolution * 9 / 16) + "，切换时会重新加载。";
                }
                else if (action == "open")
                {
                    Show(); Switch(target, true);
                    message = "已打开 LumaPane 设置。";
                }
                else if (action == "pause" || action == "resume" || action == "clear")
                {
                    Command(action == "pause" ? 110 : action == "resume" ? 120 : 140 + Array.IndexOf(Preferences.Apps, target));
                    message = action == "clear" ? "已恢复默认背景。" : action == "pause" ? "已暂停全部背景。" :
                        GuardPaused ? "仍在隐私保护中。" : "已恢复播放。";
                }
                else
                {
                    string id = (string)req["id"];
                    var item = library.Items.Find(x => String.Equals(x.Revision, id, StringComparison.OrdinalIgnoreCase));
                    if (item == null)
                    {
                        if (!scanning) Rescan(false);
                        return PluginApi.Failure("正在更新本机壁纸库，请稍后刷新并重试。");
                    }
                    if (action == "favorite")
                    {
                        if (Starred(item)) settings.Favorites.RemoveAll(p => String.Equals(p, item.Project, StringComparison.OrdinalIgnoreCase));
                        else if (settings.Favorites.Count < 4000) settings.Favorites.Add(item.Project);
                        else return PluginApi.Failure("收藏数量已达上限。");
                        if (Window != null)
                        {
                            if (filter == "star") Filter(false); else RefreshMarkers();
                        }
                        Changed();
                        message = "收藏已更新。";
                    }
                    else if (action == "opacity" || action == "lighting" || action == "base" ||
                        action == "surface" || action == "appearance")
                    {
                        // A delayed slider event must never apply an old project,
                        // re-enable a cleared target, or resume a paused session.
                        Profile profile = settings.Profiles[target];
                        var selected = manager.Selected(target);
                        if (!PluginApi.CurrentSelection(profile, item, selected, id))
                            return PluginApi.Failure("当前壁纸已变化，请刷新后再调节。");
                        if (action == "appearance")
                            SetAppearance(target, (string)req["appearanceMode"], (string)req["field"], req["value"]);
                        else if (action == "surface")
                        {
                            bool hidden=profile.Hidden;
                            PluginApi.SetLook(profile,req);
                            if (hidden != profile.Hidden) manager.Reconcile();
                            else manager.TunePage(target);
                            Changed();
                        }
                        else if (action == "base")
                        {
                            bool wasBase = profile.UseBase, wasHidden = profile.Hidden;
                            PluginApi.SetBaseLook(profile, req);
                            RefreshBase(profile, wasBase != profile.UseBase || wasHidden != profile.Hidden);
                        }
                        else if (action == "lighting") SetLightBoost(target, (bool)req["lightBoost"]);
                        else SetOpacity(target, (int)req["strength"]);
                        if (action != "appearance" && Window != null && AppId == target)
                        {
                            suppress = true;
                            try
                            {
                                Get<System.Windows.Controls.Slider>("OpacityControl").Value = profile.Strength;
                                Box("LightBoost").IsChecked = profile.LightBoost;
                                if (action == "base" || action == "surface") DisplayBase();
                                if (action == "lighting" && profile.LightBoost) previewMode = 1;
                            }
                            finally { suppress = false; }
                            DrawPreview();
                            Indicate();
                        }
                        message = action == "appearance" && ((string)req["field"] == "textColor" ||
                            (string)req["field"] == "protectText") ?
                            PluginApi.ColorMessage(profile, TextStatus(target)) :
                            settings.Paused ? "已保存显示设置，恢复播放后生效。" :
                            action == "appearance" ? "已保存分区设置。" :
                            action == "surface" ? "已调整页面分层。" :
                            action == "base" ? PluginApi.BaseMessage(profile) :
                            action == "lighting" ? (profile.LightBoost ? "已选择浅色增强，不支持时使用普通模式。" : "已恢复普通模式。") :
                            profile.OverlayHidden ? "已隐藏壁纸，向右调节可恢复。" :
                            profile.OverlayRegions ? "主区壁纸不透明度已调到 " + profile.Strength + "%。" :
                            "壁纸不透明度已调到 " + profile.Strength + "%。";
                    }
                    else if (action == "apply")
                    {
                        bool still = req.ContainsKey("still") && (bool)req["still"];
                        if (!still && !item.CanPlay) return PluginApi.Failure(item.Reason);
                        if (still && String.IsNullOrEmpty(item.Preview)) return PluginApi.Failure("此项目没有可用封面。");
                        if (!still && manager.NeedsConsent(item) && awaitingWeb)
                            return PluginApi.Failure("请先处理本机网页壁纸的确认提示。");
                        int ticket = ++playRequest;
                        if (!still && manager.NeedsConsent(item))
                        {
                            awaitingWeb = true;
                            Ui.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                            {
                                try
                                {
                                    if (disposed || quitting || ticket != playRequest) return;
                                    if (MessageBox.Show("本机插件请求通过 Wallpaper Engine 运行此网页，可能联网。\n\n" +
                                        item.Title + "\n\n本次运行期间允许加载此项目？", "LumaPane · 确认网页壁纸",
                                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                                    if (disposed || quitting || ticket != playRequest ||
                                        !library.Items.Any(x => x.Project == item.Project && x.Revision == item.Revision)) return;
                                    manager.Accept(item);
                                    ApplyFromPlugin(target, item, req, false);
                                }
                                catch (Exception ex) { Notify(ex.Message); }
                                finally { awaitingWeb = false; }
                            }));
                            message = "请在本机确认网页壁纸后再查看效果。";
                        }
                        else message = ApplyFromPlugin(target, item, req, still);
                    }
                    else return PluginApi.Failure("不支持的插件操作。");
                }
                Save();
                var result = PanelStatus(host, req);
                result["message"] = message;
                return result;
            }
            catch (Exception) { return PluginApi.Failure("无法完成操作，项目可能已经变化。请刷新后重试。"); }
        }

        private string ApplyFromPlugin(string target, Wallpaper item, Dictionary<string, object> request, bool still)
        {
            if (disposed || quitting) return "渲染服务正在退出。";
            Profile profile = settings.Profiles[target];
            // Recheck authorization after any asynchronous web confirmation.
            string appearanceError = PluginApi.AppearanceError(profile, manager.PageActive(target), request);
            if (appearanceError.Length != 0) throw new InvalidOperationException(appearanceError);
            if (request.ContainsKey("shade")) PluginApi.SetLook(profile,request);
            if (request.ContainsKey("baseMode"))
            {
                if (!PluginApi.Host(target) || !profile.BaseAllowed)
                    throw new InvalidOperationException("壁纸打底授权已撤销。");
                PluginApi.SetBaseLook(profile, request);
            }
            if (request.ContainsKey("strength")) profile.Strength = (int)request["strength"];
            if (request.ContainsKey("fit")) profile.Fit = (string)request["fit"];
            if (request.ContainsKey("focusOnly")) profile.FocusOnly = (bool)request["focusOnly"];
            if (request.ContainsKey("lightBoost")) profile.LightBoost = (bool)request["lightBoost"];
            manager.Apply(target, item, still);
            if (Window != null && AppId == target) Switch(target, false);
            Indicate();
            poll.Interval = TimeSpan.FromMilliseconds(160);
            Changed(); Save();
            if (target == "terminal" && manager.Terminal == null)
            {
                Show(); Switch(target, true); Launch();
                return "请在 10 秒内切换至要使用的终端。";
            }
            if (settings.Paused) return "已保存选择。全部背景仍处于暂停状态，恢复后生效。";
            if (profile.PageLayer) return profile.Hidden ? "调低遮罩后即可显示壁纸。" : "壁纸已提交到页面底层。";
            if (profile.PageOnly) return "已保存选择，请在桌面版点「分层启动」。";
            if (profile.Hidden && profile.UseBase && profile.BaseRegions)
                return "已保存，调低主区或其他分区的底色不透明度即可显示壁纸。";
            if (profile.Hidden) return profile.UseBase ? "已保存，调低界面底色不透明度即可显示壁纸。" :
                "已保存选择。不透明度为 0%，向右调节即可显示。";
            if (!still && !manager.Running) return "已保存选择，等待 Wallpaper Engine 启动。";
            return manager.Count[target] == 0 ? "已保存选择，等待目标窗口打开。" : "已提交本机渲染。";
        }
    }
}
