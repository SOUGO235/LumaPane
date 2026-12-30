using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumaPane
{
    // Application sessions only. No endpoint volume, microphone, stream data,
    // device names, window titles, or arbitrary process IDs cross this boundary.
    // A single worker owns this cache, and releases all COM interfaces on that worker.
    internal sealed class EngineAudio
    {
        internal interface IChannel
        {
            float Gain { get; set; }
            bool Muted { get; set; }
        }

        internal sealed class Reading
        {
            internal bool Running, Error, CommandSent;
            internal int Count, Active, Confirmed, Silent, Highest, Zero;
            internal bool AllMuted { get { return Count > 0 && Silent == Count; } }
            internal bool Verified { get { return !Error && Count > 0 && Count == Confirmed; } }

            internal string Describe(bool mute)
            {
                if (!Running) return "等待 Wallpaper Engine 启动";
                if (!mute && Count > 0 && Zero == Count) return "应用音量为 0%，请调高滑块";
                if (Error || (Count > 0 && !Verified)) return "音频未完全同步，请重试";
                if (Count == 0) return CommandSent ? "已发送指令，等待音频确认" : "等待壁纸音频会话";
                if (AllMuted) return "已静音" + (Highest > 0 ? " · 保留 " + Highest + "%" : "");
                if (mute) return "正在同步静音";
                if (Silent > 0) return "部分壁纸音频已静音";
                return "音量 " + Highest + "%" + (Active == 0 ? " · 待播放" : "");
            }
        }

        // A mute action preserves the existing gain. When restoring or setting
        // a nonzero level, write the gain before enabling sound to avoid a burst.
        internal static void Sync(IChannel channel, int percent, bool? mute, bool active, Reading result,
            CancellationToken cancel = default(CancellationToken))
        {
            if (percent != -1 && (percent < 1 || percent > 100)) throw new ArgumentOutOfRangeException("percent");
            cancel.ThrowIfCancellationRequested();
            float desired = percent / 100f;
            if (mute == true && !channel.Muted) { cancel.ThrowIfCancellationRequested(); channel.Muted = true; }
            if (percent > 0 && Math.Abs(channel.Gain - desired) > 0.0001f)
            {
                cancel.ThrowIfCancellationRequested();
                channel.Gain = desired;
            }
            if (mute == false && channel.Muted) { cancel.ThrowIfCancellationRequested(); channel.Muted = false; }
            bool silent = channel.Muted;
            float level = channel.Gain;
            if (!(level >= 0 && level <= 1)) throw new InvalidOperationException();
            int actual = (int)Math.Round(level * 100, MidpointRounding.AwayFromZero);
            ++result.Count;
            // Show the loudest *playing* session. A dormant HDMI endpoint
            // may still have its original 100% gain. Verify every endpoint.
            if (active)
            {
                if (result.Active == 0) result.Highest = 0;
                ++result.Active;
            }
            if (active || result.Active == 0) result.Highest = Math.Max(result.Highest, actual);
            if (silent || level == 0) ++result.Silent;
            if (level == 0) ++result.Zero;
            if ((!mute.HasValue || (mute.Value == silent && (mute.Value || level > 0))) && (percent < 0 || percent == actual))
                ++result.Confirmed;
        }

        internal static bool IsOwner(EngineWindow.Server engine, EngineWindow.Server owner)
        {
            if (engine == null || owner == null || engine.Session != owner.Session || owner.Id <= 0 ||
                owner.Created <= 0 || String.IsNullOrWhiteSpace(engine.Path) || String.IsNullOrWhiteSpace(owner.Path))
                return false;
            if (engine.Id == owner.Id)
                return engine.Created == owner.Created && String.Equals(engine.Path, owner.Path, StringComparison.OrdinalIgnoreCase);
            string bin = Path.Combine(Path.GetDirectoryName(engine.Path), "bin");
            return String.Equals(Path.Combine(bin, "webwallpaper32.exe"), owner.Path, StringComparison.OrdinalIgnoreCase) ||
                   String.Equals(Path.Combine(bin, "webwallpaper64.exe"), owner.Path, StringComparison.OrdinalIgnoreCase);
        }

        private readonly Dictionary<int, EngineWindow.Server> trusted = new Dictionary<int, EngineWindow.Server>();
        private readonly HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        private long started;
        private bool Trusted(EngineWindow.Server owner, bool main)
        {
            EngineWindow.Server old;
            if (trusted.TryGetValue(owner.Id, out old) && old.Created == owner.Created &&
                String.Equals(old.Path, owner.Path, StringComparison.OrdinalIgnoreCase)) return true;
            if (!(main ? EngineWindow.TrustedEngine(owner.Path) : Targets.TrustedPublisher(owner.Path, "wallpaper")))
                return false;
            if (trusted.Count >= 48) trusted.Clear();
            trusted[owner.Id] = owner;
            return true;
        }

        // An explicit gesture affects all matching sessions. Later probes seed
        // newly created sessions (web renderers and device switches) without
        // continually resetting someone else's mixer adjustments.
        internal Reading Probe(string path, int level, bool mute, bool gesture, bool sendCommand,
            CancellationToken cancel = default(CancellationToken))
        {
            var result = new Reading();
            try
            {
                cancel.ThrowIfCancellationRequested();
                var engine = EngineWindow.Detect(path);
                if (engine == null) { seen.Clear(); started = 0; return result; }
                result.Running = true;
                if (started != engine.Created) { seen.Clear(); trusted.Clear(); started = engine.Created; }
                if (!Trusted(engine, true)) { result.Error = true; return result; }
                var found = new HashSet<string>(StringComparer.Ordinal);
                // Native mute is still useful on an output where the mixer
                // cannot be enumerated. Keep such a result unconfirmed.
                try { VisitSessions(engine, level, mute, gesture, result, found, cancel); }
                catch (COMException) { result.Error = true; }
                seen.IntersectWith(found);
                // Also notify the engine of a mute transition. Its native
                // command affects the desktop, but can miss pop-out/web audio.
                // Sending a command alone never counts as mixer confirmation.
                if (sendCommand)
                {
                    try { result.CommandSent = EngineWindow.SetMute(engine, mute, cancel); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception) { result.CommandSent = false; }
                    if (!result.CommandSent && !mute) result.Error = true;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { result.Error = true; }
            return result;
        }

        private void VisitSessions(EngineWindow.Server engine, int level, bool mute, bool gesture,
            Reading result, HashSet<string> found, CancellationToken cancel)
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection devices = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                Check(enumerator.EnumAudioEndpoints(0, 1, out devices)); // eRender, DEVICE_STATE_ACTIVE
                int count;
                Check(devices.GetCount(out count));
                for (int i = 0; i < count; i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    IMMDevice device = null;
                    IAudioSessionManager2 manager = null;
                    IAudioSessionEnumerator sessions = null;
                    try
                    {
                        Check(devices.Item(i, out device));
                        var iid = typeof(IAudioSessionManager2).GUID;
                        Check(device.Activate(ref iid, 23, IntPtr.Zero, out manager));
                        Check(manager.GetSessionEnumerator(out sessions));
                        int length;
                        Check(sessions.GetCount(out length));
                        for (int j = 0; j < length; j++)
                        {
                            IAudioSessionControl ctl = null;
                            bool matched = false;
                            try
                            {
                                if (sessions.GetSession(j, out ctl) != 0 || ctl == null) continue;
                                var session = (IAudioSessionControl2)ctl;
                                int pid, state;
                                // A multi-process session does not identify a unique owner.
                                if (session.GetProcessId(out pid) != 0 || pid <= 0 ||
                                    session.GetState(out state) != 0 || (state != 0 && state != 1)) continue;
                                var owner = EngineWindow.Describe(pid, "");
                                if (!IsOwner(engine, owner)) continue;
                                matched = true;
                                if (!Trusted(owner, pid == engine.Id) || !owner.IsCurrent())
                                {
                                    result.Error = true; continue;
                                }
                                string key;
                                Check(session.GetSessionInstanceIdentifier(out key));
                                if (String.IsNullOrEmpty(key)) { result.Error = true; continue; }
                                found.Add(key);
                                bool initial = !seen.Contains(key);
                                bool writeLevel = gesture || initial;
                                // Fresh, unconfigured installations follow Windows. An
                                // existing mixer mute is lifted only by a manual gesture.
                                bool? setMute = gesture ? (bool?)mute : mute ? (bool?)true : null;
                                int prior = result.Confirmed;
                                Sync(new Channel((ISimpleAudioVolume)ctl), writeLevel ? level : -1, setMute, state == 1, result, cancel);
                                if (result.Confirmed > prior) seen.Add(key); else seen.Remove(key);
                            }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception) { if (matched) result.Error = true; }
                            finally { Release(ctl); }
                        }
                    }
                    catch (COMException) { result.Error = true; }
                    finally { Release(sessions); Release(manager); Release(device); }
                }
            }
            finally { Release(devices); Release(enumerator); }
        }

        private static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        private static void Release(object o) { if (o != null) Marshal.ReleaseComObject(o); }

        private sealed class Channel : IChannel
        {
            private readonly ISimpleAudioVolume volume;
            private Guid context = new Guid("2581e3b2-562d-48e8-b48b-0c44c447fb45");
            internal Channel(ISimpleAudioVolume mixer) { volume = mixer; }
            public float Gain
            {
                get { float v; Check(volume.GetMasterVolume(out v)); return v; }
                set { Check(volume.SetMasterVolume(value, ref context)); }
            }
            public bool Muted
            {
                get { int v; Check(volume.GetMute(out v)); return v != 0; }
                set { Check(volume.SetMute(value ? 1 : 0, ref context)); }
            }
        }

        // COM declarations follow mmdeviceapi.h, audiopolicy.h and audioclient.h.
        // Unused vtable entries keep the native slot order.
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int flags, out IMMDeviceCollection collection);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int Item(int index, out IMMDevice device);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int context, IntPtr activation, out IAudioSessionManager2 manager);
        }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            void GetAudioSessionControl();
            void GetSimpleAudioVolume();
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetSession(int index, out IAudioSessionControl session);
        }
        [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl { }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int state);
            void GetDisplayName(); void SetDisplayName(); void GetIconPath(); void SetIconPath();
            void GetGroupingParam(); void SetGroupingParam(); void RegisterAudioSessionNotification();
            void UnregisterAudioSessionNotification(); void GetSessionIdentifier();
            [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetProcessId(out int pid);
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float value, ref Guid context);
            [PreserveSig] int GetMasterVolume(out float value);
            [PreserveSig] int SetMute(int value, ref Guid context);
            [PreserveSig] int GetMute(out int value);
        }
    }
}
