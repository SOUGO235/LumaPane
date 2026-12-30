using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LumaPane
{
    // Each grant requires both a current settings entry and a matching, per-client
    // consent record. The ordinary color, base permission and CLI are independent.
    public sealed partial class Preferences
    {
        public Dictionary<string,string> TextGrants = new Dictionary<string,string>();
        private readonly HashSet<string> grantingText = new HashSet<string>();
        private readonly HashSet<string> revokingText = new HashSet<string>();
        internal bool TextRevocationPending { get { return revokingText.Count > 0; } }
        internal bool TextRevocationAtRisk { get; private set; }

        private static string TextRecord(string path, string app)
        {
            if (!PluginApi.Host(app)) throw new ArgumentException("仅桌面客户端可使用文字着色。");
            return path + "." + app + ".ink";
        }

        // null is missing, empty means the record is malformed. No unbounded
        // reads and no following symlinks. Never overwrite an unrelated file.
        private static string ReadTextRecord(string path, string app)
        {
            string file = TextRecord(path, app);
            string prefix = "LumaPane-ink-v1 " + app + " ";
            try
            {
                if ((File.GetAttributes(file) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    return "";
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    var bytes = new byte[prefix.Length + 32];
                    if (stream.Length != bytes.Length || stream.Read(bytes, 0, bytes.Length) != bytes.Length) return "";
                    var text = System.Text.Encoding.ASCII.GetString(bytes);
                    Guid id;
                    return text.StartsWith(prefix, StringComparison.Ordinal) &&
                        Guid.TryParseExact(text.Substring(prefix.Length), "N", out id) ? id.ToString("N") : "";
                }
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        private static void WriteTextRecord(string path, string app, string value)
        {
            if (ReadTextRecord(path, app) == "") throw new IOException("文字着色授权文件无效。");
            Commit(TextRecord(path, app), Utf8.GetBytes("LumaPane-ink-v1 " + app + " " + value), false);
            if (ReadTextRecord(path, app) != value) throw new IOException("无法核对文字着色授权。");
        }

        private bool ValidTextRecord(string path, string app)
        {
            string token;
            Guid id;
            if (path == null || !TextGrants.TryGetValue(app, out token) ||
                !Guid.TryParseExact(token, "N", out id) || id == Guid.Empty) return false;
            try { return ReadTextRecord(path, app) == token; }
            catch (Exception) { return false; }
        }

        private void LoadTextGrants(string path, bool primary)
        {
            if (!primary || TextGrants == null) TextGrants = new Dictionary<string,string>();
            foreach (var key in TextGrants.Keys.ToArray())
            {
                if (PluginApi.Host(key) && ValidTextRecord(path, key)) Profiles[key].TextAllowed = true;
                else TextGrants.Remove(key);
            }
        }

        internal void GrantText(string app)
        {
            if (!PluginApi.Host(app)) throw new ArgumentException("Invalid desktop client.");
            if (Profiles[app].TextAllowed) return;
            if (revokingText.Contains(app)) throw new IOException("撤销授权尚未保存，请稍后重试。");
            grantingText.Add(app);
        }

        internal void RevokeText(string app)
        {
            if (!PluginApi.Host(app)) throw new ArgumentException("Invalid desktop client.");
            Profiles[app].TextAllowed = false;
            grantingText.Remove(app);
            TextGrants.Remove(app);
            revokingText.Add(app);
            TextRevocationAtRisk = true;
        }

        internal bool ObserveTextDenial(string app)
        {
            if (!PluginApi.Host(app) || !Profiles[app].TextAllowed || settingsPath == null ||
                ValidTextRecord(settingsPath, app)) return false;
            Profiles[app].TextAllowed = false;
            TextGrants.Remove(app);
            return true;
        }

        // Called under the same settings mutex as the primary commit. Invalidate
        // an old grant before rotating settings, even if the primary is locked.
        private void PrepareTextGrants(string path)
        {
            if (TextGrants == null) TextGrants = new Dictionary<string,string>();
            bool risk = false;
            foreach (string app in revokingText)
            {
                try
                {
                    string previous = ReadTextRecord(path, app);
                    if (!String.IsNullOrEmpty(previous) && previous != Guid.Empty.ToString("N"))
                        WriteTextRecord(path, app, Guid.Empty.ToString("N"));
                }
                catch (Exception) { risk = true; }
            }
            TextRevocationAtRisk = risk;
            foreach (var app in TextGrants.Keys.ToArray())
            {
                if (PluginApi.Host(app))
                {
                    if (Profiles[app].TextAllowed && ValidTextRecord(path, app)) continue;
                    Profiles[app].TextAllowed = false;
                }
                TextGrants.Remove(app);
            }
            foreach (string app in grantingText) TextGrants[app] = Guid.NewGuid().ToString("N");
        }

        private void FinishTextGrants(string path)
        {
            // A locked record must be retried. Dropping it only from settings
            // cannot block a stale writer that still has the previous token.
            if (TextRevocationAtRisk) throw new IOException("无法撤销本机文字着色记录。");
            revokingText.Clear();
            foreach (string app in grantingText) WriteTextRecord(path, app, TextGrants[app]);
            foreach (string app in grantingText) Profiles[app].TextAllowed = true;
            grantingText.Clear();
        }

        private void CancelTextGrants()
        {
            foreach (string app in grantingText)
            {
                Profiles[app].TextAllowed = false;
                TextGrants.Remove(app);
            }
            grantingText.Clear();
        }
    }
}
