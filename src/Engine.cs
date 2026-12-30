using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LumaPane
{
    // Each source is a named pop-out, never a desktop monitor. Only send commands
    // to a *running* copy of Wallpaper Engine in our Windows session.
    internal sealed class EngineWindow : IDisposable
    {
        internal readonly string Name;
        internal IntPtr Handle { get; private set; }
        internal Task LateCleanup { get; private set; }
        private readonly Server server;
        private readonly int width;
        private volatile bool submitted;
        private int disposed;
        private const string Popout = "WPEOverlappedWallpaper";
        private static readonly Regex NamePattern = new Regex(
            @"\ALumaPane-([1-9][0-9]{0,9})-[0-9a-f]{32}\z", RegexOptions.CultureInvariant);
        private static readonly object commands = new object();
        private static readonly int ownPid = Process.GetCurrentProcess().Id;
        private static readonly int session = Process.GetCurrentProcess().SessionId;

        private static readonly int[] CleanupDelays = { 250, 500, 1000, 2000, 4000, 8000, 16000, 30000 };
        private static readonly object cleanupGate = new object();
        private static int pendingCleanups;

        private EngineWindow(Server engine, int resolution)
        {
            server = engine;
            width = Preferences.NormalizeResolution(resolution);
            Name = "LumaPane-" + ownPid.ToString(CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N");
        }

        internal sealed class Server
        {
            internal readonly int Id, Session;
            internal readonly long Created;
            internal readonly string Path, WindowClass;

            internal Server(int pid, int sessionId, long created, string path, string cls)
            {
                Id = pid; Session = sessionId; Created = created; Path = path; WindowClass = cls;
            }

            internal bool IsCurrent()
            {
                var actual = Describe(Id, WindowClass);
                return actual != null && actual.Created == Created && actual.Session == Session
                    && String.Equals(Path, actual.Path, StringComparison.OrdinalIgnoreCase);
            }
        }

        internal static int Running(string path)
        {
            var current = Detect(path);
            return current == null ? 0 : current.Id;
        }

        // The short-lived -control process shares the filename, signature, session and
        // installation directory with the resident engine. Only the latter owns a WPE
        // event/tray window or an actual pop-out. No titles or command lines are read.
        private static bool IsResidentClass(string cls)
        {
            return cls == "WPEEventWindow" || cls == "WPETrayWindow" || cls == Popout;
        }

        internal static Server Oldest(IEnumerable<Server> candidates, int localSession, string path)
        {
            Server oldest = null;
            foreach (var candidate in candidates)
            {
                if (candidate == null || candidate.Id <= 0 || candidate.Created <= 0 ||
                    candidate.Session != localSession || !IsResidentClass(candidate.WindowClass) ||
                    !String.Equals(path, candidate.Path, StringComparison.OrdinalIgnoreCase)) continue;
                if (oldest == null || candidate.Created < oldest.Created ||
                    (candidate.Created == oldest.Created && candidate.Id < oldest.Id)) oldest = candidate;
            }
            return oldest;
        }

        internal static Server Describe(int id, string cls)
        {
            // QueryFullProcessImageName works across 32/64-bit boundaries.
            IntPtr process = OpenProcess(0x1000 | 0x100000, false, id); // QUERY_LIMITED_INFORMATION | SYNCHRONIZE
            if (process == IntPtr.Zero) return null;
            try
            {
                int sid;
                long created, exit, kernel, user;
                var image = new StringBuilder(1024);
                int capacity = image.Capacity;
                if (!ProcessIdToSessionId(id, out sid) || sid != session ||
                    !QueryFullProcessImageName(process, 0, image, ref capacity) ||
                    !GetProcessTimes(process, out created, out exit, out kernel, out user) ||
                    WaitForSingleObject(process, 0) != 258) return null; // WAIT_TIMEOUT = process still running
                return new Server(id, sid, created, image.ToString(), cls);
            }
            finally { CloseHandle(process); }
        }

        internal static Server Detect(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path,
                @"\A[A-Za-z]:\\(?:[^\\:]+\\)*wallpaper(?:32|64)\.exe\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return null;
            var candidates = new List<Server>();
            var inspected = new HashSet<int>();
            var buffer = new StringBuilder(128);
            EnumWindows(delegate(IntPtr window, IntPtr ignored)
            {
                buffer.Clear();
                if (GetClassName(window, buffer, buffer.Capacity) == 0) return true;
                var cls = buffer.ToString();
                if (!IsResidentClass(cls)) return true;
                int id;
                if (GetWindowThreadProcessId(window, out id) > 0 && inspected.Add(id))
                    candidates.Add(Describe(id, cls));
                return true;
            }, IntPtr.Zero);
            return Oldest(candidates, session, path);
        }

        // Verify at launch, off the UI thread. File metadata alone is not a trust decision.
        internal static bool TrustedEngine(string path)
        {
            try
            {
                return Targets.TrustedPublisher(path, "wallpaper") &&
                    (FileVersionInfo.GetVersionInfo(path).ProductName ?? "").StartsWith("Wallpaper Engine",
                        StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        internal static EngineWindow Open(string path, Wallpaper item, int resolution, bool allowWeb,
            CancellationToken cancel = default(CancellationToken), Action<EngineWindow> onSubmitted = null)
        {
            cancel.ThrowIfCancellationRequested();
            var current = Detect(path);
            if (current == null) throw new InvalidOperationException("请先启动 Wallpaper Engine，或改用静态封面。");
            var source = new EngineWindow(current, resolution);
            try
            {
                string properties = null;
                Send(current, delegate
                {
                    // Reinspect *after* waiting for any other command, just before launching.
                    var fresh = Library.Inspect(item.Project, item.Source, item.DependencyProject);
                    CheckRevision(item, fresh, allowWeb);
                    int x, y;
                    Parking(out x, out y);
                    string file = fresh.Kind == "preset" ? fresh.DependencyProject : fresh.Project;
                    if (fresh.Kind == "preset") properties = PresetArguments(source.Name, Library.PresetValues(fresh));
                    return OpenArguments(file, source.Name, source.width, x, y);
                }, () =>
                {
                    source.submitted = true;
                    if (onSubmitted != null) onSubmitted(source);
                }, cancel);
                var timer = Stopwatch.StartNew();
                while (timer.ElapsedMilliseconds < 7000)
                {
                    IntPtr h = FindWindow(Popout, source.Name);
                    if (Matches(h, current.Id, source.Name))
                    {
                        source.Handle = h;
                        // After submission keep the existing discovery deadline: releasing
                        // early could leave a late window running after shutdown.
                        cancel.ThrowIfCancellationRequested();
                        source.Park(true);
                        if (properties != null)
                        {
                            // Let the embedded renderer attach before delivering the preset.
                            if (cancel.WaitHandle.WaitOne(650)) cancel.ThrowIfCancellationRequested();
                            Send(current, delegate
                            {
                                if (!source.Alive) throw new InvalidOperationException("预设依赖的渲染窗口已关闭。");
                                return properties;
                            }, null, cancel);
                        }
                        return source;
                    }
                    Thread.Sleep(40);
                }
                throw new InvalidOperationException("引擎未创建独立窗口。请检查项目、引擎版本和权限，或改用静态封面。");
            }
            catch
            {
                try { source.Dispose(); }
                catch (Exception) { } // Dispose schedules a bounded retry. Preserve the original failure.
                throw;
            }
        }

        internal static void CheckRevision(Wallpaper item, Wallpaper fresh, bool allowWeb)
        {
            if (!fresh.CanPlay) throw new InvalidOperationException(fresh.Reason);
            if (String.IsNullOrEmpty(item.Revision) || fresh.Revision != item.Revision ||
                fresh.Kind != item.Kind || fresh.Dependency != item.Dependency ||
                fresh.RequiresWebConsent != item.RequiresWebConsent || (fresh.RequiresWebConsent && !allowWeb))
                throw new InvalidOperationException("项目已变化或需要确认网页内容，请刷新后手动应用。");
        }

        // Use a positive origin: some engine versions clamp negative -x/-y to 0.
        internal static void Parking(out int x, out int y)
        {
            x = Math.Max(16000, GetSystemMetrics(76) + GetSystemMetrics(78) + 128);
            y = Math.Max(16000, GetSystemMetrics(77) + GetSystemMetrics(79) + 128);
        }

        internal static string OpenArguments(string project, string name, int width, int x, int y)
        {
            ValidateName(name);
            if (!Preferences.ValidResolution(width)) throw new ArgumentOutOfRangeException("width");
            if (String.IsNullOrEmpty(project) || !Regex.IsMatch(project, @"\A[a-zA-Z]:\\")
                || project.Length > 30000 || project.IndexOf(':', 2) >= 0
                || Regex.IsMatch(project, @"[\p{Cc}""]|RAW~\(|\)~END|\s-(?:control|location|monitor|file|playInWindow|properties)\b",
                    RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)
                || !String.Equals(Path.GetFileName(project), "project.json", StringComparison.OrdinalIgnoreCase)
                || !String.Equals(Path.GetFullPath(project), project, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("无效的项目路径。");
            return String.Format(CultureInfo.InvariantCulture,
                "-control openWallpaper -file \"{0}\" -playInWindow \"{1}\" -width {2} -height {3} -x {4} -y {5} -borderless",
                project, name, width, width * 9 / 16, x, y);
        }

        internal static string CloseArguments(string name)
        {
            ValidateName(name);
            return "-control closeWallpaper -location \"" + name + "\"";
        }

        internal static string MuteArguments(bool muted)
        {
            return muted ? "-control mute" : "-control unmute";
        }

        internal static bool SetMute(Server current, bool muted, CancellationToken cancel)
        {
            if (current == null) return false;
            Send(current, () => MuteArguments(muted), null, cancel);
            return true;
        }

        internal static string PresetArguments(string name, string properties)
        {
            ValidateName(name);
            if (String.IsNullOrEmpty(properties) || properties.Length > 26000 ||
                properties[0] != '{' || properties[properties.Length - 1] != '}' ||
                Regex.IsMatch(properties, @"[\p{Cc}]|RAW~\(|\)~END|(\s|"")-(control|location|monitor|file|playInWindow|properties)\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new InvalidDataException("预设属性过长或包含不支持的控制字符。");
            return "-control applyProperties -location \"" + name + "\" -properties RAW~(" + properties + ")~END";
        }

        private static void ValidateName(string name)
        {
            var match = NamePattern.Match(name ?? "");
            int owner;
            if (!match.Success || !Int32.TryParse(match.Groups[1].Value, NumberStyles.None,
                CultureInfo.InvariantCulture, out owner)) throw new ArgumentException("无效的独立渲染窗口名称。");
        }

        private static void Send(Server server, Func<string> build, Action submitted = null,
            CancellationToken cancel = default(CancellationToken))
        {
            lock (commands)
            {
                cancel.ThrowIfCancellationRequested();
                string path = server.Path;
                Process command;
                // Deny file writes/deletion between the trust check and process creation.
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (!TrustedEngine(path)) throw new InvalidOperationException("无法验证 Wallpaper Engine 的数字签名。");
                    var arguments = build();
                    if (arguments == null) return; // The named window disappeared while this command was queued.
                    if (!server.IsCurrent()) throw new InvalidOperationException("Wallpaper Engine 已退出或重启。");
                    cancel.ThrowIfCancellationRequested();
                    command = Process.Start(new ProcessStartInfo(path, arguments) {
                        UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(path)
                    });
                }
                using (command)
                {
                    if (command == null) throw new InvalidOperationException("无法发送 Wallpaper Engine 命令。");
                    if (submitted != null) submitted();
                    if (!command.WaitForExit(4500)) throw new TimeoutException("等待 Wallpaper Engine 响应超时。");
                    if (command.ExitCode != 0) throw new InvalidOperationException("Wallpaper Engine 返回错误 " + command.ExitCode + "。");
                }
            }
        }

        private static bool Matches(IntPtr h, int id, string name)
        {
            int windowPid;
            if (h == IntPtr.Zero || GetWindowThreadProcessId(h, out windowPid) == 0 || windowPid != id) return false;
            var buf = new StringBuilder(128);
            if (GetClassName(h, buf, buf.Capacity) == 0 || buf.ToString() != Popout) return false;
            buf.Clear();
            return GetWindowText(h, buf, buf.Capacity) != 0 && buf.ToString() == name;
        }

        internal bool Alive { get { return Volatile.Read(ref disposed) == 0 && Matches(Handle, server.Id, Name); } }
        // Alive becomes false as disposal starts. After a failed close, check
        // the actual named pop-out in the same engine before replacing it.
        internal bool StillPresent { get { return submitted && server.IsCurrent() && Present(server, Name); } }

        internal void Park(bool initial)
        {
            if (!Alive) return;
            int x, y;
            Parking(out x, out y);
            Rect rect;
            if (!initial && GetWindowRect(Handle, out rect) && rect.Left == x && rect.Top == y
                && rect.Right - rect.Left == width && rect.Bottom - rect.Top == width * 9 / 16 && !IsIconic(Handle)) return;
            // Touch only the dedicated pop-out we requested. Never reparent a client or change its style.
            const int tool = 0x08000080;
            int style = GetWindowLong(Handle, -20);
            SetWindowLong(Handle, -20, (style & ~0x40000) | tool);
            if (IsIconic(Handle)) ShowWindowAsync(Handle, 4);
            if (!SetWindowPos(Handle, new IntPtr(1), x, y, width, width * 9 / 16, 0x10 | 0x20 | 0x200)
                || (GetWindowLong(Handle, -20) & tool) != tool)
                throw new InvalidOperationException("无法将渲染窗口移出屏幕，请让两个程序以相同权限运行。");
        }

        private static bool Present(Server server, string name)
        {
            return Matches(FindWindow(Popout, name), server.Id, name);
        }

        private static void Close(Server server, string name)
        {
            // A PID and a strict, unguessable window name are both required, even for orphan recovery.
            string arguments = CloseArguments(name);
            for (int attempt = 0; attempt < 2; ++attempt)
            {
                if (!Present(server, name) || !server.IsCurrent()) return;
                try { Send(server, () => Present(server, name) ? arguments : null); }
                catch (Exception)
                {
                    if (!server.IsCurrent() || !Present(server, name)) return;
                    if (attempt == 1) throw;
                }
                for (int i = 0; i < 15; i++)
                {
                    if (!Present(server, name)) return;
                    Thread.Sleep(40);
                }
            }
            if (Present(server, name))
                throw new InvalidOperationException("引擎没有关闭独立窗口。请重启 LumaPane 重试清理。");
        }

        internal static int Recover(string path)
        {
            var current = Detect(path);
            if (current == null) return 0;
            var names = new List<string>();
            EnumWindows(delegate(IntPtr h, IntPtr ignored)
            {
                int proc;
                if (GetWindowThreadProcessId(h, out proc) == 0 || proc != current.Id) return true;
                var buf = new StringBuilder(128);
                if (GetClassName(h, buf, buf.Capacity) == 0 || buf.ToString() != Popout) return true;
                buf.Clear();
                GetWindowText(h, buf, buf.Capacity);
                var match = NamePattern.Match(buf.ToString());
                int owner;
                if (!match.Success || !Int32.TryParse(match.Groups[1].Value, out owner) || owner == ownPid) return true;
                try { using (Process.GetProcessById(owner)) { return true; } }
                catch (ArgumentException) { names.Add(buf.ToString()); }
                catch (Exception) { }
                return true;
            }, IntPtr.Zero);
            return CloseOrphans(names, name => Close(current, name));
        }

        // A busy renderer must not strand unrelated pop-outs. Report the first
        // error to the caller after all independently verified names were tried.
        internal static int CloseOrphans(IEnumerable<string> names, Action<string> close)
        {
            ExceptionDispatchInfo first = null;
            int count = 0;
            foreach (string name in names)
            {
                try { close(name); ++count; }
                catch (Exception ex) { if (first == null) first = ExceptionDispatchInfo.Capture(ex); }
            }
            if (first != null) first.Throw();
            return count;
        }

        // A command may return late even after Open times out. Keep retrying only
        // this exact name for ~1 minute, without sleeping on a UI or pool thread.
        // A later program launch also scans for orphans whose owner no longer exists.
        internal static async Task RetryLateWindow(Func<bool> sameServer, Func<bool> present, Action close, int[] delays)
        {
            // Register synchronously, before Open/Dispose can return or throw.
            // An unsuccessful Open never hands its EngineWindow to the manager.
            lock (cleanupGate) ++pendingCleanups;
            try
            {
                foreach (int delay in delays)
                {
                    await Task.Delay(delay).ConfigureAwait(false);
                    try
                    {
                        if (!sameServer()) return;
                        if (!present()) continue;
                        close();
                        if (!present()) return;
                    }
                    catch (Exception) { } // Bounded retries also handle a temporarily busy engine.
                }
            }
            finally
            {
                lock (cleanupGate)
                    if (--pendingCleanups == 0) Monitor.PulseAll(cleanupGate);
            }
        }

        // Call after draining opening and closing tasks, including faulted ones.
        // Never extend the caller's shutdown budget or cancel an unfinished retry.
        internal static bool WaitForLateCleanup(TimeSpan remaining)
        {
            var timer = Stopwatch.StartNew();
            lock (cleanupGate)
            {
                while (pendingCleanups != 0)
                {
                    double ms = remaining.TotalMilliseconds - timer.Elapsed.TotalMilliseconds;
                    if (ms <= 0) return false;
                    Monitor.Wait(cleanupGate, (int)Math.Min(Int32.MaxValue, Math.Ceiling(ms)));
                }
                return true;
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0 || !submitted) return;
            bool confirmed = false;
            try
            {
                if (Handle != IntPtr.Zero || Present(server, Name))
                {
                    Close(server, Name);
                    confirmed = true;
                }
            }
            finally
            {
                if (!confirmed) LateCleanup = RetryLateWindow(server.IsCurrent, () => Present(server, Name),
                    () => Close(server, Name), CleanupDelays);
            }
        }

        [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
        private delegate bool EnumProc(IntPtr h, IntPtr data);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int id);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr process);
        [DllImport("kernel32.dll")] private static extern bool ProcessIdToSessionId(int pid, out int id);
        [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint timeout);
        [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr process, out long start, out long exit, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int capacity);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc fn, IntPtr data);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder name, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder text, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out Rect rect);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int width, int height, int flags);
    }
}
