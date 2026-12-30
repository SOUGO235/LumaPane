using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using Installer = LumaPane.NativePlugins.Installation;

namespace LumaPane.Tests
{
    internal static class NativePluginsTests
    {
        private const string Exe = @"bin\LumaPane.exe";
        private const string Receipt = ".lumapane-native.v1.json";
        private static readonly string[] Claude = {
            @".claude-plugin\plugin.json", @"hooks\hooks.json", @"hooks\register.js", Exe, Receipt
        };
        private static readonly string[] Ag = { "plugin.json", "mcp_config.json", Exe, Receipt };

        private static void Check(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException("Native plugins: " + reason);
        }

        private static void Refused(Action action)
        {
            try { action(); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException("Plugin mutation should have been refused.");
        }

        private static string Write(string path, string data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, data, new UTF8Encoding(false));
            return path;
        }

        // No test calls the wrappers that use the live user's directories.
        private sealed class Fixture
        {
            internal readonly string Home, Source, ClaudePath, AgPath;
            internal readonly Installer Setup;
            internal Fixture(string dir)
            {
                Home = Path.Combine(dir, "新 用户 [1]");
                Source = Write(Path.Combine(dir, @"portable\LumaPane.exe"), "fixture 1");
                ClaudePath = Path.Combine(Home, @".claude\skills\lumapane");
                AgPath = Path.Combine(Home, @".gemini\config\plugins\lumapane");
                Setup = new Installer(Home, Source);
            }
        }

        internal static void Run()
        {
            string parent = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
            string name = "lp-native-" + Guid.NewGuid().ToString("N").Substring(0, 20);
            string root = Path.GetFullPath(Path.Combine(parent + "\\", name));
            if (Directory.Exists(root)) throw new IOException("Unexpected fixture directory.");
            Directory.CreateDirectory(root);
            try
            {
                Lifecycle(new Fixture(Path.Combine(root, "a")));
                Conflicts(new Fixture(Path.Combine(root, "b")));
                Locks(new Fixture(Path.Combine(root, "c")));
                Override(new Fixture(Path.Combine(root, "d")));
                Links(new Fixture(Path.Combine(root, "e")));
                Check(!Directory.EnumerateDirectories(root, ".lp-*", SearchOption.AllDirectories).Any(),
                      "transaction directories left behind");
            }
            finally
            {
                if (Directory.Exists(root) && Path.GetDirectoryName(root).TrimEnd('\\') == parent &&
                    Path.GetFileName(root) == name && (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0)
                    Directory.Delete(root, true);
            }
        }

        private static void Resource(string path, string name)
        {
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var copy = new MemoryStream())
            {
                Check(input != null, "missing embedded asset " + name);
                input.CopyTo(copy);
                Check(copy.ToArray().SequenceEqual(File.ReadAllBytes(path)), "asset mismatch " + name);
            }
        }

        private static void Lifecycle(Fixture f)
        {
            foreach (string app in new[] { "claude", "antigravity" })
            {
                Check(f.Setup.State(app) == "missing", "new user status");
                f.Setup.Remove(app);
            }
            Check(!Directory.Exists(f.Home), "status or no-op wrote files");
            string other = Write(Path.Combine(f.Home, @".claude\skills\private\SKILL.md"), "my skill");
            string config = Write(Path.Combine(f.Home, @".gemini\config\settings.json"), "personal");
            string sibling = Write(Path.Combine(f.Home, @".gemini\config\skills\lumapane\SKILL.md"), "legacy");
            using (File.Open(other, FileMode.Open, FileAccess.Read, FileShare.None))
            using (File.Open(config, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                f.Setup.Install("claude");
                f.Setup.Install("antigravity");
                foreach (string app in new[] { "claude", "antigravity" })
                    Check(f.Setup.State(app) == "installed", "install " + app);
                foreach (string file in Claude.Take(3))
                    Resource(Path.Combine(f.ClaudePath, file), "LumaPane.claude." + file.Replace('\\', '.'));
                Resource(Path.Combine(f.AgPath, "plugin.json"), "LumaPane.antigravity.plugin.json");
                Check(!File.Exists(Path.Combine(f.ClaudePath, "SKILL.md")), "unexpected legacy skill");
                foreach (string folder in new[] { f.ClaudePath, f.AgPath })
                {
                    Check(File.ReadAllText(Path.Combine(folder, Exe)) == "fixture 1", "binary copy");
                    Check(Directory.GetFileSystemEntries(Path.Combine(folder, "bin")).Length == 1,
                        "unexpected command in plugin bin");
                    string receipt = File.ReadAllText(Path.Combine(folder, Receipt));
                    Check(receipt.Contains("lumapane-native-v1") && !receipt.Contains("新 用户"), "receipt contents");
                }
                var doc = new JavaScriptSerializer().DeserializeObject(
                    File.ReadAllText(Path.Combine(f.AgPath, "mcp_config.json"))) as Dictionary<string, object>;
                var servers = (Dictionary<string, object>)doc["mcpServers"];
                var picker = (Dictionary<string, object>)servers["picker"];
                Check(doc.Count == 1 && servers.Count == 1 && picker.Count == 2 &&
                    (string)picker["command"] == Path.Combine(f.AgPath, Exe) &&
                    ((object[])picker["args"]).SequenceEqual(new object[] { "--mcp", "antigravity" }),
                    "unexpected MCP configuration");

                Write(f.Source, "fixture 2");
                Check(f.Setup.State("claude") == "outdated" && f.Setup.State("antigravity") == "outdated",
                      "update discovery");
                f.Setup.Install("claude");
                Check(f.Setup.State("claude") == "installed" && f.Setup.State("antigravity") == "outdated" &&
                      File.ReadAllText(Path.Combine(f.AgPath, Exe)) == "fixture 1", "update leaked to another host");
                f.Setup.Install("antigravity");
                var running = new Installer(f.Home, Path.Combine(f.AgPath, Exe));
                running.Install("antigravity"); // Already installed, no writes required.
                Refused(() => running.Remove("antigravity"));
                f.Setup.Remove("claude");
                Check(!Directory.Exists(f.ClaudePath) && f.Setup.State("antigravity") == "installed",
                      "uninstall affected unrelated plugin");
                f.Setup.Remove("antigravity");
                Check(!Directory.Exists(f.AgPath) && File.ReadAllText(f.Source) == "fixture 2", "cleanup");
            }
            Check(File.ReadAllText(other) == "my skill" && File.ReadAllText(config) == "personal" &&
                  File.ReadAllText(sibling) == "legacy", "unrelated data changed");
        }

        private static void Conflict(Installer setup, string app)
        {
            Check(setup.State(app) == "conflict", "failed to report conflict");
            Refused(() => setup.Install(app));
            Refused(() => setup.Remove(app));
        }

        private static void Conflicts(Fixture f)
        {
            string personal = Write(Path.Combine(f.ClaudePath, "SKILL.md"), "existing skill");
            Conflict(f.Setup, "claude");
            Check(File.ReadAllText(personal) == "existing skill", "claimed an existing skill");
            File.Delete(personal);
            Conflict(f.Setup, "claude"); // An empty, unowned folder is also not ours.
            Directory.Delete(f.ClaudePath, false);
            foreach (var app in new[] { "claude", "antigravity" })
            {
                var folder = app == "claude" ? f.ClaudePath : f.AgPath;
                f.Setup.Install(app);
                foreach (var relative in app == "claude" ? Claude : Ag)
                {
                    string file = Path.Combine(folder, relative);
                    byte[] original = File.ReadAllBytes(file);
                    File.AppendAllText(file, "custom");
                    Conflict(f.Setup, app);
                    Check(File.ReadAllText(file).EndsWith("custom"), "modified asset changed");
                    File.WriteAllBytes(file, original);
                }
                string extra = Write(Path.Combine(folder, @"bin\notes.txt"), "private");
                Conflict(f.Setup, app);
                Check(File.ReadAllText(extra) == "private", "unknown file removed");
                File.Delete(extra);
                File.Delete(Path.Combine(folder, Receipt));
                Conflict(f.Setup, app);
            }
            foreach (var unknown in new[] { null, "codex", "terminal", @"..\claude" }) Conflict(f.Setup, unknown);
        }

        private static void Locks(Fixture f)
        {
            f.Setup.Install("antigravity");
            Write(f.Source, "new version");
            foreach (string relative in Ag)
            {
                using (File.Open(Path.Combine(f.AgPath, relative), FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Refused(() => f.Setup.Install("antigravity"));
                    Refused(() => f.Setup.Remove("antigravity"));
                    Check(f.Setup.State("antigravity") == "outdated" &&
                          File.ReadAllText(Path.Combine(f.AgPath, Exe)) == "fixture 1", "locked plugin damaged");
                }
            }
            f.Setup.Install("antigravity");
            Check(f.Setup.State("antigravity") == "installed", "upgrade after closing files");
            f.Setup.Remove("antigravity");
        }

        private static void Override(Fixture f)
        {
            string custom = Path.Combine(f.Home, "other");
            var explicitRoot = new Installer(f.Home, f.Source, custom);
            explicitRoot.Install("claude");
            string path = Path.Combine(custom, @"skills\lumapane");
            Check(File.Exists(Path.Combine(path, Exe)) && !Directory.Exists(f.ClaudePath),
                  "configured Claude home not respected");
            foreach (string file in Claude)
            {
                string to = Path.Combine(f.ClaudePath, file);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(Path.Combine(path, file), to);
            }
            Conflict(f.Setup, "claude"); // Copied receipts cannot confer ownership of another directory.
            explicitRoot.Remove("claude");
            foreach (string invalid in new[] { "..", "C:relative", @"\\server\share", custom + new string('x', 230) })
                Conflict(new Installer(f.Home, f.Source, invalid), "claude");
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool CreateHardLink(string link, string other, IntPtr security);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool CreateSymbolicLink(string link, string other, uint flags);

        private static void Links(Fixture f)
        {
            f.Setup.Install("claude");
            var other = Path.Combine(f.Home, "other");
            if (CreateHardLink(other, Path.Combine(f.ClaudePath, Exe), IntPtr.Zero))
            {
                try { Conflict(f.Setup, "claude"); }
                finally { File.Delete(other); }
            }
            f.Setup.Remove("claude");
            Directory.CreateDirectory(other);
            if (CreateSymbolicLink(f.ClaudePath, other, 3))
            {
                try
                {
                    Conflict(f.Setup, "claude");
                    Check(Directory.GetFileSystemEntries(other).Length == 0, "link followed");
                }
                finally { Directory.Delete(f.ClaudePath, false); }
            }
        }
    }
}
