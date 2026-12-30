using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace LumaPane
{
    // Read-only hint for selecting the same project that Wallpaper Engine has
    // saved for this Windows user. Never execute or open a path from config.json.
    internal static class DesktopSelection
    {
        internal static HashSet<string> Read(Library library)
        {
            var empty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (String.IsNullOrEmpty(library.Engine)) return empty;
            try
            {
                string file = Path.Combine(Path.GetDirectoryName(library.Engine), "config.json");
                var info = new FileInfo(file);
                if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > 16 * 1024 * 1024) return empty;
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length > 16 * 1024 * 1024) return empty;
                    using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                        return Match(reader.ReadToEnd(), Environment.UserName, library.Items);
                }
            }
            catch (Exception) { return empty; }
        }

        internal static HashSet<string> Match(string text, string user, IList<Wallpaper> items)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var parser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024, RecursionLimit = 96 };
            var root = parser.DeserializeObject(text) as Dictionary<string, object>;
            if (root == null || String.IsNullOrWhiteSpace(user)) return paths;
            var data = root.FirstOrDefault(p => String.Equals(p.Key, user, StringComparison.OrdinalIgnoreCase))
                .Value as Dictionary<string, object>;
            foreach (var name in new[] { "general", "wallpaperconfig", "selectedwallpapers" })
            {
                object child;
                if (data == null || !data.TryGetValue(name, out child)) return paths;
                data = child as Dictionary<string, object>;
            }
            if (data == null) return paths;
            var folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
                if (!String.IsNullOrEmpty(item.Project)) folders[Path.GetDirectoryName(item.Project)] = item.Project;
            foreach (var value in data.Values)
            {
                var obj = value as Dictionary<string, object>;
                object raw;
                if (obj == null || !obj.TryGetValue("file", out raw) || !(raw is string)) continue;
                string path = ((string)raw).Replace('/', '\\');
                if (path.Length < 4 || path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0) continue;
                try
                {
                    string dir = Path.GetDirectoryName(Path.GetFullPath(path));
                    for (int i = 0; !String.IsNullOrEmpty(dir) && i < 8; i++, dir = Path.GetDirectoryName(dir))
                    {
                        string project;
                        if (folders.TryGetValue(dir, out project)) { paths.Add(project); break; }
                    }
                }
                catch (Exception) { }
            }
            return paths;
        }
    }
}
