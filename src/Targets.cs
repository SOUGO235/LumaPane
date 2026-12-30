using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace LumaPane
{
    public sealed class TargetWindow
    {
        public IntPtr Handle;
        public int Pid;
        public string App;
        public string Host;
        internal uint Thread;
        internal long ProcessStart;
    }

    /// <summary>
    /// Identifies desktop windows without reading titles, command lines or UI content.
    /// A console is always a manual target. Its active tab cannot be inferred from its host.
    /// </summary>
    public static class Targets
    {
        private const string CodexFamily = "OpenAI.Codex_2p2nqsd0c76g0";
        private const string ClaudeFamily = "Claude_pzs8sxrjxfjjc";
        private const string DeepSeekPublisher = "Hangzhou DeepSeek Artificial Intelligence Co., Ltd.";
        private const string ElectronClass = "Chrome_WidgetWin_1";
        private const string TerminalClass = "CASCADIA_HOSTING_WINDOW_CLASS";
        private const string ConsoleClass = "ConsoleWindowClass";
        private const uint QueryLimitedInformation = 0x1000;

        public static List<TargetWindow> List()
        {
            var windows = new List<TargetWindow>();
            EnumWindows(delegate(IntPtr hwnd, IntPtr ignored)
            {
                string cls = MainClass(hwnd, false);
                if (cls == null) return true;

                int pid;
                uint thread = GetWindowThreadProcessId(hwnd, out pid);
                if (thread == 0 || pid <= 0) return true;
                var target = Inspect(hwnd, pid, thread, cls);
                if (target != null) windows.Add(target);
                return true;
            }, IntPtr.Zero);
            return windows;
        }

        private static string MainClass(IntPtr hwnd, bool mask)
        {
            if (!IsWindowVisible(hwnd) || GetWindow(hwnd, 4) != IntPtr.Zero) return null; // GW_OWNER
            var name = new StringBuilder(128);
            if (GetClassName(hwnd, name, name.Capacity) == 0) return null;
            string cls = name.ToString();
            if (cls != ElectronClass && (mask || (cls != TerminalClass && cls != ConsoleClass))) return null;
            int cloaked;
            int result = DwmGetWindowAttribute(hwnd, 14, out cloaked, 4);
            if (result == 0 ? cloaked != 0 : mask) return null;
            Rect bounds;
            if (IsIconic(hwnd))
            {
                // A minimized window can report a 0 x 0 client area.
                var placement = new Placement { Length = Marshal.SizeOf(typeof(Placement)) };
                if (!GetWindowPlacement(hwnd, ref placement)) return null;
                bounds = placement.Normal;
            }
            else if (!GetWindowRect(hwnd, out bounds)) return null;
            return IsMain(cls, GetWindowLong(hwnd, -16), GetWindowLong(hwnd, -20),
                          bounds.Right - bounds.Left, bounds.Bottom - bounds.Top) ? cls : null;
        }

        internal static bool IsMain(string cls, int style, int exStyle, int width, int height)
        {
            // WS_CHILD, WS_EX_TOOLWINDOW, WS_EX_NOACTIVATE
            if ((style & 0x40000000) != 0 || (exStyle & 0x08000080) != 0) return false;
            if (cls == TerminalClass || cls == ConsoleClass) return width >= 180 && height >= 90;
            // Require a resizable frame, a minimize/maximize box or WS_EX_APPWINDOW.
            // This excludes most helper surfaces such as transient Electron popovers.
            return cls == ElectronClass && width >= 340 && height >= 200 &&
                   ((style & 0x70000) != 0 || (exStyle & 0x40000) != 0);
        }

        private static TargetWindow Inspect(IntPtr hwnd, int pid, uint thread, string cls, bool mask = false)
        {
            IntPtr process = OpenProcess(QueryLimitedInformation, false, pid);
            if (process == IntPtr.Zero) return null;
            try
            {
                var buffer = new StringBuilder(1024);
                int size = buffer.Capacity;
                if (!QueryFullProcessImageName(process, 0, buffer, ref size)) return null;
                string path = buffer.ToString();
                if (mask && (!LocalImage(path) || cls != ElectronClass)) return null;
                string file = Path.GetFileName(path);
                string family = null;
                string product = null;
                string company = null;
                if (cls == ElectronClass)
                {
                    if (!Eq(file, "ChatGPT.exe") && !Eq(file, "Codex.exe") &&
                        !Eq(file, "Claude.exe") && !Eq(file, "Antigravity.exe") && !Eq(file, "DeepSeek Harness.exe")) return null;
                    buffer.Clear();
                    size = buffer.Capacity;
                    int packageResult = GetPackageFamilyName(process, ref size, buffer);
                    if (packageResult == 0) family = buffer.ToString();
                    else if (packageResult == 15700) // APPMODEL_ERROR_NO_PACKAGE
                    {
                        FileVersionInfo version = FileVersionInfo.GetVersionInfo(path);
                        product = version.ProductName;
                        company = version.CompanyName;
                    }
                    else return null;
                }
                string host;
                string app = Identify(cls, file, family, product, company, out host);
                long start, exit, kernel, user;
                if (app == null || !GetProcessTimes(process, out start, out exit, out kernel, out user))
                    return null;
                if (mask && !MaskIdentity(process, pid, start, app, family, path)) return null;
                return new TargetWindow { Handle = hwnd, Pid = pid, App = app, Host = host,
                                          Thread = thread, ProcessStart = start };
            }
            // The window may disappear, update or be inaccessible while enumerating.
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (System.ComponentModel.Win32Exception) { return null; }
            finally { CloseHandle(process); }
        }

        private static bool Eq(string x, string y)
        {
            return String.Equals(x, y, StringComparison.OrdinalIgnoreCase);
        }

        // The snapshot alone only routes the wallpaper. Before GPU masking,
        // inspect the live process and revalidate the window after trust checks.
        internal static bool CanMask(TargetWindow target)
        {
            if (target == null || !PluginApi.Host(target.App) || !Alive(target)) return false;
            IntPtr hwnd = target.Handle;
            if (MainClass(hwnd, true) != ElectronClass) return false;
            var verified = Inspect(hwnd, target.Pid, target.Thread, ElectronClass, true);
            return verified != null && verified.App == target.App && verified.Host == target.Host &&
                verified.Handle == target.Handle && verified.Pid == target.Pid && verified.Thread == target.Thread &&
                verified.ProcessStart == target.ProcessStart && MainClass(hwnd, true) == ElectronClass && Alive(verified);
        }

        private static bool LocalImage(string path)
        {
            if (String.IsNullOrEmpty(path) || path.Length < 4 || !Char.IsLetter(path[0]) ||
                path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0 ||
                !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            DriveType drive = new DriveInfo(path.Substring(0,3)).DriveType;
            return drive == DriveType.Fixed || drive == DriveType.Removable;
        }

        private static bool MaskIdentity(IntPtr process, int pid, long start, string app, string family, string path)
        {
            if (family == null)
            {
                // Keep the executable open against writes and replacement while
                // checking the publisher. Version metadata alone is untrusted.
                if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    return false;
                using (var image = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    FileIdentity file;
                    if (image.Length == 0 || !GetFileInformationByHandle(image.SafeFileHandle, out file)) return false;
                    var prior = lastVerified;
                    if (prior != null && prior.Pid == pid && prior.Start == start && prior.App == app &&
                        Eq(prior.Path, path) && prior.File.Volume == file.Volume && prior.File.Index == file.Index &&
                        prior.File.WriteTime == file.WriteTime && prior.File.Size == file.Size &&
                        Stopwatch.GetTimestamp() < prior.Expires) return true;
                    if (!TrustedPublisher(path, app)) return false;
                    lastVerified = new VerifiedImage {
                        Pid = pid, Start = start, App = app, Path = path, File = file,
                        Expires = Stopwatch.GetTimestamp() + 2 * Stopwatch.Frequency
                    };
                    return true;
                }
            }

            var full = new StringBuilder(256);
            var id = new StringBuilder(256);
            var root = new StringBuilder(1024);
            int size = full.Capacity;
            if (GetPackageFullName(process, ref size, full) != 0) return false;
            size = id.Capacity;
            if (GetApplicationUserModelId(process, ref size, id) != 0) return false;
            size = root.Capacity;
            if (GetPackagePathByFullName(full.ToString(), ref size, root) != 0) return false;
            return PackageMatches(app, family, id.ToString(), root.ToString(), path);
        }

        // Reuse only a successful signature check across the capture setup
        // pair. Always reopen and identify the file and inspect the live HWND.
        // One immutable cache entry bounds retention across client restarts.
        private static volatile VerifiedImage lastVerified;
        private sealed class VerifiedImage
        {
            internal int Pid;
            internal long Start, Expires;
            internal string App, Path;
            internal FileIdentity File;
        }

        // BY_HANDLE_FILE_INFORMATION. The pairs of DWORDs are compared as
        // opaque values, never arithmetically interpreted as a size or index.
        [StructLayout(LayoutKind.Explicit, Size = 52)]
        private struct FileIdentity
        {
            [FieldOffset(20)] internal long WriteTime;
            [FieldOffset(28)] internal uint Volume;
            [FieldOffset(32)] internal long Size;
            [FieldOffset(44)] internal long Index;
        }

        internal static bool PackageMatches(string app, string family, string id, string root, string path)
        {
            if (String.IsNullOrEmpty(root) || root.Length < 4 || !Char.IsLetter(root[0]) ||
                root[1] != ':' || root[2] != '\\' || root.IndexOf(':', 2) >= 0) return false;
            if (app == "codex" && Eq(family, CodexFamily) && Eq(id, CodexFamily + "!App"))
                return Eq(path, Path.Combine(root, @"app\ChatGPT.exe")) ||
                       Eq(path, Path.Combine(root, @"app\Codex.exe"));
            return app == "claude" && Eq(family, ClaudeFamily) && Eq(id, ClaudeFamily + "!Claude") &&
                   Eq(path, Path.Combine(root, @"app\Claude.exe"));
        }

        internal static string Identify(string cls, string file, string family,
                                        string product, string company, out string host)
        {
            host = null;
            if (cls == TerminalClass && Eq(file, "WindowsTerminal.exe"))
            {
                host = "Windows Terminal";
                return "terminal";
            }
            if (cls == ConsoleClass && (Eq(file, "conhost.exe") || Eq(file, "OpenConsole.exe")))
            {
                host = "Windows Console";
                return "terminal";
            }
            if (cls != ElectronClass) return null;

            bool unpackaged = String.IsNullOrEmpty(family);
            // Recent Codex packages launch ChatGPT.exe. Never match that name on its own.
            if ((Eq(file, "Codex.exe") || Eq(file, "ChatGPT.exe")) &&
                (Eq(family, CodexFamily) || (unpackaged && Eq(product, "Codex") &&
                 (Eq(company, "OpenAI OpCo, LLC") || Eq(company, "OpenAI")))))
            {
                host = "Codex";
                return "codex";
            }
            if (Eq(file, "Claude.exe") && (Eq(family, ClaudeFamily) ||
                (unpackaged && Eq(product, "Claude") &&
                 (Eq(company, "Anthropic") || Eq(company, "Anthropic, PBC") || Eq(company, "Anthropic PBC")))))
            {
                host = "Claude";
                return "claude";
            }
            if (unpackaged && Eq(file, "DeepSeek Harness.exe") && Eq(product, "DeepSeek Harness") &&
                Eq(company, DeepSeekPublisher))
            {
                host = "DeepSeek Harness";
                return "deepseek";
            }
            if (Eq(file, "Antigravity.exe") && unpackaged &&
                (Eq(product, "Antigravity") || Eq(product, "Google Antigravity") || Eq(product, "Antigravity IDE")) &&
                (Eq(company, "Google") || Eq(company, "Google LLC")))
            {
                host = "Antigravity";
                return "antigravity";
            }
            return null;
        }

        /// <summary>Check identity, retaining minimized or temporarily hidden windows.</summary>
        public static bool Alive(TargetWindow target)
        {
            // Only snapshots from List() carry the thread and process creation stamp.
            // A handle and PID alone may be recycled between two polling intervals.
            if (target == null || target.Handle == IntPtr.Zero || target.Pid <= 0 ||
                target.Thread == 0 || target.ProcessStart <= 0) return false;
            int pid;
            uint thread = GetWindowThreadProcessId(target.Handle, out pid);
            if (pid != target.Pid || thread != target.Thread)
                return false;
            IntPtr process = OpenProcess(QueryLimitedInformation, false, pid);
            if (process == IntPtr.Zero) return false;
            try
            {
                long start, exit, kernel, user;
                return GetProcessTimes(process, out start, out exit, out kernel, out user) &&
                       target.ProcessStart == start;
            }
            finally { CloseHandle(process); }
        }

        /// <summary>Launch a desktop client with no arguments. Never run a CLI or open a chat.</summary>
        public static bool Launch(string app)
        {
            if (!PluginApi.Host(app)) return false;
            if (app == "claude" && Activate(ClaudeFamily + "!Claude")) return true;
            if (app == "codex" && Activate(CodexFamily + "!App")) return true;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string name = app == "codex" ? "Codex" : app == "claude" ? "Claude" :
                app == "deepseek" ? "DeepSeek Harness" : "Antigravity";
            foreach (string root in new[] { Path.Combine(local, "Programs"), programs, local })
            {
                if (!Path.IsPathRooted(root)) continue;
                string dir = Path.Combine(root, name);
                string file = Path.Combine(dir, name + ".exe");
                if (!File.Exists(file)) continue;
                try
                {
                    FileVersionInfo info = FileVersionInfo.GetVersionInfo(file);
                    string host;
                    if (Identify(ElectronClass, Path.GetFileName(file), null, info.ProductName,
                                 info.CompanyName, out host) != app || !TrustedPublisher(file, app)) continue;
                    using (Process launched = Process.Start(new ProcessStartInfo
                    {
                        FileName = file, WorkingDirectory = dir, UseShellExecute = true
                    })) return launched != null;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (System.ComponentModel.Win32Exception) { }
                catch (System.Security.Cryptography.CryptographicException) { }
            }
            return false;
        }

        private static bool Activate(string appId)
        {
            IApplicationActivationManager manager = null;
            try
            {
                manager = (IApplicationActivationManager)new ApplicationActivationManager();
                uint pid;
                return manager.ActivateApplication(appId, null, 2, out pid) == 0 && pid != 0; // AO_NOERRORUI
            }
            catch (COMException) { return false; }
            finally { if (manager != null) Marshal.ReleaseComObject(manager); }
        }

        // A per-user installation path is writable. Verify the local Authenticode signature
        // before launching it. Cache-only trust checks avoid network requests and prompts.
        internal static bool TrustedPublisher(string path, string app)
        {
            if (app != "wallpaper" && !PluginApi.Host(app))
                return false;
            if (String.IsNullOrEmpty(path) || path.Length < 3 || path[1] != ':' ||
                (path[2] != '\\' && path[2] != '/') || path.IndexOf(':', 2) >= 0 ||
                !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                return false;
            try { return CheckSignature(path, app); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Security.Cryptography.CryptographicException) { return false; }
        }

        private static bool CheckSignature(string path, string app)
        {
            var file = new TrustFile { Size = Marshal.SizeOf(typeof(TrustFile)), Path = path };
            var data = new TrustData { Size = Marshal.SizeOf(typeof(TrustData)), NoUI = 2,
                                       FileChoice = 1, Flags = 0x1010 };
            data.File = Marshal.AllocHGlobal(file.Size);
            try
            {
                Marshal.StructureToPtr(file, data.File, false);
                Guid action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
                if (WinVerifyTrust(new IntPtr(-1), ref action, ref data) != 0) return false;
            }
            finally
            {
                Marshal.DestroyStructure(data.File, typeof(TrustFile));
                Marshal.FreeHGlobal(data.File);
            }
            using (var original = X509Certificate.CreateFromSignedFile(path))
            using (var cert = new X509Certificate2(original))
            {
                string publisher = cert.GetNameInfo(X509NameType.SimpleName, false);
                return (app == "wallpaper" && Eq(publisher, "Skutta Software GmbH")) ||
                       (app == "deepseek" && Eq(publisher, DeepSeekPublisher)) ||
                       (app == "antigravity" && Eq(publisher, "Google LLC")) ||
                       (app == "claude" && (Eq(publisher, "Anthropic, PBC") || Eq(publisher, "Anthropic PBC"))) ||
                       (app == "codex" && Eq(publisher, "OpenAI OpCo, LLC"));
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TrustFile { internal int Size; internal string Path; internal IntPtr File, KnownSubject; }
        [StructLayout(LayoutKind.Sequential)]
        private struct TrustData
        {
            internal int Size;
            internal IntPtr PolicyData, SipData;
            internal int NoUI, Revocation, FileChoice;
            internal IntPtr File;
            internal int StateAction;
            internal IntPtr State, Url;
            internal int Flags, Context;
            internal IntPtr Signature;
        }
        [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
        private class ApplicationActivationManager { }
        [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IApplicationActivationManager
        {
            [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appId,
                [MarshalAs(UnmanagedType.LPWStr)] string arguments, uint options, out uint processId);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Placement
        {
            internal int Length, Flags, Show, MinX, MinY, MaxX, MaxY;
            internal Rect Normal;
        }
        private delegate bool Callback(IntPtr hwnd, IntPtr state);
        [DllImport("user32.dll")] private static extern bool EnumWindows(Callback callback, IntPtr state);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect bounds);
        [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr process, out long start, out long exit, out long kernel, out long user);
        [DllImport("kernel32.dll")] private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileIdentity info);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetPackageFamilyName(IntPtr process, ref int size, StringBuilder family);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetPackageFullName(IntPtr process, ref int size, StringBuilder fullName);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetPackagePathByFullName(string fullName, ref int size, StringBuilder path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetApplicationUserModelId(IntPtr process, ref int size, StringBuilder id);
        [DllImport("wintrust.dll", ExactSpelling = true)]
        private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);
    }
}
