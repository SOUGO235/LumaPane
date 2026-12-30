using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace LumaPane
{
    // DSH owns the desktop profile. Use its signed desktop launcher and the
    // same bundled CLI entry as dsh.cmd. Never rewrite cordis.yml or a lockfile.
    internal static class DeepSeekPlugin
    {
        internal const string Package = "dsh-plugin-lumapane";
        private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        private static readonly string Folder = Path.Combine(Home, @".lumapane\deepseek\lumapane");
        private static readonly string Profile = Path.Combine(Home, @".dsh\profiles\desktop");
        private const string Conflict = "DeepSeek 插件或配置不匹配，已保留原文件。";
        private const string Closed = "请先启动一次 DeepSeek Harness，然后完全退出再安装或卸载插件。";

        private static string Executable()
        {
            foreach (string root in new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) })
            {
                if (String.IsNullOrEmpty(root) || !Path.IsPathRooted(root)) continue;
                string file = Path.Combine(root, @"DeepSeek Harness\DeepSeek Harness.exe");
                if (File.Exists(file) && File.Exists(Path.Combine(Path.GetDirectoryName(file), @"resources\runtime\cli\bin\dsh.cmd")))
                    return file;
            }
            return null;
        }

        private static Dictionary<string, object> ObjectField(Dictionary<string, object> parent, string key)
        {
            object value;
            if (parent == null || !parent.TryGetValue(key, out value) || !(value is Dictionary<string, object>))
                throw new IOException(Conflict);
            return (Dictionary<string, object>)value;
        }

        // Read only bundle registration metadata. An existing different link
        // with the same package name must never be removed or overwritten.
        internal static string Registration(string profile, string folder)
        {
            NativePlugins.Installation.ValidateDirectory(profile);
            var manifest = new FileInfo(Path.Combine(profile, "package.json"));
            if (!manifest.Exists) return "unavailable";
            if (manifest.Length > 1024 * 1024 || (manifest.Attributes & FileAttributes.ReparsePoint) != 0)
                return "conflict";
            var data = new JavaScriptSerializer { RecursionLimit = 24, MaxJsonLength = 1024 * 1024 }
                .DeserializeObject(File.ReadAllText(manifest.FullName, new UTF8Encoding(false, true))) as Dictionary<string, object>;
            object name, priv, list;
            if (data == null || !data.TryGetValue("name", out name) || !Object.Equals(name, "dsh-profile-desktop") ||
                !data.TryGetValue("private", out priv) || !Object.Equals(priv, true) ||
                !ObjectField(ObjectField(data, "dsh"), "profile").TryGetValue("bundles", out list) || !(list is object[]))
                return "conflict";
            bool assigned = ((object[])list).Contains(Package);
            object spec;
            if (!ObjectField(data, "dependencies").TryGetValue(Package, out spec))
                return assigned ? "conflict" : "missing";
            string link = spec as string;
            if (link == null || !link.StartsWith("link:", StringComparison.Ordinal)) return "conflict";
            string relative = link.Substring(5).Replace('/', '\\');
            if (!String.Equals(Path.GetFullPath(Path.Combine(profile, relative)), folder, StringComparison.OrdinalIgnoreCase))
                return "conflict";
            return assigned ? "installed" : "disabled";
        }

        internal static string State()
        {
            if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DSH_HOME")) || Executable() == null)
                return "unavailable";
            string registration = Registration(Profile, Folder);
            if (registration == "conflict" || registration == "unavailable") return registration;
            string files = NativePlugins.State("deepseek");
            if (files == "conflict") return files;
            if (registration == "missing") return files == "missing" ? "missing" : "outdated";
            if (registration == "disabled") return registration;
            if (!File.Exists(Path.Combine(Profile, "node_modules", Package, "package.json"))) return "outdated";
            return files == "installed" ? files : "outdated";
        }

        internal static void Change(bool remove)
        {
            string state = State();
            if (state == "unavailable") throw new IOException(Closed);
            if (state == "conflict" || (!remove && state == "disabled")) throw new IOException(Conflict);
            if ((remove && state == "missing") || (!remove && state == "installed")) return;
            var processes = Process.GetProcessesByName("DeepSeek Harness");
            try
            {
                using (var self = Process.GetCurrentProcess())
                    if (processes.Any(p => p.SessionId == self.SessionId)) throw new IOException(Closed);
            }
            finally { foreach (var p in processes) p.Dispose(); }
            string registration = Registration(Profile, Folder);
            string exe = Executable();
            NativePlugins.Installation.ValidateDirectory(Path.GetDirectoryName(exe));
            if ((File.GetAttributes(exe) & FileAttributes.ReparsePoint) != 0) throw new IOException(Conflict);
            using (var image = File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (!Targets.TrustedPublisher(exe, "deepseek")) throw new IOException("无法验证 DeepSeek Harness 签名。");
                if (registration != "missing" && registration != "installed" && registration != "disabled")
                    throw new IOException(Conflict);
                if (!remove) NativePlugins.Install("deepseek");
                if ((remove && registration != "missing") ||
                    (!remove && (registration == "missing" || !File.Exists(Path.Combine(Profile, "node_modules", Package, "package.json")))))
                    Run(exe, remove);
                if (Registration(Profile, Folder) != (remove ? "missing" : "installed"))
                    throw new IOException("未能确认 DeepSeek 插件注册结果，请刷新。");
                if (remove && NativePlugins.State("deepseek") != "missing") NativePlugins.Remove("deepseek");
            }
        }

        private static void Run(string exe, bool remove)
        {
            string root = Path.GetDirectoryName(exe);
            string entry = Path.Combine(root, @"resources\app.asar\dsh\node_modules\@deepseek-ai\dsh-desktop-host\lib\cli.js");
            string action = remove ? "remove --config.offline=true --config.ignore-scripts=true " + Package :
                "add --offline --ignore-scripts \"" + Folder + "\"";
            var info = new ProcessStartInfo {
                FileName = exe, WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                Arguments = "--expose-internals \"" + entry + "\" plugin --profile desktop " + action,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
            };
            info.EnvironmentVariables.Remove("NODE_OPTIONS");
            info.EnvironmentVariables.Remove("NODE_PATH");
            info.EnvironmentVariables["ELECTRON_RUN_AS_NODE"] = "1";
            info.EnvironmentVariables["DSH_TELEMETRY_DISABLED"] = "1";
            info.EnvironmentVariables["npm_config_offline"] = "true";
            info.EnvironmentVariables["CI"] = "1";
            using (var proc = Process.Start(info))
            {
                proc.StandardInput.Close();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                if (!proc.WaitForExit(60000))
                    throw new IOException("DeepSeek 安装命令还未结束，请稍后刷新状态。");
                if (proc.ExitCode != 0) throw new IOException("DeepSeek 离线插件管理命令失败。请完全退出客户端后重试。");
            }
        }
    }
}
