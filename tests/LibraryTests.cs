using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace LumaPane.Tests
{
    // All data here is synthetic. No registry, installed Steam library or engine process is used.
    public static class LibraryTests
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Library: " + message);
        }

        private static string Write(string folder, string relative, string text)
        {
            string path = Path.Combine(folder, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text, new UTF8Encoding(true));
            return path;
        }

        private static string Manifest(string root, string name, string json)
        {
            return Write(Path.Combine(root, name), "project.json", json);
        }

        private static string Json(object value)
        {
            return new JavaScriptSerializer().Serialize(value);
        }

        private static Wallpaper Item(Library library, string id)
        {
            return library.Items.Single(w => w.Id == id);
        }

        public static void Run()
        {
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
            string name = "LumaPane-Library-" + Guid.NewGuid().ToString("N");
            string root = Path.GetFullPath(Path.Combine(temp + "\\", name));
            Directory.CreateDirectory(root);
            try
            {
                Discovery(root);
                OverlappingRoots(root);
                ProjectOrder(root);
                Validation(root);
                Presets(root);
                Revisions(root);
            }
            finally
            {
                if (Directory.Exists(root) && Path.GetDirectoryName(root).TrimEnd('\\') == temp &&
                    Path.GetFileName(root) == name && (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0)
                    Directory.Delete(root, true);
            }
        }

        private static void OverlappingRoots(string root)
        {
            string outer = Path.Combine(root, "Overlap");
            string inner = Path.Combine(outer, @"a\b\c\d\e\f\g");
            string nested = Manifest(inner, @"h\911", Json(new { type = "web", file = "index.html" }));
            Write(inner, @"h\911\index.html", "fixture");
            Manifest(inner, @"h\911\912", "{}"); // An internal asset must stay hidden.
            string other = Manifest(inner, "910", Json(new { type = "scene", file = "scene.json" }));
            Write(inner, @"910\scene.json", "{}");
            Func<string[], Library> scan = selected => Library.ScanLocations(null, new List<string>(),
                new List<string>(), selected);
            Check(scan(new[] { outer }).Items.Single().Project == other, "respect the outer root's depth limit");
            foreach (var roots in new[] { new[] { outer, inner, outer }, new[] { inner, outer, inner } })
            {
                var library = scan(roots);
                Check(library.Items.Count == 2 && Item(library, "910").Project == other &&
                    Item(library, "911").Project == nested && Item(library, "911").RequiresWebConsent,
                    "each selected root gets its search depth, without duplicates or nested assets");
            }
        }

        private static void ProjectOrder(string root)
        {
            string set = Path.Combine(root, "Ordering");
            string a = Path.Combine(set, "A"), b = Path.Combine(set, "B"), others = Path.Combine(set, "Mixed");
            var schema = new { properties = new { gain = new { type = "slider" } } };
            string first = Manifest(a, "900", Json(new { type = "web", file = "page.html", title = "Same",
                general = schema, description = new string('x', 128 * 1024) }));
            Write(a, @"900\page.html", "");
            string second = Manifest(b, "900", Json(new { type = "scene", file = "scene.json", title = "Same", general = schema }));
            Write(b, @"900\scene.json", "{}");
            Manifest(others, "901", Json(new { dependency = "900", preset = new { gain = 2 } }));
            for (int i = 0; i < 30; ++i)
                Manifest(others, (1000 + i).ToString(), i % 2 == 0 ? "{" : Json(new { type = "application", title = "Same" }));
            foreach (bool reverse in new[] { false, true })
            {
                string[] roots = { reverse ? b : a, others, reverse ? a : b, a, first };
                var scan = Library.ScanLocations(null, new List<string>(), new List<string>(), roots);
                Check(scan.Items.Count == 33, "mixed projects retained exactly once");
                var item = Item(scan, "901");
                Check(item.CanPlay && item.DependencyProject == (reverse ? second : first) &&
                    item.RequiresWebConsent == !reverse, "first discovered dependency wins regardless of read completion");
                var ties = scan.Items.Where(w => w.Title == "Same").Select(w => w.Project).ToList();
                Check(ties.Count == 17 && ties.SequenceEqual(ties.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)),
                    "deterministic ordering for equal titles");
            }
        }

        private static void Discovery(string root)
        {
            string first = Path.Combine(root, "Steam");
            string second = Path.Combine(root, "库 B");
            string third = Path.Combine(root, "Legacy");
            string engine = Path.Combine(second, @"steamapps\common\wallpaper_engine");
            string exe32 = Write(engine, "wallpaper32.exe", "");
            string exe64 = Write(engine, "wallpaper64.exe", "");
            string projects = Path.Combine(engine, "projects");
            string workshop = @"steamapps\workshop\content\431960";
            string a = Path.Combine(first, workshop);
            string b = Path.Combine(second, workshop);
            string c = Path.Combine(third, workshop);
            string custom = Path.Combine(root, "Extra");
            Write(first, @"steamapps\libraryfolders.vdf",
                "\"libraryfolders\"\n{\n\"0\" { \"path\" " + Json(first) + " }\n" +
                "\"1\" { \"path\" " + Json(second) + " }\n\"2\" " + Json(third) + "\n}");
            Manifest(a, "101", Json(new { type = "Scene", file = "scene.json", workshopid = "999", preview = "../escape.jpg" }));
            Write(a, @"101\scene.pkg", "");
            Write(a, "escape.jpg", "");
            string movie = Manifest(a, "102", Json(new { type = "video", title = "星 河", file = "影 片.MP4", preview = "a.GIF" }));
            string media = Write(a, @"102\影 片.MP4", "");
            Write(a, @"102\a.GIF", "");
            string preset = Manifest(a, "103", Json(new { dependency = "201", preset = new { gain = 2 } }));
            Manifest(a, "104", Json(new { dependency = "987", preset = new { gain = 2 } }));
            Manifest(a, "105", Json(new { type = "application", file = "example.exe" }));
            Write(a, @"105\example.exe", "");
            Manifest(a, "106", Json(new { dependency = 105, preset = new { } }));
            Manifest(a, "107", Json(new { dependency = 107, preset = new { } }));
            Manifest(a, "108", "{");
            Manifest(a, "109", Json(new { type = "Other", file = "unknown" }));
            string web = Manifest(b, "201", Json(new { type = "Web", file = "./html/index.htm",
                general = new { properties = new { gain = new { type = "slider" } } } }));
            Write(b, @"201\html\index.htm", "");
            Manifest(b, @"201\html\internal", Json(new { type = "scene", file = "scene.json" }));
            Manifest(c, "301", Json(new { type = "video", file = "loop.webm" }));
            Write(c, @"301\loop.webm", "");
            Manifest(projects, @"defaultprojects\old", Json(new { title = "Old", file = "old.json" }));
            Write(projects, @"defaultprojects\old\old.json", "{}");
            Manifest(projects, @"myprojects\nested\original", Json(new { type = "scene", file = "scene.json" }));
            Write(projects, @"myprojects\nested\original\scene.json", "{}");
            Manifest(projects, @"backup\401", Json(new { type = "scene", file = "scene.pkg" }));
            Write(projects, @"backup\401\scene.pkg", "");
            Manifest(projects, @"templates\502", "{}");
            string extra = Manifest(custom, @"作品\501", Json(new { type = "video", file = "loop.mp4" }));
            Write(custom, @"作品\501\loop.mp4", "");

            var steam = new List<string> { first };
            Library x = Library.ScanLocations(null, new List<string>(), steam,
                new[] { custom, extra, first, a.ToUpperInvariant(), media });
            Check(x.Engine == exe64 && x.Errors.Count == 0, "64-bit executable in second Steam library");
            Check(x.Items.Count == 15 && x.Items.Select(w => w.Project).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 15,
                "duplicates, templates and internal project files must be omitted");
            Check(Item(x, "101").CanPlay && Item(x, "101").Preview == "" && Item(x, "101").Kind == "scene",
                "packed Workshop scene and out-of-tree preview");
            Check(Item(x, "102").Title == "星 河" && Item(x, "102").Preview.EndsWith("a.GIF") && Item(x, "102").CanPlay,
                "BOM, Unicode and case-insensitive extensions");
            Check(Item(x, "103").CanPlay && Item(x, "103").DependencyProject == web && Item(x, "103").RequiresWebConsent,
                "cross-library preset inherits web confirmation");
            Check(Item(x, "103").Revision == Library.Inspect(preset, "custom", web).Revision,
                "cross-library preset has the same revision during scan and revalidation");
            Check(Item(x, "105").Kind == "application" && Item(x, "109").Kind == "unknown", "blocked kinds");
            foreach (string id in new[] { "104", "105", "106", "107", "108", "109" })
                Check(!Item(x, id).CanPlay && Item(x, id).Reason.Length != 0, "disabled " + id);
            Check(Item(x, "201").CanPlay && Item(x, "201").RequiresWebConsent, "nested web entry");
            Check(Item(x, "301").Source == "workshop" && Item(x, "301").CanPlay, "legacy numeric VDF");
            Check(x.Items.Single(w => w.Source == "default").Kind == "scene", "legacy built-in without type");
            Check(x.Items.Count(w => w.Source == "local" && w.CanPlay) == 2, "backup and user-created wallpapers");
            Check(Item(x, "501").Source == "custom" && Item(x, "501").CanPlay, "custom nested root");
            Check(Library.Inspect(media, "workshop").Project == movie, "media resolves to sibling project.json");
            Check(Library.Inspect(Path.GetDirectoryName(movie), "workshop").Project == movie, "folder resolves to manifest");
            Check(Library.Inspect(preset, "workshop", web).CanPlay, "explicit dependency revalidation");
            Check(!Library.Inspect(preset, "workshop", movie).CanPlay, "unrelated dependency refused");
            Check(!Library.Inspect(preset, "workshop").CanPlay, "no dependency next to preset");
            Check(Library.ScanLocations(null, new List<string> { exe32, engine }, steam, null).Engine == exe32,
                "running binary preferred over installation fallback");
            Check(Library.ScanLocations(engine, new List<string> { exe32 }, steam, null).Engine == exe64,
                "explicit engine folder preferred");
            Check(Library.ScanLocations(exe32, new List<string>(), steam, null).Engine == exe32, "manual file override");
            Library invalid = Library.ScanLocations(movie, new List<string> { exe32 }, steam, new[] { @"\\example.invalid\share" });
            Check(invalid.Engine == "" && invalid.Errors.Count == 2, "manual overrides must fail closed");
        }

        private static void Revisions(string root)
        {
            string set = Path.Combine(root, "Revisions");
            string entry = Write(set, @"801\page.html", "<p>A</p>");
            string cover = Write(set, @"801\cover.jpg", "cover");
            var schema = new { properties = new { gain = new { type = "slider" }, photo = new { type = "file" } } };
            string project = Manifest(set, "801", Json(new { type = "web", title = "One", file = "page.html",
                preview = "cover.jpg", general = schema }));
            string preset = Manifest(set, "802", Json(new { dependency = "801", preview = "own.png",
                preset = new { gain = 12, photo = "pick.jpg" } }));
            string photo = Write(set, @"802\pick.jpg", "pre");
            string own = Write(set, @"802\own.png", "preset");
            string packed = Manifest(set, "803", Json(new { type = "scene", file = "scene.json" }));
            string package = Write(set, @"803\scene.pkg", "package");
            string app = Manifest(set, "804", Json(new { type = "application", file = "bad.exe", preview = "icon.jpg" }));
            string icon = Write(set, @"804\icon.jpg", "icon");
            Func<Library> scan = () => Library.ScanLocations(null, new List<string>(), new List<string>(), new[] { set });
            Func<Wallpaper> inspectBase = () => Library.Inspect(project, "custom");
            Func<Wallpaper> inspectPreset = () => Library.Inspect(preset, "custom", project);
            Library initial = scan();
            Check(initial.Items.Count == 4, "revision fixture count");
            foreach (var w in initial.Items)
            {
                Check(w.Revision.Length == 64 && w.Revision.All(Uri.IsHexDigit), "digest format");
                Check(w.Revision == Library.Inspect(w.Project.ToUpperInvariant(), "local", w.DependencyProject).Revision,
                    "revision independent of path casing and source label");
            }
            var old = Item(initial, "801");
            var previous = Item(initial, "802");
            Check(previous.CanPlay && previous.RequiresWebConsent, "web dependency consent");
            Check(old.Revision == Library.Inspect(entry, "custom").Revision, "entry and project resolve identically");
            Write(set, "unrelated.txt", "ignored");
            Check(old.Revision == inspectBase().Revision && previous.Revision == inspectPreset().Revision,
                "unrelated files must not invalidate a wallpaper");

            // Content changes with identical size and mtime in metadata and normal HTML entries.
            DateTime date = File.GetLastWriteTimeUtc(project);
            Manifest(set, "801", Json(new { type = "web", title = "Two", file = "page.html",
                preview = "cover.jpg", general = schema }));
            File.SetLastWriteTimeUtc(project, date);
            Check(old.Revision != inspectBase().Revision, "same-length manifest change");
            CheckChangedPreset(inspectPreset, ref previous, "basis metadata");
            old = inspectBase();
            date = File.GetLastWriteTimeUtc(entry);
            Write(set, @"801\page.html", "<p>B</p>");
            File.SetLastWriteTimeUtc(entry, date);
            Check(old.Revision != inspectBase().Revision, "same-length web replacement");
            CheckChangedPreset(inspectPreset, ref previous, "basis HTML replacement");
            File.SetLastWriteTimeUtc(entry, date.AddMinutes(10));
            CheckChangedPreset(inspectPreset, ref previous, "basis entry timestamp");
            date = File.GetLastWriteTimeUtc(cover);
            Write(set, @"801\cover.jpg", "longer cover");
            File.SetLastWriteTimeUtc(cover, date);
            CheckChangedPreset(inspectPreset, ref previous, "basis preview length");
            File.SetLastWriteTimeUtc(cover, date.AddMinutes(10));
            CheckChangedPreset(inspectPreset, ref previous, "basis preview timestamp");
            File.SetLastWriteTimeUtc(photo, date.AddMinutes(20));
            CheckChangedPreset(inspectPreset, ref previous, "preset local file property");
            File.SetLastWriteTimeUtc(own, date.AddMinutes(30));
            CheckChangedPreset(inspectPreset, ref previous, "preset preview");
            Manifest(set, "802", Json(new { dependency = "801", preview = "own.png",
                preset = new { gain = 13, photo = "pick.jpg" } }));
            CheckChangedPreset(inspectPreset, ref previous, "preset value");
            Check(Item(scan(), "802").Revision == previous.Revision, "scan matches updated preset");

            File.SetLastWriteTimeUtc(package, File.GetLastWriteTimeUtc(package).AddMinutes(4));
            Check(Item(initial, "803").Revision != Library.Inspect(packed, "local").Revision, "packed scene timestamp");
            File.SetLastWriteTimeUtc(icon, File.GetLastWriteTimeUtc(icon).AddMinutes(4));
            Wallpaper blocked = Library.Inspect(app, "custom");
            Check(!blocked.CanPlay && Item(initial, "804").Revision != blocked.Revision, "preview-only project");
            File.Delete(entry);
            Check(!inspectBase().CanPlay && !inspectPreset().CanPlay, "missing dependency entry");
        }

        private static void CheckChangedPreset(Func<Wallpaper> inspect, ref Wallpaper previous, string reason)
        {
            Wallpaper next = inspect();
            Check(next.CanPlay && next.Revision != previous.Revision, "new revision after " + reason);
            bool rejected = false;
            try { Library.PresetValues(previous); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "stale preset refused after " + reason);
            previous = next;
        }

        private static void Validation(string root)
        {
            string set = Path.Combine(root, "Checks");
            string folder = Path.Combine(set, "demo");
            string outside = Write(set, "outside.mp4", "");
            Write(folder, "inside.mp4", "");
            Write(folder, "scene.pkg", "");
            Write(folder, "example.exe", "");
            Write(folder, "image.svg", "");
            foreach (string file in new[] { "../outside.mp4", @"..\outside.mp4", outside, "inside.mp4:alt.mp4",
                @"\\example.invalid\share\file.mp4", "NUL.mp4", "C:outside.mp4", "example.exe", "absent.mp4", "inside.mp4." })
            {
                string project = Manifest(set, "demo", Json(new { type = "video", file = file }));
                Check(!Library.Inspect(project, "custom").CanPlay, "unsafe or absent media entry");
            }
            foreach (string file in new[] { "../outside.json", "project.json", @"C:\file.json", "outside.mp4" })
                Check(!Library.Inspect(Manifest(set, "demo", Json(new { type = "scene", file = file })), "custom").CanPlay,
                    "packed scene cannot bypass entry checks");
            foreach (string preview in new[] { "../outside.mp4", outside, "image.svg", "missing.png", "inside.mp4" })
            {
                Wallpaper w = Library.Inspect(Manifest(set, "demo",
                    Json(new { type = "video", file = "inside.mp4", preview = preview })), "custom");
                Check(w.CanPlay && w.Preview == "", "bad preview ignored independently of playback");
            }
            foreach (string payload in new[] { "[]", "null", "{}", "not valid JSON", new string('x', 4 * 1024 * 1024 + 1),
                "{\"type\":\"application\",\"type\":\"video\",\"file\":\"inside.mp4\"}",
                "{\"type\":\"video\",\"file\":\"example.exe\",\"fi\\u006ce\":\"inside.mp4\"}",
                "{\"type\":\"video\",\"File\":\"example.exe\",\"file\":\"inside.mp4\"}",
                "{\"type\":{},\"file\":\"inside.mp4\"}",
                "{\"dependency\":\"..\",\"preset\":{}}", "{\"dependency\":\"111\",\"preset\":\"bad\"}" })
            {
                Wallpaper invalid = Library.Inspect(Manifest(set, "demo", payload), "custom");
                Check(!invalid.CanPlay && invalid.Reason.Length > 0, "malformed or oversized metadata");
            }
            foreach (string path in new[] { null, "", "project.json", "not-a-path", @"\\?\C:\Windows\project.json",
                @"\\example.invalid\share\project.json", Path.Combine(folder, "example.exe") })
                Check(!Library.Inspect(path, "custom").CanPlay, "unsafe manual input");
        }

        private static void Presets(string root)
        {
            string set = Path.Combine(root, "Presets");
            var definitions = new Dictionary<string, object>();
            var values = new Dictionary<string, object>();
            foreach (string key in new[] { "gain", "wrapped", "unknownObject", "badNumber" })
                definitions.Add(key, new { type = "slider" });
            foreach (string key in new[] { "wall", "outside", "absolute", "program", "missing", "unsafeName" })
                definitions.Add(key, new { type = "file" });
            foreach (string key in new[] { "font", "badSwitch", "badRaw", "badEnd", "badKey\n", "badQuote",
                "badUrl", "badCr", "badSlash", "badNull", "badDash", "__proto__", "constructor" })
                definitions.Add(key, new { type = "combo" });
            definitions.Add("shade", new { type = "color" });
            definitions.Add("folder", new { type = "directory" });
            definitions.Add("action", new { type = "usershortcut" });
            definitions.Add("enabled", new { type = "bool" });
            string image = Write(set, @"701\assets\picture one.jpg", "");
            Write(set, @"701\assets\image -control.jpg", "");
            Write(set, @"701\assets\app.exe", "");
            Write(set, @"702\index.html", "");
            values.Add("gain", 14);
            values.Add("enabled", false);
            values.Add("audioprocessing", true);
            values.Add("wrapped", new { value = 21 });
            values.Add("shade", "0.2 0.4 0.5");
            values.Add("font", "Font One, Font Two");
            values.Add("wall", "assets/picture one.jpg");
            values.Add("unknownObject", new { type = "value" });
            values.Add("badNumber", "14");
            values.Add("undeclared", true);
            values.Add("folder", "assets");
            values.Add("action", "app");
            values.Add("outside", "../outside.jpg");
            values.Add("absolute", Write(set, "outside.jpg", ""));
            values.Add("program", @"assets\app.exe");
            values.Add("missing", "missing.jpg");
            values.Add("unsafeName", "assets/image -control.jpg");
            values.Add("badSwitch", "foo -location y");
            values.Add("badRaw", "rAw~({}");
            values.Add("badEnd", "foo)~END");
            values.Add("badKey\n", true);
            values.Add("badQuote", "a\"b");
            values.Add("badUrl", "https://example.invalid");
            values.Add("badCr", "\rcontrol");
            values.Add("badSlash", @"a\b");
            values.Add("badNull", "a\0b");
            values.Add("badDash", "-monitor 0");
            values.Add("__proto__", false);
            values.Add("constructor", true);
            string basis = Manifest(set, "702", Json(new { file = "index.html", type = "web",
                general = new { properties = definitions } }));
            string preset = Manifest(set, "701", Json(new { dependency = "702", preset = values }));
            Wallpaper item = Library.Inspect(preset, "custom");
            Check(item.CanPlay && item.RequiresWebConsent && item.DependencyProject == basis, "adjacent web preset");
            string json = Library.PresetValues(item);
            var safe = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            Check(safe.Count == 7 && (string)safe["wall"] == image.Replace('\\', '/') &&
                (int)safe["gain"] == 14 && (int)safe["wrapped"] == 21 && !(bool)safe["enabled"] &&
                (bool)safe["audioprocessing"] && (string)safe["shade"] == "0.2 0.4 0.5" &&
                (string)safe["font"] == "Font One, Font Two", "only declared scalars and contained media survive");
            Manifest(set, "701", Json(new { dependency = "703", preset = values }));
            bool rejected = false;
            try { Library.PresetValues(item); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "stale dependency must be rejected");
            Manifest(set, "701", Json(new { dependency = "702", preset = new { undeclared = true } }));
            Check(!Library.Inspect(preset, "custom").CanPlay, "empty safe payload is not playable");
            values.Clear();
            for (int i = 0; i < 20; i++)
            {
                definitions.Add("option" + i, new { type = "combo" });
                values.Add("option" + i, new string('x', 1500));
            }
            Manifest(set, "702", Json(new { file = "index.html", type = "web",
                general = new { properties = definitions } }));
            Manifest(set, "701", Json(new { dependency = "702", preset = values }));
            Check(!Library.Inspect(preset, "custom").CanPlay, "oversized command payload is not playable");
        }
    }
}
