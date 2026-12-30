using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;

namespace LumaPane
{
    internal sealed partial class Shell
    {
        // All decisions and visible state are serialized by the UI dispatcher.
        // One background operation at most, with just the most recent gesture next.
        private readonly EngineAudio mixer = new EngineAudio();
        private readonly DispatcherTimer audioTimer = new DispatcherTimer(DispatcherPriority.Background);
        private TaskCompletionSource<bool> audioReply;
        private CancellationTokenSource audioCancel;
        private EngineAudio.Reading observed;
        private bool audioInFlight, audioQueued, pendingSwitch, pendingGain, updatingPlayback;
        private int audioVersion;
        private DateTime lastAudioPoll;
        private string audioStatus = "等待壁纸音频";

        internal bool AudioMuted
        {
            get { return observed != null && observed.Count > 0 ? observed.AllMuted : settings.Muted; }
        }

        internal int AudioVolume
        {
            get
            {
                if (AudioMuted) return 0;
                if (observed != null && observed.Count > 0) return observed.Highest;
                return settings.Volume > 0 ? settings.Volume : 100;
            }
        }

        internal string AudioStatus { get { return audioStatus; } }

        internal string QualityStatus
        {
            get
            {
                string ceiling = RenderBudget.Label(settings.Resolution);
                if (!settings.AutoBalance || settings.Resolution == 1280) return "固定渲染 · " + ceiling;
                if (!manager.HasLiveDemand) return "画质上限 " + ceiling + " · 暂无动态壁纸显示";
                if (manager.Busy) return "正在载入 " + RenderBudget.Label(manager.EffectiveWidth) + " 壁纸…";
                if (manager.RendererCount == 0) return "画质上限 " + ceiling + " · 等待引擎";
                if (manager.EffectiveWidth < settings.Resolution)
                    return "自动平衡 · 当前 " + RenderBudget.Label(manager.EffectiveWidth) + " · 上限 " + ceiling;
                return "当前 " + ceiling + (manager.HasLoadData ? " · 自动平衡" : " · 等待显卡负载数据");
            }
        }

        internal void SetMuted(bool muted)
        {
            settings.Muted = muted;
            QueueAudio(true);
        }

        internal void SetVolume(int percent)
        {
            if (percent < 0 || percent > 100) throw new ArgumentOutOfRangeException("percent");
            bool switching = percent == 0 || AudioMuted || settings.Muted;
            if (percent > 0) { settings.Volume = percent; pendingGain = true; }
            settings.Muted = percent == 0;
            QueueAudio(switching);
        }

        internal void SetResolution(int width)
        {
            if (!Preferences.ValidResolution(width)) throw new ArgumentOutOfRangeException("width");
            if (settings.Resolution == width) return;
            settings.Resolution = width;
            if (!isolated) manager.Reconcile();
            Changed();
            RefreshPlayback();
        }

        private void QueueAudio(bool switching)
        {
            observed = null;
            audioStatus = "正在同步壁纸音频…";
            Changed();
            RefreshPlayback();
            if (isolated || disposed || quitting) return;
            ++audioVersion;
            if (audioCancel != null) audioCancel.Cancel();
            pendingSwitch |= switching;
            audioQueued = true;
            if (audioReply == null) audioReply = new TaskCompletionSource<bool>();
            if (!audioInFlight && !audioTimer.IsEnabled)
            {
                if (switching) PumpAudio();
                else audioTimer.Start();
            }
        }

        private void SetupAudio()
        {
            if (isolated) return;
            audioTimer.Interval = TimeSpan.FromMilliseconds(80);
            audioTimer.Tick += (s, e) => { audioTimer.Stop(); PumpAudio(); };
        }

        private void PollAudio(bool immediate)
        {
            if (disposed || isolated || quitting || audioQueued || audioInFlight || scanning) return;
            bool managed = settings.Muted || settings.Volume > 0;
            if (!immediate && !managed && !dock.DrawerOpen && (Window == null || !Window.IsVisible)) return;
            double interval = managed ? (observed != null && observed.Count > 0 ? 2.5 : 1.5) : 6;
            if (!immediate && (DateTime.UtcNow - lastAudioPoll).TotalSeconds < interval) return;
            PumpAudio();
        }

        private async void PumpAudio()
        {
            if (disposed || quitting || isolated || audioInFlight) return;
            audioTimer.Stop();
            audioInFlight = true;
            if (audioReply == null) audioReply = new TaskCompletionSource<bool>();
            bool gesture = audioQueued, toggle = pendingSwitch, mute = settings.Muted;
            int version = audioVersion, volume = settings.Volume;
            // Explicit mute/unmute affects only the mute bit. The mixer
            // may now hold different gains on different playback devices.
            int gain = !gesture || pendingGain ? volume : -1;
            audioQueued = pendingSwitch = pendingGain = false;
            string path = String.IsNullOrEmpty(library.Engine) ? settings.EnginePath : library.Engine;
            EngineAudio.Reading next;
            audioCancel = new CancellationTokenSource();
            var token = audioCancel.Token;
            try { next = await Task.Run(() => mixer.Probe(path, gain, mute, gesture, toggle, token)); }
            catch (Exception) { next = new EngineAudio.Reading { Running = true, Error = true }; }
            finally { audioCancel.Dispose(); audioCancel = null; }
            audioInFlight = false;
            if (disposed || quitting) return;
            if (version != audioVersion)
            {
                // The response belongs to an obsolete slider position. Do not
                // acknowledge it or let it move the controls back underneath a drag.
                // Carry any unfinished gain or engine toggle into the latest gesture.
                pendingGain |= gesture && gain > 0;
                pendingSwitch |= toggle;
                audioTimer.Start();
                return;
            }
            lastAudioPoll = DateTime.UtcNow;
            int oldLevel = AudioVolume;
            bool oldMute = AudioMuted;
            string oldStatus = audioStatus;
            observed = next;
            audioStatus = next.Describe(mute);
            if (oldLevel != AudioVolume || oldMute != AudioMuted || oldStatus != audioStatus)
                RefreshPlayback();
            if (gesture && toggle) dock.ShowHudAll(audioStatus);
            var waiting = audioReply;
            audioReply = null;
            if (waiting != null) waiting.TrySetResult(next.Verified);
        }

        private void StopAudio()
        {
            audioTimer.Stop();
            if (audioCancel != null) audioCancel.Cancel();
            if (audioReply != null) audioReply.TrySetResult(false);
            audioReply = null;
        }

        private void RefreshPlayback()
        {
            if (disposed || updatingPlayback) return;
            updatingPlayback = true;
            try
            {
                if (trayMute != null) trayMute.Checked = AudioMuted;
                if (Window != null && quality.Count > 0)
                {
                    var slider = Get<Slider>("WallpaperVolume");
                    if (!slider.IsMouseCaptureWithin && !slider.IsStylusCaptureWithin &&
                        !slider.AreAnyTouchesCapturedWithin) slider.Value = AudioVolume;
                    Text("VolumeLabel").Text = AudioVolume + "%";
                    Text("VolumeStatus").Text = AudioStatus;
                    Text("QualityStatus").Text = QualityStatus;
                    Btn("MuteWallpaper").Content = AudioMuted ? "取消静音" : "静音";
                    foreach (var p in quality) Highlight(p.Value, p.Key == settings.Resolution);
                }
                dock.RefreshPlayback();
            }
            finally { updatingPlayback = false; }
        }

        private void AttachPlayback(Dictionary<string, object> result)
        {
            if (result == null || !result.ContainsKey("ok") || !Object.Equals(result["ok"], true)) return;
            result["playbackSupported"] = true;
            result["volume"] = AudioVolume;
            result["muted"] = AudioMuted;
            result["resolution"] = settings.Resolution;
            result["autoBalance"] = settings.AutoBalance;
            result["qualityStatus"] = QualityStatus;
            result["audioStatus"] = AudioStatus;
            result["audioState"] = observed == null || !observed.Running ? "pending" :
                observed.Error ? "failed" : observed.Count == 0 ? "pending" :
                observed.Verified ? "verified" : "failed";
        }

        internal async Task<Dictionary<string, object>> PluginRequest(string host, Dictionary<string, object> req)
        {
            var reply = PluginCommand(host, req);
            string action = (string)req["action"];
            if (action == "appearance" && (Object.Equals(req["field"], "textColor") || Object.Equals(req["field"], "protectText")) &&
                reply.ContainsKey("textStatus") && Object.Equals(reply["textStatus"], "waiting") && manager.Count[host] > 0)
            {
                // First frame arrival is asynchronous. Keep the dispatcher free
                // and never report another selection's frame as this request's.
                var p = settings.Profiles[host];
                string color = p.TextColor, project = p.Project;
                bool contrast = p.ContrastEnabled;
                for (int attempt = 0; attempt < 6 && TextStatus(host) == "waiting"; ++attempt)
                {
                    await Task.Delay(60);
                    if (disposed || quitting || p != settings.Profiles[host] || !p.Enabled || p.Project != project ||
                        p.TextColor != color || p.ContrastEnabled != contrast || Appearance.Mode(p) != "overlay" || !p.TextAllowed)
                        return PluginApi.Failure("当前选择已变化，请刷新面板。");
                }
                reply = PanelStatus(host, req);
                reply["message"] = PluginApi.ColorMessage(p, TextStatus(host));
            }
            if (action == "status" && Object.Equals(reply["ok"], true) &&
                (DateTime.UtcNow - lastAudioPoll).TotalSeconds >= 1)
            {
                // An embedded panel may be the only visible UI. Give refresh
                // a bounded chance to observe changes in the Windows mixer.
                PollAudio(true);
                var refresh = audioReply;
                if (refresh != null) await Task.WhenAny(refresh.Task, Task.Delay(450));
                if (disposed || quitting) return PluginApi.Failure("渲染服务已退出。");
            }
            if (action == "audio" && Object.Equals(reply["ok"], true))
            {
                var pending = audioReply;
                bool pendingReply = pending != null && await Task.WhenAny(pending.Task, Task.Delay(2000)) != pending.Task;
                if (disposed || quitting) return PluginApi.Failure("渲染服务已退出。");
                if (!pendingReply && pending != null && !pending.Task.Result &&
                    observed != null && (observed.Count != 0 || observed.Error))
                    return PluginApi.Failure(AudioStatus);
                reply["message"] = AudioStatus;
            }
            AttachPlayback(reply);
            return reply;
        }
    }
}
