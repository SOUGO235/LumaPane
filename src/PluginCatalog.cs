using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumaPane
{
    // All plugin requests enter here before the host handles an action.
    // Query is deliberately read-only, including for post-action status replies.
    internal static class PluginCatalog
    {
        private const int MaxCount = 8;
        private const int ImageBudget = 700 * 1024; // leaves room for JSON, titles and escaping
        private static readonly PreviewCache Previews = new PreviewCache();
        private static readonly string[] Actions = { "library", "status", "apply", "opacity", "lighting", "base",
            "surface", "appearance", "palette", "audio", "quality", "clear", "pause", "resume", "open", "favorite" };
        private static readonly string[] SurfaceFields = { "shade", "area", "sidebar", "bubble", "blur",
            "fps", "composer", "topbar", "toolsOpacity" };
        private static readonly string[] RegionFields = { "regionSide", "regionTop", "regionBottom" };
        private static readonly string[] Kinds = { "all", "desktop", "scene", "web", "video", "preset", "star" };
        private static readonly Regex PathLike = new Regex(
            @"\\|[a-zA-Z]:/|//|(?:^|[\s\(\[='""~])/(?!\s)|(?:^|\s)\.\.?/|%[a-zA-Z_][a-zA-Z0-9_]*%",
            RegexOptions.CultureInvariant);

        private static string Text(Dictionary<string, object> request, string key, string fallback)
        {
            object value;
            return request.TryGetValue(key, out value) ? value as string : fallback;
        }

        private static bool Revision(string value)
        {
            return value != null && value.Length == 64 && value.All(Uri.IsHexDigit);
        }

        private static bool InRange(object value, int minimum, int maximum)
        {
            // Never coerce booleans, floats, numeric strings or JSON objects into integers.
            return value is int && (int)value >= minimum && (int)value <= maximum;
        }

        private static bool SearchText(string value)
        {
            if (value == null || value.Length > 160) return false;
            for (int i = 0; i < value.Length; i++)
            {
                if (Char.IsControl(value[i])) return false;
                if (!Char.IsSurrogate(value[i])) continue;
                if (!Char.IsSurrogatePair(value, i)) return false;
                i++;
            }
            return true;
        }

        private static bool SurfaceTarget(string host, string target)
        {
            return target == host && (host == "codex" || host == "antigravity");
        }

        internal static bool OptionalSurfaceField(string name)
        {
            return name == "fps" || name == "composer" || name == "topbar" || name == "toolsOpacity";
        }

        internal static string Validate(string host, Dictionary<string, object> request)
        {
            if (host != "codex" && host != "claude" && host != "antigravity") return "不支持此客户端。";
            if (request == null) return "缺少请求。";
            string action = Text(request, "action", null);
            if (!Actions.Contains(action)) return "操作无效。";
            string target = Text(request, "target", host);
            if (target != host && target != "terminal") return "只能控制当前客户端或手动绑定的终端。";
            if (action == "appearance")
            {
                object value;
                string mode = Text(request, "appearanceMode", null);
                return target == host && request.Count == 6 && request.ContainsKey("target") &&
                    Revision(Text(request, "id", null)) && (mode != "surface" || SurfaceTarget(host, target)) &&
                    request.TryGetValue("value", out value) && Appearance.Valid(mode, Text(request, "field", null), value)
                    ? "" : "请指定当前客户端和壁纸，每次只调一项有效的分区或文字颜色设置。";
            }
            if (action == "audio" || action == "quality")
            {
                // Playback settings are independent of the selected wallpaper and appearance mode.
                if (!request.ContainsKey("target") || request.Count != 3)
                    return "请明确指定目标客户端或终端，每次只调整一项播放设置。";
                object setting;
                if (action == "quality")
                    return request.TryGetValue("resolution", out setting) && setting is int &&
                        Preferences.ValidResolution((int)setting) ? "" : "分辨率必须为 1280、1920、2560 或 3840。";
                if (request.TryGetValue("volume", out setting))
                    return InRange(setting, 0, 100) ? "" : "音量必须是 0 至 100 的整数。";
                return request.TryGetValue("muted", out setting) && setting is bool ? "" : "静音开关必须为布尔值。";
            }
            if (action == "palette")
                return host == "claude" && target == "claude" && request.ContainsKey("target") &&
                    request.Count==3 && Revision(Text(request,"id",null)) ? "" : "封面配色仅供 Claude Code 桌面面板使用。";
            bool needsId = action == "apply" || action == "favorite" || action == "opacity" ||
                action == "lighting" || action == "base" || action == "surface";
            if (needsId && !Revision(Text(request, "id", null)))
                return "请使用壁纸库返回的项目标识。";
            if (action == "opacity" && !request.ContainsKey("strength")) return "请选择壁纸不透明度。";
            if (action == "lighting" && (!request.ContainsKey("target") || !request.ContainsKey("lightBoost")))
                return "请指定浅色增强的目标和开关。";
            if (action == "base" && !request.ContainsKey("target")) return "请指定壁纸打底的目标客户端。";
            bool hasRegions = RegionFields.Any(request.ContainsKey);
            bool hasBase = hasRegions || action == "base" || request.ContainsKey("baseMode") ||
                request.ContainsKey("panelOpacity") || request.ContainsKey("darkBase");
            bool hasSurface = action == "surface" || SurfaceFields.Any(request.ContainsKey);
            if (hasSurface)
            {
                if ((action != "surface" && action != "apply") || !request.ContainsKey("target") ||
                    !SurfaceTarget(host, target)) return "页面分层仅支持当前 Codex 或 Antigravity 客户端。";
                if (host != "codex" && request.ContainsKey("toolsOpacity")) return "工具面板底色仅支持 Codex。";
                if (hasBase || request.ContainsKey("strength") || request.ContainsKey("lightBoost"))
                    return "页面分层不能与壁纸打底、壁纸不透明度或浅色增强同时设置。";
                foreach (string name in SurfaceFields)
                {
                    object number;
                    if (!request.TryGetValue(name, out number))
                    {
                        if (OptionalSurfaceField(name)) continue;
                        return "请同时指定五项基础页面分层参数。";
                    }
                    if (name == "fps")
                    {
                        if (!(number is int) || !Profile.ValidFps((int)number))
                            return "页面帧率上限必须是 15、24、30、45 或 60。";
                        continue;
                    }
                    if (!InRange(number, 0, name == "blur" ? 16 : 100))
                        return name == "blur" ? "模糊程度必须是 0 至 16 的整数。" : "分层不透明度必须是 0 至 100 的整数。";
                }
            }
            if (hasBase)
            {
                if (action != "base" && action != "apply") return "此操作不支持壁纸打底选项。";
                if (target == "terminal") return "终端不支持壁纸打底。";
                object mode, opacity, dark;
                if (!request.TryGetValue("baseMode", out mode) || !request.TryGetValue("panelOpacity", out opacity) ||
                    !request.TryGetValue("darkBase", out dark)) return "请同时指定壁纸打底开关、面板不透明度和深色底板开关。";
                if (!(mode is bool) || !(dark is bool)) return "壁纸打底和深色底板开关必须为布尔值。";
                if (!InRange(opacity, 0, 100)) return "面板不透明度必须是 0 至 100 的整数。";
                if (hasRegions)
                {
                    if (!(bool)mode || target != host || !request.ContainsKey("target"))
                        return "请先明确指定当前桌面客户端并开启壁纸打底。";
                    foreach (string key in RegionFields)
                    {
                        object amount;
                        if (!request.TryGetValue(key, out amount) || !InRange(amount, 0, 100))
                            return "侧栏、顶部栏和输入区底色均需为 0 至 100 的整数。";
                    }
                }
            }
            foreach (var field in request)
            {
                string key = field.Key;
                object value = field.Value;
                if (key == "action" || key == "target") continue;
                if (key == "id" && needsId) continue;
                if (hasSurface && SurfaceFields.Contains(key)) continue;
                if (hasRegions && RegionFields.Contains(key)) continue;
                if (hasBase && (key == "baseMode" || key == "panelOpacity" || key == "darkBase")) continue;
                if (key == "lightBoost" && (action == "apply" || action == "lighting"))
                {
                    if (!(value is bool)) return "浅色增强必须为布尔值。";
                    continue;
                }
                if (key == "strength" && (action == "apply" || action == "opacity"))
                {
                    if (!InRange(value, 0, 85)) return "壁纸不透明度必须是 0 至 85 的整数。";
                    continue;
                }
                if (action == "library")
                {
                    switch (key)
                    {
                        case "kind":
                            if (!Kinds.Contains(value as string)) return "壁纸分类无效。";
                            continue;
                        case "query":
                            if (!SearchText(value as string)) return "请输入最多 160 个字符的单行搜索词。";
                            continue;
                        case "page":
                            if (!InRange(value, 0, Int32.MaxValue)) return "页码必须是从 0 开始的整数。";
                            continue;
                        case "count":
                            if (!InRange(value, 1, MaxCount)) return "每页可显示 1 至 8 张壁纸。";
                            continue;
                        case "thumbnails":
                            if (host != "claude" || !(value is bool)) return "此客户端不支持该缩略图选项。";
                            continue;
                    }
                }
                if (action == "apply")
                {
                    switch (key)
                    {
                        case "fit":
                            string fit = value as string;
                            if (fit != "cover" && fit != "contain" && fit != "stretch") return "布局无效。";
                            continue;
                        case "still":
                        case "focusOnly":
                            if (!(value is bool)) return "显示选项必须为布尔值。";
                            continue;
                    }
                }
                return "此操作包含不支持的字段。";
            }
            return "";
        }

        internal static Dictionary<string, object> Query(string host, Dictionary<string, object> request,
            Preferences settings, Library lib)
        {
            string error = Validate(host, request);
            Profile profile;
            if (error.Length != 0) return Failure(error);
            string target = Text(request, "target", host);
            if (settings == null || settings.Profiles == null ||
                !settings.Profiles.TryGetValue(target, out profile) || profile == null ||
                lib == null || lib.Items == null) return Failure("壁纸库尚未准备好。");

            // Use a positive allow-list of response fields. Neither preferences nor a
            // Wallpaper instance can be serialized into a plugin response verbatim.
            var available = lib.Items.Where(w => w != null && Revision(w.Revision)).ToList();
            if ((string)request["action"]=="palette")
            {
                if (profile.Enabled) return Failure("请先移除 Claude 窗口背景，再启用原生柔光。");
                var source=available.FirstOrDefault(x=>String.Equals(x.Revision,(string)request["id"],StringComparison.OrdinalIgnoreCase));
                if (source==null || String.IsNullOrEmpty(source.Preview)) return Failure("请选择有静态封面的壁纸。");
                try
                {
                    return new Dictionary<string,object> { {"ok",true}, {"colors",Pictures.ColorGrid(source.Preview)} };
                }
                catch (Exception) { return Failure("无法从当前壁纸封面取色，请选择其他项目。"); }
            }
            var current = available.FirstOrDefault(w => profile.Enabled && !String.IsNullOrEmpty(profile.Project)
                && String.Equals(w.Project, profile.Project, StringComparison.OrdinalIgnoreCase));
            var result = new Dictionary<string, object> {
                { "ok", true }, { "message", "" }, { "engine", EngineWindow.Running(lib.Engine) > 0 },
                { "paused", settings.Paused }, { "enabled", profile.Enabled },
                { "active", current == null ? "" : current.Revision },
                { "strength", Math.Max(0, Math.Min(85, profile.Strength)) },
                { "fit", profile.Fit == "stretch" || profile.Fit == "contain" ? profile.Fit : "cover" },
                { "still", profile.Still }, { "focusOnly", profile.FocusOnly },
                { "lightBoost", profile.LightBoost },
                { "baseMode", profile.BaseMode }, { "panelOpacity", Math.Max(0, Math.Min(100, profile.PanelOpacity)) },
                { "baseRegions", target != "terminal" && profile.BaseRegions },
                { "baseHidden", target != "terminal" && profile.UseBase && profile.Hidden },
                { "darkBase", profile.DarkBase }, { "baseAllowed", target != "terminal" && profile.BaseAllowed },
                { "page", 0 }, { "pages", 1 }, { "total", available.Count }
            };
            // Appearance is scoped to this host. A pending page is not a
            // connection and no appearance control can confer permission.
            if (target == host && current != null && (!(profile.PageOnly || profile.PageLayer) ||
                (profile.PageLayer && SurfaceTarget(host, target))))
            {
                result["appearance"] = Appearance.Snapshot(profile, Appearance.Mode(profile));
                result["overlayHidden"] = profile.OverlayHidden;
                if (Appearance.Mode(profile) == "overlay")
                {
                    result["textAllowed"] = profile.TextAllowed;
                    result["textStatus"] = !profile.TextAllowed ? "permission" :
                        String.IsNullOrEmpty(profile.TextColor) ? "default" :
                        settings.Paused || profile.Hidden ? "paused" : "waiting";
                }
            }
            // Keep the original three values for older underlay panels.
            if (target == host && profile.BaseAllowed && profile.BaseRegions && !profile.PageOnly && !profile.PageLayer)
            {
                result["regionSide"] = Math.Max(0, Math.Min(100, profile.RegionSide));
                result["regionTop"] = Math.Max(0, Math.Min(100, profile.RegionTop));
                result["regionBottom"] = Math.Max(0, Math.Min(100, profile.RegionBottom));
            }
            if (SurfaceTarget(host, target) && profile.PageLayer)
            {
                result["pageLayer"] = true;
                result["shade"] = Math.Max(0, Math.Min(100, profile.Shade));
                result["area"] = Math.Max(0, Math.Min(100, profile.Area));
                result["sidebar"] = Math.Max(0, Math.Min(100, profile.Sidebar));
                result["bubble"] = Math.Max(0, Math.Min(100, profile.Bubble));
                result["composer"] = Math.Max(0, Math.Min(100, profile.Composer));
                result["topbar"] = Math.Max(0, Math.Min(100, profile.Topbar));
                if (host == "codex") result["toolsOpacity"] = Math.Max(0, Math.Min(100, profile.ToolsOpacity));
                result["blur"] = Math.Max(0, Math.Min(16, profile.Blur));
                result["fps"] = Profile.ValidFps(profile.PageFps) ? profile.PageFps : 30;
            }
            else if (SurfaceTarget(host, target) && profile.PageOnly)
            {
                // A saved page preference is not permission to connect or use
                // an overlay. The picker may still save a wallpaper selection.
                result["pagePending"] = true;
            }
            if ((string)request["action"] != "library") return result;
            bool images = !request.ContainsKey("thumbnails") || (bool)request["thumbnails"];
            if (images && host == "claude") result["brand"] = AppIcons.Png(host);

            var desktop = DesktopSelection.Read(lib);
            var stars = new HashSet<string>(settings.Favorites ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            string kind = Text(request, "kind", "all");
            string[] words = Text(request, "query", "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            int count = request.ContainsKey("count") ? (int)request["count"] : 6;
            int page = request.ContainsKey("page") ? (int)request["page"] : 0;
            var matches = available.Where(w =>
                (kind == "all" || (kind == "star" ? stars.Contains(w.Project) :
                    kind == "desktop" ? desktop.Contains(w.Project) : w.Kind == kind)) && Matches(w, words))
                .OrderByDescending(w => w == current)
                .ThenByDescending(w => desktop.Contains(w.Project))
                .ThenByDescending(w => stars.Contains(w.Project)).ToList();
            int pages = matches.Count == 0 ? 1 : 1 + (matches.Count - 1) / count;
            page = Math.Min(page, pages - 1);
            var selected = matches.Skip(page * count).Take(count).ToList();
            var rows = new List<Dictionary<string, object>>();
            int remaining = ImageBudget;
            foreach (var w in selected)
            {
                string image = images ? Thumbnail(w, remaining / (selected.Count - rows.Count)) : "";
                remaining -= image.Length;
                rows.Add(new Dictionary<string, object> {
                    { "id", w.Revision }, { "title", Label(w.Title, "未命名壁纸") },
                    { "kind", Kind(w.Kind) }, { "png", image },
                    { "hasCover", !String.IsNullOrEmpty(w.Preview) },
                    { "favorite", stars.Contains(w.Project) }, { "desktop", desktop.Contains(w.Project) },
                    { "canPlay", w.CanPlay }, { "web", w.RequiresWebConsent },
                    { "reason", Label(w.Reason, w.CanPlay ? "" : "无法动态播放此项目。") }
                });
            }
            result["page"] = page;
            result["pages"] = pages;
            result["total"] = matches.Count;
            result["items"] = rows;
            return result;
        }

        private static Dictionary<string, object> Failure(string message)
        {
            return new Dictionary<string, object> { { "ok", false }, { "message", message } };
        }

        private static string Kind(string kind)
        {
            switch (kind)
            {
                case "scene": case "video": case "web": case "preset": case "application": return kind;
                default: return "unknown";
            }
        }

        private static bool Matches(Wallpaper item, string[] words)
        {
            if (words.Length == 0) return true;
            string category = item.Kind == "scene" ? "场景" : item.Kind == "video" ? "视频" :
                item.Kind == "web" ? "网页" : item.Kind == "preset" ? "预设" : "其他";
            string source = item.Source == "workshop" ? "创意工坊 workshop" : item.Source == "default" ? "引擎内置 default" :
                item.Source == "local" ? "本地项目 local" : "添加目录 custom";
            string searchable = Label(item.Title, "未命名壁纸") + " " + Kind(item.Kind) + " " + category + " " + source;
            if (!String.IsNullOrEmpty(item.Id) && item.Id.All(Char.IsDigit)) searchable += " " + item.Id;
            return words.All(word => searchable.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static string Label(string value, string fallback)
        {
            if (String.IsNullOrWhiteSpace(value) || value.Length > 1024 || PathLike.IsMatch(value)) return fallback;
            var clean = new StringBuilder();
            for (int i = 0; i < value.Length && clean.Length < 160; ++i)
            {
                char c = value[i];
                if (Char.IsSurrogate(c))
                {
                    if (!Char.IsSurrogatePair(value, i) || clean.Length >= 159) continue;
                    clean.Append(c).Append(value[++i]);
                }
                else if (Char.IsControl(c) || (c >= '\u202A' && c <= '\u202E') || (c >= '\u2066' && c <= '\u2069'))
                    clean.Append(' ');
                else clean.Append(c);
            }
            string result = clean.ToString().Trim();
            return result.Length == 0 ? fallback : result;
        }

        // Per-process LRU. Only a sanitized wire image and opaque digests are
        // retained, never source paths, WPF bitmaps, open files or entire pages.
        internal sealed class PreviewCache
        {
            internal const int Capacity = 32, MaxBytes = 4 * 1024 * 1024;
            private sealed class Entry
            {
                internal string Revision, Digest, Image;
                internal int Budget, Cost;
            }

            private readonly LinkedList<Entry> order = new LinkedList<Entry>();
            private readonly Dictionary<string, LinkedListNode<Entry>> entries =
                new Dictionary<string, LinkedListNode<Entry>>(StringComparer.Ordinal);
            private int used;

            internal void Drop(string revision)
            {
                lock (order)
                {
                    LinkedListNode<Entry> node;
                    if (!entries.TryGetValue(revision, out node)) return;
                    used -= node.Value.Cost;
                    entries.Remove(revision);
                    order.Remove(node);
                }
            }

            internal string Find(string revision, string digest, int limit)
            {
                lock (order)
                {
                    LinkedListNode<Entry> node;
                    if (!entries.TryGetValue(revision, out node)) return null;
                    var item = node.Value;
                    if (item.Digest != digest) { Drop(revision); return null; }
                    // A smaller raster must be re-encoded when the row budget
                    // changes. A full-size raster can be reused whenever it fits.
                    if (item.Image.Length > limit || (item.Budget != 0 && item.Budget != limit)) return null;
                    order.Remove(node);
                    order.AddFirst(node);
                    return item.Image;
                }
            }

            internal void Save(string revision, string digest, int budget, string image)
            {
                if (String.IsNullOrEmpty(image) || image.Length > 256 * 1024) return;
                int cost = 512 + 2 * (revision.Length + digest.Length + image.Length);
                if (cost > MaxBytes) return;
                lock (order)
                {
                    Drop(revision);
                    while (entries.Count >= Capacity || used + cost > MaxBytes) Drop(order.Last.Value.Revision);
                    var item = new Entry { Revision = revision, Digest = digest, Budget = budget, Image = image, Cost = cost };
                    entries.Add(revision, order.AddFirst(item));
                    used += cost;
                }
            }
        }

        private static string Thumbnail(Wallpaper item, int limit)
        {
            if (String.IsNullOrEmpty(item.Preview)) return "";
            try
            {
                var fresh = Library.Inspect(item.Project, item.Source, item.DependencyProject);
                if (fresh.Revision != item.Revision || String.IsNullOrEmpty(fresh.Preview))
                {
                    Previews.Drop(item.Revision);
                    return "";
                }
                // Revision includes preview length and mtime. Also verify its
                // bytes before every hit so equal-size replacements cannot
                // disclose a previous image. Hold the same file against writes
                // and replacement through decoding, outside the cache lock.
                using (var input = new FileStream(fresh.Preview, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 32768, FileOptions.SequentialScan))
                {
                    if (input.Length <= 0 || input.Length > 32L * 1024 * 1024) return "";
                    // Avoid a second full pass through very large covers.
                    if (input.Length > 4L * 1024 * 1024) return Encode(fresh, limit, null);
                    string digest;
                    using (var hash = new SHA256Cng()) digest = Convert.ToBase64String(hash.ComputeHash(input));
                    return Previews.Find(item.Revision, digest, limit) ?? Encode(fresh, limit, digest);
                }
            }
            catch (Exception) { return ""; } // Never reveal a local exception path.
        }

        private static string Encode(Wallpaper fresh, int limit, string digest)
        {
            var original = Pictures.Read(fresh.Preview, 208);
            if (original == null) return "";
            var raster = Theme.PixelsOnly(original);
            int longest = Math.Max(raster.PixelWidth, raster.PixelHeight);
            int edge = Math.Min(208, longest);
            while (edge > 0)
            {
                BitmapSource scaled = raster;
                if (edge < longest)
                {
                    double ratio = (double)edge / longest;
                    scaled = Theme.PixelsOnly(new TransformedBitmap(raster, new ScaleTransform(ratio, ratio)));
                }
                using (var png = new MemoryStream())
                {
                    Pictures.Png(scaled, png);
                    long bytes = 4 * ((png.Length + 2) / 3);
                    if (bytes <= limit)
                    {
                        string result = Convert.ToBase64String(png.GetBuffer(), 0, (int)png.Length);
                        if (digest != null) Previews.Save(fresh.Revision, digest, edge == longest ? 0 : limit, result);
                        return result;
                    }
                    // High-entropy RGBA can exceed the per-image share. Reuse the
                    // decoded pixels and reserve space for every remaining item.
                    edge = (int)(edge * 0.94 * Math.Sqrt((double)limit / bytes));
                }
            }
            return "";
        }
    }
}
