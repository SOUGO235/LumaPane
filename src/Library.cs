using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace LumaPane
{
    public sealed class Wallpaper
    {
        public string Title = "", Project = "", Preview = "", Kind = "unknown";
        public string Source = "custom", Id = "", Dependency = "", DependencyProject = "";
        public string Revision = "";
        public bool CanPlay, RequiresWebConsent;
        public string Reason = "";
    }

    // Discovery is read-only. Never load wallpaper code or pass a media file to a shell.
    public sealed class Library
    {
        public List<Wallpaper> Items = new List<Wallpaper>();
        public List<string> Errors = new List<string>();
        public string Engine = "";

        private const int MetadataLimit = 4 * 1024 * 1024;
        private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
        private static readonly string[] Binaries = { "wallpaper64.exe", "wallpaper32.exe" };
        private static readonly Regex LibraryPath = new Regex(
            "\"(?:path|[0-9]+)\"\\s*\"([A-Za-z]:[\\\\/][^\"\\r\\n]*)\"",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private readonly HashSet<string> seen = new HashSet<string>(Paths);
        private readonly Dictionary<string, int> visited = new Dictionary<string, int>(Paths);
        private readonly List<KeyValuePair<string, string>> pending = new List<KeyValuePair<string, string>>();

        public static Library Scan(string engineOverride, string[] extraRoots)
        {
            List<string> engines = new List<string>();
            List<string> steam = new List<string>();
            int session;
            using (Process own = Process.GetCurrentProcess()) session = own.SessionId;
            foreach (string binary in Binaries)
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(binary)))
                    {
                        using (p)
                        {
                            try { if (p.SessionId == session) AddPath(engines, p.MainModule.FileName); }
                            catch (Exception) { } // Process exited or is inaccessible.
                        }
                    }
                }
                catch (Exception) { }
            }
            const string uninstall = @"HKEY_LOCAL_MACHINE\SOFTWARE\";
            foreach (string view in new[] { "", @"WOW6432Node\" })
            {
                AddPath(engines, RegistryString(uninstall + view +
                    @"Microsoft\Windows\CurrentVersion\Uninstall\Steam App 431960", "InstallLocation"));
                AddPath(steam, RegistryString(uninstall + view + @"Valve\Steam", "InstallPath"));
            }
            AddPath(steam, RegistryString(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath"));
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!String.IsNullOrEmpty(programFiles)) AddPath(steam, Path.Combine(programFiles, "Steam"));
            return ScanLocations(engineOverride, engines, steam, extraRoots);
        }

        private static string RegistryString(string key, string value)
        {
            try { return Registry.GetValue(key, value, null) as string; }
            catch (Exception) { return null; }
        }

        // Separate discovery from enumeration so tests can use isolated fake Steam libraries.
        internal static Library ScanLocations(string engineOverride, List<string> engines,
            List<string> steam, string[] extraRoots)
        {
            Library result = new Library();
            List<string> installations = new List<string>();
            List<string> libraries = new List<string>();
            bool manual = !String.IsNullOrWhiteSpace(engineOverride);
            if (manual)
            {
                result.Engine = FindExecutable(engineOverride);
                if (result.Engine.Length == 0)
                    result.Errors.Add("指定的引擎无效。请选择 Wallpaper Engine 安装目录或 wallpaper32.exe、wallpaper64.exe。");
                else AddPath(installations, Path.GetDirectoryName(result.Engine));
            }
            foreach (string entry in engines)
            {
                string exe = FindExecutable(entry);
                if (exe.Length == 0) continue;
                if (!manual && result.Engine.Length == 0) result.Engine = exe;
                AddPath(installations, Path.GetDirectoryName(exe));
            }
            foreach (string folder in installations)
            {
                DirectoryInfo common = Directory.GetParent(folder);
                if (common != null && Paths.Equals(common.Name, "common") && common.Parent != null
                    && Paths.Equals(common.Parent.Name, "steamapps") && common.Parent.Parent != null)
                    AddPath(libraries, common.Parent.Parent.FullName);
            }
            foreach (string folder in steam) AddPath(libraries, folder);
            foreach (string folder in libraries.ToArray())
            {
                foreach (string child in new[] { "steamapps", "config" })
                {
                    string vdf = Path.Combine(folder, child, "libraryfolders.vdf");
                    if (!RegularFile(vdf)) continue;
                    try
                    {
                        foreach (Match m in LibraryPath.Matches(ReadMetadata(vdf)))
                            AddPath(libraries, m.Groups[1].Value.Replace(@"\\", @"\"));
                    }
                    catch (Exception) { result.Errors.Add("无法读取 Steam 库列表，已继续扫描已知目录。"); }
                }
            }
            foreach (string folder in libraries)
            {
                string apps = Path.Combine(folder, "steamapps");
                string installation = Path.Combine(apps, "common", "wallpaper_engine");
                AddPath(installations, installation);
                if (!manual && result.Engine.Length == 0) result.Engine = FindExecutable(installation);
                result.Visit(Path.Combine(apps, "workshop", "content", "431960"), "workshop", 1);
            }
            foreach (string folder in installations)
            {
                string projects = Path.Combine(folder, "projects");
                result.Visit(Path.Combine(projects, "defaultprojects"), "default", 1);
                result.Visit(Path.Combine(projects, "myprojects"), "local", 8);
                result.Visit(Path.Combine(projects, "backup"), "local", 8);
            }
            if (extraRoots != null)
            {
                foreach (string root in extraRoots)
                {
                    if (String.IsNullOrWhiteSpace(root)) continue;
                    string path = LocalPath(root);
                    if (RegularDirectory(path) && path.Length > 3) result.Visit(path, "custom", 8);
                    else if (RegularFile(path) && ProjectPath(path).Length != 0)
                        result.AddProject(ProjectPath(path), "custom");
                    else result.Errors.Add("额外路径无效或不可访问，请选择本地项目文件夹或 project.json。");
                }
            }
            result.ReadProjects();
            result.ResolveDependencies();
            result.Items.Sort(delegate(Wallpaper a, Wallpaper b)
            {
                int order = StringComparer.CurrentCultureIgnoreCase.Compare(a.Title, b.Title);
                return order != 0 ? order : Paths.Compare(a.Project, b.Project);
            });
            return result;
        }

        private static void AddPath(List<string> list, string value)
        {
            string path = LocalPath(value);
            if (path.Length != 0 && !list.Exists(p => Paths.Equals(p, path))) list.Add(path);
        }

        private static string FindExecutable(string candidate)
        {
            string path = LocalPath(candidate);
            if (RegularDirectory(path))
            {
                foreach (string binary in Binaries)
                {
                    string exe = Path.Combine(path, binary);
                    if (RegularFile(exe)) return exe;
                }
            }
            else if (RegularFile(path))
            {
                foreach (string binary in Binaries)
                    if (Paths.Equals(Path.GetFileName(path), binary)) return path;
            }
            return "";
        }

        private void Visit(string directory, string source, int depth)
        {
            // A folder reached at one root's depth limit can itself be another
            // selected root. Revisit it only when we can search further.
            int previous;
            if (visited.TryGetValue(directory, out previous) && previous >= depth) return;
            if (!RegularDirectory(directory)) return;
            visited[directory] = depth;
            try
            {
                string manifest = Path.Combine(directory, "project.json");
                if (File.Exists(manifest))
                {
                    AddProject(manifest, source);
                    return; // Ignore nested assets and example projects inside a wallpaper.
                }
                if (depth <= 0) return;
                foreach (string child in Directory.EnumerateDirectories(directory))
                {
                    if (Paths.Equals(Path.GetFileName(directory), "projects") &&
                        Paths.Equals(Path.GetFileName(child), "templates")) continue;
                    Visit(child, source, depth - 1);
                }
            }
            catch (Exception) { Errors.Add("无法读取某个壁纸目录，已继续扫描其他目录。"); }
        }

        private void AddProject(string project, string source)
        {
            if (seen.Add(project)) pending.Add(new KeyValuePair<string, string>(project, source));
        }

        private void ReadProjects()
        {
            // Enumeration is still ordered, including the tie-breaker for
            // duplicate dependency IDs. Only independent project reads overlap.
            // Bound simultaneous manifest buffers and JSON object graphs,
            // especially on 32-bit runtimes. Avoid scheduling tiny scans.
            int workers = Math.Min(Environment.ProcessorCount, Environment.Is64BitProcess ? 6 : 2);
            if (pending.Count < 12 || workers <= 1)
            {
                foreach (var work in pending) Items.Add(ReadProject(work.Key, work.Value));
            }
            else
            {
                var items = new Wallpaper[pending.Count];
                var options = new ParallelOptions { MaxDegreeOfParallelism = workers, TaskScheduler = TaskScheduler.Default };
                Parallel.For(0, items.Length, options, i =>
                {
                    var work = pending[i];
                    items[i] = ReadProject(work.Key, work.Value);
                });
                Items.AddRange(items);
            }
            pending.Clear();
            pending.TrimExcess();
        }

        public static Wallpaper Inspect(string project, string source)
        {
            return Inspect(project, source, null);
        }

        public static Wallpaper Inspect(string project, string source, string dependencyProject)
        {
            Wallpaper item = ReadProject(ProjectPath(project), source);
            if (item.Kind == "preset" && item.Dependency.Length != 0)
            {
                string manifest = ProjectPath(dependencyProject);
                if (String.IsNullOrWhiteSpace(dependencyProject))
                {
                    DirectoryInfo parent = Directory.GetParent(Path.GetDirectoryName(item.Project));
                    if (parent != null) manifest = Path.Combine(parent.FullName, item.Dependency, "project.json");
                }
                if (RegularFile(manifest) && Path.GetFileName(Path.GetDirectoryName(manifest)) == item.Dependency)
                    BindPreset(item, ReadProject(manifest, "workshop"));
            }
            return item;
        }

        private void ResolveDependencies()
        {
            Dictionary<string, Wallpaper> installed = new Dictionary<string, Wallpaper>();
            foreach (Wallpaper item in Items)
            {
                // Never trust workshopid from an unrelated project to stand in for a dependency.
                if (item.Id.Length != 0 && Path.GetFileName(Path.GetDirectoryName(item.Project)) == item.Id
                    && !installed.ContainsKey(item.Id)) installed.Add(item.Id, item);
            }
            foreach (Wallpaper item in Items)
            {
                Wallpaper dependency;
                if (item.Kind == "preset" && installed.TryGetValue(item.Dependency, out dependency))
                    BindPreset(item, dependency);
            }
        }

        private static void BindPreset(Wallpaper item, Wallpaper dependency)
        {
            if (!dependency.CanPlay || dependency.Kind == "preset" || dependency.Id != item.Dependency)
            {
                item.Reason = "预设依赖无效或无法安全播放。";
                return;
            }
            item.DependencyProject = dependency.Project;
            item.RequiresWebConsent = dependency.RequiresWebConsent;
            item.Revision = Fingerprint(item.Revision, dependency.Revision);
            try
            {
                BuildPreset(item, true);
                item.Reason = "";
                item.CanPlay = true;
            }
            catch (InvalidDataException ex) { item.Reason = ex.Message; }
        }

        // Return plain JSON only. The command sender adds Wallpaper Engine's RAW delimiters
        // and the unique window name. Never forward untrusted Workshop JSON verbatim.
        public static string PresetValues(Wallpaper item)
        {
            return BuildPreset(item, false);
        }

        private static string BuildPreset(Wallpaper item, bool binding)
        {
            if (item == null || item.Kind != "preset" || String.IsNullOrEmpty(item.DependencyProject))
                throw new InvalidDataException("预设或依赖无效。");
            Dictionary<string, object> presetData, baseData;
            Wallpaper fresh = ReadProject(ProjectPath(item.Project), item.Source, out presetData);
            Wallpaper basis = ReadProject(ProjectPath(item.DependencyProject), "workshop", out baseData);
            if (fresh.Kind != "preset" || fresh.Dependency.Length == 0 || fresh.Dependency != item.Dependency ||
                !basis.CanPlay || basis.Id != fresh.Dependency || basis.RequiresWebConsent != item.RequiresWebConsent ||
                Path.GetFileName(Path.GetDirectoryName(basis.Project)) != fresh.Dependency)
                throw new InvalidDataException("预设或依赖已变化，请重新扫描。");
            string pairRevision = Fingerprint(fresh.Revision, basis.Revision);
            if (binding && pairRevision != item.Revision)
                throw new InvalidDataException("扫描时预设或依赖发生变化，请重新扫描。");
            var props = Value(Value(baseData, "general") as Dictionary<string, object>,
                "properties") as Dictionary<string, object>;
            var preset = Value(presetData, "preset") as Dictionary<string, object>;
            var values = new Dictionary<string, object>();
            var media = new List<string>();
            foreach (var pair in preset)
            {
                if (!Regex.IsMatch(pair.Key, @"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,127}\z") ||
                    pair.Key == "__type" || pair.Key == "__proto__" || pair.Key == "prototype" || pair.Key == "constructor")
                    continue;
                var wrapper = pair.Value as Dictionary<string, object>;
                object value = wrapper == null ? pair.Value : Value(wrapper, "value");
                var definition = Value(props, pair.Key) as Dictionary<string, object>;
                string kind = pair.Key == "audioprocessing" ? "bool" : Text(definition, "type").ToLowerInvariant();
                object safe = PresetProperty(kind, value, Path.GetDirectoryName(fresh.Project));
                if (safe == null) continue;
                values.Add(pair.Key, safe);
                if (kind == "file") media.Add(pair.Key + ":" + FileStamp((string)safe));
            }
            if (values.Count == 0) throw new InvalidDataException("预设没有可安全应用的属性。");
            string json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue }.Serialize(values);
            if (json.Length > 26000) throw new InvalidDataException("预设参数超出命令行长度限制。");
            media.Sort(StringComparer.Ordinal);
            string resolved = Fingerprint(pairRevision, String.Join("\n", media));
            if (binding) item.Revision = resolved;
            else if (item.Revision != resolved)
                throw new InvalidDataException("预设或依赖已变化，请重新扫描。");
            return json;
        }

        private static object PresetProperty(string kind, object value, string folder)
        {
            if (value is bool) return kind == "bool" || kind == "combo" ? value : null;
            if (value is int || value is long || value is decimal || value is double)
            {
                if (kind != "slider" && kind != "combo") return null;
                double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                return Double.IsNaN(number) || Double.IsInfinity(number) ? null : value;
            }
            string text = value as string;
            if (String.IsNullOrWhiteSpace(text) || text.Length > 2048) return null;
            if (kind == "file")
            {
                string path = ChildPath(folder, text);
                if (!RegularFile(path) || !Regex.IsMatch(path,
                    @"\.(?:jpe?g|png|bmp|gif|webp|avif|mp4|webm|wav|mp3|ogg|flac)\z",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
                text = path.Replace('\\', '/');
            }
            else if (kind == "color")
            {
                if (!Regex.IsMatch(text, @"\A[0-9.]+(?: [0-9.]+){2,3}\z")) return null;
            }
            else if (kind != "combo" || text.IndexOfAny(new[] { '/', '\\', ':' }) >= 0) return null;
            // Exclude delimiters and switch-like tokens even when they occur in a valid local filename.
            if (Regex.IsMatch(text, @"[\p{Cc}""]|RAW~\(|\)~END|(?:\A|\s)-[a-z]",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
            return text;
        }

        private static Wallpaper ReadProject(string project, string source)
        {
            Dictionary<string, object> data;
            return ReadProject(project, source, out data);
        }

        private static Wallpaper ReadProject(string project, string source, out Dictionary<string, object> data)
        {
            data = null;
            Wallpaper item = new Wallpaper();
            if (source == "default" || source == "local" || source == "workshop") item.Source = source;
            item.Project = project;
            item.Title = "无效的壁纸";
            item.Reason = "找不到有效的本地 project.json。";
            if (!RegularFile(project) || !Paths.Equals(Path.GetFileName(project), "project.json")) return item;
            try
            {
                string folder = Path.GetDirectoryName(project);
                string name = Path.GetFileName(folder);
                item.Title = name;
                item.Id = NumericId(name);
                JavaScriptSerializer parser = new JavaScriptSerializer { MaxJsonLength = MetadataLimit, RecursionLimit = 64 };
                byte[] manifest = ReadBytes(project);
                string json = Decode(manifest);
                data = parser.DeserializeObject(json) as Dictionary<string, object>;
                ValidateRootKeys(json, data);
                string title = Text(data, "title");
                if (title.Length > 512) title = title.Substring(0, Char.IsHighSurrogate(title[511]) ? 511 : 512);
                title = Regex.Replace(title, @"[\p{Cc}\u202a-\u202e\u2066-\u2069]+", " ").Trim();
                if (title.Length != 0) item.Title = title;
                if (item.Id.Length == 0) item.Id = NumericId(Value(data, "workshopid"));
                string preview = ChildPath(folder, Text(data, "preview"));
                if (RegularFile(preview) && new FileInfo(preview).Length <= 32L * 1024 * 1024)
                {
                    switch (Path.GetExtension(preview).ToLowerInvariant())
                    {
                        case ".jpg": case ".jpeg": case ".gif": case ".png": case ".bmp": case ".webp":
                            item.Preview = preview;
                            break;
                    }
                }

                // Preview-only projects also need an identity for cache invalidation.
                // Source labels may differ between a Steam scan and a manual inspection.
                item.Revision = Fingerprint(project.ToUpperInvariant(), Digest(manifest), FileStamp(item.Preview));

                if ((data.ContainsKey("type") && !(data["type"] is string)) ||
                    (data.ContainsKey("file") && !(data["file"] is string))) throw new InvalidDataException();
                string type = Text(data, "type").Trim().ToLowerInvariant();
                string file = Text(data, "file");
                if (type == "application" || type == "app" || FileKind(file) == "application")
                {
                    item.Kind = "application";
                    item.Reason = "应用程序壁纸可执行外部代码，已禁止启动。";
                    return item;
                }
                if (type == "preset" || data.ContainsKey("dependency") || data.ContainsKey("preset"))
                {
                    item.Kind = "preset";
                    item.Reason = "预设格式无效。";
                    if ((type.Length != 0 && type != "preset") || file.Length != 0 ||
                        !(Value(data, "preset") is Dictionary<string, object>)) return item;
                    item.Dependency = NumericId(Value(data, "dependency"));
                    if (item.Dependency.Length != 0) item.Reason = "请先安装此预设依赖的工坊壁纸。";
                    return item;
                }
                if (type.Length == 0) type = FileKind(file); // Some older built-in scenes omit type.
                item.Reason = "暂不支持此壁纸类型。";
                if (type != "scene" && type != "web" && type != "video") return item;
                item.Kind = type;
                item.RequiresWebConsent = type == "web";
                item.Reason = "壁纸入口文件的类型或路径无效。";
                string entry = ChildPath(folder, file);
                if (entry.Length == 0 || FileKind(file) != type || Paths.Equals(entry, project)) return item;
                // In packaged Workshop scenes, file names a JSON entry *inside* scene.pkg.
                string package = Path.Combine(folder, "scene.pkg");
                bool packed = type == "scene" && Paths.Equals(Path.GetExtension(file), ".json") && RegularFile(package);
                if (!IsRegular(entry, false, packed))
                {
                    item.Reason = "入口文件缺失或不可访问，可能尚未下载完成。";
                    return item;
                }
                item.Revision = Fingerprint(item.Revision, FileStamp(entry, type == "web", packed),
                    packed ? FileStamp(package) : "");
                item.CanPlay = true;
                item.Reason = "";
            }
            catch (Exception) { item.Reason = "项目清单无法读取、格式损坏或过大。"; }
            return item;
        }

        private static void ValidateRootKeys(string json, Dictionary<string, object> data)
        {
            // JavaScriptSerializer silently overwrites duplicate keys. The renderer might
            // use the first file/type instead. Reject ambiguous top-level declarations.
            if (data == null || new HashSet<string>(data.Keys, Paths).Count != data.Count)
                throw new InvalidDataException();
            int depth = 0, keys = 0;
            bool quoted = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (quoted && c == '\\') { i++; continue; }
                if (c == '"') { quoted = !quoted; continue; }
                if (quoted) continue;
                if (c == '\'') throw new InvalidDataException();
                if (c == '{' || c == '[') depth++;
                else if (c == '}' || c == ']') depth--;
                else if (c == ':' && depth == 1) keys++;
            }
            if (keys != data.Count || quoted || depth != 0) throw new InvalidDataException();
        }

        private static object Value(Dictionary<string, object> data, string key)
        {
            object value;
            return data != null && data.TryGetValue(key, out value) ? value : null;
        }

        private static string Text(Dictionary<string, object> data, string key)
        {
            return Value(data, key) as string ?? "";
        }

        private static string NumericId(object value)
        {
            string id = Convert.ToString(value, CultureInfo.InvariantCulture);
            ulong number;
            return !String.IsNullOrEmpty(id) && id[0] != '0' &&
                UInt64.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
                number.ToString(CultureInfo.InvariantCulture) == id ? id : "";
        }

        private static string FileKind(string file)
        {
            if (String.IsNullOrEmpty(file)) return "unknown";
            switch (Path.GetExtension(file).ToLowerInvariant())
            {
                case ".json": case ".pkg": return "scene";
                case ".html": case ".htm": return "web";
                case ".mp4": case ".webm": case ".avi": case ".mkv": case ".mov":
                case ".wmv": case ".m4v": case ".mpg": case ".mpeg": case ".ogv":
                    return "video";
                case ".exe": case ".scr": case ".bat": case ".cmd": case ".com":
                case ".msi": case ".dll": case ".ps1": case ".vbs": case ".lnk": case ".hta":
                    return "application";
                default: return "unknown";
            }
        }

        // These are local change tokens, not signatures. Large media, previews,
        // scene packages and unreferenced web assets are never read for indexing.
        private static string Fingerprint(params string[] parts)
        {
            return Digest(Encoding.UTF8.GetBytes(String.Join("\0", parts)));
        }

        private static string Digest(byte[] bytes)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "");
        }

        // Call only for paths already checked by IsRegular. A packed scene can
        // name an internal JSON entry that does not exist on the filesystem.
        private static string FileStamp(string path, bool web = false, bool packed = false)
        {
            if (String.IsNullOrEmpty(path)) return "";
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists && packed) return "packed";
                string stamp = String.Format(CultureInfo.InvariantCulture, "{0}:{1}",
                    file.Length, file.LastWriteTimeUtc.Ticks);
                // Detect same-size, same-mtime replacements for ordinary HTML entry points.
                if (web && file.Length <= MetadataLimit) stamp += ":" + Digest(ReadBytes(path));
                return stamp;
            }
            catch (IOException ex) { throw new InvalidDataException("请在壁纸文件更新后重新扫描。", ex); }
            catch (UnauthorizedAccessException ex) { throw new InvalidDataException("无法访问壁纸文件。", ex); }
        }

        private static string ReadMetadata(string path)
        {
            return Decode(ReadBytes(path));
        }

        private static string Decode(byte[] bytes)
        {
            return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
        }

        private static byte[] ReadBytes(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long length = stream.Length;
                if (length > MetadataLimit) throw new InvalidDataException();
                byte[] bytes = new byte[(int)length];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int count = stream.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) throw new EndOfStreamException();
                    offset += count;
                }
                return bytes;
            }
        }

        private static string ProjectPath(string value)
        {
            string path = LocalPath(value);
            if (path.Length == 0) return "";
            if (RegularDirectory(path)) return Path.Combine(path, "project.json");
            if (Paths.Equals(Path.GetFileName(path), "project.json")) return path;
            string kind = FileKind(path);
            if (kind != "video" && kind != "scene" && kind != "web") return "";
            string sibling = Path.Combine(Path.GetDirectoryName(path), "project.json");
            return RegularFile(sibling) ? sibling : "";
        }

        // Reject device paths, UNC shares and alternate data streams before probing the filesystem.
        private static string LocalPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return "";
            try
            {
                path = path.Trim().Trim('"').Replace('/', '\\');
                if (path.Length < 3 || path[1] != ':' || path[2] != '\\' ||
                    path.IndexOf(':', 2) >= 0 || !Char.IsLetter(path[0])) return "";
                path = Path.GetFullPath(path);
                return path.Length > 3 ? path.TrimEnd('\\') : path;
            }
            catch (Exception) { return ""; }
        }

        private static string ChildPath(string folder, string relative)
        {
            if (String.IsNullOrWhiteSpace(relative) || relative.Length > 32767) return "";
            try
            {
                relative = relative.Replace('/', '\\');
                if (relative[0] == '\\' || relative.IndexOf(':') >= 0) return "";
                foreach (string part in relative.Split('\\'))
                {
                    if (part == ".") continue;
                    if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") ||
                        part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                        Regex.IsMatch(part, @"^(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\.|$)",
                            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return "";
                }
                string full = LocalPath(Path.Combine(folder, relative));
                return full.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ? full : "";
            }
            catch (Exception) { return ""; }
        }

        private static bool RegularDirectory(string path)
        {
            return IsRegular(path, true);
        }

        private static bool RegularFile(string path)
        {
            return IsRegular(path, false);
        }

        private static bool IsRegular(string path, bool directory, bool allowMissing = false)
        {
            if (String.IsNullOrEmpty(path)) return false;
            try
            {
                // Check ancestors first. A link in the middle can escape an otherwise safe project.
                for (int i = path.IndexOf('\\', 3); i >= 0; i = path.IndexOf('\\', i + 1))
                {
                    FileAttributes parent = File.GetAttributes(path.Substring(0, i));
                    if ((parent & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != FileAttributes.Directory)
                        return false;
                }
                FileAttributes attrs = File.GetAttributes(path);
                return (attrs & FileAttributes.ReparsePoint) == 0 &&
                    ((attrs & FileAttributes.Directory) != 0) == directory;
            }
            catch (FileNotFoundException) { return allowMissing; }
            catch (DirectoryNotFoundException) { return allowMissing; }
            catch (Exception) { return false; }
        }
    }
}
