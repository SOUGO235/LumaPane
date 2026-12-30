using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace LumaPane
{
    // These plugins have an independent lifetime and never claim the legacy skill's files.
    internal static class NativePlugins
    {
        private static Installation Current()
        {
            return new Installation(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Assembly.GetExecutingAssembly().Location, Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"));
        }

        internal static string State(string app) { return Current().State(app); }
        internal static void Install(string app) { Current().Install(app); }
        internal static void Remove(string app) { Current().Remove(app); }

        // Tests inject a private home and a stand-in binary. All paths used for writes,
        // updates and removal come from this fixed inventory, never from a receipt.
        internal sealed class Installation
        {
            private const string Binary = @"bin\LumaPane.exe";
            private const string AgSkill = @"skills\lumapane\SKILL.md";
            // The v1 receipt records file hashes in inventory order. Version 0.2.0
            // had only these three Antigravity assets and no skills directory.
            private static readonly string[] Ag020Assets = { "plugin.json", "mcp_config.json", Binary };
            private static readonly string[] Ag020Directories = { "bin" };
            // Claude exposes everything in bin/ as a command. Keep metadata out of it.
            private const string Receipt = ".lumapane-native.v1.json";
            private const string Conflict = "插件目录包含未受管理的内容，或文件已被修改。已保留原文件。";
            private const int BinaryLimit = 128 * 1024 * 1024;
            private const int AssetLimit = 1024 * 1024;
            private readonly string home, source, claudeHome;
#if LUMAPANE_TESTS
            internal bool FailPromotion { get; set; }
#endif

            internal Installation(string profile, string executable, string claudeOverride = null)
            {
                home = profile;
                source = executable;
                claudeHome = claudeOverride;
            }

            private sealed class Layout
            {
                internal string App, Root, Parent, Folder;
                internal string[] Assets, Directories;
            }

            private static string Root(string path)
            {
                if (String.IsNullOrWhiteSpace(path) || path.Length < 3 || path[1] != ':' ||
                    (path[2] != '\\' && path[2] != '/') || path.IndexOf(':', 2) >= 0 ||
                    !Char.IsLetter(path[0]) || path.Split('\\', '/').Any(part => part == "." || part == ".."))
                    throw new IOException("插件目录必须使用本地绝对路径。");
                string full = Path.GetFullPath(path);
                if (full.Length <= 3 || new DriveInfo(Path.GetPathRoot(full)).DriveType == DriveType.Network)
                    throw new IOException("请将插件安装在本地用户目录中。");
                return full.TrimEnd('\\');
            }

            private Layout Resolve(string app)
            {
                var layout = new Layout { App = app };
                if (app == "claude")
                {
                    layout.Root = String.IsNullOrEmpty(claudeHome) ? Path.Combine(Root(home), ".claude") : Root(claudeHome);
                    layout.Parent = Path.Combine(layout.Root, "skills");
                    layout.Assets = new[] { @".claude-plugin\plugin.json", @"hooks\hooks.json", @"hooks\register.js", Binary };
                    layout.Directories = new[] { ".claude-plugin", "hooks", "bin" };
                }
                else if (app == "antigravity")
                {
                    layout.Root = Path.Combine(Root(home), @".gemini\config");
                    layout.Parent = Path.Combine(layout.Root, "plugins");
                    layout.Assets = Ag020Assets.Concat(new[] { AgSkill }).ToArray();
                    layout.Directories = new[] { "bin", "skills", @"skills\lumapane" };
                }
                else if (app == "deepseek")
                {
                    // Keep our inventory out of the application-owned DSH profile.
                    layout.Root = Path.Combine(Root(home), ".lumapane");
                    layout.Parent = Path.Combine(layout.Root, "deepseek");
                    layout.Assets = new[] { "package.json", "cordis.patch.yml", "index.js", "client.js", Binary };
                    layout.Directories = new[] { "bin" };
                }
                else throw new ArgumentException("不支持的插件目标。", "app");
                layout.Folder = Path.Combine(layout.Parent, "lumapane");
                // Leave room for the longest asset and an adjacent transaction directory.
                if (layout.Root.Length + 64 >= 260) throw new PathTooLongException("请缩短插件目录路径。");
                ValidateDirectory(layout.Parent);
                return layout;
            }

            private static int Kind(string path)
            {
                FileAttributes attrs;
                try { attrs = File.GetAttributes(path); }
                catch (FileNotFoundException) { return 0; }
                catch (DirectoryNotFoundException) { return 0; }
                if ((attrs & FileAttributes.ReparsePoint) != 0) throw new IOException(Conflict);
                return (attrs & FileAttributes.Directory) == 0 ? 1 : 2;
            }

            internal static void ValidateDirectory(string path)
            {
                var chain = new Stack<string>();
                for (string folder = path; folder != null; folder = Path.GetDirectoryName(folder)) chain.Push(folder);
                foreach (var folder in chain)
                {
                    int kind = Kind(folder);
                    if (kind == 0) return;
                    if (kind != 2) throw new IOException(Conflict);
                }
            }

            [StructLayout(LayoutKind.Explicit, Size = 52)]
            private struct HandleInfo { [FieldOffset(40)] internal uint Links; }

            [DllImport("kernel32.dll")]
            private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out HandleInfo info);

            private static byte[] Read(string file, int limit, bool exclusive = false, bool original = false)
            {
                if (Kind(file) != 1 || (!original && (File.GetAttributes(file) & FileAttributes.ReadOnly) != 0))
                    throw new IOException(Conflict);
                using (var stream = new FileStream(file, FileMode.Open, exclusive ? FileAccess.ReadWrite : FileAccess.Read,
                    exclusive ? FileShare.None : FileShare.Read))
                {
                    HandleInfo info;
                    if (!GetFileInformationByHandle(stream.SafeFileHandle, out info) || (!original && info.Links != 1) ||
                        stream.Length == 0 || stream.Length > limit) throw new IOException(Conflict);
                    using (var reader = new BinaryReader(stream)) return reader.ReadBytes((int)stream.Length);
                }
            }

            private static byte[] Resource(string name)
            {
                using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (input == null || input.Length == 0 || input.Length > AssetLimit)
                        throw new InvalidDataException("缺少原生插件资源 " + name);
                    using (var reader = new BinaryReader(input)) return reader.ReadBytes((int)input.Length);
                }
            }

            private static string Hash(byte[] bytes)
            {
                using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
            }

            private static string FolderId(Layout layout)
            {
                return Hash(Encoding.UTF8.GetBytes(layout.Folder.ToUpperInvariant()));
            }

            private static byte[] Json(object value)
            {
                return Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(value));
            }

            // The location digest prevents treating a copied tree as a managed installation.
            // Reconstruct the entire receipt instead of parsing potentially modified paths.
            private static byte[] Encode(Layout layout, Dictionary<string, byte[]> files, string[] assets)
            {
                return Json(new {
                    format = "lumapane-native-v1", app = layout.App, location = FolderId(layout),
                    files = assets.Select(name => new { path = name, sha256 = Hash(files[name]) }).ToArray()
                });
            }

            private static byte[] PickerConfig(Layout layout, bool legacy)
            {
                string command = Path.Combine(layout.Folder, Binary);
                var args = new[] { "--mcp", "antigravity" };
                if (legacy) return Json(new { mcpServers = new { picker = new { command, args } } });
                // Only the public, no-argument opener is pre-registered. The
                // private view tool remains available to the MCP App alone.
                return Json(new { mcpServers = new { picker = new {
                    command, args, tools = new { open_lumapane = new { eager = true } }
                } } });
            }

            private static bool IsAg020(Layout layout, Dictionary<string, byte[]> files)
            {
                // Only accept the released 0.2.0 manifest (LF or CRLF) and the
                // exact location-bound picker command, in addition to its receipt.
                string digest = Hash(files["plugin.json"]);
                return (digest == "43FC04A914B199E146E4CDCAF422B7793A42C8E391AD3045EB3DE29E0AA8D075" ||
                        digest == "FCA5EE1A849BD9DAEACB36D57408DCE31D16CA5A13EDDB674C501C6A63D2B884") &&
                    files["mcp_config.json"].SequenceEqual(PickerConfig(layout, true));
            }

            private Dictionary<string, byte[]> Desired(Layout layout)
            {
                var files = new Dictionary<string, byte[]>();
                foreach (string name in layout.Assets)
                {
                    if (name == Binary) files.Add(name, Read(source, BinaryLimit, false, true));
                    else if (name == "mcp_config.json") files.Add(name, PickerConfig(layout, false));
                    else files.Add(name, Resource("LumaPane." + layout.App + "." + name.Replace('\\', '.')));
                }
                files.Add(Receipt, Encode(layout, files, layout.Assets));
                return files;
            }

            // Only enumerate known plugin subdirectories. An unknown sibling, nested folder,
            // hard link, or edited asset makes the entire transaction ineligible for removal.
            private static Dictionary<string, byte[]> Inspect(Layout layout, string folder, bool exclusive = false)
            {
                ValidateDirectory(folder);
                if (Kind(folder) == 0) return null;
                bool legacy = layout.App == "antigravity" && Kind(Path.Combine(folder, "skills")) == 0;
                var assets = legacy ? Ag020Assets : layout.Assets;
                var directories = legacy ? Ag020Directories : layout.Directories;
                var names = assets.Concat(new[] { Receipt }).ToArray();
                // Visit parents before children. Match only the immediate, exact
                // names at each level, including the intermediate skills folder.
                foreach (string dir in new[] { "" }.Concat(directories))
                {
                    string path = Path.Combine(folder, dir);
                    if (Kind(path) != 2) throw new IOException(Conflict);
                    var expected = new HashSet<string>(names.Concat(directories)
                        .Where(n => Path.GetDirectoryName(n) == dir).Select(Path.GetFileName), StringComparer.Ordinal);
                    foreach (string child in Directory.EnumerateFileSystemEntries(path))
                        if (!expected.Remove(Path.GetFileName(child))) throw new IOException(Conflict);
                    if (expected.Count != 0) throw new IOException(Conflict);
                }
                var files = new Dictionary<string, byte[]>();
                foreach (string name in names)
                    files.Add(name, Read(Path.Combine(folder, name), name == Binary ? BinaryLimit : AssetLimit, exclusive));
                if (!files[Receipt].SequenceEqual(Encode(layout, files, assets)) ||
                    (legacy && !IsAg020(layout, files))) throw new IOException(Conflict);
                return files;
            }

            private static bool Same(Dictionary<string, byte[]> current, Dictionary<string, byte[]> expected)
            {
                return current != null && current[Receipt].SequenceEqual(expected[Receipt]);
            }

            internal string State(string app)
            {
                try
                {
                    var layout = Resolve(app);
                    var current = Inspect(layout, layout.Folder);
                    if (current == null) return "missing";
                    return Same(current, Desired(layout)) ? "installed" : "outdated";
                }
                catch (Exception) { return "conflict"; }
            }

            internal void Install(string app) { Change(app, false); }
            internal void Remove(string app) { Change(app, true); }

            private void Change(string app, bool removing)
            {
                Layout layout = Resolve(app);
                bool first;
                using (var mutex = new Mutex(false, @"Local\LumaPane.Native.v1." + FolderId(layout), out first))
                {
                    if (!first) throw new IOException("另一个安装操作正在进行，请稍后重试。");
                    var current = Inspect(layout, layout.Folder);
                    if (removing && current == null) return;
                    var next = removing ? null : Desired(layout);
                    if (!removing && Same(current, next)) return;
                    if (current != null && String.Equals(Path.GetFullPath(source), Path.Combine(layout.Folder, Binary),
                        StringComparison.OrdinalIgnoreCase))
                        throw new IOException("请退出插件中的 LumaPane，从原解压目录重新启动后再更新或卸载。");
                    ChangeFolder(layout, current, next);
                }
            }

            private static string WorkFolder(Layout layout)
            {
                // Outside the host's skills/plugins discovery root. Keep all renames on one volume.
                return Path.Combine(layout.Root, ".lp-" + Guid.NewGuid().ToString("N").Substring(0, 24));
            }

            private void ChangeFolder(Layout layout, Dictionary<string, byte[]> current,
                Dictionary<string, byte[]> next)
            {
                string staged = null, retired = null;
                try
                {
                    if (next != null)
                    {
                        ValidateDirectory(layout.Parent);
                        Directory.CreateDirectory(layout.Parent);
                        ValidateDirectory(layout.Parent);
                        string path = WorkFolder(layout);
                        if (Kind(path) != 0) throw new IOException(Conflict);
                        Directory.CreateDirectory(path);
                        staged = path;
                        foreach (string child in layout.Directories)
                        {
                            string target = Path.Combine(staged, child);
                            ValidateDirectory(Path.GetDirectoryName(target));
                            Directory.CreateDirectory(target);
                        }
                        foreach (var file in next)
                        {
                            string target = Path.Combine(staged, file.Key);
                            ValidateDirectory(Path.GetDirectoryName(target));
                            using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            {
                                output.Write(file.Value, 0, file.Value.Length);
                                output.Flush(true);
                            }
                        }
                        if (!Same(Inspect(layout, staged), next)) throw new IOException(Conflict);
                    }
                    if (current != null)
                    {
                        // Open every prior file exclusively before withdrawing the plugin.
                        // A live MCP server or locked hook leaves the old installation intact.
                        if (!Same(Inspect(layout, layout.Folder, true), current)) throw new IOException(Conflict);
                        string path = WorkFolder(layout);
                        Directory.Move(layout.Folder, path);
                        retired = path;
                        if (!Same(Inspect(layout, retired), current)) throw new IOException(Conflict);
                    }
                    if (staged != null)
                    {
                        ValidateDirectory(layout.Parent);
#if LUMAPANE_TESTS
                        if (FailPromotion) throw new IOException("Simulated plugin promotion failure.");
#endif
                        Directory.Move(staged, layout.Folder);
                        staged = null;
                    }
                }
                catch
                {
                    if (retired != null)
                    {
                        ValidateDirectory(layout.Parent);
                        Directory.Move(retired, layout.Folder); // Never overwrite a newly created directory.
                    }
                    throw;
                }
                finally
                {
                    if (staged != null) Clean(layout, staged, next);
                }
                if (retired != null) Clean(layout, retired, current);
            }

            // No recursive deletion. A newly appeared or modified file stays on disk.
            private static void Clean(Layout layout, string folder, Dictionary<string, byte[]> snapshot)
            {
                ValidateDirectory(folder);
                foreach (var file in snapshot)
                {
                    string path = Path.Combine(folder, file.Key);
                    ValidateDirectory(Path.GetDirectoryName(path));
                    if (Kind(path) == 0) continue;
                    if (!Read(path, file.Value.Length, true).SequenceEqual(file.Value)) throw new IOException(Conflict);
                    File.Delete(path);
                }
                var directories = layout.App == "antigravity" && !snapshot.ContainsKey(AgSkill)
                    ? Ag020Directories : layout.Directories;
                foreach (var name in directories.Reverse())
                {
                    string path = Path.Combine(folder, name);
                    ValidateDirectory(Path.GetDirectoryName(path));
                    if (Kind(path) == 2) Directory.Delete(path, false);
                }
                Directory.Delete(folder, false);
            }
        }
    }
}
