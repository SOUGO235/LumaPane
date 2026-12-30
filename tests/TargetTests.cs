using System;

namespace LumaPane.Tests
{
    public static class TargetTests
    {
        private const string Electron = "Chrome_WidgetWin_1";
        private const string Terminal = "CASCADIA_HOSTING_WINDOW_CLASS";
        private const string ConsoleHost = "ConsoleWindowClass";

        private static void Check(bool result, string label)
        {
            if (!result) throw new InvalidOperationException("Targets: " + label);
        }

        private static void Match(string expected, string expectedHost, string cls, string file,
                                  string family, string product, string company)
        {
            string host;
            string actual = Targets.Identify(cls, file, family, product, company, out host);
            Check(expected == actual && expectedHost == host,
                  "classification for " + file + " / " + cls + " / " + (family ?? "unpackaged"));
        }

        public static void Run()
        {
            // Process names alone can confuse the CLI, desktop client and other apps.
            const string codex = "OpenAI.Codex_2p2nqsd0c76g0";
            const string claude = "Claude_pzs8sxrjxfjjc";
            Match("codex", "Codex", Electron, "ChatGPT.exe", codex, null, null);
            Match("codex", "Codex", Electron, "Codex.exe", codex, null, null);
            Match("codex", "Codex", Electron, "codex.EXE", null, "Codex", "OpenAI OpCo, LLC");
            Match(null, null, Electron, "ChatGPT.exe", "OpenAI.ChatGPT_2p2nqsd0c76g0", "Codex", "OpenAI");
            Match(null, null, Electron, "ChatGPT.exe", null, "ChatGPT", "OpenAI");
            Match(null, null, Electron, "Codex.exe", null, null, null);
            Match(null, null, "Chrome_WidgetWin_0", "ChatGPT.exe", codex, null, null);
            Match(null, null, Electron, "codex-helper.exe", codex, null, null);
            Match("claude", "Claude", Electron, "Claude.exe", claude, null, null);
            Match("claude", "Claude", Electron, "claude.exe", null, "Claude", "Anthropic");
            Match(null, null, Electron, "Claude.exe", null, "Claude Code", "Anthropic PBC");
            Match(null, null, Electron, "Claude.exe", codex, "Claude", "Anthropic");
            Match("antigravity", "Antigravity", Electron, "Antigravity.exe", null, "Antigravity", "Google");
            Match("antigravity", "Antigravity", Electron, "antigravity.exe", null, "Antigravity IDE", "Google LLC");
            Match(null, null, Electron, "Antigravity.exe", null, "Antigravity", "Unrelated Company");
            Match(null, null, "#32770", "Antigravity.exe", null, "Antigravity", "Google");
            Match(null, null, Electron, "agy.exe", null, "Antigravity", "Google");
            const string publisher = "Hangzhou DeepSeek Artificial Intelligence Co., Ltd.";
            Match("deepseek", "DeepSeek Harness", Electron, "DeepSeek Harness.exe", null, "DeepSeek Harness", publisher);
            Match(null, null, Electron, "DeepSeek Harness.exe", null, "DeepSeek Harness", "Wrong Publisher");
            Match(null, null, Electron, "DeepSeek Harness.exe", "foreign", "DeepSeek Harness", publisher);
            Match(null, null, Electron, "DeepSeek.exe", null, "DeepSeek Harness", publisher);
            Match(null, null, Electron, "DeepSeek Harness.exe", null, "DeepSeek", publisher);
            Match(null, null, "#32770", "DeepSeek Harness.exe", null, "DeepSeek Harness", publisher);
            Match("terminal", "Windows Terminal", Terminal, "WindowsTerminal.exe", null, null, null);
            Match("terminal", "Windows Console", ConsoleHost, "conhost.exe", null, null, null);
            Match("terminal", "Windows Console", ConsoleHost, "OpenConsole.exe", null, null, null);
            Match(null, null, Electron, "WindowsTerminal.exe", null, null, null);
            Match(null, null, ConsoleHost, "claude.exe", null, "Claude Code", "Anthropic PBC");
            Match(null, null, Terminal, "claude.exe", null, "Claude Code", "Anthropic PBC");
            Match(null, null, Terminal, "codex.exe", codex, "Codex", "OpenAI");
            Match(null, null, Terminal, "agy.exe", null, "Antigravity", "Google");
            Match(null, null, Electron, "wallpaper64.exe", null, "Wallpaper Engine", "Skutta Software GmbH");
            Match(null, null, Electron, "Antigravity.exe", "ForeignPackage", "Antigravity", "Google LLC");
            Match(null, null, Electron, "ChatGPT.exe", null, "Codex", "Unrelated Company");

            Check(Targets.IsMain(Electron, 0x15070000, 0x00240100, 1200, 900), "Codex main");
            Check(Targets.IsMain(Electron, 0x15C70000, 0x00280100, 1100, 850), "layered Claude main");
            Check(Targets.IsMain(Electron, 0x34C70000, 0x00200100, 900, 700), "minimized Antigravity");
            Check(Targets.IsMain(Terminal, 0x34CF0000, 0x00200100, 800, 600), "minimized terminal");
            Check(!Targets.IsMain(Electron, 0x15070000, 0x80, 1100, 850), "tool window");
            Check(!Targets.IsMain(Electron, 0x15070000, 0x08000000, 1100, 850), "no-activate window");
            Check(!Targets.IsMain(Electron, 0x55070000, 0, 1100, 850), "child window");
            Check(!Targets.IsMain(Electron, 0x15070000, 0, 240, 150), "floating widget");
            Check(!Targets.IsMain(Electron, 0x10000000, 0, 640, 480), "frameless helper");
            Check(!Targets.IsMain(Terminal, 0x34CF0000, 0, 0, 0), "transient empty terminal");

            Check(!Targets.Alive(null) && !Targets.Alive(new TargetWindow()), "empty window");
            Check(!Targets.Alive(new TargetWindow { Handle = new IntPtr(1), Pid = 1, App = "terminal" }),
                  "reject incomplete identity");
            Check(!Targets.CanMask(null) && !Targets.CanMask(new TargetWindow()) &&
                !Targets.CanMask(new TargetWindow { App = "codex", Host = "Codex", Handle = new IntPtr(1), Pid = 1 }),
                "reject missing identity for masking");
            foreach (var name in new[] { "terminal", "codex", "claude", "antigravity", "wallpaper", "other" })
                Check(!Targets.CanMask(new TargetWindow { App = name, Pid = 1, Thread = 1, ProcessStart = 1,
                    Handle = new IntPtr(-1) }), "reject stale or fabricated target");
            const string root = @"D:\WindowsApps\Client";
            Check(Targets.PackageMatches("codex", codex, codex + "!App", root, root + @"\app\ChatGPT.exe") &&
                Targets.PackageMatches("codex", codex, codex + "!App", root, root + @"\app\Codex.exe") &&
                Targets.PackageMatches("claude", claude, claude + "!Claude", root, root + @"\app\Claude.exe"),
                "known package entrypoints");
            Check(!Targets.PackageMatches("codex", codex, codex + "!Skydive", root, root + @"\app\ChatGPT.exe") &&
                !Targets.PackageMatches("codex", codex, codex + "!App", root, root + @"\app\resources\codex.exe") &&
                !Targets.PackageMatches("codex", codex, codex + "!App", root, root + @"2\app\ChatGPT.exe") &&
                !Targets.PackageMatches("codex", claude, codex + "!App", root, root + @"\app\ChatGPT.exe") &&
                !Targets.PackageMatches("claude", claude, claude + "!SshProxy", root, root + @"\app\Claude.exe") &&
                !Targets.PackageMatches("claude", claude, claude + "!Claude", null, null) &&
                !Targets.PackageMatches("claude", claude, claude + "!Claude", @"\\remote\app", @"\\remote\app\app\Claude.exe") &&
                !Targets.PackageMatches("antigravity", codex, codex + "!App", root, root + @"\app\Antigravity.exe") &&
                !Targets.PackageMatches("terminal", codex, codex + "!App", root, root + @"\app\ChatGPT.exe"),
                "reject helper processes, foreign paths and mismatched package identities");
            Check(!Targets.TrustedPublisher(typeof(TargetTests).Assembly.Location, "antigravity"),
                "test host does not carry a valid Google signature");
            Check(!Targets.Launch("terminal") && !Targets.Launch("other.exe") &&
                  !Targets.Launch("wallpaper") && !Targets.Launch("wallpaper64.exe") &&
                  !Targets.Launch("claude --untrusted") && !Targets.Launch(null),
                  "reject unrecognized launch requests");
            Check(!Targets.TrustedPublisher(null, "wallpaper") &&
                  !Targets.TrustedPublisher("wallpaper64.exe", "wallpaper") &&
                  !Targets.TrustedPublisher(@"\\example.invalid\demo\wallpaper64.exe", "wallpaper") &&
                  !Targets.TrustedPublisher(@"C:\invalid\wallpaper64.exe:alternate.exe", "wallpaper") &&
                  !Targets.TrustedPublisher(@"C:\invalid\test.exe", "unknown"),
                  "reject invalid binary paths and unrecognized publisher roles");
        }
    }
}
