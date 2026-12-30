using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace LumaPane
{
    // A private transport to one new, verified desktop process. No discovery
    // socket, shell, caller-supplied switches or connection to an existing app.
    internal sealed class CodexPipe : IDisposable
    {
        internal readonly Stream Input, Output;
        internal readonly int Pid;
        private readonly SafeWaitHandle process;
        private readonly string antigravity;
        private readonly long started;
        private static readonly object LaunchLock = new object();
        private int disposed;

        private CodexPipe(AnonymousPipeServerStream input, AnonymousPipeServerStream output, ProcessInfo child, string image)
        {
            Input = input;
            Output = output;
            Pid = child.Id;
            process = new SafeWaitHandle(child.Process, true);
            if (String.Equals(Path.GetFileName(image), "Antigravity.exe", StringComparison.OrdinalIgnoreCase))
            {
                // The verified image was held against replacement through process creation.
                antigravity = image;
                long created, exit, kernel, user;
                if (GetProcessTimes(process, out created, out exit, out kernel, out user)) started = created;
            }
        }

        internal bool Alive
        {
            get
            {
                if (Volatile.Read(ref disposed) != 0) return false;
                try { return WaitForSingleObject(process, 0) == 258; } // WAIT_TIMEOUT
                catch (ObjectDisposedException) { return false; }
            }
        }

        // Accept only the exact IPv4 loopback listener supplied by the signed
        // Antigravity instance. Never connect to it or inspect any page contents.
        internal bool OwnsUiPort(int port)
        {
            if (antigravity == null || started <= 0 || port < 1 || port > 65535 || !Alive) return false;
            try
            {
                int session;
                long created;
                if (!ProcessIdToSessionId(GetCurrentProcessId(), out session) ||
                    !MatchesProcess(process, Pid, session, antigravity, out created) || created != started) return false;
                int owner = LoopbackOwner(port);
                if (owner <= 0) return false;
                if (owner == Pid) return LoopbackOwner(port) == owner && Alive;

                using (var child = OpenProcess(0x101000, false, owner)) // limited query + synchronize
                {
                    string image = CompanionPath(antigravity);
                    if (!MatchesProcess(child, owner, session, image, out created) || created < started) return false;
                    BasicInfo info;
                    int size = Marshal.SizeOf(typeof(BasicInfo)), written;
                    if (NtQueryInformationProcess(child, 0, out info, size, out written) != 0 ||
                        written != size || info.Id.ToInt64() != owner || info.Parent.ToInt64() != Pid) return false;
                    // Recheck after opening and pinning the listener process. A PID
                    // from the first table alone cannot establish port ownership.
                    return LoopbackOwner(port) == owner && WaitForSingleObject(child, 0) == 258 && Alive;
                }
            }
            catch (Exception) { return false; }
        }

        private static bool MatchesProcess(SafeWaitHandle handle, int pid, int session, string expected, out long created)
        {
            created = 0;
            int actual;
            long exit, kernel, user;
            if (handle.IsInvalid || WaitForSingleObject(handle, 0) != 258 || GetProcessId(handle) != pid ||
                !ProcessIdToSessionId(pid, out actual) || actual != session ||
                !GetProcessTimes(handle, out created, out exit, out kernel, out user) || created <= 0) return false;
            var image = new StringBuilder(32768);
            int length = image.Capacity;
            return QueryFullProcessImageNameW(handle, 0, image, ref length) &&
                String.Equals(image.ToString(), expected, StringComparison.OrdinalIgnoreCase);
        }

        private static int LoopbackOwner(int port)
        {
            // AF_INET, TCP_TABLE_OWNER_PID_LISTENER. Each IPv4 row has six
            // DWORDs. Check the network-order port before reading the owner.
            const int rowSize = 24;
            int size = 0;
            if (GetExtendedTcpTable(null, ref size, false, 2, 3, 0) != 122) return 0;
            for (int attempt = 0; attempt < 3 && size >= 4 && size <= 16 * 1024 * 1024; attempt++)
            {
                var table = new byte[size];
                try
                {
                    int status = GetExtendedTcpTable(table, ref size, false, 2, 3, 0);
                    if (status == 122) continue; // A new listener appeared while allocating.
                    if (status != 0 || size < 4 || size > table.Length) return 0;
                    int count = BitConverter.ToInt32(table, 0), owner = 0;
                    if (count < 0 || count > (size - 4) / rowSize) return 0;
                    for (int i = 0, row = 4; i < count; i++, row += rowSize)
                    {
                        if (table[row + 8] != (port >> 8) || table[row + 9] != (port & 255) ||
                            BitConverter.ToInt32(table, row) != 2) continue; // MIB_TCP_STATE_LISTEN
                        int address = BitConverter.ToInt32(table, row + 4);
                        if (address == 0) return 0; // Wildcard listener could also serve this port.
                        if (address != 0x0100007f) continue; // 127.0.0.1
                        if (owner != 0) return 0;
                        owner = BitConverter.ToInt32(table, row + 20);
                        if (owner <= 0) return 0;
                    }
                    return owner;
                }
                finally { Array.Clear(table, 0, table.Length); }
            }
            return 0;
        }

        internal static CodexPipe Launch()
        {
            return Launch("codex");
        }

        internal static CodexPipe Launch(string app)
        {
            using (var choice = new LaunchChoice(app)) return choice.Launch(false);
        }

#if LUMAPANE_TESTS
        internal static CodexPipe LaunchIsolated(string emptyFolder)
        {
            return LaunchIsolated(emptyFolder, "codex");
        }

        internal static CodexPipe LaunchIsolated(string emptyFolder, string app)
        {
            lock (LaunchLock)
            {
                if (String.IsNullOrWhiteSpace(emptyFolder) || emptyFolder.Length < 4 ||
                    !Char.IsLetter(emptyFolder[0]) || emptyFolder[1] != ':' || emptyFolder[2] != '\\' ||
                    emptyFolder.IndexOf(':', 2) >= 0 || emptyFolder.IndexOfAny(new[] { '"', '\r', '\n', '\0' }) >= 0)
                    throw new ArgumentException("Expected an absolute local test folder.");
                var folder = new DirectoryInfo(emptyFolder);
                if (!folder.Exists || folder.Parent == null ||
                    !String.Equals(folder.FullName.TrimEnd('\\'), emptyFolder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Expected an existing local test folder.");
                for (var d = folder; d != null; d = d.Parent)
                    if ((d.Attributes & FileAttributes.ReparsePoint) != 0)
                        throw new ArgumentException("Reparse points are not allowed in the test path.");
                if (folder.EnumerateFileSystemInfos().Any())
                    throw new ArgumentException("The isolated test folder must be empty.");
                // The isolated test entry point has no interactive confirmation.
                // Keep its profile validation and main image checks unchanged.
                using (var choice = new LaunchChoice(app))
                    return LaunchVerified(app, choice.Executable, folder.FullName);
            }
        }

        private static string CreateProfileFolder(string parent, string leaf)
        {
            string path = Path.Combine(parent, leaf);
            // Never accept a directory which appeared after the emptiness check.
            if (!CreateDirectoryW(path, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error());
            return path;
        }
#endif

        private static string Name(string app)
        {
            if (app == "codex") return "Codex";
            if (app == "antigravity") return "Antigravity";
            throw new ArgumentException("不支持此桌面客户端。", "app");
        }

        private static string CompanionPath(string executable)
        {
            return Path.Combine(Path.GetDirectoryName(executable), @"resources\bin\language_server.exe");
        }

        private static IEnumerable<string> Locations(string app)
        {
            if (app == "codex")
            {
                string cli = CodexPlugin.LocalCli.Locate();
                if (!cli.EndsWith(@"\app\resources\codex.exe", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("无法确认 Codex 安装目录。");
                yield return Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(cli)), "ChatGPT.exe");
                yield break;
            }
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            foreach (string root in new[] { Path.Combine(local, "Programs"), programs, local })
            {
                if (root.Length < 3 || !Char.IsLetter(root[0]) || root[1] != ':' || root[2] != '\\' ||
                    new DriveInfo(root.Substring(0, 3)).DriveType != DriveType.Fixed) continue;
                yield return Path.Combine(root, "Antigravity", "Antigravity.exe");
            }
        }

        // Resolve candidates once. Keep the selected images open across the UI
        // confirmation so an update cannot silently change the approved files.
        internal sealed class LaunchChoice : IDisposable
        {
            private readonly string app;
            internal readonly string Executable;
            private readonly FileStream image;
            private FileStream companion;
            private bool used;
            internal bool NeedsCompanionConsent { get; private set; }

            internal LaunchChoice(string app)
            {
                string display = Name(app);
                this.app = app;
                foreach (string file in Locations(app))
                {
                    if (!File.Exists(file) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                    var candidate = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                    try
                    {
                        if (candidate.Length == 0 || !Targets.TrustedPublisher(file, app)) continue;
                        if (app == "antigravity")
                        {
                            if (!ProductMatches(file, null, app)) continue;
                            NeedsCompanionConsent = !CheckCompanion(CompanionPath(file));
                        }
                        Executable = file;
                        image = candidate;
                        return;
                    }
                    finally
                    {
                        if (image == null) Release(candidate);
                    }
                }
                throw new InvalidOperationException("未找到签名和产品信息均可信的 " + display + " 桌面程序，请安装或更新官方版本。");
            }

            private bool CheckCompanion(string file)
            {
                try
                {
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return false;
                    companion = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                    return companion.Length > 0 && Targets.TrustedPublisher(file, app);
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
                catch (System.Security.SecurityException) { return false; }
            }

            internal CodexPipe Launch(bool companionConsent)
            {
                lock (LaunchLock)
                {
                    if (used || !image.CanRead) throw new InvalidOperationException("请重新选择分层启动。");
                    if (NeedsCompanionConsent && !companionConsent)
                        throw new InvalidOperationException("尚未确认页面服务签名警告。");
                    used = true;
                    return LaunchVerified(app, Executable, null);
                }
            }

            private void Release(FileStream main)
            {
                try { if (companion != null) companion.Dispose(); }
                finally { main.Dispose(); }
            }

            public void Dispose() { Release(image); }
        }

        private static bool ProductMatches(string file, string package, string app)
        {
            var version = FileVersionInfo.GetVersionInfo(file);
            string host;
            return Targets.Identify("Chrome_WidgetWin_1", Path.GetFileName(file), package,
                version.ProductName, version.CompanyName, out host) == app;
        }

        private static CodexPipe LaunchVerified(string app, string executable, string isolated)
        {
            bool requireExit = true;
#if LUMAPANE_TESTS
            requireExit = isolated == null;
#endif
            if (requireExit && DesktopRunning(app, executable))
                throw new InvalidOperationException(Name(app) + " 桌面版仍在运行。请保存工作，从系统托盘彻底退出后重试。");

            var environment = DesktopEnvironment();
            var command = new StringBuilder().Append('"').Append(executable).Append('"');
            string working = Path.GetDirectoryName(executable);
            var startup = new Startup { Size = Marshal.SizeOf(typeof(Startup)) };
#if LUMAPANE_TESTS
            if (isolated != null)
            {
                string home = CreateProfileFolder(isolated, "home");
                string chrome = CreateProfileFolder(isolated, "chromium");
                if (app == "codex")
                {
                    environment["CODEX_HOME"] = home;
                    environment["CODEX_ELECTRON_USER_DATA_PATH"] = CreateProfileFolder(isolated, "surface");
                    environment["CODEX_CHROME_USER_DATA_DIR"] = chrome;
                }
                else
                {
                    environment["USERPROFILE"] = environment["HOME"] = home;
                    environment["HOMEDRIVE"] = home.Substring(0, 2);
                    environment["HOMEPATH"] = home.Substring(2);
                    environment.Remove("HOMESHARE");
                    environment["APPDATA"] = CreateProfileFolder(isolated, "roaming");
                    environment["LOCALAPPDATA"] = CreateProfileFolder(isolated, "local");
                    environment["TEMP"] = environment["TMP"] = CreateProfileFolder(isolated, "temp");
                    environment["GEMINI_HOME"] = CreateProfileFolder(isolated, "gemini");
                    environment["GEMINI_CLI_HOME"] = CreateProfileFolder(isolated, "gemini-cli");
                    environment["ANTIGRAVITY_HOME"] = CreateProfileFolder(isolated, "antigravity");
                }
                command.Append(" \"--user-data-dir=").Append(chrome).Append('"');
                working = isolated;
                startup.Flags = 1; // STARTF_USESHOWWINDOW, SW_HIDE
            }
#endif
            var block = new StringBuilder();
            foreach (var entry in environment)
                block.Append(entry.Key).Append('=').Append(entry.Value).Append('\0');
            // StringToHGlobalUni supplies the second terminating NUL.
            IntPtr variables = Marshal.StringToHGlobalUni(block.ToString());
            try { return Spawn(executable, command, working, variables, startup); }
            finally { Marshal.FreeHGlobal(variables); }
        }

        private static SortedDictionary<string, string> DesktopEnvironment()
        {
            // Start from OS/profile fields only. Do not forward the plugin host's
            // tokens, task settings, Python/Node hooks, debug flags or profile overrides.
            const string keys = "ALLUSERSPROFILE APPDATA CommonProgramFiles CommonProgramFiles(x86) CommonProgramW6432 " +
                "COMPUTERNAME ComSpec HOMEDRIVE HOMEPATH HOMESHARE LOCALAPPDATA LOGONSERVER NUMBER_OF_PROCESSORS " +
                "OS PATHEXT PROCESSOR_ARCHITECTURE PROCESSOR_ARCHITEW6432 PROCESSOR_IDENTIFIER PROCESSOR_LEVEL " +
                "PROCESSOR_REVISION ProgramData ProgramFiles ProgramFiles(x86) ProgramW6432 PUBLIC SESSIONNAME " +
                "SystemDrive SystemRoot TEMP TMP USERDOMAIN USERDOMAIN_ROAMINGPROFILE USERNAME USERPROFILE windir";
            var result = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in keys.Split(' '))
            {
                string value = Environment.GetEnvironmentVariable(key);
                if (!String.IsNullOrEmpty(value)) result[key] = value;
            }
            string machine = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine);
            string user = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User);
            result["Path"] = String.Join(";", new[] { machine, user }.Where(s => !String.IsNullOrWhiteSpace(s)));
            return result;
        }

        // Process enumeration covers tray-only instances, without reading the
        // command line or any window name. The packaged CLI is not a desktop app.
        private static bool DesktopRunning(string app, string executable)
        {
            int session;
            using (var self = Process.GetCurrentProcess()) session = self.SessionId;
            foreach (string name in app == "codex" ? new[] { "ChatGPT", "Codex" } : new[] { "Antigravity" })
            {
                var candidates = Process.GetProcessesByName(name);
                try
                {
                    foreach (var candidate in candidates)
                    {
                        if (candidate.SessionId != session) continue;
                        using (var handle = OpenProcess(0x1000, false, candidate.Id))
                        {
                            if (handle.IsInvalid)
                            {
                                if (Marshal.GetLastWin32Error() == 5) throw CannotVerify(app);
                                continue; // A short-lived helper may have exited.
                            }
                            var path = new StringBuilder(32768);
                            int length = path.Capacity;
                            if (!QueryFullProcessImageNameW(handle, 0, path, ref length))
                            {
                                if (Marshal.GetLastWin32Error() == 5) throw CannotVerify(app);
                                continue;
                            }
                            string file = path.ToString();
                            if (String.Equals(file, executable, StringComparison.OrdinalIgnoreCase)) return true;
                            if (file.EndsWith(@"\resources\codex.exe", StringComparison.OrdinalIgnoreCase) ||
                                !Targets.TrustedPublisher(file, app)) continue;
                            var family = new StringBuilder(256);
                            length = family.Capacity;
                            string package = GetPackageFamilyName(handle, ref length, family) == 0 ? family.ToString() : null;
                            if (ProductMatches(file, package, app)) return true;
                        }
                    }
                }
                finally { foreach (var candidate in candidates) candidate.Dispose(); }
            }
            return false;
        }

        private static InvalidOperationException CannotVerify(string app)
        {
            return new InvalidOperationException("无法核实当前会话的 " + Name(app) + " 进程。请先从系统托盘彻底退出后重试。");
        }

        private static CodexPipe Spawn(string executable, StringBuilder command, string working,
                                       IntPtr environment, Startup startup)
        {
            AnonymousPipeServerStream input = null, output = null;
            SafePipeHandle keepAlive = null;
            bool initialized = false, transferred = false;
            var child = new ProcessInfo();
            IntPtr handles = IntPtr.Zero;
            try
            {
                input = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None, 65536);
                output = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.None, 65536);
                var read = output.ClientSafePipeHandle;
                var write = input.ClientSafePipeHandle;
                command.Append(" --remote-debugging-pipe --remote-debugging-io-pipes=")
                    .Append(read.DangerousGetHandle().ToInt64().ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(write.DangerousGetHandle().ToInt64().ToString(CultureInfo.InvariantCulture));

                IntPtr bytes = IntPtr.Zero;
                InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref bytes);
                if (bytes == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                startup.Attributes = Marshal.AllocHGlobal(bytes);
                if (!InitializeProcThreadAttributeList(startup.Attributes, 1, 0, ref bytes))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                initialized = true;
                // Electron can quit on a debugging-pipe EOF. Give this child one
                // unused writer for its own input pipe. It survives even an abrupt
                // exit of the host and is reclaimed when the desktop app exits.
                // Duplicate locally only. Never send this handle on the command line.
                IntPtr self = GetCurrentProcess();
                if (!DuplicateHandle(self, output.SafePipeHandle, self, out keepAlive, 0, false, 2))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                handles = Marshal.AllocHGlobal(3 * IntPtr.Size);
                Marshal.WriteIntPtr(handles, read.DangerousGetHandle());
                Marshal.WriteIntPtr(handles, IntPtr.Size, write.DangerousGetHandle());
                Marshal.WriteIntPtr(handles, 2 * IntPtr.Size, keepAlive.DangerousGetHandle());
                // PROC_THREAD_ATTRIBUTE_HANDLE_LIST: two client ends and their EOF guard.
                if (!SetHandleInformation(read, 1, 1) || !SetHandleInformation(write, 1, 1) ||
                    !SetHandleInformation(keepAlive, 1, 1) ||
                    !UpdateProcThreadAttribute(startup.Attributes, 0, new IntPtr(0x20002), handles,
                        new IntPtr(3 * IntPtr.Size), IntPtr.Zero, IntPtr.Zero) ||
                    !CreateProcessW(executable, command, IntPtr.Zero, IntPtr.Zero, true,
                        0x00080000 | 0x400, environment, working, ref startup, out child))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                var transport = new CodexPipe(input, output, child, executable);
                transferred = true;
                return transport;
            }
            finally
            {
                if (keepAlive != null) keepAlive.Dispose();
                if (input != null) input.DisposeLocalCopyOfClientHandle();
                if (output != null) output.DisposeLocalCopyOfClientHandle();
                if (child.Thread != IntPtr.Zero) CloseHandle(child.Thread);
                if (initialized) DeleteProcThreadAttributeList(startup.Attributes);
                Marshal.FreeHGlobal(startup.Attributes);
                Marshal.FreeHGlobal(handles);
                if (!transferred)
                {
                    if (child.Process != IntPtr.Zero) CloseHandle(child.Process);
                    if (input != null) input.Dispose();
                    if (output != null) output.Dispose();
                }
            }
        }

        private static void CloseStream(Stream stream)
        {
            using (stream)
            {
                try { CancelIoEx(((AnonymousPipeServerStream)stream).SafePipeHandle, IntPtr.Zero); }
                catch (ObjectDisposedException) { }
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            try { CloseStream(Input); }
            finally
            {
                try { CloseStream(Output); }
                finally { process.Dispose(); }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Startup
        {
            internal int Size;
            internal IntPtr Reserved, Desktop, Title;
            internal int X, Y, Width, Height, Columns, Rows, Fill, Flags;
            internal short ShowWindow, ReservedSize;
            internal IntPtr ReservedData, StdInput, StdOutput, StdError, Attributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInfo
        {
            internal IntPtr Process, Thread;
            internal int Id, ThreadId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BasicInfo
        {
            internal IntPtr ExitStatus, Peb, Affinity, Priority, Id, Parent;
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int GetExtendedTcpTable([Out] byte[] table, ref int length, bool ordered,
            int family, int tableClass, int reserved);
        [DllImport("ntdll.dll", ExactSpelling = true)]
        private static extern int NtQueryInformationProcess(SafeWaitHandle process, int infoClass,
            out BasicInfo info, int size, out int written);
        [DllImport("kernel32.dll")] private static extern int GetCurrentProcessId();
        [DllImport("kernel32.dll")] private static extern int GetProcessId(SafeWaitHandle process);
        [DllImport("kernel32.dll")] private static extern bool ProcessIdToSessionId(int pid, out int session);
        [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(SafeWaitHandle process,
            out long created, out long exit, out long kernel, out long user);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool UpdateProcThreadAttribute(IntPtr list, int flags, IntPtr key, IntPtr data,
            IntPtr size, IntPtr previous, IntPtr returned);
        [DllImport("kernel32.dll")] private static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetHandleInformation(SafePipeHandle handle, int mask, int flags);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DuplicateHandle(IntPtr sourceProcess, SafePipeHandle source, IntPtr targetProcess,
            out SafePipeHandle target, int access, bool inherit, int flags);
        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcessW(string app, StringBuilder command, IntPtr processAttributes,
            IntPtr threadAttributes, bool inherit, int flags, IntPtr environment, string folder, ref Startup startup, out ProcessInfo child);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CancelIoEx(SafePipeHandle file, IntPtr overlapped);
        [DllImport("kernel32.dll")] private static extern int WaitForSingleObject(SafeWaitHandle handle, int timeout);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeWaitHandle OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern bool QueryFullProcessImageNameW(SafeWaitHandle process, int flags, StringBuilder path, ref int length);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetPackageFamilyName(SafeWaitHandle process, ref int length, StringBuilder family);
#if LUMAPANE_TESTS
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern bool CreateDirectoryW(string name, IntPtr security);
#endif
    }
}
