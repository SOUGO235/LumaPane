using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Installer = LumaPane.NativePlugins.Installation;

namespace LumaPane.Tests
{
    internal static class NativePluginsTests
    {
        private const string Exe = @"bin\LumaPane.exe";
        private const string AgSkill = @"skills\lumapane\SKILL.md";
        private const string Receipt = ".lumapane-native.v1.json";
        private static readonly string[] Claude = {
            @".claude-plugin\plugin.json", @"hooks\hooks.json", @"hooks\register.js", Exe, Receipt
        };
        private static readonly string[] Ag = { "plugin.json", "mcp_config.json", Exe, AgSkill, Receipt };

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
                UpgradeAg020(new Fixture(Path.Combine(root, "f")));
                DeepSeek(new Fixture(Path.Combine(root, "dsh")));
                NestedSkills(new Fixture(Path.Combine(root, "g")));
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

        private static void DeepSeek(Fixture f)
        {
            const string app = "deepseek";
            string target = Path.Combine(f.Home, @".lumapane\deepseek\lumapane");
            string profile = Path.Combine(f.Home, @".dsh\profiles\desktop");
            string manifest = Path.Combine(profile, "package.json");
            Check(f.Setup.State(app) == "missing" && DeepSeekPlugin.Registration(profile, target) == "unavailable",
                "DSH missing");
            f.Setup.Install(app);
            Check(f.Setup.State(app) == "installed" && !Directory.Exists(profile), "DSH managed files only");
            foreach (string name in new[] { "package.json", "index.js", "client.js", "cordis.patch.yml" })
                Check(File.Exists(Path.Combine(target, name)), "DSH inventory");
            var json = new JavaScriptSerializer();
            var pkg = (Dictionary<string, object>)json.DeserializeObject(File.ReadAllText(Path.Combine(target,"package.json")));
            Check((string)pkg["name"] == DeepSeekPlugin.Package && (string)pkg["version"] == "0.2.5" &&
                !pkg.ContainsKey("scripts"), "DSH local package");
            Action<string,bool> profileData = (spec, enabled) => {
                var deps = new Dictionary<string, string>();
                if (spec != null) deps[DeepSeekPlugin.Package] = spec;
                Write(manifest, json.Serialize(new { name = "dsh-profile-desktop", @private = true, dependencies = deps,
                    dsh = new { profile = new { bundles = enabled ? new[] { DeepSeekPlugin.Package } : new string[0] } } }));
            };
            profileData(null, false);
            Check(DeepSeekPlugin.Registration(profile, target) == "missing", "DSH unregistered bundle");
            profileData("link:" + target.Replace('\\','/'), true);
            Check(DeepSeekPlugin.Registration(profile, target) == "installed", "DSH registered link");
            profileData("link:../../../.lumapane/deepseek/lumapane", false);
            Check(DeepSeekPlugin.Registration(profile, target) == "disabled", "DSH disabled link");
            profileData("link:../other", true);
            Check(DeepSeekPlugin.Registration(profile, target) == "conflict", "DSH foreign link");
            profileData("1.0.0", true);
            Check(DeepSeekPlugin.Registration(profile, target) == "conflict", "DSH registry package");
            Write(f.Source, "fixture 2");
            Check(f.Setup.State(app) == "outdated", "DSH version");
            f.Setup.Install(app);
            string js = Path.Combine(target, "client.js");
            byte[] original = File.ReadAllBytes(js);
            Write(js, "edited");
            Conflict(f.Setup, app);
            File.WriteAllBytes(js, original);
            f.Setup.Remove(app);
            Check(!Directory.Exists(target) && File.Exists(manifest), "DSH removal scope");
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
                Resource(Path.Combine(f.AgPath, AgSkill), "LumaPane.antigravity.skills.lumapane.SKILL.md");
                var manifest = new JavaScriptSerializer().DeserializeObject(
                    File.ReadAllText(Path.Combine(f.AgPath, "plugin.json"))) as Dictionary<string, object>;
                Check((string)manifest["name"] == "lumapane" && (string)manifest["version"] == "0.2.5" &&
                    ((object[])manifest["suggestedPrompts"]).Contains("/lumapane"), "picker entry prompt and version");
                string skill = File.ReadAllText(Path.Combine(f.AgPath, AgSkill)).Replace("\r\n", "\n");
                Check(skill.StartsWith("---\nname: lumapane\ndescription: ", StringComparison.Ordinal) &&
                    skill.Contains("\ndisable-slash-command: false\n---\n") && skill.Contains("open_lumapane") &&
                    skill.Contains("mcp_lumapane_picker_open_lumapane") && skill.Contains("{}") && !skill.Contains("lumapane_view"),
                    "visible picker skill must open only the public tool");
                Check(!File.Exists(Path.Combine(f.ClaudePath, "SKILL.md")), "unexpected legacy skill");
                foreach (string folder in new[] { f.ClaudePath, f.AgPath })
                {
                    Check(File.ReadAllText(Path.Combine(folder, Exe)) == "fixture 1", "binary copy");
                    Check(Directory.GetFileSystemEntries(Path.Combine(folder, "bin")).Length == 1,
                        "unexpected command in plugin bin");
                    string receipt = File.ReadAllText(Path.Combine(folder, Receipt));
                    Check(receipt.Contains("lumapane-native-v1") && !receipt.Contains("新 用户"), "receipt contents");
                }
                CheckPicker(f);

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

        private static string Digest(byte[] data)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        private static void CheckPicker(Fixture f)
        {
            var doc = new JavaScriptSerializer().DeserializeObject(
                File.ReadAllText(Path.Combine(f.AgPath, "mcp_config.json"))) as Dictionary<string, object>;
            var servers = (Dictionary<string, object>)doc["mcpServers"];
            var picker = (Dictionary<string, object>)servers["picker"];
            var tools = (Dictionary<string, object>)picker["tools"];
            var open = (Dictionary<string, object>)tools["open_lumapane"];
            Check(doc.Count == 1 && servers.Count == 1 && picker.Count == 3 &&
                (string)picker["command"] == Path.Combine(f.AgPath, Exe) &&
                ((object[])picker["args"]).SequenceEqual(new object[] { "--mcp", "antigravity" }) &&
                tools.Count == 1 && open.Count == 1 && (bool)open["eager"],
                "only the public opener is eager in the picker configuration");
        }

        // Reproduce the released three-asset v1 receipt independently of the new installer.
        private static void OldReceipt(Fixture f)
        {
            string[] priorAssets = { "plugin.json", "mcp_config.json", Exe };
            var record = new {
                format = "lumapane-native-v1", app = "antigravity",
                location = Digest(Encoding.UTF8.GetBytes(f.AgPath.ToUpperInvariant())),
                files = priorAssets.Select(name => new {
                    path = name, sha256 = Digest(File.ReadAllBytes(Path.Combine(f.AgPath, name)))
                }).ToArray()
            };
            Write(Path.Combine(f.AgPath, Receipt), new JavaScriptSerializer().Serialize(record));
        }

        private static void UpgradeAg020(Fixture f)
        {
            const string app = "antigravity";
            string sibling = Write(Path.Combine(f.Home, @".gemini\config\plugins\other\plugin.json"), "other");
            string old = String.Join("\n", new[] {
                "{",
                @"  ""$schema"": ""https://antigravity.google/schemas/v1/plugin.json"",",
                @"  ""name"": ""lumapane"",",
                @"  ""displayName"": ""LumaPane"",",
                @"  ""version"": ""0.2.0"",",
                @"  ""description"": ""在插件面板浏览本机 Wallpaper Engine 壁纸，为 Antigravity 设置动态背景、调整壁纸不透明度或恢复默认。仅适用于 Windows。"",",
                @"  ""author"": { ""name"": ""LumaPane"" },",
                @"  ""keywords"": [""wallpaper-engine"", ""wallpaper"", ""windows"", ""appearance""],",
                @"  ""suggestedPrompts"": [""打开 LumaPane 壁纸选择器""]",
                "}", ""
            });
            string binary = Write(Path.Combine(f.AgPath, Exe), "old fixture");
            string picker = new JavaScriptSerializer().Serialize(new { mcpServers = new { picker = new {
                command = binary, args = new[] { "--mcp", "antigravity" }
            } } });
            string config = Write(Path.Combine(f.AgPath, "mcp_config.json"), picker);
            string manifest = Write(Path.Combine(f.AgPath, "plugin.json"), old);
            string receipt = Path.Combine(f.AgPath, Receipt);
            OldReceipt(f);
            Check(f.Setup.State(app) == "outdated", "0.2.0 must be eligible for upgrade");
            var previous = Directory.GetFiles(f.AgPath, "*", SearchOption.AllDirectories)
                .ToDictionary(path => path, File.ReadAllBytes);
            File.AppendAllText(binary, "changed");
            Conflict(f.Setup, app);
            File.WriteAllBytes(binary, previous[binary]);
            Write(manifest, old.Replace("0.2.0", "0.9.0"));
            OldReceipt(f);
            Conflict(f.Setup, app);
            Write(manifest, old);
            Write(config, picker.Replace("antigravity", "other"));
            OldReceipt(f);
            Conflict(f.Setup, app);
            Write(config, picker);
            File.WriteAllBytes(receipt, previous[receipt]);
            string skills = Path.Combine(f.AgPath, "skills");
            Directory.CreateDirectory(skills);
            Conflict(f.Setup, app);
            Directory.Delete(skills, false);
            using (File.Open(binary, FileMode.Open, FileAccess.Read, FileShare.Read))
                Refused(() => f.Setup.Install(app));
#if LUMAPANE_TESTS
            f.Setup.FailPromotion = true;
            try { Refused(() => f.Setup.Install(app)); }
            finally { f.Setup.FailPromotion = false; }
#endif
            Check(f.Setup.State(app) == "outdated" && !Directory.Exists(skills) &&
                previous.All(pair => File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)),
                "rollback must return the complete original installation");
            f.Setup.Install(app);
            Check(f.Setup.State(app) == "installed" && File.ReadAllText(binary) == "fixture 1" &&
                File.ReadAllText(config) != picker && !File.ReadAllBytes(receipt).SequenceEqual(previous[receipt]),
                "0.2.0 upgrade failed to publish the new inventory");
            CheckPicker(f);
            Resource(Path.Combine(f.AgPath, AgSkill), "LumaPane.antigravity.skills.lumapane.SKILL.md");
            f.Setup.Remove(app);
            Write(binary, "old fixture");
            Write(config, picker);
            Write(manifest, old.Replace("\n", "\r\n"));
            OldReceipt(f);
            Check(f.Setup.State(app) == "outdated", "recognized 0.2.0 CRLF inventory");
            f.Setup.Remove(app);
            Check(!Directory.Exists(f.AgPath) && File.ReadAllText(sibling) == "other", "legacy removal scope");
        }

        private static void NestedSkills(Fixture f)
        {
            f.Setup.Install("antigravity");
            string skill = Path.Combine(f.AgPath, AgSkill);
            string folder = Path.GetDirectoryName(skill);
            string skills = Path.GetDirectoryName(folder);
            foreach (string extra in new[] { Path.Combine(skills, "extra"), Path.Combine(folder, "private.md") })
            {
                Write(extra, "mine");
                Conflict(f.Setup, "antigravity");
                Check(File.ReadAllText(extra) == "mine", "unmanaged skill asset overwritten");
                File.Delete(extra);
            }
            string moved = Path.Combine(folder, "other.md");
            File.Move(skill, moved);
            Conflict(f.Setup, "antigravity");
            File.Move(moved, skill);
            string outside = Path.Combine(f.Home, "saved-skills");
            Directory.Move(skills, outside);
            Conflict(f.Setup, "antigravity"); // A damaged new tree cannot pass as an old installation.
            if (CreateSymbolicLink(skills, outside, 3))
            {
                try { Conflict(f.Setup, "antigravity"); }
                finally { Directory.Delete(skills, false); }
            }
            Directory.Move(outside, skills);
            Check(f.Setup.State("antigravity") == "installed", "nested files not preserved");
            f.Setup.Remove("antigravity");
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
