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
    internal sealed class BackdropManager : IDisposable
    {
        private readonly Preferences settings;
        private readonly LightDevice gpu = new LightDevice();
        internal int GpuSources { get { return gpu.Users; } }
        internal bool WantsFastBase { get; private set; }
#if LUMAPANE_TESTS
        internal int GpuFrames { get { return pool.Values.Sum(s => s.Light == null ? 0 : s.Light.Frames); } }
#endif
        internal int BaseCount { get { return bindings.Values.Count(b => b.Mode == 2 && b.Window.Presented); } }
        internal bool HasBase { get { return bindings.Values.Any(b => b.Mode == 2); } }
        internal IntPtr OverlayHandle(IntPtr target)
        {
            Binding b;
            return bindings.TryGetValue(target, out b) && b.Window != null && b.Window.Visible
                ? b.Window.Handle : IntPtr.Zero;
        }
        internal int BaseFrames { get { return bindings.Values.Sum(b => b.Window.BaseFrames); } }
        internal int EnhancedCount { get { return bindings.Values.Count(b => b.Mode == 1 && b.Window.Presented); } }
        private readonly Dictionary<string, Source> pool = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<IntPtr, Binding> bindings = new Dictionary<IntPtr, Binding>();
        private readonly Dictionary<string, DateTime> lastShown = new Dictionary<string, DateTime>();
        private readonly Dictionary<string, int> lastLaunch = new Dictionary<string, int>();
        private readonly List<Task> closing = new List<Task>();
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

        // The inspector participates in the same source pool as the three
        // apps, so previewing the active project never starts a second player.
        private Source Acquire(Wallpaper item, bool still, HashSet<string> used, string consumer)
        {
            string key = (still ? "cover|" + (settings.Resolution == 3840 ? 3840 : 2560)
                : exe + "|" + settings.Resolution + "|" + enginePid) + "|" + Stamp(item);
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
                src = new Source(exe, item, still, settings.Resolution, consent.Contains(Stamp(item)), rapid);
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

        private bool CheckPermission(string app)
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
                if (settings.Profiles[app].UseBase) CheckPermission(app);
            // Revocation must take effect even if enumeration or a replacement
            // renderer fails. Stop client capture before doing any of that work.
            foreach (var b in bindings.Values)
            {
                if (b.Mode != 2) continue;
                Profile p = settings.Profiles[b.Target.App];
                if (IsPaused || !p.Enabled || !p.UseBase || p.Hidden) b.Detach();
            }
            foreach (var t in closing.Where(c => c.IsCompleted).ToArray())
            {
                if (t.IsFaulted) Warning = t.Exception.GetBaseException().Message;
                closing.Remove(t);
            }
            Windows = Targets.List();
            if (Terminal != null && !Targets.Alive(Terminal)) Terminal = null;
            int pid = EngineWindow.Running(exe);
            enginePid = pid;
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var linked = new HashSet<IntPtr>();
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

                var reasons = targets.Select(t => Overlay.HiddenReason(t.Handle, profile.FocusOnly)).ToList();
                bool shown = reasons.Any(String.IsNullOrEmpty);
                if (shown) lastShown[app] = DateTime.UtcNow;
                if (!shown && settings.SleepWhenHidden && (!lastShown.ContainsKey(app) ||
                    (DateTime.UtcNow - lastShown[app]).TotalSeconds >= 6))
                {
                    State[app] = reasons[0] + " · 已休眠";
                    continue;
                }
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
                    State[app] = !shown ? reasons[0] : page.Status ??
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
                State[app] = connected == 0 ? "无法关联窗口" : !shown ? reasons[0] :
                    (profile.Still ? "静态封面" : "动态壁纸") + " · " + connected + " 个窗口";
            }
            foreach (var pair in pages) if (!activePages.Contains(pair.Key)) pair.Value.Hide();
            foreach (var hwnd in bindings.Keys.Where(k => !linked.Contains(k)).ToArray()) Unlink(hwnd);
            foreach (var key in pool.Keys.Where(k => !used.Contains(k)).ToArray()) Release(key);
            // A page can outlive the last ordinary overlay using this cover.
            // Keep the JPEG and drop the hidden Form and its full-size bitmap.
            foreach (var src in pool.Values)
                if (src.Still != null && !bindings.Values.Any(b => b.Source == src)) src.ReleaseSurfaces();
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
                bool gpuMode = p.UseBase || p.LightBoost;
                if (b.CanShow && gpuMode)
                    b.CanShow = Overlay.HiddenReason(b.Target.Handle, p.FocusOnly).Length == 0;
                if (b.Mode == 2 && (!b.CanShow || !p.UseBase || b.Blocked)) b.Detach();
                if (!b.CanShow || !gpuMode || (p.UseBase && b.Blocked)) continue;
                b.Source.NeedGpu = true;
                if (p.UseBase && p.FastBase && b.Source.Live!=null) b.Source.Fast=true;
                if (!p.UseBase) b.Source.NeedLight = true;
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
                    int mode = p.UseBase ? 2 : ready && p.LightBoost && light.Handle != IntPtr.Zero ? 1 : 0;
                    if (mode == 2 && b.Mode != 2 && !CheckPermission(b.Target.App)) continue;
                    b.ChangeMode(mode, p);
                    if (!b.CanShow) b.Window.Hide();
                    else b.Window.Sync(mode == 2 ? p.BaseStrength :
                        mode == 1 ? LightTone.Weight(p.Strength) : p.Strength, p.Fit, p.FocusOnly);
                    if (mode == 2 && b.Window.Presented) State[b.Target.App] =
                        (p.BaseRegions ? "分区打底 · 主区 " : "壁纸打底 · 底色 ") + p.PanelOpacity + "%";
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
            if (live != null) closing.Add(Task.Run(() => live.Dispose()));
            if (s.Opening != null)
            {
                // A queued request can now disappear without starting a renderer.
                // A submitted command still owns and retires its exact named window.
                var cancelled = s.Cancellation;
                cancelled.Cancel();
                closing.Add(s.Opening.ContinueWith(t =>
                {
                    try
                    {
                        if (t.Status == TaskStatus.RanToCompletion) t.Result.Dispose();
                        else if (t.IsFaulted) GC.KeepAlive(t.Exception);
                    }
                    finally { cancelled.Dispose(); }
                }, TaskScheduler.Default));
                s.Opening = null;
                s.Cancellation = null;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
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
                var replacement = new Overlay(Target.Handle, next == 1 ? Source.Light.Handle : Source.Handle, next != 0);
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
            private static readonly SemaphoreSlim Starts = new SemaphoreSlim(5, 5); // three clients, terminal and preview
            internal readonly Wallpaper Item;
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
            internal CancellationTokenSource Cancellation;
            internal string Error;
            internal IntPtr Handle
            {
                get { return Live != null ? Live.Handle : Still != null ? Still.Handle : IntPtr.Zero; }
            }

            internal Source(string path, Wallpaper item, bool still, int width, bool webConsent, bool rapid)
            {
                Item = item;
                try
                {
                    if (still) Cover = new CatalogCover(item,width);
                    else
                    {
                        Cancellation = new CancellationTokenSource();
                        Opening = Start(path, item, width, webConsent, rapid, Cancellation.Token);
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

            private static async Task<EngineWindow> Start(string path, Wallpaper item, int width, bool webConsent,
                bool rapid, CancellationToken cancel)
            {
                if (rapid) await Task.Delay(85, cancel).ConfigureAwait(false);
                await Starts.WaitAsync(cancel).ConfigureAwait(false);
                try
                {
                    return await Task.Run(() => EngineWindow.Open(path, item, width, webConsent, cancel),
                        cancel).ConfigureAwait(false);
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
