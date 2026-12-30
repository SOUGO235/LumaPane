using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace LumaPane
{
    public sealed class Profile
    {
        public string Project = "";
        public bool Enabled;
        private int? strength;
        public int Strength { get { return strength ?? 18; } set { strength = value; } }
        internal void SetDefaultStrength(int fallback) { if (!strength.HasValue) strength = fallback; }
        private int? dockOffset;
        public int DockOffset { get { return dockOffset ?? 156; } set { dockOffset = value; } }
        internal void SetDefaultDockOffset(int fallback) { if (!dockOffset.HasValue) dockOffset = fallback; }
        public string Fit = "cover";
        public bool FocusOnly;
        public bool LightBoost;
        public bool BaseAllowed;
        public bool BaseMode;
        public bool DarkBase;
        public int PanelOpacity = 20;
        public bool BaseRegions;
        public bool FastBase;
        public int RegionSide = 56, RegionTop = 38, RegionBottom = 54;
        public int RegionFooter = 54, RegionTools = 56;
        public bool OverlayRegions, OverlayConfigured;
        public int OverlaySide = 18, OverlayTop = 18, OverlayBottom = 18, OverlayFooter = 18, OverlayTools = 18;
        public int SidePercent = 24, TopPercent = 8, BottomPercent = 18;
        private int? footerPercent;
        public int FooterPercent { get { return footerPercent ?? 4; } set { footerPercent = value; } }
        public int InputWidth = 100, ToolsPercent;
        public int Footer;
        public string TextColor = "";
        // Older settings defaulted ProtectText to true even when no colour
        // was selected. Only an explicit switch action may opt into automatic
        // ink. Neither this preference nor a fade can grant access to a window.
        public bool AutoText;
        internal bool ThemeText { get { return AutoText && ProtectText && String.IsNullOrEmpty(TextColor); } }
        internal bool HasText
        {
            get { return ThemeText || (!String.IsNullOrEmpty(TextColor) && Appearance.ValidColor(TextColor)); }
        }
        internal bool ContrastEnabled { get { return ProtectText && HasText; } }
        internal string RenderColor { get { return ThemeText ? "#FFFFFF" : TextColor; } }
        public int LeftFade, BottomFade;
        private bool? protectText;
        public bool ProtectText { get { return protectText ?? true; } set { protectText = value; } }
        internal void PreferNativeLabels() { if (!protectText.HasValue) protectText = false; }
        public bool Borderless; // desktop-only preference, not a capture grant
        internal bool HasFade { get { return LeftFade > 0 || BottomFade > 0; } }
        // A profile, a backup, or a plugin request cannot confer this permission.
        internal bool TextAllowed;
        internal bool UseInk
        {
            get
            {
                return TextAllowed && Enabled && !PageLayer && !PageOnly && !UseBase && !OverlayHidden && HasText;
            }
        }
        public int Softness = 3;
        public int Shade = 28, Area = 18, Sidebar = 56, Bubble = 54, Blur = 3;
        private int? composer;
        public int Composer { get { return composer ?? 54; } set { composer = value; } }
        public int Topbar = 38;
        public int ToolsOpacity = 56;
        public int PageFps = 30;
        public bool PageOnly;
        // Set only for the lifetime of a user-launched style connection.
        // An internal field is never imported from or serialized to JSON.
        internal bool PageLayer;
        internal bool UseBase { get { return !PageOnly && !PageLayer && BaseAllowed && BaseMode; } }
        internal int BaseStrength
        {
            get
            {
                if (!BaseRegions)
                    return PanelOpacity < 100 && (HasFade || HasText) ? 100 : 100 - PanelOpacity;
                return Appearance.AnyVisible(this, true) ? 100 : 0;
            }
        }
        internal bool OverlayHidden { get { return OverlayRegions ? !Appearance.AnyVisible(this, false) : Strength == 0; } }
        internal bool Hidden { get { return PageLayer || PageOnly ? Shade >= 100 : UseBase ? BaseStrength == 0 : OverlayHidden; } }
        public bool Still;

        // Fill missing fields once, after reading all JSON properties.
        internal void MigrateLayout()
        {
            if (!composer.HasValue) composer = Bubble;
            if (!footerPercent.HasValue && BaseRegions)
            {
                // The old bottom strip included the footer. Preserve its outer
                // edge and original tint, then allow the two to diverge.
                int height = Math.Max(0, Math.Min(45, BottomPercent));
                FooterPercent = Math.Min(4, height);
                BottomPercent = height - FooterPercent;
                RegionFooter = RegionBottom;
            }
        }

        internal static bool ValidFps(int fps)
        {
            return fps == 15 || fps == 24 || fps == 30 || fps == 45 || fps == 60;
        }

        internal void Normalize()
        {
            Project = Project ?? "";
            ToolsOpacity = Math.Min(100, Math.Max(0, ToolsOpacity));
            if (String.IsNullOrWhiteSpace(Project)) Enabled = false;
            Strength = Math.Min(85, Math.Max(0, Strength));
            DockOffset = Math.Min(640, Math.Max(48, DockOffset));
            PanelOpacity = Math.Min(100, Math.Max(0, PanelOpacity));
            RegionSide = Math.Min(100, Math.Max(0, RegionSide));
            RegionTop = Math.Min(100, Math.Max(0, RegionTop));
            RegionBottom = Math.Min(100, Math.Max(0, RegionBottom));
            RegionFooter = Math.Min(100, Math.Max(0, RegionFooter));
            RegionTools = Math.Min(100, Math.Max(0, RegionTools));
            OverlaySide = Math.Min(85, Math.Max(0, OverlaySide));
            OverlayTop = Math.Min(85, Math.Max(0, OverlayTop));
            OverlayBottom = Math.Min(85, Math.Max(0, OverlayBottom));
            OverlayFooter = Math.Min(85, Math.Max(0, OverlayFooter));
            OverlayTools = Math.Min(85, Math.Max(0, OverlayTools));
            if (OverlayRegions) OverlayConfigured = true;
            SidePercent = Math.Min(70, Math.Max(0, SidePercent));
            TopPercent = Math.Min(25, Math.Max(0, TopPercent));
            BottomPercent = Math.Min(45, Math.Max(0, BottomPercent));
            FooterPercent = Math.Min(15, Math.Max(0, FooterPercent));
            InputWidth = Math.Min(100, Math.Max(20, InputWidth));
            ToolsPercent = Math.Min(Math.Min(45, 90 - SidePercent), Math.Max(0, ToolsPercent));
            Footer = Math.Min(100, Math.Max(0, Footer));
            AutoText = ThemeText;
            TextColor = Appearance.Color(TextColor);
            LeftFade = Math.Min(100, Math.Max(0, LeftFade));
            BottomFade = Math.Min(100, Math.Max(0, BottomFade));
            Softness = Math.Min(12, Math.Max(0, Softness));
            Shade = Math.Min(100, Math.Max(0, Shade));
            Area = Math.Min(100, Math.Max(0, Area));
            Sidebar = Math.Min(100, Math.Max(0, Sidebar));
            Bubble = Math.Min(100, Math.Max(0, Bubble));
            Composer = Math.Min(100, Math.Max(0, Composer));
            Topbar = Math.Min(100, Math.Max(0, Topbar));
            Blur = Math.Min(16, Math.Max(0, Blur));
            if (!ValidFps(PageFps)) PageFps = 30;
            if (!BaseAllowed) BaseMode = false;
            if (Fit != "contain" && Fit != "stretch") Fit = "cover";
        }
    }

    public sealed partial class Preferences
    {
        private const int MaxBytes = 2 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        // Preserve terminal command IDs 133/143 when extending the client list.
        internal static readonly string[] Apps = { "codex", "claude", "antigravity", "terminal", "deepseek" };
        internal static readonly string[] DesktopApps = Apps.Where(id => id != "terminal").ToArray();
        internal static readonly string[] Names = { "Codex", "Claude Code", "Antigravity", "终端窗口", "DeepSeek Harness" };
        internal static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LumaPane");
        internal static readonly string FileName = Path.Combine(Folder, "settings.json");

        public Dictionary<string, Profile> Profiles = new Dictionary<string, Profile>();
        public List<string> Favorites = new List<string>();
        public List<string> Roots = new List<string>();
        public string EnginePath = "";
        public string SelectedApp = "codex";
        public int Resolution = 1920;
        // The selected resolution is a ceiling. Never persist a temporary tier.
        public bool AutoBalance = true;
        public bool Paused;
        public bool SleepWhenHidden = true;
        public bool CloseToTray = true;
        public bool DockButton = true;
        public string DrawerTheme = "auto";
        public bool Muted;
        // -1 follows the existing Wallpaper Engine mixer level. A plain
        // mute never destroys the previous gain, including a per-device value.
        public int Volume = -1;
        public bool BossKey = true;
        public bool MeetingGuard;

        private static int DefaultStrength(string id) { return id == "claude" ? 36 : 18; }
        private static int DefaultDockOffset(string id) { return id == "antigravity" ? 206 : 156; }
        private static Profile DefaultProfile(string id)
        {
            return new Profile { Strength = DefaultStrength(id), DockOffset = DefaultDockOffset(id), ProtectText = id != "deepseek" };
        }

        public Preferences()
        {
            foreach (var id in Apps) Profiles.Add(id, DefaultProfile(id));
        }

        internal static bool ValidResolution(int value)
        {
            return value == 1280 || value == 1920 || value == 2560 || value == 3840;
        }

        internal static int NormalizeResolution(int value)
        {
            return ValidResolution(value) ? value : 1920;
        }

        internal void Normalize()
        {
            if (Profiles == null) Profiles = new Dictionary<string, Profile>();
            foreach (var id in Apps)
            {
                if (!Profiles.ContainsKey(id) || Profiles[id] == null) Profiles[id] = DefaultProfile(id);
                Profiles[id].SetDefaultStrength(DefaultStrength(id));
                if (id == "deepseek") Profiles[id].PreferNativeLabels();
                Profiles[id].SetDefaultDockOffset(DefaultDockOffset(id));
                if (id == "terminal")
                {
                    var p = Profiles[id];
                    p.BaseAllowed = p.BaseMode = p.FastBase = p.OverlayRegions = false;
                    p.AutoText = p.TextAllowed = p.Borderless = false;
                    p.LeftFade = p.BottomFade = 0;
                    p.TextColor = "";
                }
                if (id != "antigravity" && id != "codex") Profiles[id].PageOnly = Profiles[id].PageLayer = false;
                Profiles[id].Normalize();
            }
            Profiles = Apps.ToDictionary(k => k, k => Profiles[k]);
            EnginePath = EnginePath ?? "";
            if (!Apps.Contains(SelectedApp)) SelectedApp = "codex";
            Resolution = NormalizeResolution(Resolution);
            if (Volume < 1 || Volume > 100) Volume = -1;
            if (DrawerTheme != "dark" && DrawerTheme != "light") DrawerTheme = "auto";
            Favorites = Clean(Favorites, 4000);
            Roots = Clean(Roots, 32);
        }

        private static List<string> Clean(List<string> values, int max)
        {
            return (values ?? new List<string>()).Where(x => !String.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(max).ToList();
        }

        // Read one handle for both the size check and the data. An atomic replacement
        // can happen concurrently, but the reader sees just one complete version.
        private static Preferences Read(string path)
        {
            byte[] bytes;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                if (stream.Length > MaxBytes) throw new InvalidDataException();
                bytes = new byte[(int)stream.Length];
                for (int offset = 0; offset < bytes.Length; )
                {
                    int count = stream.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) throw new EndOfStreamException();
                    offset += count;
                }
            }
            try
            {
                string json = Utf8.GetString(bytes).TrimStart('\uFEFF').Trim();
                if (json.Length < 2 || json[0] != '{' || json[json.Length - 1] != '}')
                    throw new InvalidDataException();
                var data = new JavaScriptSerializer().Deserialize<Preferences>(json);
                if (data == null) throw new InvalidDataException();
                if (data.Profiles != null)
                    foreach (var profile in data.Profiles.Values)
                        if (profile != null) profile.MigrateLayout();
                data.Normalize();
                return data;
            }
            catch (InvalidDataException) { throw; }
            catch (Exception ex) { throw new InvalidDataException("设置格式无效。", ex); }
        }

        // A locked or oversized settings file may still contain a previous
        // permission. A per-client marker can only deny capture. Its random
        // version prevents a stale grant from clearing a later revocation.
        private readonly Dictionary<string, Guid> revokedBase = new Dictionary<string, Guid>();
        private readonly HashSet<string> pendingBase = new HashSet<string>();
        private readonly HashSet<string> savedBase = new HashSet<string>();
        private string settingsPath;
        internal bool BaseRevocationPending { get { return pendingBase.Any(app => !Profiles[app].BaseAllowed); } }
        internal bool BaseRevocationAtRisk
        {
            get { return pendingBase.Any(app => !Profiles[app].BaseAllowed && !revokedBase.ContainsKey(app)); }
        }

        internal void RevokeBase(string app)
        {
            if (app == "terminal" || !Apps.Contains(app)) throw new ArgumentException("Invalid desktop app.");
            Profiles[app].BaseMode = Profiles[app].BaseAllowed = false;
            savedBase.Remove(app);
            // A second revocation invalidates a stale grant even if a previous
            // denial is still present. A retry of this same action keeps its ID.
            revokedBase.Remove(app);
            pendingBase.Add(app);
        }

        private static string RevocationPath(string path, string app)
        {
            return path + "." + app + ".revoked";
        }

        private static Guid ReadRevocation(string marker)
        {
            if ((File.GetAttributes(marker) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                return Guid.Empty;
            using (var file = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                var bytes = new byte[16];
                return file.Length == bytes.Length && file.Read(bytes, 0, bytes.Length) == bytes.Length
                    ? new Guid(bytes) : Guid.Empty;
            }
        }

        // null means absent. Empty means present but unreadable or invalid.
        private static Guid? RevocationVersion(string path, string app)
        {
            try { return ReadRevocation(RevocationPath(path, app)); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (Exception) { return Guid.Empty; }
        }

        private void RememberGrants()
        {
            savedBase.Clear();
            foreach (string app in Apps)
                if (app != "terminal" && Profiles[app].BaseAllowed) savedBase.Add(app);
        }

        private void CheckRevocations(string path, ref string warning)
        {
            settingsPath = Path.GetFullPath(path);
            foreach (string app in Apps)
            {
                if (app == "terminal") continue;
                Guid? version = RevocationVersion(path, app);
                if (!version.HasValue) continue;
                var p = Profiles[app];
                if (warning == null && (p.BaseAllowed || version.Value == Guid.Empty))
                    warning = "已停用此前撤销或无法核实授权的壁纸打底。";
                p.BaseAllowed = p.BaseMode = false;
                revokedBase[app] = version.Value;
            }
            RememberGrants();
        }

        // Called at capture startup and on the low-frequency window poll.
        // In-memory test profiles never consult the user's settings directory.
        internal bool ObserveDenial(string app)
        {
            var p = Profiles[app];
            if (settingsPath == null || app == "terminal" || !p.BaseAllowed) return false;
            Guid? version = RevocationVersion(settingsPath, app);
            if (!version.HasValue) return false;
            p.BaseMode = p.BaseAllowed = false;
            savedBase.Remove(app);
            revokedBase[app] = version.Value;
            return true;
        }

        private void VerifyGrants(string path)
        {
            bool rejected = false;
            foreach (string app in Apps)
            {
                if (app == "terminal" || !Profiles[app].BaseAllowed) continue;
                Guid expected;
                Guid? current = RevocationVersion(path, app);
                bool observed = revokedBase.TryGetValue(app, out expected);
                if (observed ? expected != Guid.Empty && current == expected : !current.HasValue) continue;

                // A new denial also invalidates a running instance that was
                // saving unrelated settings. Preserve that unrelated save.
                Profiles[app].BaseAllowed = Profiles[app].BaseMode = false;
                if (!savedBase.Remove(app)) rejected = true;
                if (current.HasValue) revokedBase[app] = current.Value;
                else revokedBase.Remove(app);
            }
            if (rejected) throw new InvalidDataException("壁纸打底授权已变化或无法核实，请重新确认。");
        }

        private void PersistRevocations(string path)
        {
            foreach (string app in pendingBase)
            {
                if (Profiles[app].BaseAllowed) continue;
                string marker = RevocationPath(path, app);
                Guid prior;
                if (revokedBase.TryGetValue(app, out prior) && prior != Guid.Empty &&
                    prior == RevocationVersion(path, app)) continue;
                revokedBase.Remove(app);
                try
                {
                    Guid version = Guid.NewGuid();
                    Commit(marker, version.ToByteArray(), false);
                    if (version == RevocationVersion(path, app)) revokedBase[app] = version;
                }
                catch (IOException) { } // The primary commit may still succeed.
                catch (UnauthorizedAccessException) { } // Still attempt the primary commit.
            }
        }

        internal static Preferences Load(string path, out string warning)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("Missing settings path.", "path");
            warning = null;
            foreach (var file in new[] { path, path + ".bak" })
            {
                try
                {
                    var data = Read(file);
                    if (file != path)
                    {
                        // A previous backup can predate a permission revocation.
                        foreach (var p in data.Profiles.Values) p.BaseAllowed = p.BaseMode = false;
                        warning = "已从备份恢复设置，壁纸打底和普通文字着色需要重新授权。";
                    }
                    data.CheckRevocations(path, ref warning);
                    data.LoadTextGrants(data.settingsPath, file == path);
                    return data;
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                catch (Exception) { warning = "设置文件无法读取，已使用默认设置。"; }
            }
            var defaults = new Preferences();
            defaults.CheckRevocations(path, ref warning);
            return defaults;
        }

        internal void Save(string path)
        {
            try
            {
                SaveChecked(path);
                settingsPath = Path.GetFullPath(path);
                RememberGrants();
            }
            catch
            {
                CancelTextGrants();
                // A failed first grant or reauthorization must never survive in
                // memory, even if reading or deleting the denial marker threw.
                foreach (string app in Apps)
                    if (app != "terminal" && !savedBase.Contains(app))
                        Profiles[app].BaseAllowed = Profiles[app].BaseMode = false;
                throw;
            }
        }

        private void SaveChecked(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("Missing settings path.", "path");
            path = Path.GetFullPath(path);
            string scope;
            using (var hash = SHA256.Create())
                scope = BitConverter.ToString(hash.ComputeHash(Utf8.GetBytes(path.ToUpperInvariant()))).Replace("-", "");
            // Serialize writers sharing this profile, including short-lived CLI commands.
            using (var gate = new Mutex(false, @"Local\LumaPane.Settings.v1." + scope))
            {
                bool held;
                try { held = gate.WaitOne(TimeSpan.FromSeconds(4)); }
                catch (AbandonedMutexException) { held = true; }
                if (!held) throw new IOException("其他程序正在保存设置，请稍后重试。");
                try
                {
                    // Both the denial and the primary write participate in the
                    // same critical section as grant verification and removal.
                    PrepareTextGrants(path);
                    PersistRevocations(path);
                    VerifyGrants(path);
                    byte[] bytes = Utf8.GetBytes(new JavaScriptSerializer().Serialize(this));
                    if (bytes.Length > MaxBytes) throw new InvalidDataException("设置文件不能超过 2 MB。");
                    Commit(path, bytes);
                    VerifyGrants(path);
                    // Only a fresh desktop grant after this instance observed
                    // the denial can remove it, and only after a durable save.
                    foreach (string app in revokedBase.Keys.ToArray())
                    {
                        if (!Profiles[app].BaseAllowed) continue;
                        File.Delete(RevocationPath(path, app));
                        revokedBase.Remove(app);
                    }
                    pendingBase.Clear();
                    FinishTextGrants(path);
                }
                finally { gate.ReleaseMutex(); }
            }
        }

        private static void Commit(string path, byte[] bytes, bool primary = true)
        {
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path))
                {
                    // Never rotate an invalid primary over a known-good backup after recovery.
                    // An I/O failure (e.g. a locked file) must abort the save instead.
                    string backup = null;
                    if (primary)
                    {
                        backup = path + ".bak";
                        try { Read(path); }
                        catch (InvalidDataException) { backup = null; }
                    }
                    else if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("无法安全写入撤销记录。");
                    File.Replace(temp, path, backup, true);
                }
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    internal static class Commands
    {
        private static readonly string[] Actions = { "open", "--pause", "--resume", "--app", "--clear" };

        // Only a small integer crosses the single-instance boundary. No paths or arbitrary text.
        internal static int Parse(string[] args)
        {
            if (args == null) return -1;
            if (args.Length == 0) return 100;
            if (args.Length == 1 && args[0] == "--exit") return 150;
            int action = Array.IndexOf(Actions, args[0]);
            if (action == 1 && args.Length == 1) return 110;
            if (action == 2 && args.Length == 1) return 120;
            if (args.Length != 2 || action < 3) return -1;
            if (action == 4 && args[1] == "all") return 145;
            int index = Array.IndexOf(Preferences.Apps, args[1]);
            return index < 0 ? -1 : 100 + action * 10 + index;
        }

        internal static bool Valid(int value)
        {
            return value == 100 || value == 110 || value == 120 || value == 145 || value == 150 ||
                   (value >= 130 && value < 130 + Preferences.Apps.Length) || (value >= 140 && value < 140 + Preferences.Apps.Length);
        }

        internal static void Change(Preferences settings, int value)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            if (!Valid(value)) throw new ArgumentException("Invalid request");
            if (value == 150) return;
            if (value == 110 || value == 120) settings.Paused = value == 110;
            if (value >= 130 && value < 130 + Preferences.Apps.Length) settings.SelectedApp = Preferences.Apps[value - 130];
            if (value >= 140)
            {
                if (settings.Profiles == null || Preferences.Apps.Any(app =>
                    !settings.Profiles.ContainsKey(app) || settings.Profiles[app] == null))
                    settings.Normalize();
                foreach (var app in Preferences.Apps)
                    if (value == 145 || Preferences.Apps[value - 140] == app)
                    {
                        settings.Profiles[app].Enabled = false;
                        settings.Profiles[app].Project = "";
                    }
            }
        }
    }
}
