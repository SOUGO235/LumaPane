using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace LumaPane.Tests
{
    // Fake CLI for offline builds. All known-folder inputs are private test roots.
    internal static class CodexPluginTests
    {
        private const string DisabledEntry = "[plugins.\"lumapane@lumapane-local\"]\nenabled = false\n";
        private const string Skill = @"skills\lumapane\SKILL.md";
        private const string Manifest = @".codex-plugin\plugin.json";

        private static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("Codex plugin: " + label);
        }

        private static void Refused(Action op, string label)
        {
            try { op(); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            throw new InvalidOperationException("Codex plugin unexpectedly allowed " + label);
        }

        private sealed class Fixture
        {
            internal readonly string Home, AppData, Source, Root, Cache, Exe, Package;
            internal string LegacyCache { get { return Path.Combine(Path.GetDirectoryName(Cache), "0.2.0"); } }
            internal readonly CodexPlugin.Installation Setup;
            internal string MarketRoot, NextFailure;
            internal int Writes;
            internal bool Disabled, DisableDuringUpdate, Registered, SkipRegistration, DropMarket, KeepConfig;
            internal bool ForeignMarketOnAdd, DisableOnAdd;
            private readonly JavaScriptSerializer json = new JavaScriptSerializer();

            internal Fixture(string dir)
            {
                Home = Path.Combine(dir, "cli");
                AppData = Path.Combine(dir, "测试 [Local]");
                Source = Path.Combine(dir, "LumaPane.exe");
                Root = Path.Combine(AppData, @"LumaPane\codex-market");
                Package = Path.Combine(Root, @"plugins\lumapane");
                Exe = Path.Combine(Root, @"bin\LumaPane.exe");
                Cache = Path.Combine(Home, @"plugins\cache", CodexPlugin.Market, "lumapane", CodexPlugin.Version);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Source, "test binary v1");
                Setup = new CodexPlugin.Installation(AppData, Home, Source, Execute);
            }

            internal static void DeleteSkill(string folder)
            {
                if (!File.Exists(Path.Combine(folder, Skill))) return;
                File.Delete(Path.Combine(folder, Skill));
                Directory.Delete(Path.Combine(folder, @"skills\lumapane"));
                Directory.Delete(Path.Combine(folder, "skills"));
            }

            private static void ClearVersion(string folder)
            {
                if (!Directory.Exists(folder)) return;
                DeleteSkill(folder);
                File.Delete(Path.Combine(folder, ".mcp.json"));
                File.Delete(Path.Combine(folder, Manifest));
                Directory.Delete(Path.Combine(folder, ".codex-plugin"));
                Directory.Delete(folder);
            }

            internal string RefreshCache()
            {
                var manifest = json.Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(Package,Manifest)));
                string version = (string)manifest["version"];
                bool legacy = version == "0.2.0";
                Check(legacy || version == CodexPlugin.Version, "unexpected cache version");
                ClearVersion(legacy ? Cache : LegacyCache);
                string dest = legacy ? LegacyCache : Cache;
                Directory.CreateDirectory(Path.Combine(dest, ".codex-plugin"));
                foreach (string name in new[] { Manifest, ".mcp.json" })
                    File.Copy(Path.Combine(Package, name), Path.Combine(dest, name), true);
                if (!legacy)
                {
                    Check((string)manifest["skills"] == "./skills/", "missing skills declaration");
                    Directory.CreateDirectory(Path.Combine(dest, @"skills\lumapane"));
                    File.Copy(Path.Combine(Package, Skill), Path.Combine(dest, Skill), true);
                }
                return version;
            }

            internal string Execute(string[] args)
            {
                Check(args.Length >= 4 && args[0] == "plugin" && args.Last() == "--json", "unexpected CLI command");
                string verb = args[1] == "marketplace" ? "marketplace " + args[2] : args[1];
                if (verb == NextFailure)
                {
                    NextFailure = null;
                    throw new IOException("Simulated CLI failure.");
                }
                if (verb == "marketplace list")
                    return json.Serialize(new { marketplaces = MarketRoot == null ? new object[0] :
                        new object[] { new { name = CodexPlugin.Market, root = MarketRoot } } });
                if (verb == "list")
                {
                    Check(args.SequenceEqual(new[] { "plugin", "list", "--marketplace", CodexPlugin.Market,
                        "--available", "--json" }) && MarketRoot == Root, "unscoped plugin query");
                    // Real CLI state is independent of stale cache contents.
                    bool installed = Registered && (Directory.Exists(Cache) || Directory.Exists(LegacyCache));
                    bool enabled = !Disabled && Registered;
                    var entry = new object[] { new { pluginId = CodexPlugin.Id, installed, enabled } };
                    if (DisableDuringUpdate) { Disabled = true; DisableDuringUpdate = false; }
                    return json.Serialize(new { installed = installed ? entry : new object[0],
                        available = installed ? new object[0] : entry });
                }
                Writes++;
                switch (verb)
                {
                    case "marketplace add":
                        Check(args.Length == 5 && args[3] == Root, "market source");
                        MarketRoot = Root;
                        return json.Serialize(new { marketplaceName = CodexPlugin.Market, installedRoot = Root });
                    case "marketplace remove":
                        Check(args[3] == CodexPlugin.Market && !Directory.Exists(Cache) && !Directory.Exists(LegacyCache),
                            "market removal order");
                        MarketRoot = null;
                        return "{}";
                    case "add":
                        Check(args.Length == 4 && args[2] == CodexPlugin.Id && MarketRoot == Root, "plugin selector");
                        Check(!Disabled, "re-enabled a disabled plugin");
                        string version = RefreshCache();
                        Registered = !SkipRegistration;
                        if (DropMarket) MarketRoot = null;
                        if (ForeignMarketOnAdd) MarketRoot = AppData;
                        if (DisableOnAdd) Disabled = true;
                        return json.Serialize(new { pluginId = CodexPlugin.Id, version });
                    case "remove":
                        Check(args[2] == CodexPlugin.Id, "plugin removal");
                        ClearVersion(Cache);
                        ClearVersion(LegacyCache);
                        // The CLI also prunes an empty parent after a user
                        // has deleted just the version directory.
                        if (Directory.Exists(Path.GetDirectoryName(Cache))) Directory.Delete(Path.GetDirectoryName(Cache));
                        Registered = false;
                        string config = Path.Combine(Home, "config.toml");
                        if (!KeepConfig && File.Exists(config) && File.ReadAllText(config) == DisabledEntry)
                            File.WriteAllText(config, "");
                        return json.Serialize(new { pluginId = CodexPlugin.Id });
                    default: throw new InvalidOperationException("Unexpected CLI verb");
                }
            }

            internal void Conflict(string label)
            {
                int n = Writes;
                Check(Setup.State() == "conflict", label);
                Refused(Setup.Install, label + " install");
                Refused(Setup.Remove, label + " remove");
                Check(n == Writes, label + " touched registry");
            }
        }

        internal static void Run()
        {
            string parent = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
            string name = "lp-cdx-" + Guid.NewGuid().ToString("N").Substring(0,16);
            string directory = Path.GetFullPath(Path.Combine(parent + "\\",name));
            if (Directory.Exists(directory)) throw new InvalidOperationException("Temporary folder collision.");
            Directory.CreateDirectory(directory);
            try
            {
                Lifecycle(new Fixture(Path.Combine(directory,"a")));
                Failure(new Fixture(Path.Combine(directory,"b")));
                Conflicts(new Fixture(Path.Combine(directory,"c")));
                PathTests(new Fixture(Path.Combine(directory,"d")));
                MissingCache(new Fixture(Path.Combine(directory,"e")));
                DisabledPlugin(new Fixture(Path.Combine(directory,"f")));
                DisabledDuringUpdate(new Fixture(Path.Combine(directory,"g")));
                CacheOnly(new Fixture(Path.Combine(directory,"h")));
                VerifyRegistration(new Fixture(Path.Combine(directory,"i")));
                LegacyMigration(new Fixture(Path.Combine(directory,"j")));
                LegacyRemoval(new Fixture(Path.Combine(directory,"k")));
            }
            finally
            {
                if (Path.GetDirectoryName(directory).TrimEnd('\\') == parent && Path.GetFileName(directory) == name &&
                    (File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0) Directory.Delete(directory,true);
            }
        }

        private static void Lifecycle(Fixture f)
        {
            Check(f.Setup.State() == "missing", "empty state");
            f.Setup.Remove();
            Check(!Directory.Exists(f.AppData) && !Directory.Exists(f.Home), "query wrote files");
            f.Setup.Install();
            Check(f.Setup.State() == "installed", "fresh install");
            Check(File.ReadAllBytes(f.Source).SequenceEqual(File.ReadAllBytes(f.Exe)), "binary copy");
            CheckSkill(f);
            string conf = File.ReadAllText(Path.Combine(f.Package, ".mcp.json"));
            var parsed = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(conf);
            var servers = (Dictionary<string,object>)parsed["mcpServers"];
            var server = (Dictionary<string,object>)servers["lumapane"];
            Check(servers.Count == 1 && server.Count == 2 && (string)server["command"] == f.Exe,
                "fixed program only");
            Check(new JavaScriptSerializer().Serialize(server["args"]) == "[\"--mcp\",\"codex\"]", "fixed arguments");
            int writes = f.Writes;
            f.Setup.Install();
            Check(writes == f.Writes, "duplicate installation");
            var active = new CodexPlugin.Installation(f.AppData, f.Home, f.Exe, f.Execute);
            Refused(active.Remove, "self removal");
            File.WriteAllText(f.Source,"test binary v2");
            Check(f.Setup.State() == "outdated", "source update detected");
            using (File.Open(f.Exe, FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                Refused(f.Setup.Install, "locked update");
                Refused(f.Setup.Remove, "locked removal");
            }
            Check(f.Writes == writes, "changed registration under lock");
            f.Setup.Install();
            Check(f.Setup.State() == "installed" && File.ReadAllText(f.Exe) == "test binary v2", "updated");
            f.Setup.Remove();
            f.Setup.Remove();
            Check(f.Setup.State() == "missing" && !Directory.Exists(f.Root) && f.MarketRoot == null &&
                File.Exists(f.Source), "clean uninstall");
        }

        private static void CheckSkill(Fixture f)
        {
            var manifest = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(
                File.ReadAllText(Path.Combine(f.Package, Manifest)));
            Check((string)manifest["name"] == "lumapane" && (string)manifest["version"] == CodexPlugin.Version &&
                (string)manifest["skills"] == "./skills/" && (string)manifest["mcpServers"] == "./.mcp.json",
                "manifest must register both the bundled skill and the server");
            foreach (var asset in new[] { Manifest, Skill })
            {
                var bytes = File.ReadAllBytes(Path.Combine(f.Package, asset));
                Check(bytes.SequenceEqual(File.ReadAllBytes(Path.Combine(f.Cache, asset))), "source/cache mismatch");
                using (var stream = typeof(CodexPlugin).Assembly.GetManifestResourceStream("LumaPane.codex." + Path.GetFileName(asset)))
                using (var copy = new MemoryStream())
                {
                    Check(stream != null, "missing embedded plugin resource");
                    stream.CopyTo(copy);
                    Check(copy.ToArray().SequenceEqual(bytes), "installed skill or manifest differs from build");
                }
            }
            string prompt = File.ReadAllText(Path.Combine(f.Package, Skill)).Replace("\r\n", "\n");
            Check(prompt.StartsWith("---\nname: lumapane\ndescription: ", StringComparison.Ordinal) &&
                prompt.Contains("$lumapane:lumapane") && prompt.Contains("open_lumapane({})") &&
                !prompt.Contains("lumapane_view("), "skill must open the public panel without calling private actions");
        }

        private static string Sha(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        // Recreate the original four-file receipt independently of the production serializer.
        private static void LegacyInstall(Fixture f)
        {
            f.Setup.Install();
            Fixture.DeleteSkill(f.Package);
            File.WriteAllText(Path.Combine(f.Package, Manifest),
                "{\"name\":\"lumapane\",\"version\":\"0.2.0\",\"mcpServers\":\"./.mcp.json\"}\n");
            f.RefreshCache();
            var paths = new[] { Path.Combine(f.Root, @".agents\plugins\marketplace.json"), Path.Combine(f.Package, Manifest),
                Path.Combine(f.Package, ".mcp.json"), f.Exe };
            string prefix = "LumaPane Codex v1\n0.2.0\n" +
                Sha(Encoding.UTF8.GetBytes((f.Root + "\n" + f.Home).ToUpperInvariant())) + "\n" +
                String.Join("\n", paths.Select(path => Sha(File.ReadAllBytes(path)))) + "\n";
            File.WriteAllText(Path.Combine(f.Root, "managed.v1"), prefix + Sha(Encoding.UTF8.GetBytes(prefix)));
            Check(f.Setup.State() == "outdated" && Directory.Exists(f.LegacyCache), "0.2.0 receipt not recognized");
        }

        private static void LegacyMigration(Fixture f)
        {
            LegacyInstall(f);
            var old = File.ReadAllBytes(Path.Combine(f.Root, "managed.v1"));
            f.Disabled = true;
            Check(f.Setup.State() == "disabled", "disabled 0.2.0 plugin");
            Refused(f.Setup.Install, "disabled plugin migration");
            f.Disabled = false;
            var extra = Path.Combine(f.Package, "skills");
            Directory.CreateDirectory(extra);
            f.Conflict("0.2.0 plugin with personal skills");
            Directory.Delete(extra);
            f.NextFailure = "add";
            Refused(f.Setup.Install, "failed migration");
            Check(f.Setup.State() == "outdated" && Directory.Exists(f.LegacyCache) && !Directory.Exists(f.Cache) &&
                !Directory.Exists(extra) && File.ReadAllBytes(Path.Combine(f.Root,"managed.v1")).SequenceEqual(old),
                "migration rollback lost legacy source or cache");
            f.Setup.Install();
            Check(f.Setup.State() == "installed" && !Directory.Exists(f.LegacyCache), "upgrade to bundled skill");
            CheckSkill(f);
            f.Setup.Remove();
            Check(f.Setup.State() == "missing", "uninstall after migration");
        }

        private static void LegacyRemoval(Fixture f)
        {
            LegacyInstall(f);
            f.Setup.Remove();
            Check(f.Setup.State() == "missing" && !Directory.Exists(f.LegacyCache) && !Directory.Exists(f.Root),
                "uninstall 0.2.0 without upgrading");
        }

        private static void Failure(Fixture f)
        {
            foreach (var step in new[]{"marketplace add","add"})
            {
                f.NextFailure = step;
                Refused(f.Setup.Install,"rollback " + step);
                Check(f.MarketRoot == null && !Directory.Exists(f.Root) && !Directory.Exists(f.Cache),
                    "failed new installation left managed files");
            }
            f.Setup.Install();
            string original = File.ReadAllText(f.Exe);
            File.WriteAllText(f.Source,"newer");
            f.NextFailure = "add";
            Refused(f.Setup.Install, "failed upgrade");
            Check(f.Setup.State() == "outdated" && File.ReadAllText(f.Exe) == original &&
                f.MarketRoot == f.Root && Directory.Exists(f.Cache), "failed upgrade discarded old install");
            f.NextFailure = "remove";
            Refused(f.Setup.Remove,"failed plugin removal");
            Check(Directory.Exists(f.Cache) && File.Exists(f.Exe), "failed removal left missing source");
            f.NextFailure = "marketplace remove";
            Refused(f.Setup.Remove,"failed market removal");
            Check(!Directory.Exists(f.Cache) && File.Exists(f.Exe), "market removal not retryable");
            f.Setup.Remove();
            Check(!Directory.Exists(f.Root) && f.MarketRoot == null,"retry cleanup");
        }

        private static void Conflicts(Fixture f)
        {
            f.MarketRoot = f.AppData;
            Refused(f.Setup.Install,"foreign market registration");
            Check(f.Writes == 0 && !Directory.Exists(f.Root), "handled unknown market destructively");
            f.MarketRoot = null;
            f.Setup.Install();
            File.SetAttributes(f.Exe, FileAttributes.ReadOnly);
            try { f.Conflict("read-only managed binary"); }
            finally { File.SetAttributes(f.Exe, FileAttributes.Normal); }
            foreach (var p in new[] { f.Exe, Path.Combine(f.Root,"managed.v1"),
                Path.Combine(f.Root,@".agents\plugins\marketplace.json"),
                Path.Combine(f.Package,@".codex-plugin\plugin.json"),
                Path.Combine(f.Package,".mcp.json"), Path.Combine(f.Cache,".mcp.json"),
                Path.Combine(f.Package, Skill), Path.Combine(f.Cache, Skill) })
            {
                byte[] saved = File.ReadAllBytes(p);
                File.AppendAllText(p,"changed");
                f.Conflict("modified file");
                Check(File.ReadAllText(p).EndsWith("changed"),"manual edit removed");
                File.WriteAllBytes(p,saved);
            }
            foreach (string folder in new[] {f.Package, f.Root, f.Cache, Path.Combine(f.Cache,".codex-plugin"),
                Path.Combine(f.Package, @"skills\lumapane"), Path.Combine(f.Cache, @"skills\lumapane") })
            {
                string path = Path.Combine(folder,"keep.txt");
                File.WriteAllText(path,"personal");
                f.Conflict("unexpected file");
                Check(File.ReadAllText(path)=="personal","unowned file removed");
                File.Delete(path);
            }
            f.MarketRoot = f.AppData;
            f.Conflict("registered location changed");
            f.MarketRoot = f.Root;
            var other = new CodexPlugin.Installation(f.AppData, f.Home+"-other", f.Source, f.Execute);
            Refused(other.Remove,"wrong CODEX_HOME");
            f.Setup.Remove();
        }

        private static void MissingCache(Fixture f)
        {
            Directory.CreateDirectory(f.Home);
            string config = Path.Combine(f.Home, "config.toml");
            const string existing = DisabledEntry;
            File.WriteAllText(config, existing);
            Check(f.Setup.State() == "conflict", "orphaned registration reported missing");
            Refused(f.Setup.Install, "orphaned plugin registration");
            Check(f.Writes == 0 && File.ReadAllText(config) == existing, "claimed a previous plugin registration");
            File.WriteAllText(config, "# lumapane@lumapane-local\n[plugins.\"other@local-qa\"]\nenabled = true\n");
            f.Setup.Install();
            File.SetAttributes(config, FileAttributes.ReadOnly);
            try { Refused(f.Setup.Remove, "read-only Codex configuration"); }
            finally { File.SetAttributes(config, FileAttributes.Normal); }
            Check(File.Exists(f.Exe) && Directory.Exists(f.Cache), "changed files before config check");
            Directory.Move(Path.GetDirectoryName(f.Cache), Path.Combine(f.Home, "saved-cache"));
            Check(f.Setup.State() == "outdated", "missing cache detected");
            int writes = f.Writes;
            f.Setup.Remove();
            Check(f.Writes == writes + 2 && f.MarketRoot == null && !Directory.Exists(f.Root),
                "missing cache left plugin config");
            Check(Directory.Exists(Path.Combine(f.Home, "saved-cache")), "removed unrelated cache");
        }

        private static void PathTests(Fixture f)
        {
            foreach (var root in new[] { @"\\server\test", @"\relative", @"C:relative", @"\\?\C:\data",
                f.Home + ":alternate", f.Home + new string('X',240), f.Home + @"\..\other", f.Home + @"\.\sub" })
                Refused(delegate { new CodexPlugin.Installation(f.AppData,root,f.Source,f.Execute); }, "invalid path");
            Directory.CreateDirectory(f.Root);
            File.WriteAllText(Path.Combine(f.Root,"keep.txt"), "leave alone");
            f.Conflict("existing directory");
            Check(File.Exists(Path.Combine(f.Root,"keep.txt")), "claimed foreign directory");
        }

        private static void DisabledPlugin(Fixture f)
        {
            f.Setup.Install();
            int writes = f.Writes;
            string config = Path.Combine(f.Home, "config.toml");
            const string entry = DisabledEntry;
            File.WriteAllText(config, entry);
            f.Disabled = true;
            Check(f.Setup.State() == "disabled", "disabled install reported active");
            Refused(f.Setup.Install, "disabled reinstall");
            File.WriteAllText(f.Source, "upgrade");
            Check(f.Setup.State() == "disabled", "disabled update offered");
            Refused(f.Setup.Install, "disabled update");
            Directory.Move(f.Cache, Path.Combine(f.Home, "saved-version"));
            Check(f.Setup.State() == "disabled", "disabled with missing version cache");
            Refused(f.Setup.Install, "disabled cache repair");
            f.MarketRoot = null;
            Check(f.Setup.State() == "disabled", "disabled with missing marketplace");
            Refused(f.Setup.Install, "disabled marketplace repair");
            Check(f.Writes == writes && File.ReadAllText(config) == entry && File.ReadAllText(f.Exe) == "test binary v1",
                "modified a disabled plugin");
            f.MarketRoot = f.Root;
            f.KeepConfig = true;
            Refused(f.Setup.Remove, "CLI left the plugin registered");
            Check(f.MarketRoot == f.Root && File.Exists(f.Exe), "removed source before configuration cleanup");
            f.KeepConfig = false;
            f.Setup.Remove();
            Check(f.Setup.State() == "missing" && f.MarketRoot == null && !Directory.Exists(f.Root),
                "could not remove disabled plugin");
        }

        private static void CacheOnly(Fixture f)
        {
            f.Setup.Install();
            int writes = f.Writes;
            f.Registered = false;
            string config = Path.Combine(f.Home, "config.toml");
            const string unrelated = "[plugins.\"other@local-qa\"]\nenabled = false\n";
            File.WriteAllText(config, unrelated);
            Check(f.Setup.State() == "outdated" && f.Writes == writes, "cache alone reported installed");
            f.NextFailure = "add";
            Refused(f.Setup.Install, "failed cache-only repair");
            Check(!f.Registered && f.Writes == writes && Directory.Exists(f.Cache) &&
                f.Setup.State() == "outdated", "rollback registered a previously unregistered plugin");
            f.Setup.Install();
            Check(f.Registered && f.Writes == writes + 1 && f.Setup.State() == "installed",
                "cache-only repair skipped plugin registration");
            f.Setup.Remove();
            Check(File.ReadAllText(config) == unrelated, "changed unrelated registration");
        }

        private static void VerifyRegistration(Fixture f)
        {
            f.SkipRegistration = true;
            Refused(f.Setup.Install, "CLI returned a cache without registering the plugin");
            Check(!f.Registered && f.MarketRoot == null && !Directory.Exists(f.Cache) && !Directory.Exists(f.Root),
                "unverified add left a partial installation");
            f.SkipRegistration = false;
            f.DropMarket = true;
            Refused(f.Setup.Install, "marketplace lost during plugin add");
            Check(!f.Registered && !Directory.Exists(f.Root) && !Directory.Exists(f.Cache),
                "lost marketplace left a partial installation");
            f.DropMarket = false;
            f.MarketRoot = f.Root;
            string config = Path.Combine(f.Home, "config.toml");
            File.WriteAllText(config, "[marketplaces.lumapane-local]\n");
            Check(f.Setup.State() == "conflict", "orphaned marketplace reported missing");
            int writes = f.Writes;
            Refused(f.Setup.Install, "orphaned marketplace");
            f.Setup.Remove();
            Check(f.Writes == writes && f.MarketRoot == f.Root, "adopted orphaned marketplace");

            File.WriteAllText(config, "");
            f.MarketRoot = null;
            f.ForeignMarketOnAdd = true;
            Refused(f.Setup.Install, "marketplace replaced during plugin add");
            Check(f.Writes == writes + 2 && f.Registered && f.MarketRoot == f.AppData &&
                f.Setup.State() == "conflict", "rollback removed a foreign registration");
            f.ForeignMarketOnAdd = false;
            f.MarketRoot = f.Root;
            f.Setup.Remove();

            writes = f.Writes;
            f.DisableOnAdd = true;
            Refused(f.Setup.Install, "plugin disabled during add");
            Check(f.Writes == writes + 2 && f.Registered && f.Setup.State() == "disabled",
                "rollback removed a newly disabled registration");
            f.Setup.Remove();
        }

        private static void DisabledDuringUpdate(Fixture f)
        {
            f.Setup.Install();
            File.WriteAllText(f.Source, "upgrade");
            int writes = f.Writes;
            f.DisableDuringUpdate = true;
            Refused(f.Setup.Install, "disabled during update");
            Check(f.Writes == writes && File.ReadAllText(f.Exe) == "test binary v1" && f.Setup.State() == "disabled",
                "rollback overrode a disabled plugin");
            f.Disabled = false;
            f.Setup.Install();
            Check(f.Setup.State() == "installed" && File.ReadAllText(f.Exe) == "upgrade",
                "update after user re-enabled plugin");
            f.Setup.Remove();
        }
    }
}
