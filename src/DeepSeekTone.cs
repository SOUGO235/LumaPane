using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace LumaPane
{
    // The desktop bundle can change DSH's own label palette. Nothing crosses
    // this pipe except a seven-byte colour and its echo (or seven dashes).
    // A failed or stale acknowledgement returns drawing to the GPU fallback.
    internal sealed class DeepSeekTone : IDisposable
    {
        internal const string Empty = "-------";
        private readonly object gate = new object();
        private string value = Empty, confirmed = "";
        private int seen;
        private TaskCompletionSource<bool> changed = new TaskCompletionSource<bool>();
        private NamedPipeServerStream active;
        private bool disposed, started;
        private readonly string name;
        internal DeepSeekTone()
        {
            name = Address(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }
#if LUMAPANE_TESTS
        internal DeepSeekTone(string fixtureHome) { name = Address(fixtureHome); }
#endif

        private int cachedPid;
        private long cachedStart;

        internal static string Address(string home)
        {
            using (var sha = SHA256.Create())
                return "LumaPane.dsh.ink.1." + BitConverter.ToString(sha.ComputeHash(
                    Encoding.UTF8.GetBytes(home))).Replace("-", "").ToLowerInvariant();
        }

        internal void Set(string color)
        {
            string next = String.IsNullOrEmpty(color) || !Appearance.ValidColor(color) ? Empty : color;
            TaskCompletionSource<bool> wake;
            NamedPipeServerStream idle = null;
            lock (gate)
            {
                if (disposed || next == value) return;
                value = next;
                if (value == Empty)
                {
                    confirmed = "";
                    if (active != null && !active.IsConnected) idle = active;
                }
                wake = changed;
                changed = new TaskCompletionSource<bool>();
                if (!started)
                {
                    started = true;
                    Task.Run((Func<Task>)Listen);
                }
            }
            wake.TrySetResult(true);
            if (idle != null) idle.Dispose();
        }

        internal bool Applied
        {
            get { lock (gate) return confirmed == value && IsConnected(); }
        }

        internal bool Connected
        {
            get { lock (gate) return IsConnected(); }
        }

        private bool IsConnected()
        {
            return !disposed && value != Empty && confirmed.Length == 7 &&
                unchecked((uint)(Environment.TickCount - seen)) < 4200u;
        }

        private bool Accept(NamedPipeServerStream channel)
        {
            int pid;
            if (!GetNamedPipeClientProcessId(channel.SafePipeHandle, out pid) || pid <= 0) return false;
            using (var peer = Process.GetProcessById(pid))
            using (var self = Process.GetCurrentProcess())
            {
                if (peer.SessionId != self.SessionId || peer.HasExited) return false;
                long start = peer.StartTime.ToFileTimeUtc();
#if LUMAPANE_TESTS
                if (pid == self.Id) return true;
#endif
                if (cachedPid == pid && cachedStart == start) return true;
                string file = peer.MainModule.FileName;
                if (!String.Equals(Path.GetFileName(file), "DeepSeek Harness.exe", StringComparison.OrdinalIgnoreCase)
                    || !Targets.TrustedPublisher(file, "deepseek") || peer.HasExited) return false;
                cachedPid = pid;
                cachedStart = start;
                return true;
            }
        }

        private async Task Listen()
        {
            while (true)
            {
                lock (gate)
                {
                    if (disposed || value == Empty) { started = false; return; }
                }
                bool backoff = false;
                try
                {
                    var acl = new PipeSecurity();
                    acl.SetAccessRuleProtection(true, false);
                    acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                        PipeAccessRights.FullControl, AccessControlType.Deny));
                    using (var owner = WindowsIdentity.GetCurrent())
                        acl.AddAccessRule(new PipeAccessRule(owner.User, PipeAccessRights.FullControl, AccessControlType.Allow));
                    using (var channel = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous, 128, 128, acl))
                    {
                        lock (gate)
                        {
                            if (disposed || value == Empty) { started = false; return; }
                            active = channel;
                        }
                        await channel.WaitForConnectionAsync().ConfigureAwait(false);
                        if (!Accept(channel)) continue;
                        var bytes = new byte[7];
                        var deadline = Task.Delay(1200);
                        int count = 0;
                        while (count < bytes.Length)
                        {
                            var read = channel.ReadAsync(bytes, count, bytes.Length - count);
                            if (await Task.WhenAny(read, deadline).ConfigureAwait(false) != read) throw new TimeoutException();
                            int n = await read.ConfigureAwait(false);
                            if (n == 0) throw new EndOfStreamException();
                            count += n;
                        }
                        string echo = Encoding.ASCII.GetString(bytes);
                        Task wait = null;
                        lock (gate)
                        {
                            if (value != Empty && echo == value)
                            {
                                confirmed = echo;
                                seen = Environment.TickCount;
                                wait = changed.Task;
                            }
                            else if (echo == Empty) confirmed = "";
                        }
                        if (wait != null) await Task.WhenAny(wait, Task.Delay(1350)).ConfigureAwait(false);
                        lock (gate) bytes = Encoding.ASCII.GetBytes(disposed ? Empty : value);
                        await channel.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                    }
                }
                catch (Exception) { backoff = true; }
                finally { lock (gate) active = null; }
                if (backoff) await Task.Delay(200).ConfigureAwait(false);
            }
        }

        public void Dispose()
        {
            TaskCompletionSource<bool> wake;
            NamedPipeServerStream old;
            lock (gate)
            {
                disposed = true;
                wake = changed;
                old = active;
            }
            wake.TrySetResult(true);
            if (old != null) old.Dispose();
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out int pid);
    }
}
