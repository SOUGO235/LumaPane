using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace LumaPane
{
    // Window handles and overlays belong to this thread. Renderer startup,
    // shutdown and page-only cover decoding can run on background workers.
    internal sealed partial class BackdropManager : IDisposable
    {
        private readonly Preferences settings;
        private readonly LightDevice gpu = new LightDevice();
        internal int GpuSources { get { return gpu.Users; } }
        internal bool WantsFastBase { get; private set; }
#if LUMAPANE_TESTS
        internal int GpuFrames { get { return pool.Values.Sum(s => s.Light == null ? 0 : s.Light.Frames); } }
        internal EngineWindow PreviewLiveForTest { get { return previewSource == null ? null : previewSource.Live; } }
#endif
        internal int BaseCount { get { return bindings.Values.Count(b => b.Mode == 2 && b.Window.Presented); } }
        internal bool HasBase { get { return bindings.Values.Any(b => b.Mode == 2); } }
        internal IntPtr OverlayHandle(IntPtr target)
        {
            Binding b;
            return bindings.TryGetValue(target, out b) && b.Window != null && b.Window.Visible
                ? b.Window.Anchor : IntPtr.Zero;
        }
        internal int BaseFrames { get { return bindings.Values.Sum(b => b.Window.BaseFrames); } }
        internal int EnhancedCount { get { return bindings.Values.Count(b => b.Mode == 1 && b.Window.Presented); } }
        private readonly Dictionary<string, Source> pool = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<IntPtr, Binding> bindings = new Dictionary<IntPtr, Binding>();
        private readonly AdaptiveQuality adaptive;
        private readonly HashSet<string> switching = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int fallbackWidth;
        private readonly Dictionary<string, WarmSource> lastShown = new Dictionary<string, WarmSource>();
        internal int EffectiveWidth { get { return adaptive.Width; } }
        internal bool HasLoadData { get { return adaptive.Available; } }
        internal bool HasLiveDemand { get; private set; }
        private readonly Dictionary<string, int> lastLaunch = new Dictionary<string, int>();
        private readonly List<Task> closing = new List<Task>();
        private readonly Dictionary<string, Task<EngineWindow>> retirements =
            new Dictionary<string, Task<EngineWindow>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> consent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Wallpaper> projects = new Dictionary<string, Wallpaper>(StringComparer.OrdinalIgnoreCase);
        private bool disposed;
        private string exe;
        private int enginePid;
        private Wallpaper previewItem;
        private Source previewSource;
        internal IntPtr PreviewFrame { get { return previewSource == null ? IntPtr.Zero : previewSource.Handle; } }
        internal string PreviewError { get; private set; }
        internal TargetWindow Terminal { get; private set; }
        internal readonly Dictionary<string, string> State = new Dictionary<string, string>();
        internal readonly Dictionary<string, int> Count = new Dictionary<string, int>();
        internal bool GuardPaused;
        internal string GuardReason;
        private bool IsPaused { get { return settings.Paused || GuardPaused; } }
        internal bool Running { get { return enginePid > 0; } }
        internal int RendererCount { get { return pool.Values.Count(s => s.Live != null); } }
        private readonly Dictionary<string, PageStream> pages = new Dictionary<string, PageStream>();
        internal int VisibleCount { get { return bindings.Values.Count(b => b.Window.Presented) + pages.Values.Count(v => v.Presented); } }
        internal bool HasPages { get { return pages.Count != 0; } }
        internal bool PageActive(string app)
        {
            PageStream view;
            return !disposed && pages.TryGetValue(app, out view) && view.Active;
        }
        internal void ConnectPage(PageStream view)
        {
            if (disposed || view == null || !view.Active || pages.ContainsKey(view.App))
                throw new InvalidOperationException("分层会话已关闭或重复。");
            pages.Add(view.App, view);
            var p = settings.Profiles[view.App];
            p.PageOnly = p.PageLayer = true;
            p.BaseMode = false;
            StopBase(view.App);
            Reconcile();
        }

        internal void EndPage(string app, bool normal)
        {
            var profile = settings.Profiles[app];
            profile.PageLayer = false;
            if (normal) profile.PageOnly = false;
            PageStream view;
            if (!pages.TryGetValue(app, out view)) return;
            pages.Remove(app);
            view.Dispose();
        }

        internal void TunePage(string app)
        {
            if (!PageActive(app)) return;
            var p = settings.Profiles[app];
            if (p.Hidden || IsPaused || !p.Enabled) pages[app].Hide();
            else pages[app].Retune(p);
        }
        internal string Warning { get; private set; }
        internal List<TargetWindow> Windows { get; private set; }
        internal bool Busy { get { return pool.Values.Any(s => s.Opening != null); } }
        // Raised from a worker only; the UI coalesces calls into one dispatcher turn.
        internal event Action SourceReady;
        internal event Action<bool> TrackingChanged;
        internal event Action<string> PermissionLost;
        internal bool Retiring { get { return closing.Count != 0; } }

        internal BackdropManager(Preferences config)
        {
            settings = config;
            adaptive = new AdaptiveQuality(settings.Resolution);
            Windows = new List<TargetWindow>();
            foreach (var app in Preferences.Apps) { State[app] = ""; Count[app] = 0; }
        }

        internal void Catalog(Library library)
        {
            projects.Clear();
            foreach (var item in library.Items) projects[item.Project] = item;
            var stamps = new HashSet<string>(library.Items.Select(Stamp), StringComparer.OrdinalIgnoreCase);
            consent.RemoveWhere(key => !stamps.Contains(key));
            exe = library.Engine;
            foreach (var pair in pool.ToArray())
                if (pair.Value.Error != null) Release(pair.Key);
            Reconcile();
        }

        internal Wallpaper Selected(string app)
        {
            Wallpaper result;
            projects.TryGetValue(settings.Profiles[app].Project ?? "", out result);
            return result;
        }

        private static string Stamp(Wallpaper item) { return item.Project + "|" + item.Revision; }
        internal bool NeedsConsent(Wallpaper item) { return item.RequiresWebConsent && !consent.Contains(Stamp(item)); }
        internal void Accept(Wallpaper item) { consent.Add(Stamp(item)); }

        internal void Apply(string app, Wallpaper item, bool still)
        {
            Wallpaper current;
            if (!projects.TryGetValue(item.Project, out current) || current.Revision != item.Revision)
                throw new InvalidOperationException("请先刷新壁纸库。");
            if (!still)
            {
                if (!item.CanPlay) throw new InvalidOperationException(item.Reason);
                if (NeedsConsent(item)) throw new InvalidOperationException("请先确认网页内容。");
            }
            if (still && String.IsNullOrEmpty(item.Preview)) throw new InvalidOperationException("没有可用的静态封面。");
            var profile = settings.Profiles[app];
            profile.Project = item.Project;
            profile.Enabled = true;
            profile.Still = still;
            foreach (var pair in pool.ToArray()) if (pair.Value.Error != null) Release(pair.Key);
            Reconcile();
        }

        internal void BindTerminal(TargetWindow target)
        {
            if (target != null && (target.App != "terminal" || !Targets.Alive(target)))
                throw new InvalidOperationException("请选择仍在运行的终端窗口。");
            Terminal = target;
            Reconcile();
        }

        internal void Preview(Wallpaper item)
        {
            if (disposed) return;
            if (item != null && (IsPaused || !item.CanPlay || NeedsConsent(item)))
                throw new InvalidOperationException("请先恢复播放并确认壁纸权限。");
            previewItem = item;
            if (item != null)
                foreach (var pair in pool.ToArray()) if (pair.Value.Error != null) Release(pair.Key);
            Reconcile();
        }

        private string SourceKey(Wallpaper item, bool still)
        {
            return (still ? "cover|" + (settings.Resolution == 3840 ? 3840 : 2560)
                : exe + "|" + EffectiveWidth + "|" + enginePid) + "|" + Stamp(item);
        }

        // A grace period is only a lease on an existing renderer. Neither a
        // new project nor a quality change may start a player behind a window.
        internal struct WarmSource
        {
            private readonly string key;
            private readonly int seen;
            internal WarmSource(string sourceKey, int tick) { key = sourceKey; seen = tick; }
            internal bool Retain(string expected, int tick)
            {
                return key != null && String.Equals(key, expected, StringComparison.OrdinalIgnoreCase) &&
                    unchecked((uint)(tick - seen)) < 6000;
            }
        }

        private bool RetainIfWarm(string app, string key, HashSet<string> used)
        {
            WarmSource lease;
            Source existing;
            if (!lastShown.TryGetValue(app, out lease) || !lease.Retain(key, Environment.TickCount) ||
                !pool.TryGetValue(key, out existing) || existing.Error != null ||
                existing.Live == null || !existing.Live.Alive)
            {
                lastShown.Remove(app);
                return false;
            }
            used.Add(key);
            return true;
        }

        // The inspector participates in the same source pool as the three
        // apps, so previewing the active project never starts a second player.
        private Source Acquire(Wallpaper item, bool still, HashSet<string> used, string consumer)
        {
            string key = SourceKey(item, still);
            Source src;
            if (pool.TryGetValue(key, out src) && src.Live != null && !src.Live.Alive)
            {
                Release(key);
                src = null;
            }
            if (src == null)
            {
                // Only delay *repeat* selections in the same slot. A fresh start,
                // another client and a shared preview remain immediate.
                int now = Environment.TickCount, previous;
                bool rapid = lastLaunch.TryGetValue(consumer, out previous) && unchecked((uint)(now - previous)) < 120;
                lastLaunch[consumer] = now;
                Task<EngineWindow> predecessor;
                retirements.TryGetValue(item.Project, out predecessor);
                src = new Source(exe, item, still, still ? settings.Resolution : EffectiveWidth,
                    consent.Contains(Stamp(item)), rapid, predecessor);
                pool[key] = src;
                if (src.Opening != null) src.Opening.ContinueWith(t =>
                {
                    var notify = SourceReady;
                    if (!t.IsCanceled && notify != null) notify();
                }, TaskScheduler.Default);
            }
            used.Add(key);
            src.Check();
            if (src.Error != null && (src.Live != null || src.Still != null)) Retire(src);
            return src;
        }

        private static bool Same(TargetWindow a, TargetWindow b)
        {
            return a != null && b != null && a.Handle == b.Handle && a.Pid == b.Pid &&
                a.Thread == b.Thread && a.ProcessStart == b.ProcessStart && a.App == b.App;
        }

        internal static TargetWindow ActiveTerminal()
        {
            var fg = GetForegroundWindow();
            return Targets.List().Find(w => w.App == "terminal" && w.Handle == fg);
        }

        internal bool CheckPermission(string app)
        {
            if (!settings.ObserveDenial(app)) return true;
            // Sync can discover a denial while iterating this collection.
            // Release all of this client's captures without removing keys.
            foreach (var b in bindings.Values)
                if (b.Mode == 2 && b.Target.App == app) b.Detach();
            if (PermissionLost != null) PermissionLost(app);
            return false;
        }

        // Called every ~1 s and immediately after configuration changes.
        internal void Reconcile()
        {
            if (disposed) return;
            Warning = null;
            foreach (string app in Preferences.Apps)
            {
                var profile = settings.Profiles[app];
                if (profile.UseBase) CheckPermission(app);
                if (profile.UseInk) CheckTextPermission(app);
            }
            // Revocation must take effect even if enumeration or a replacement
            // renderer fails. Stop client capture before doing any of that work.
            foreach (var b in bindings.Values)
            {
                b.InkVisible = false;
                if (b.Window.HasInk && (IsPaused || !settings.Profiles[b.Target.App].UseInk))
                    b.Window.StopInk();
                if (b.Mode != 2) continue;
                Profile p = settings.Profiles[b.Target.App];
                if (IsPaused || !p.Enabled || !p.UseBase || p.Hidden) b.Detach();
            }
            foreach (var t in closing.Where(c => c.IsCompleted).ToArray())
            {
                if (t.IsFaulted) Warning = t.Exception.GetBaseException().Message;
                closing.Remove(t);
            }
            foreach (var pair in retirements.Where(pair => pair.Value.IsCompleted).ToArray())
            {
                if (pair.Value.IsFaulted) Warning = pair.Value.Exception.GetBaseException().Message;
                if (pair.Value.Status == TaskStatus.RanToCompletion &&
                    pair.Value.Result != null && pair.Value.Result.StillPresent) continue;
                retirements.Remove(pair.Key);
            }
            Windows = Targets.List();
            if (Terminal != null && !Targets.Alive(Terminal)) Terminal = null;
            var server = EngineWindow.Detect(exe);
            int pid = server == null ? 0 : server.Id;
            int previousWidth = EffectiveWidth;
            enginePid = pid;
            adaptive.Tick(settings.Resolution, pid, settings.AutoBalance,
                !IsPaused && HasLiveDemand && RendererCount != 0, !Busy && !Retiring, server == null ? 0 : server.Created);
            if (previousWidth != EffectiveWidth) switching.Clear();
            if (adaptive.ChangedTier)
            {
                fallbackWidth = previousWidth;
                foreach (var s in pool.Values)
                    if (s.Live != null && s.Live.Alive) switching.Add(Stamp(s.Item));
            }
            if (!settings.AutoBalance || fallbackWidth > settings.Resolution || IsPaused) switching.Clear();
            // A width switch must not run the same WEB project twice. Some
            // engine builds keep the new HWND but stop animating it when the
            // previous instance closes. Retire first, then open on the worker.
            foreach (var pair in pool.ToArray())
                if (pair.Value.Cover == null && pair.Value.Width != EffectiveWidth) Release(pair.Key);
            HasLiveDemand = false;
            if (IsPaused) lastShown.Clear();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var linked = new HashSet<IntPtr>();
            var inkVisible = new HashSet<IntPtr>();
            var activePages = new HashSet<string>();
            foreach (var entry in pages.Where(pair => !pair.Value.Active).ToArray())
                EndPage(entry.Key, false);
            previewSource = null;
            PreviewError = null;
            if (previewItem != null)
            {
                Wallpaper current;
                if (!Running || IsPaused) PreviewError = "引擎已退出或播放已暂停。";
                else if (!projects.TryGetValue(previewItem.Project, out current) || current.Revision != previewItem.Revision ||
                         !current.CanPlay || NeedsConsent(current)) PreviewError = "预览项目已更改，请重新选择。";
                else
                {
                    previewSource = Acquire(current, false, used, "preview");
                    HasLiveDemand = true;
                    PreviewError = previewSource.Error;
                }
            }
            foreach (var app in Preferences.Apps)
            {
                Profile profile = settings.Profiles[app];
                PageStream page;
                pages.TryGetValue(app, out page);
                var item = Selected(app);
                var targets = Windows.Where(w => w.App == app && (app != "terminal" || Same(w, Terminal)) &&
                    (page == null || page.Pid == w.Pid)).ToList();
                Count[app] = targets.Count;
                if (!profile.Enabled) { State[app] = "未启用"; continue; }
                if (settings.Paused) { State[app] = "已暂停"; continue; }
                if (GuardPaused) { State[app] = "隐私保护中 · " + (GuardReason ?? "会议/录屏"); continue; }
                if (profile.PageOnly && page == null) { State[app] = "等待分层启动"; continue; }
                if (page != null && !page.Ready) { State[app] = "等待进入客户端工作区"; continue; }
                if (profile.Hidden) { State[app] = page != null ? "遮罩为 100%，已隐藏壁纸" :
                    profile.UseBase ? "底色为 100%，已隐藏壁纸" : "不透明度为 0%，已隐藏"; continue; }
                if (item == null) { State[app] = "未找到已选项目，请刷新或重新选择"; continue; }
                if (!profile.Still && !item.CanPlay) { State[app] = item.Reason; continue; }
                if (!profile.Still && NeedsConsent(item)) { State[app] = "网页项目需要本次确认，请重新应用"; continue; }
                if (!profile.Still && !Running) { State[app] = "等待 Wallpaper Engine 启动"; continue; }
                if (targets.Count == 0)
                {
                    State[app] = app == "terminal" ? "等待手动绑定终端" : "等待应用窗口";
                    lastShown.Remove(app);
                    continue;
                }

                string reason = null;
                var visible = new List<TargetWindow>();
                bool pageHidden = page != null && page.PageHidden;
                foreach (var target in targets)
                {
                    string why = Overlay.HiddenReason(target.Handle, profile.FocusOnly);
                    if (why.Length == 0 && pageHidden) why = "页面已隐藏";
                    if (why.Length == 0 && settings.SleepWhenHidden &&
                        WindowCoverage.FullyCovered(target.Handle, Windows)) why = "窗口已被遮挡";
                    if (profile.UseInk && why.Length == 0 && (settings.SleepWhenHidden ||
                        !WindowCoverage.FullyCovered(target.Handle, Windows)))
                        inkVisible.Add(target.Handle);
                    if (why.Length == 0) visible.Add(target);
                    else if (reason == null) reason = why;
                }
                bool shown = visible.Count > 0;
                if (shown && !profile.Still)
                    lastShown[app] = new WarmSource(SourceKey(item, false), Environment.TickCount);
                if (!shown && settings.SleepWhenHidden)
                {
                    bool warm = !profile.Still && RetainIfWarm(app, SourceKey(item, false), used);
                    State[app] = reason + (warm ? " · 暂停显示" : " · 已休眠");
                    continue;
                }
                // Drop hidden siblings even if another window of this app is
                // still visible. Sync cannot revive an unlinked GPU capture.
                if (settings.SleepWhenHidden) targets = visible;
                // With sleep disabled the engine keeps working even when the
                // client is minimized. Continue budgeting that real work.
                if (!profile.Still) HasLiveDemand = true;
                bool pageCover = profile.Still && page != null;
                var src = Acquire(item, profile.Still, used, app);
                if (profile.Still && !pageCover) src.EnsureStillWindow();
                // A page uses the validated cover directly. It does not need
                // a desktop HWND, even if a sibling overlay could not open one.
                if (!pageCover && src.Error != null)
                {
                    State[app] = src.Error;
                    continue;
                }
                if (!pageCover && src.Handle == IntPtr.Zero)
                {
                    // Keep a valid frame during startup, dropping it immediately
                    // on clear, pause, lost consent or a changed window identity.
                    State[app] = "正在载入壁纸…";
                    if (page != null) continue;
                    foreach (var target in targets)
                    {
                        Binding previous;
                        if (!bindings.TryGetValue(target.Handle, out previous) || !Same(previous.Target, target)) continue;
                        Source old = previous.Source;
                        if (old.Handle == IntPtr.Zero || old.Error != null || (old.Live != null && !old.Live.Alive)) continue;
                        Wallpaper original;
                        if (!projects.TryGetValue(old.Item.Project, out original) || old.Item.Revision != original.Revision ||
                            old.Live != null && NeedsConsent(original)) continue;
                        foreach (var pair in pool)
                            if (pair.Value == old) { used.Add(pair.Key); linked.Add(target.Handle); break; }
                    }
                    continue;
                }
                if (page != null)
                {
                    if (shown)
                    {
                        activePages.Add(app);
                        page.Update(item,src.Live,profile,pageCover ? src.Cover.ForPage() : null);
                    }
                    State[app] = !shown ? reason : page.Status ??
                        (!page.Presented ? "正在载入页面背景…" : profile.Still ? "页面分层 · 静态封面" : page.Activity);
                    continue;
                }
                int connected = 0;
                foreach (var target in targets)
                {
                    Binding binding;
                    if (bindings.TryGetValue(target.Handle, out binding) &&
                        (binding.Source != src || !Same(binding.Target, target)))
                    {
                        Unlink(target.Handle);
                        binding = null;
                    }
                    try
                    {
                        if (binding == null)
                        {
                            binding = new Binding { Target = target, Source = src,
                                Window = new Overlay(target.Handle, src.Handle) };
                            bindings.Add(target.Handle, binding);
                        }
                        linked.Add(target.Handle);
                        connected++;
                    }
                    catch (Exception ex) { Warning = "无法关联窗口 · " + ex.Message; }
                }
                State[app] = connected == 0 ? "无法关联窗口" : !shown ? reason :
                    (profile.Still ? "静态封面" : "动态壁纸") + " · " + connected + " 个窗口";
            }
            foreach (var pair in pages) if (!activePages.Contains(pair.Key)) pair.Value.Hide();
            foreach (var hwnd in bindings.Keys.Where(k => !linked.Contains(k)).ToArray()) Unlink(hwnd);
            foreach (var key in pool.Keys.Where(k => !used.Contains(k)).ToArray()) Release(key);
            if (switching.Count != 0 && !Busy)
            {
                if (pool.Values.Any(s => s.Cover == null && s.Error != null && switching.Contains(Stamp(s.Item))))
                {
                    adaptive.Restore(fallbackWidth);
                    Warning = "自动调整未成功，正在恢复上次可用的画质。";
                }
                switching.Clear();
            }
            // A page can outlive the last ordinary overlay using this cover.
            // Keep the JPEG and drop the hidden Form and its full-size bitmap.
            foreach (var src in pool.Values)
                if (src.Still != null && !bindings.Values.Any(b => b.Source == src)) src.ReleaseSurfaces();
            foreach (var b in bindings.Values) b.InkVisible = inkVisible.Contains(b.Target.Handle);
            Sync();
            if (TrackingChanged != null) TrackingChanged(bindings.Count != 0 && !IsPaused);
        }

        internal void Sync()
        {
            if (disposed) return;
            WantsFastBase = false;
            foreach (var s in pool.Values) s.NeedGpu = s.NeedLight = s.Fast = false;
            foreach (var b in bindings.Values)
            {
                Profile p = settings.Profiles[b.Target.App];
                b.CanShow = !IsPaused && p.Enabled && !p.Hidden && Targets.Alive(b.Target);
                // Native labels with only a gradient keep their existing
                // DWM wallpaper. No extra copy of each video frame is needed.
                bool tint = GpuText(b, p);
                bool gpuMode = p.UseBase || p.LightBoost || tint;
                if (b.CanShow && gpuMode)
                    b.CanShow = Overlay.HiddenReason(b.Target.Handle, p.FocusOnly).Length == 0;
                if (b.Mode == 2 && (!b.CanShow || !p.UseBase || b.Blocked)) b.Detach();
                if (!b.CanShow || !gpuMode || (p.UseBase && b.Blocked)) continue;
                b.Source.NeedGpu = true;
                if (p.UseBase && p.FastBase && b.Source.Live!=null) b.Source.Fast=true;
                if (!p.UseBase && p.LightBoost && !tint) b.Source.NeedLight = true;
            }
            foreach (var s in pool.Values)
            {
                if (!s.NeedGpu || s.GpuFailed) continue;
                try
                {
                    if (s.Light == null) s.Light = new LightLayer(gpu, s.Live, s.Still);
                    s.Light.Advance(s.Fast);
                    if (s.Fast) WantsFastBase=true;
                    if (s.NeedLight) s.Light.Enhance();
                }
                catch (Exception ex)
                {
                    s.GpuFailed = true;
                    Warning = "显卡增强暂不可用 · " + ex.Message;
                }
            }
            foreach (var b in bindings.Values)
            {
                Profile p = settings.Profiles[b.Target.App];
                try
                {
                    if (!p.UseBase) b.Blocked = false;
                    var light = b.Source.Light;
                    bool ready = b.CanShow && !b.Source.GpuFailed && light != null && light.Ready;
                    if (p.UseBase && (!ready || b.Blocked))
                    {
                        b.Detach();
                        if (b.Blocked || b.Source.GpuFailed) State[b.Target.App] = "壁纸打底不可用 · 已隐藏，请检查授权或切回普通模式";
                        else if (b.CanShow) State[b.Target.App] = "正在准备壁纸打底…";
                        continue;
                    }
                    int mode = p.UseBase ? 2 : ready && p.LightBoost && !GpuText(b, p) && light.Handle != IntPtr.Zero ? 1 : 0;
                    if (mode == 2 && b.Mode != 2 && !CheckPermission(b.Target.App)) continue;
                    b.ChangeMode(mode, p);
                    if (!b.CanShow) b.Window.Hide();
                    else if (mode != 2 && p.OverlayRegions && PluginApi.Host(b.Target.App))
                        b.Window.SyncRegions(p, mode == 1);
                    else b.Window.Sync(mode == 2 ? p.BaseStrength :
                        mode == 1 ? LightTone.Weight(p.Strength) : p.Strength, p.Fit, p.FocusOnly);
                    SyncText(b, p);
                    if (b.Window.HasInk || b.Mode == 2)
                    {
                        if (b.FrameReady == null) b.FrameReady = () => RefreshClient(b);
                        b.Window.FollowClient(b.CanShow && p.HasText ? b.FrameReady : null);
                    }
                    if (mode == 2 && b.Window.Presented) State[b.Target.App] =
                        (p.BaseRegions ? "分区打底 · 主区 " : "壁纸打底 · 底色 ") + p.PanelOpacity + "%";
                    else if (mode != 2 && p.OverlayRegions && b.Window.Presented && !b.Source.GpuFailed)
                        State[b.Target.App] = (mode == 1 ? "浅色增强分区" : "壁纸分区") + " · 主区 " + p.Strength + "%";
                    else if (mode == 1) State[b.Target.App] = "浅色增强 · 壁纸 " + p.Strength + "%";
                    else if (p.LightBoost && b.Source.GpuFailed) State[b.Target.App] = "浅色增强不可用 · 已切回普通模式";
                }
                catch (Exception ex)
                {
                    if (p.UseBase) b.Blocked = true;
                    else if (b.Mode == 1) b.Source.GpuFailed = true;
                    b.Detach();
                    Warning = "窗口合成暂不可用 · " + ex.Message;
                }
            }
            SyncDeepSeekTone();
            foreach (var s in pool.Values)
            {
                if (!s.NeedGpu || s.GpuFailed)
                {
                    s.CloseLight();
                    if (!s.NeedGpu) s.GpuFailed = false;
                }
                else if (!s.NeedLight && s.Light != null && s.Light.Handle != IntPtr.Zero) s.Light.DropSurface();
            }
        }

        // Called directly from the desktop revocation handler, before saving
        // preferences or attempting to rebuild a standard overlay.
        internal void StopBase(string app)
        {
            if (disposed || !PluginApi.Host(app)) return;
            foreach (var hwnd in bindings.Where(pair => pair.Value.Mode == 2 && pair.Value.Target.App == app)
                                         .Select(pair => pair.Key).ToArray())
                Unlink(hwnd);
        }

        private void Unlink(IntPtr h)
        {
            bindings[h].Window.Dispose();
            bindings.Remove(h);
        }

        private void Release(string key)
        {
            var s = pool[key];
            pool.Remove(key);
            Retire(s);
        }

        private void Retire(Source s)
        {
            foreach (var h in bindings.Where(b => b.Value.Source == s).Select(b => b.Key).ToArray()) Unlink(h);
            s.ReleaseSurfaces();
            var live = s.Live;
            s.Live = null;
            bool submitted = s.Submitted != null;
            Task cleanup = null;
            if (live != null) cleanup = Task.Run(() => live.Dispose());
            if (s.Opening != null)
            {
                // A queued request can now disappear without starting a renderer.
                // A submitted command still owns and retires its exact named window.
                var cancelled = s.Cancellation;
                submitted = s.CancelQueuedOrReportStarted();
                cancelled.Cancel();
                cleanup = s.Opening.ContinueWith(t =>
                {
                    try
                    {
                        if (t.Status == TaskStatus.RanToCompletion) t.Result.Dispose();
                        else if (t.IsFaulted) GC.KeepAlive(t.Exception);
                    }
                    finally { cancelled.Dispose(); }
                }, TaskScheduler.Default);
                s.Opening = null;
                s.Cancellation = null;
            }
            if (cleanup != null) closing.Add(cleanup);
            // A request cancelled before admission owns no HWND. Keep the
            // predecessor's actual close barrier instead of adding another.
            if (!submitted) return;
            // Closing a pop-out is asynchronous in the web renderer even
            // after its HWND disappears. Other projects can start immediately.
            retirements[s.Item.Project] = AfterClose(cleanup, s);
        }

        private static async Task<EngineWindow> AfterClose(Task cleanup, Source source)
        {
            // The manager reports errors from the original cleanup task. Its
            // own named retry, if any, must finish before the next Open.
            try { if (cleanup != null) await cleanup.ConfigureAwait(false); }
            catch (Exception) { if (source.Submitted == null) throw; }
            var previous = source.Submitted;
            if (previous == null) return null;
            if (previous.LateCleanup != null)
            {
                await previous.LateCleanup.ConfigureAwait(false);
                if (previous.StillPresent) return previous;
            }
            if (source.Item.RequiresWebConsent) await Task.Delay(450).ConfigureAwait(false);
            return null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            deepSeekTone.Dispose();
            adaptive.Dispose();
            SourceReady = null;
            foreach (var key in pages.Keys.ToArray()) EndPage(key, false);
            foreach (var key in pool.Keys.ToArray()) Release(key);
            var budget = TimeSpan.FromSeconds(18);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (!Task.WaitAll(closing.ToArray(), budget))
                    Warning = "部分渲染窗口等待超时。下次打开时会重试清理。";
            }
            catch (AggregateException ex) { Warning = ex.GetBaseException().Message; }
            finally
            {
                if (!EngineWindow.WaitForLateCleanup(budget - timer.Elapsed))
                    Warning = "仍有渲染窗口待确认关闭。下次打开时会重试清理。";
            }
        }

        private sealed class Binding
        {
            internal TargetWindow Target;
            internal Source Source;
            internal Overlay Window;
            internal bool CanShow, Blocked;
            internal bool InkVisible;
            internal int? InkFailure;
            internal Action FrameReady;
            internal int Mode; // -1 = detached, 0 = plain DWM, 1 = light, 2 = client background mask

            internal void Detach()
            {
                if (Mode == -1) return;
                Mode = -1;
                Window.Dispose();
            }

            internal void ChangeMode(int next, Profile p)
            {
                if (Mode == next) return;
                // Never depend on creating a replacement HWND to close a mask.
                if (Mode == 2) Detach();
                var replacement = new Overlay(Target.Handle, next == 1 ? Source.Light.Handle : Source.Handle);
                try
                {
                    if (next == 2) replacement.UseBase(new BaseView(replacement.Handle, Target, p, Source.Light));
                    Window.Dispose();
                }
                catch { replacement.Dispose(); throw; }
                Window = replacement;
                Mode = next;
            }
        }

        private sealed class Source
        {
            // Never queue an unbounded number of synchronous starts behind the
            // engine command lock. Waiting entries use no worker and can be cancelled.
            private static readonly SemaphoreSlim Starts = new SemaphoreSlim(5, 5); // bound simultaneous starts, including preview
            internal readonly Wallpaper Item;
            internal readonly int Width;
            internal LightLayer Light;
            internal bool NeedGpu, NeedLight, GpuFailed, Fast;
            internal void CloseLight()
            {
                if (Light != null) Light.Dispose();
                Light = null;
            }
            internal EngineWindow Live;
            internal StillWindow Still;
            internal readonly CatalogCover Cover;
            internal Task<EngineWindow> Opening;
            internal volatile EngineWindow Submitted;
            private int admission;
            internal bool CancelQueuedOrReportStarted()
            {
                // 0 queued, 1 inside Open, 2 cancelled before calling the engine.
                return Interlocked.CompareExchange(ref admission, 2, 0) == 1;
            }
            internal CancellationTokenSource Cancellation;
            internal string Error;
            internal IntPtr Handle
            {
                get { return Live != null ? Live.Handle : Still != null ? Still.Handle : IntPtr.Zero; }
            }

            internal Source(string path, Wallpaper item, bool still, int width, bool webConsent, bool rapid,
                Task<EngineWindow> predecessor)
            {
                Item = item;
                Width = width;
                try
                {
                    if (still) Cover = new CatalogCover(item,width);
                    else
                    {
                        Cancellation = new CancellationTokenSource();
                        Opening = Start(path, item, width, webConsent, rapid, predecessor, Cancellation.Token);
                    }
                }
                catch (Exception ex) { Error = ex.Message; }
            }

            internal void EnsureStillWindow()
            {
                if (Still != null || Error != null) return;
                try
                {
                    Still = new StillWindow(Cover);
                    Still.Show();
                    Still.Refresh();
                }
                catch (Exception ex)
                {
                    Error = ex.Message;
                    ReleaseSurfaces();
                }
            }

            internal void ReleaseSurfaces()
            {
                CloseLight();
                if (Still != null) Still.Dispose();
                Still = null;
            }

            private async Task<EngineWindow> Start(string path, Wallpaper item, int width, bool webConsent,
                bool rapid, Task<EngineWindow> predecessor, CancellationToken cancel)
            {
                if (rapid) await Task.Delay(85, cancel).ConfigureAwait(false);
                if (predecessor != null)
                {
                    var interrupted = new TaskCompletionSource<bool>();
                    using (cancel.Register(() => interrupted.TrySetResult(true)))
                        await Task.WhenAny(predecessor, interrupted.Task).ConfigureAwait(false);
                    cancel.ThrowIfCancellationRequested();
                    var previous = await predecessor.ConfigureAwait(false);
                    if (previous != null && previous.StillPresent)
                        throw new InvalidOperationException("旧渲染窗口仍在关闭，请稍后重试。");
                }
                cancel.ThrowIfCancellationRequested();
                await Starts.WaitAsync(cancel).ConfigureAwait(false);
                try
                {
                    return await Task.Run(() =>
                    {
                        if (Interlocked.CompareExchange(ref admission, 1, 0) != 0)
                            throw new OperationCanceledException(cancel);
                        return EngineWindow.Open(path, item, width, webConsent, cancel, window => Submitted = window);
                    }, cancel).ConfigureAwait(false);
                }
                finally { Starts.Release(); }
            }

            internal void Check()
            {
                if (Error != null) return;
                try
                {
                    if (Opening != null && Opening.IsCompleted)
                    {
                        var task = Opening;
                        Opening = null;
                        Cancellation.Dispose();
                        Cancellation = null;
                        Live = task.GetAwaiter().GetResult();
                    }
                    if (Live != null) Live.Park(false);
                }
                catch (Exception ex) { Error = ex.Message; }
            }
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    }
}
