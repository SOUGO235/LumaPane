using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace LumaPane
{
    // The CLI owns its registry and plugin cache. We publish a private local
    // marketplace, and use the supported CLI to register and remove it.
    internal static class CodexPlugin
    {
        internal const string Version = "0.2.6";
        private const string LegacyVersion = "0.2.0";
        private static readonly System.Version LatestRelease = new System.Version(Version);
        internal const string Market = "lumapane-local", Id = "lumapane@lumapane-local";
        private const string Family = "OpenAI.Codex_2p2nqsd0c76g0";
        private const string Conflict = "Codex 插件目录、注册记录或缓存与原安装不符。为保护现有文件，已停止操作。";
        private const string Busy = "文件正在使用。请退出 Codex 和插件副本，再从原解压目录运行 LumaPane。";
        private const string DisabledHint = "Codex 插件已停用。请先在 Codex 中启用 LumaPane，再更新。也可以手动卸载。";

        private static Installation Current()
        {
            string home = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (String.IsNullOrEmpty(home))
                home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            home = Installation.Root(home);
            return new Installation(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                home, Assembly.GetExecutingAssembly().Location, new LocalCli(home).Invoke);
        }

        internal static string State()
        {
            try { return Current().State(); }
            catch (Exception) { return "conflict"; }
        }
        internal static void Install() { Current().Install(); }
        internal static void Remove() { Current().Remove(); }

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static string Hash(byte[] data)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        private static byte[] Json(object value)
        {
            return Utf8.GetBytes(new JavaScriptSerializer().Serialize(value) + "\n");
        }

        private static byte[] Resource(string name)
        {
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("LumaPane.codex." + name))
            {
                if (input == null || input.Length < 1 || input.Length > 65536)
                    throw new InvalidDataException("缺少 Codex 插件资源 " + name);
                using (var reader = new BinaryReader(input)) return reader.ReadBytes((int)input.Length);
            }
        }

        // Ship the checked-in plugin manifest and skill verbatim.
        // Serialize the machine-specific EXE path directly, without a shell.
        internal static byte[][] Files(string exe, string command)
        {
            return new[] {
                Json(new { name = Market, plugins = new[] { new {
                    name = "lumapane", source = new { source = "local", path = "./plugins/lumapane" },
                    policy = new { installation = "AVAILABLE", authentication = "ON_INSTALL" },
                    category = "Productivity"
                } } }),
                Resource("plugin.json"),
                Json(new { mcpServers = new { lumapane = new { command = command, args = new[] { "--mcp", "codex" } } } }),
                ReadFile(exe, 128 * 1024 * 1024, false, true),
                Resource("SKILL.md")
            };
        }

        // Paths are derived solely from fixed names, never from a mutable receipt.
        internal sealed class Installation
        {
            private const string Receipt = "managed.v1";
            private const string Skill = @"skills\lumapane\SKILL.md";
            private static readonly string[] LegacyAssets = {
                @".agents\plugins\marketplace.json", @"plugins\lumapane\.codex-plugin\plugin.json",
                @"plugins\lumapane\.mcp.json", @"bin\LumaPane.exe"
            };
            private static readonly string[] Assets = LegacyAssets.Concat(new[] { @"plugins\lumapane\" + Skill }).ToArray();
            private static readonly string[] LegacyFolders = {
                ".agents", @".agents\plugins", "plugins", @"plugins\lumapane",
                @"plugins\lumapane\.codex-plugin", "bin"
            };
            private static readonly string[] Folders = LegacyFolders.Concat(new[] {
                @"plugins\lumapane\skills", @"plugins\lumapane\skills\lumapane"
            }).ToArray();
            private readonly string root, parent, home, source, cache, binary;
            private readonly Func<string[], string> cli;
            private sealed class Owned
            {
                internal string Release;
                internal byte[][] Content;
                internal bool Cached;
                internal bool Legacy { get { return Release == LegacyVersion; } }
                internal string[] Relative { get { return (Legacy ? LegacyAssets : Assets).Concat(new[] { Receipt }).ToArray(); } }
                internal string[] Directories { get { return Legacy ? LegacyFolders : Folders; } }
                internal byte[] Proof { get { return Content[Content.Length - 1]; } }
            }

            internal Installation(string appData, string codexHome, string exe, Func<string[],string> command)
            {
                home = Root(codexHome);
                parent = Path.Combine(Root(appData), "LumaPane");
                root = Path.Combine(parent, "codex-market");
                source = Root(exe);
                cache = Path.Combine(home, @"plugins\cache", Market);
                binary = Path.Combine(root, Assets[3]);
                cli = command;
            }

            internal static string Root(string path)
            {
                if (String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path, @"\A[A-Za-z]:[\\/]")
                    || path.IndexOf(':', 2) != -1 || path.Split('\\','/').Any(part => part == "." || part == ".."))
                    throw new IOException("Codex 需要本地绝对路径。");
                string result = Path.GetFullPath(path).TrimEnd('\\');
                if (result.Length < 4 || result.Length > 225) throw new IOException("Codex 路径过短或过长。");
                if (new DriveInfo(Path.GetPathRoot(result)).DriveType == DriveType.Network)
                    throw new IOException("请将 Codex 和 LumaPane 安装到本地磁盘。");
                return result;
            }

            // When the local cache or marketplace disappears, distinguish a
            // configured plugin from a never-installed catalog entry. The CLI
            // reports enabled=false for both disabled and uninstalled entries.
            // Only look for our identifiers. The CLI owns all TOML edits.
            private bool CheckConfig(bool lookForId, string identifier = Id)
            {
                if (!DirectorySafe(home)) return false;
                string config = Path.Combine(home, "config.toml");
                try { File.GetAttributes(config); }
                catch (FileNotFoundException) { return false; }
                using (var stream = OpenFile(config, 4 * 1024 * 1024, false, false))
                using (var reader = new StreamReader(stream, Utf8, true))
                {
                    if (!lookForId) return false;
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.TrimStart().StartsWith("#", StringComparison.Ordinal)) continue;
                        if (line.IndexOf(identifier, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                    }
                }
                return false;
            }

            private byte[] ReceiptFor(string version, byte[][] files)
            {
                string prefix = "LumaPane Codex v1\n" + version + "\n" +
                    Hash(Utf8.GetBytes((root + "\n" + home).ToUpperInvariant())) + "\n" +
                    String.Join("\n", files.Take(version == LegacyVersion ? LegacyAssets.Length : Assets.Length).Select(Hash)) + "\n";
                return Utf8.GetBytes(prefix + Hash(Utf8.GetBytes(prefix)));
            }

            private Owned Plan()
            {
                var files = Files(source, binary);
                if (files[3].Length == 0) throw new InvalidDataException("LumaPane 程序文件为空。");
                return new Owned { Release = Version, Content = files.Concat(new[] { ReceiptFor(Version, files) }).ToArray() };
            }

            private static bool Same(string a, string b)
            {
                return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }

            private static void Only(string dir, params string[] names)
            {
                if (!DirectorySafe(dir)) throw new IOException(Conflict);
                string[] actual = Directory.GetFileSystemEntries(dir);
                if (actual.Length != names.Length || actual.Any(path => !names.Contains(
                    Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))) throw new IOException(Conflict);
            }

            private static void CheckPackage(string package, bool legacy)
            {
                if (legacy) Only(package, ".codex-plugin", ".mcp.json");
                else
                {
                    Only(package, ".codex-plugin", ".mcp.json", "skills");
                    Only(Path.Combine(package, "skills"), "lumapane");
                    Only(Path.Combine(package, @"skills\lumapane"), "SKILL.md");
                }
                Only(Path.Combine(package, ".codex-plugin"), "plugin.json");
            }

            // Receipt v1 shipped in every 0.2.x build. The layout changed once,
            // when 0.2.1 added the bundled skill. Keep patch releases readable
            // without accepting newer versions, aliases or unknown layouts.
            private static bool KnownRelease(string release)
            {
                System.Version parsed;
                return System.Version.TryParse(release, out parsed) && parsed.ToString() == release &&
                    parsed.Major == 0 && parsed.Minor == 2 && parsed.Build >= 0 && parsed.Revision == -1 &&
                    parsed <= LatestRelease;
            }

            private static void CheckManifest(Owned state)
            {
                Map manifest;
                try { manifest = new JavaScriptSerializer().DeserializeObject(Utf8.GetString(state.Content[1])) as Map; }
                catch (ArgumentException) { throw new IOException(Conflict); }
                catch (InvalidOperationException) { throw new IOException(Conflict); }
                object name, version, mcp, skills;
                if (manifest == null || !manifest.TryGetValue("name", out name) || !Object.Equals(name, "lumapane") ||
                    !manifest.TryGetValue("version", out version) || !Object.Equals(version, state.Release) ||
                    !manifest.TryGetValue("mcpServers", out mcp) || !Object.Equals(mcp, "./.mcp.json") ||
                    (state.Legacy ? manifest.ContainsKey("skills") :
                        !manifest.TryGetValue("skills", out skills) || !Object.Equals(skills, "./skills/")))
                    throw new IOException(Conflict);
            }

            private static Owned ReadTree(string dir, bool exclusive)
            {
                Only(dir, ".agents", "plugins", "bin", Receipt);
                Only(Path.Combine(dir, ".agents"), "plugins");
                Only(Path.Combine(dir, @".agents\plugins"), "marketplace.json");
                Only(Path.Combine(dir, "plugins"), "lumapane");
                Only(Path.Combine(dir, "bin"), "LumaPane.exe");

                // Only 0.2.0 used the original four-asset receipt. Never interpret
                // a missing skill, an unknown version or a future layout as legacy.
                byte[] proof = ReadFile(Path.Combine(dir, Receipt), 65536, exclusive);
                var lines = Utf8.GetString(proof).Split('\n');
                if (lines.Length < 2 || lines[0] != "LumaPane Codex v1" || !KnownRelease(lines[1]))
                    throw new IOException(Conflict);
                var state = new Owned { Release = lines[1] };
                var assets = state.Legacy ? LegacyAssets : Assets;
                if (lines.Length != assets.Length + 4) throw new IOException(Conflict);
                CheckPackage(Path.Combine(dir, @"plugins\lumapane"), state.Legacy);
                state.Content = assets.Select((rel,i) => ReadFile(Path.Combine(dir, rel),
                    i == 3 ? 128 * 1024 * 1024 : 65536, exclusive)).Concat(new[] { proof }).ToArray();
                CheckManifest(state);
                return state;
            }

            private Owned Inspect(bool exclusive)
            {
                if (!DirectorySafe(root))
                {
                    if (DirectorySafe(cache)) Only(cache);
                    return null;
                }
                var current = ReadTree(root, exclusive);
                if (!ReceiptFor(current.Release, current.Content).SequenceEqual(current.Proof)) throw new IOException(Conflict);
                current.Cached = CachePresent(current, exclusive);
                return current;
            }

            private bool CachePresent(Owned state, bool exclusive)
            {
                if (!DirectorySafe(cache)) return false;
                if (!Directory.EnumerateFileSystemEntries(cache).Any()) return false;
                Only(cache, "lumapane");
                string folder = Path.Combine(cache, "lumapane");
                if (DirectorySafe(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) return false;
                Only(folder, state.Release);
                string version = Path.Combine(folder, state.Release);
                CheckPackage(version, state.Legacy);
                if (!ReadFile(Path.Combine(version, @".codex-plugin\plugin.json"), 65536, exclusive)
                    .SequenceEqual(state.Content[1]) ||
                    !ReadFile(Path.Combine(version, ".mcp.json"), 65536, exclusive).SequenceEqual(state.Content[2]) ||
                    (!state.Legacy && !ReadFile(Path.Combine(version, Skill), 65536, exclusive).SequenceEqual(state.Content[4])))
                    throw new IOException(Conflict);
                return true;
            }

            private Map Run(params string[] args)
            {
                var data = new JavaScriptSerializer().DeserializeObject(cli(args)) as Map;
                if (data == null) throw new InvalidDataException("Codex CLI 返回了无法识别的响应。");
                return data;
            }

            private static string Field(Map data, string key)
            {
                object value;
                if (!data.TryGetValue(key, out value) || !(value is string)) throw new InvalidDataException(Conflict);
                return (string)value;
            }

            private bool Registered()
            {
                var response = Run("plugin", "marketplace", "list", "--json");
                object list;
                if (!response.TryGetValue("marketplaces", out list) || !(list is object[]))
                    throw new InvalidDataException(Conflict);
                bool matched = false;
                foreach (Map item in (object[])list)
                {
                    if (!Same(Field(item, "name"), Market)) continue;
                    string path = Field(item, "root");
                    if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path.Substring(4);
                    if (matched || !Same(Root(path), root)) throw new IOException(Conflict);
                    matched = true;
                }
                return matched;
            }

            // A cached plugin can still be in the available catalog only.
            // Only the CLI's installed + enabled result confirms activation.
            private enum Registration { Available, Disabled, Active }

            private Registration PluginRegistration(bool listed)
            {
                // Without its marketplace, the CLI may omit a configured plugin
                // altogether. Never repair such a registration by enabling it.
                if (!listed) return CheckConfig(true) ? Registration.Disabled : Registration.Available;
                var response = Run("plugin", "list", "--marketplace", Market, "--available", "--json");
                Registration? status = null;
                foreach (string group in new[] { "installed", "available" })
                {
                    object entries;
                    if (!response.TryGetValue(group, out entries) || !(entries is object[]))
                        throw new InvalidDataException(Conflict);
                    foreach (Map entry in (object[])entries)
                    {
                        if (!Same(Field(entry, "pluginId"), Id)) continue;
                        object enabled, installed;
                        if (status.HasValue || !entry.TryGetValue("enabled", out enabled) || !(enabled is bool) ||
                            !entry.TryGetValue("installed", out installed) || !Object.Equals(installed, group == "installed"))
                            throw new InvalidDataException(Conflict);
                        if ((bool)installed) status = (bool)enabled ? Registration.Active : Registration.Disabled;
                        else status = !(bool)enabled && CheckConfig(true) ? Registration.Disabled : Registration.Available;
                    }
                }
                if (!status.HasValue) throw new InvalidDataException(Conflict);
                return status.Value;
            }

            internal string State()
            {
                try
                {
                    Owned current = Inspect(false);
                    if (current == null)
                    {
                        // Avoid launching the CLI for unrelated or empty homes.
                        if (!CheckConfig(true, Market)) return "missing";
                        return CheckConfig(true) || Registered() ? "conflict" : "missing";
                    }
                    var status = PluginRegistration(Registered());
                    if (status == Registration.Disabled) return "disabled";
                    if (!current.Cached || status != Registration.Active) return "outdated";
                    return Plan().Proof.SequenceEqual(current.Proof) ? "installed" : "outdated";
                }
                catch (Exception) { return "conflict"; }
            }
            internal void Install() { Change(false); }
            internal void Remove() { Change(true); }

            private void Change(bool remove)
            {
                bool first;
                using (var mutex = new Mutex(false, @"Local\LumaPane.CodexPlugin.v1." +
                    Hash(Utf8.GetBytes(root.ToUpperInvariant())).Substring(0,24), out first))
                {
                    if (!first) throw new IOException("另一个 Codex 插件操作尚未完成，请稍后重试。");
                    var old = Inspect(false);
                    if (remove && old == null) return;
                    if (CheckConfig(old == null)) throw new IOException(Conflict);
                    bool listed = Registered();
                    if (listed && old == null) throw new IOException(Conflict);
                    var status = !remove && old != null ? PluginRegistration(listed) : Registration.Available;
                    if (status == Registration.Disabled) throw new IOException(DisabledHint);
                    var next = remove ? null : Plan();
                    if (status == Registration.Active && old.Cached &&
                        old.Proof.SequenceEqual(next.Proof)) return;

                    if (old != null)
                    {
                        if (Same(source, binary)) throw new IOException(Busy);
                        var locked = Inspect(true);
                        if (locked == null || !locked.Proof.SequenceEqual(old.Proof) || locked.Cached != old.Cached)
                            throw new IOException(Conflict);
                    }
                    if (remove)
                    {
                        // 'plugin remove' also clears a stale config entry when
                        // the CLI cache has already been deleted by the user.
                        Unregister(old);
                        if (listed) RemoveMarket();
                        Erase(root, old);
                        return;
                    }
                    Replace(old, next, listed, status == Registration.Active);
                }
            }

            private void AddPlugin(Owned next)
            {
                if (!Registered()) throw new IOException("Codex 没有识别本地市场。");
                // Recheck immediately before 'plugin add', including rollbacks.
                // The CLI otherwise overrides a user's explicit disabled flag.
                if (PluginRegistration(true) == Registration.Disabled) throw new IOException(DisabledHint);
                var result = Run("plugin", "add", Id, "--json");
                if (Field(result, "pluginId") != Id || Field(result, "version") != next.Release ||
                    !CachePresent(next, false)) throw new IOException("Codex 插件缓存校验失败。");
                if (!Registered() || PluginRegistration(true) != Registration.Active)
                    throw new IOException("Codex 未确认插件已安装并启用。");
            }

            private void Unregister(Owned current)
            {
                if (CachePresent(current, true) != current.Cached) throw new IOException(Conflict);
                var result = Run("plugin", "remove", Id, "--json");
                if (Field(result, "pluginId") != Id || CachePresent(current, false) || CheckConfig(true))
                    throw new IOException("Codex 未能移除本地插件。");
            }

            private void RemoveMarket()
            {
                if (!Registered()) return;
                Run("plugin", "marketplace", "remove", Market, "--json");
                if (Registered()) throw new IOException("Codex 未能移除本地市场。");
            }

            private void Replace(Owned old, Owned next, bool listed, bool wasActive)
            {
                // Prepare the whole replacement first. Keep the old tree until
                // both the CLI response and the installed cache have been checked.
                string suffix = Guid.NewGuid().ToString("N").Substring(0,16);
                string stage = Path.Combine(parent, ".lp-stage-" + suffix);
                string backup = Path.Combine(parent, ".lp-prior-" + suffix);
                if (DirectorySafe(stage) || DirectorySafe(backup)) throw new IOException(Conflict);
                bool moved = false, promoted = false, prepared = false;
                try
                {
                    Publish(stage, next);
                    prepared = true;
                    if (old != null)
                    {
                        CheckBeforeMove(root, old);
                        Directory.Move(root, backup);
                        moved = true;
                    }
                    CheckBeforeMove(stage, next);
                    Directory.Move(stage, root);
                    promoted = true;
                    if (!listed)
                    {
                        var added = Run("plugin", "marketplace", "add", root, "--json");
                        if (Field(added, "marketplaceName") != Market || !Same(Root(Field(added, "installedRoot")), root))
                            throw new IOException("Codex 返回的市场标识不匹配。");
                    }
                    AddPlugin(next);
                }
                catch (Exception failure)
                {
                    try
                    {
                        if (promoted)
                        {
                            bool hasNew;
                            try { hasNew = CachePresent(next, false); }
                            catch (IOException)
                            {
                                if (old == null || !CachePresent(old, false)) throw;
                                hasNew = false;
                            }
                            // If the user disabled the plugin while the CLI was
                            // replacing its cache, preserve the matching new
                            // package. Restoring just the old source would leave
                            // a mismatched cache and block an explicit uninstall.
                            if (hasNew && (old == null || !old.Cached || old.Release != next.Release) &&
                                PluginRegistration(Registered()) == Registration.Disabled)
                                throw new IOException(DisabledHint);
                            if (hasNew && (old == null || !old.Cached))
                            {
                                next.Cached = true;
                                Unregister(next);
                            }
                            if (!listed) RemoveMarket();
                            CheckBeforeMove(root, next);
                            Directory.Move(root, stage);
                        }
                        if (moved)
                        {
                            CheckBeforeMove(backup, old);
                            Directory.Move(backup, root);
                            // A failed repair must not register a previously
                            // cache-only plugin as a side effect of rollback.
                            if (old.Cached && wasActive && Registered() &&
                                PluginRegistration(true) != Registration.Disabled) AddPlugin(old);
                        }
                        if (prepared) Erase(stage, next);
                    }
                    catch (Exception)
                    {
                        throw new IOException("安装中断，已保留无法安全回滚的文件，请检查 Codex 插件状态。" + failure.Message, failure);
                    }
                    throw;
                }
                if (moved) Erase(backup, old);
            }

            private static void Publish(string path, Owned state)
            {
                if (DirectorySafe(path)) throw new IOException(Conflict);
                Directory.CreateDirectory(path);
                foreach (var folder in state.Directories)
                {
                    string d = Path.Combine(path, folder);
                    Directory.CreateDirectory(d);
                    if (!DirectorySafe(d)) throw new IOException(Conflict);
                }
                var files = state.Relative;
                for (int i=0; i<files.Length; i++)
                {
                    string file = Path.Combine(path, files[i]);
                    using (var stream = new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {
                        stream.Write(state.Content[i],0,state.Content[i].Length);
                        stream.Flush(true);
                    }
                }
            }

            private static void CheckBeforeMove(string dir, Owned state)
            {
                var actual = ReadTree(dir, true);
                if (actual.Release != state.Release) throw new IOException(Conflict);
                for (int i=0;i<state.Content.Length;i++)
                    if (!actual.Content[i].SequenceEqual(state.Content[i])) throw new IOException(Conflict);
            }

            private static void Erase(string dir, Owned state)
            {
                CheckBeforeMove(dir, state);
                var files = state.Relative;
                for (int i=0;i<files.Length;i++)
                {
                    string file = Path.Combine(dir,files[i]);
                    if (!DirectorySafe(Path.GetDirectoryName(file)) ||
                        !ReadFile(file,state.Content[i].Length,true).SequenceEqual(state.Content[i]))
                        throw new IOException(Conflict);
                    File.Delete(file);
                }
                foreach (var folder in state.Directories.Reverse()) Directory.Delete(Path.Combine(dir,folder),false);
                Directory.Delete(dir,false);
            }
        }

        // Reparse points, hard links and unknown files never become owned assets.
        private static bool DirectorySafe(string path)
        {
            if (path.Length > 240) throw new PathTooLongException("Codex 安装路径过长，请缩短目录名。");
            var chain = new Stack<string>();
            for (string p = path; p != null; p = Path.GetDirectoryName(p)) chain.Push(p);
            foreach (var p in chain)
            {
                FileAttributes flags;
                try { flags = File.GetAttributes(p); }
                catch (DirectoryNotFoundException) { return false; }
                catch (FileNotFoundException) { return false; }
                if ((flags & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != FileAttributes.Directory)
                    throw new IOException(Conflict);
            }
            return true;
        }

        [StructLayout(LayoutKind.Explicit, Size = 52)]
        private struct Info { [FieldOffset(40)] internal uint Links; }
        [DllImport("kernel32.dll")] private static extern bool GetFileInformationByHandle(SafeFileHandle h, out Info info);
        private static FileStream OpenFile(string path, int maximum, bool exclusive, bool source)
        {
            var denied = FileAttributes.Directory | FileAttributes.ReparsePoint;
            if (!source) denied |= FileAttributes.ReadOnly;
            if (!DirectorySafe(Path.GetDirectoryName(path)) ||
                (File.GetAttributes(path) & denied) != 0)
                throw new IOException(Conflict);
            FileStream input;
            try
            {
                input = new FileStream(path, FileMode.Open,
                    exclusive ? FileAccess.ReadWrite : FileAccess.Read, exclusive ? FileShare.None : FileShare.Read);
            }
            catch (IOException) { if (exclusive) throw new IOException(Busy); throw; }
            try
            {
                Info info;
                if (input.Length > maximum || !GetFileInformationByHandle(input.SafeFileHandle, out info)
                    || info.Links != 1) throw new IOException(Conflict);
                return input;
            }
            catch { input.Dispose(); throw; }
        }

        private static byte[] ReadFile(string path, int maximum, bool exclusive, bool source = false)
        {
            using (var input = OpenFile(path,maximum,exclusive,source))
            using (var reader = new BinaryReader(input)) return reader.ReadBytes((int)input.Length);
        }

        // Resolve only the CLI in the installed Codex MSIX package. No PATH
        // search, dependency installation, shell, sign-in or remote marketplace.
        internal sealed class LocalCli
        {
            private readonly string home;
            private string executable;
            internal LocalCli(string codexHome) { home = codexHome; }

            [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
            private static extern int GetPackagesByPackageFamily(string familyName, ref uint count,
                IntPtr names, ref uint size, IntPtr buffer);
            [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
            private static extern int GetPackagePathByFullName(string name, ref uint length, StringBuilder path);

            internal static string Locate()
            {
                uint count=0, size=0;
                if (GetPackagesByPackageFamily(Family, ref count, IntPtr.Zero, ref size, IntPtr.Zero)==122 &&
                    count>0 && count<512 && size>0 && size<1024*1024)
                {
                    IntPtr names = Marshal.AllocHGlobal((int)count * IntPtr.Size);
                    IntPtr chars = Marshal.AllocHGlobal((int)size*2);
                    try
                    {
                        if (GetPackagesByPackageFamily(Family,ref count,names,ref size,chars)==0)
                            for (int i=0; i<count; i++)
                            {
                                string full = Marshal.PtrToStringUni(Marshal.ReadIntPtr(names, i*IntPtr.Size));
                                uint length=0;
                                if (GetPackagePathByFullName(full, ref length, null)!=122 || length>32768) continue;
                                var folder = new StringBuilder((int)length);
                                if (GetPackagePathByFullName(full, ref length, folder)!=0) continue;
                                string cli=Path.Combine(folder.ToString(), @"app\resources\codex.exe");
                                if (File.Exists(cli) && Targets.TrustedPublisher(cli,"codex")) return cli;
                            }
                    }
                    finally { Marshal.FreeHGlobal(chars); Marshal.FreeHGlobal(names); }
                }
                throw new FileNotFoundException("未找到已签名的 Codex 桌面版命令行程序，请先安装或更新 Codex。");
            }

            internal string Invoke(string[] args)
            {
                if (executable == null) executable = Locate();
                if (args.Any(a => String.IsNullOrEmpty(a) || a.IndexOfAny(new[]{'"','\r','\n','\0'})>=0 ||
                    a.EndsWith("\\",StringComparison.Ordinal))) throw new ArgumentException("无效的 Codex 参数。");
                var info = new ProcessStartInfo(executable,String.Join(" ",args.Select(a=>"\""+a+"\""))) {
                    UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=Path.GetDirectoryName(executable),
                    RedirectStandardOutput=true, RedirectStandardError=true, RedirectStandardInput=true,
                    StandardOutputEncoding=Encoding.UTF8, StandardErrorEncoding=Encoding.UTF8
                };
                info.EnvironmentVariables["CODEX_HOME"]=home;
                info.EnvironmentVariables["DO_NOT_TRACK"]="1";
                using (var p = Process.Start(info))
                {
                    if (p == null) throw new IOException("无法启动 Codex 命令行。");
                    p.StandardInput.Close();
                    var stdout = p.StandardOutput.ReadToEndAsync();
                    var stderr = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(20000))
                    {
                        try { p.Kill(); } catch (Exception) { }
                        throw new TimeoutException("Codex 插件命令响应超时。");
                    }
                    if (!stdout.Wait(3000) || !stderr.Wait(3000)) throw new TimeoutException("Codex 输出超时。");
                    if (p.ExitCode!=0)
                        throw new IOException("Codex " + String.Join(" ",args.Take(args[1]=="marketplace"?3:2)) +
                            " 失败（" + p.ExitCode.ToString(CultureInfo.InvariantCulture) + "）。请检查客户端版本、配置和插件权限。");
                    return stdout.Result;
                }
            }
        }
    }
}
