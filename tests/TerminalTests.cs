using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace LumaPane.Tests
{
    // Explicit --terminal-tests only, in a console-subsystem test executable.
    // The child owns the new tab and exits normally. No title matching,
    // terminal I/O inspection, synthesized input, settings writes or WM_CLOSE.
    internal static class TerminalTests
    {
        private const string Prefix = @"Local\LumaPane.Terminal.";
        private const int ChildPid = 0, Result = 4, ConsoleHandle = 8, ParentPid = 16;

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Terminal test: " + message);
        }

        private static bool Wait(Func<bool> condition, int timeout)
        {
            var timer = Stopwatch.StartNew();
            do
            {
                if (condition()) return true;
                PlaybackTests.Pump(60);
            } while (timer.ElapsedMilliseconds < timeout);
            return condition();
        }

        private static string ClaudeCode()
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                                      ".local", "bin", "claude.exe");
            Check(File.Exists(exe) && FileVersionInfo.GetVersionInfo(exe).ProductName == "Claude Code" &&
                  Targets.TrustedPublisher(exe, "claude"), "requires the signed native Claude Code CLI.");
            return exe;
        }

        private static bool IsTestProcess(int pid)
        {
            using (var me = Process.GetCurrentProcess())
            using (var peer = Process.GetProcessById(pid))
                return !peer.HasExited && peer.Id != me.Id && peer.SessionId == me.SessionId &&
                    String.Equals(peer.MainModule.FileName, me.MainModule.FileName, StringComparison.OrdinalIgnoreCase);
        }

        // Only a live parent running this same test executable can arm the
        // fixed --version command. Neither a file path nor a command is passed.
        internal static int RunChild(string token)
        {
            Guid id;
            if (!Guid.TryParseExact(token, "N", out id)) return 2;
            string key = Prefix + id.ToString("N");
            try
            {
                using (var memory = MemoryMappedFile.OpenExisting(key))
                using (var info = memory.CreateViewAccessor())
                using (var run = EventWaitHandle.OpenExisting(key + ".run"))
                using (var done = EventWaitHandle.OpenExisting(key + ".done"))
                {
                    try
                    {
                        Check(IsTestProcess(info.ReadInt32(ParentPid)), "invalid parent");
                        IntPtr console = GetConsoleWindow();
                        Check(ClassOf(console) == "PseudoConsoleWindow", "no Windows Terminal pseudoconsole");
                        info.Write(ConsoleHandle, console.ToInt64());
                        using (var me = Process.GetCurrentProcess()) info.Write(ChildPid, me.Id);
                        if (WaitHandle.WaitAny(new WaitHandle[] { done, run }, 30000) != 1) return 0;
                        Check(IsTestProcess(info.ReadInt32(ParentPid)), "test parent exited");
                        var command = new ProcessStartInfo(ClaudeCode(), "--version")
                        {
                            UseShellExecute = false, WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
                        };
                        using (var cli = Process.Start(command))
                            Check(cli != null && cli.WaitForExit(12000) && cli.ExitCode == 0, "CLI version check");
                        info.Write(Result, 1);
                        done.WaitOne(15000);
                    }
                    catch (Exception) { info.Write(Result, -1); }
                }
                return 0; // Report failures in the parent. Let Terminal close the test tab.
            }
            catch (FileNotFoundException) { return 2; }
            catch (WaitHandleCannotBeOpenedException) { return 2; }
        }

        internal static void Run()
        {
            string version = FileVersionInfo.GetVersionInfo(ClaudeCode()).ProductVersion;
            string wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                     "Microsoft", "WindowsApps", "wt.exe");
            Check(File.Exists(wt) && (File.GetAttributes(wt) & FileAttributes.ReparsePoint) != 0,
                  "requires the Windows Terminal app execution alias.");
            var library = Library.Scan(null, null);
            Check(EngineWindow.Running(library.Engine) > 0, "start Wallpaper Engine first.");
            string project = Path.Combine(Path.GetDirectoryName(library.Engine), "projects", "defaultprojects",
                                          "neon_sunset", "project.json");
            var scene = library.Items.Find(w => w.Source == "default" && w.Kind == "scene" && w.CanPlay &&
                String.Equals(w.Project, project, StringComparison.OrdinalIgnoreCase));
            Check(scene != null, "missing built-in Neon Sunset scene.");

            var existing = Targets.List().Where(w => w.App == "terminal").ToList();
            string token = Guid.NewGuid().ToString("N"), key = Prefix + token;
            using (var me = Process.GetCurrentProcess())
            using (var memory = MemoryMappedFile.CreateNew(key, 32))
            using (var info = memory.CreateViewAccessor())
            using (var run = new EventWaitHandle(false, EventResetMode.ManualReset, key + ".run"))
            using (var done = new EventWaitHandle(false, EventResetMode.ManualReset, key + ".done"))
            {
                info.Write(ParentPid, me.Id);
                string host = me.MainModule.FileName;
                Check(host.IndexOfAny(new[] { ';', '"', '\r', '\n' }) < 0, "unsafe test executable path");
                var start = new ProcessStartInfo(wt,
                    "-w new --size 72,14 new-tab --title LumaPane --suppressApplicationTitle \"" +
                    host + "\" --terminal-test-child " + token) { UseShellExecute = false };
                TargetWindow target = null;
                try
                {
                    using (var launcher = Process.Start(start)) Check(launcher != null, "cannot launch Terminal");
                    Check(Wait(() => info.ReadInt32(ChildPid) > 0 || info.ReadInt32(Result) < 0, 10000)
                        && info.ReadInt32(Result) == 0, "child handshake failed");
                    int child = info.ReadInt32(ChildPid);
                    Check(IsTestProcess(child), "unexpected child process");
                    IntPtr console = new IntPtr(info.ReadInt64(ConsoleHandle));
                    // wt.exe can delegate to an existing WindowsTerminal.exe.
                    // A new PID or the foreground window alone cannot identify this tab.
                    Check(Wait(delegate
                    {
                        IntPtr owner = GetWindow(console, 4); // GW_OWNER
                        if (owner == IntPtr.Zero || GetAncestor(console, 3) != owner ||
                            existing.Any(w => w.Handle == owner)) return false;
                        target = Targets.List().Find(w => w.App == "terminal" && w.Host == "Windows Terminal" &&
                            w.Handle == owner && Targets.Alive(w));
                        return target != null;
                    }, 6000), "cannot establish the new Terminal window's identity");
                    Check(IsTestProcess(child) && ClassOf(console) == "PseudoConsoleWindow" &&
                          GetWindow(console, 4) == target.Handle, "pseudoconsole detached");
                    Exercise(library, scene, target, console, me.Id, delegate
                    {
                        run.Set();
                        Check(Wait(() => info.ReadInt32(Result) != 0, 15000) && info.ReadInt32(Result) == 1,
                            "signed claude.exe --version did not succeed");
                    });
                }
                finally { done.Set(); }
                Check(Wait(() => !Targets.Alive(target), 5000),
                    "Terminal kept the test window open. Check its closeOnExit setting.");
                Console.WriteLine("  Claude Code {0} --version, dedicated Terminal binding and cleanup OK.", version);
                Console.WriteLine("  Pre-existing terminal windows excluded: {0}.", existing.Count);
            }
        }

        private static void Exercise(Library library, Wallpaper item, TargetWindow target,
                                     IntPtr console, int pid, Action runVersion)
        {
            var settings = new Preferences { Resolution = 1280 };
            var manager = new BackdropManager(settings);
            int style = GetWindowLong(target.Handle, -20);
            using (manager)
            {
                manager.Catalog(library);
                manager.Apply("terminal", item, false);
                Check(manager.Count["terminal"] == 0 && !manager.Busy && manager.VisibleCount == 0,
                    "unbound terminals must stay untouched");
                manager.BindTerminal(target);
                Check(Wait(delegate
                {
                    manager.Reconcile();
                    return !manager.Busy;
                }, 10000), "renderer startup timeout");
                PlaybackTests.Pump(450);
                manager.Sync();
                Check(manager.RendererCount == 1 && manager.VisibleCount == 1 &&
                      manager.Count["terminal"] == 1 && manager.Terminal.Handle == target.Handle,
                      "expected only the test window to be bound: " + manager.State["terminal"]);

                IntPtr popup = GetWindow(target.Handle, 3); // GW_HWNDPREV
                int owner;
                GetWindowThreadProcessId(popup, out owner);
                Check(owner == pid && IsWindowVisible(popup) && (GetWindowLong(popup, -20) & 0x080800A8) == 0x080800A0,
                    "expected our non-topmost, click-through, non-activating overlay");
                Check(manager.Windows.Where(w => w.App == "terminal" && w.Handle != target.Handle)
                    .All(w => GetWindow(w.Handle, 3) != popup), "another terminal received the overlay");
                Check(GetWindow(console, 4) == target.Handle && Targets.Alive(target), "owner changed");
                runVersion();
                manager.Sync();
                Check(manager.VisibleCount == 1 && GetWindow(target.Handle, 3) == popup &&
                    GetWindow(console, 4) == target.Handle, "binding did not survive CLI completion");
                manager.BindTerminal(null);
                Check(manager.Terminal == null && manager.Count["terminal"] == 0 && manager.VisibleCount == 0 &&
                    manager.RendererCount == 0 && !IsWindow(popup), "unbind left a live overlay");
                Commands.Change(settings, Commands.Parse(new[] { "--clear", "terminal" }));
                manager.Reconcile();
                Check(!settings.Profiles["terminal"].Enabled && manager.Selected("terminal") == null &&
                    GetWindowLong(target.Handle, -20) == style, "clear or terminal style restoration");
            }
            Check(String.IsNullOrEmpty(manager.Warning), "renderer cleanup: " + manager.Warning);
        }

        private static string ClassOf(IntPtr handle)
        {
            var name = new StringBuilder(80);
            GetClassName(handle, name, name.Capacity);
            return name.ToString();
        }

        [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int key);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int capacity);
    }
}
