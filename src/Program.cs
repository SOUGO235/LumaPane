using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;

namespace LumaPane
{
    internal static class Program
    {
        private const string Channel = "LumaPane.Companion.Win32.v1";
        private static readonly int Request = RegisterWindowMessage(Channel + ".Command");
        private static readonly Mutex Single = new Mutex(false, @"Local\" + Channel);
        private static HwndSource receiver;
        private static Shell shell;
        private static bool closing;
        // This link is fixed. File paths, user prompts and bridge requests
        // cannot select an application, a command or a different plugin.
        internal const string CodexPanelLink = "codex://plugins/" + CodexPlugin.Id + "/app/open_lumapane";
        internal static bool OpenCodexPanel()
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(CodexPanelLink) { UseShellExecute = true })) { }
                return true;
            }
            catch (System.ComponentModel.Win32Exception) { return false; }
            catch (InvalidOperationException) { return false; }
        }
        internal static bool HasReceiver
        {
            get { return FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, Channel) != IntPtr.Zero; }
        }

        [STAThread] public static int Main(string[] args)
        {
            // Plugin transports must stay independent of the UI instance lock.
            if (args.Length == 2 && args[0] == "--native" && PluginApi.Host(args[1]))
                return PluginApi.Run(args[1]);
            if (args.Length == 2 && args[0] == "--mcp" && (args[1] == "codex" || args[1] == "antigravity" || args[1] == "deepseek"))
                return McpServer.Run(args[1]);
            if (args.Length == 1 && args[0] == "--open-codex-panel")
                return OpenCodexPanel() ? 0 : 5;
            bool resident = args.Length == 1 && args[0] == "--resident";
            int code = resident ? 0 : Commands.Parse(args);
            if (code < 0) return 2;
            bool first;
            try { first = Single.WaitOne(0); }
            catch (AbandonedMutexException) { first = true; }
            if (!first)
            {
                if (resident) return 0;
                for (int attempt = 0; attempt < 60; attempt++)
                {
                    IntPtr target = FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, Channel);
                    if (target != IntPtr.Zero)
                    {
                        int pid;
                        GetWindowThreadProcessId(target, out pid);
                        if (code == 100 || (code >= 130 && code < 130 + Preferences.Apps.Length)) AllowSetForegroundWindow(pid);
                        return PostMessage(target, Request, new IntPtr(code), IntPtr.Zero) ? 0 : 4;
                    }
                    Thread.Sleep(50);
                }
                return 3;
            }
            try
            {
                if (code == 150) return 0;
                string warning;
                var options = Preferences.Load(Preferences.FileName, out warning);
                if (!resident) Commands.Change(options, code);
                if (code == 110 || code >= 140)
                {
                    options.Save(Preferences.FileName);
                    EngineWindow.Recover(Library.Scan(options.EnginePath, null).Engine);
                    return 0;
                }
                var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                application.DispatcherUnhandledException += (s, e) =>
                {
                    e.Handled = true;
                    if (closing) return;
                    closing = true;
                    if (shell != null) shell.Dispose();
                    MessageBox.Show("程序已停止，壁纸图层已释放。\n" + e.Exception.Message, "LumaPane",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    application.Shutdown(1);
                };
                var parms = new HwndSourceParameters(Channel) {
                    ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 0, Height = 0
                };
                using (receiver = new HwndSource(parms))
                {
                    receiver.AddHook(Receive);
                    using (shell = new Shell(options, false, resident || code == 120))
                    {
                        if (shell.Window != null) application.MainWindow = shell.Window;
                        shell.Start(warning, resident || code == 120);
                        return application.Run();
                    }
                }
            }
            catch (Exception ex)
            {
                if (code == 100 || (code >= 130 && code < 130 + Preferences.Apps.Length))
                    MessageBox.Show("无法启动 LumaPane。\n" + ex.GetBaseException().Message, "LumaPane",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
            finally { Single.ReleaseMutex(); }
        }

        internal static Window WindowFromResource()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LumaPane.Window.xaml"))
            {
                var window = (Window)XamlReader.Load(stream);
                window.FontFamily = new System.Windows.Media.FontFamily(new Uri("pack://application:,,,/"),
                    "./assets/fonts/#Google Sans, Noto Sans SC, Microsoft YaHei UI, Segoe UI");
                SuspendHiddenLayout(window);
                return window;
            }
        }

        // Collapsing a WPF parent does not stop its descendants from
        // scheduling their own Measure passes. Detach the existing tree
        // while hidden. The window's name scope still resolves the controls,
        // and reattaching the same instances presents the latest values.
        internal static void SuspendHiddenLayout(Window window)
        {
            var root = (UIElement)window.Content;
            Action update = () =>
            {
                if (window.IsVisible && window.WindowState != WindowState.Minimized)
                {
                    if (window.Content == null) window.Content = root;
                }
                else if (ReferenceEquals(window.Content, root)) window.Content = null;
            };
            window.IsVisibleChanged += (s, e) => update();
            window.StateChanged += (s, e) => update();
        }

        private static IntPtr Receive(IntPtr hwnd, int m, IntPtr w, IntPtr l, ref bool handled)
        {
            if (m == Request && Request != 0 && w.ToInt64() >= 100 && w.ToInt64() <= 150)
            {
                int code = (int)w.ToInt64();
                if (Commands.Valid(code))
                {
                    handled = true;
                    Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => {
                        if (shell != null && !closing) shell.Command(code);
                    }));
                }
            }
            return IntPtr.Zero;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int id);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int id);
    }
}
