using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace LumaPane
{
    /// <summary>
    /// Manages the optional per-user Windows login auto-start entry.
    /// Writes only HKCU Run under value name "LumaPane".
    /// </summary>
    internal static class AutoStart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "LumaPane";

        internal static string FormatCommand(string exePath)
        {
            if (String.IsNullOrWhiteSpace(exePath))
                throw new ArgumentException("Executable path is required.", "exePath");
            string trimmed = exePath.Trim();
            if (trimmed.Length < 4 || !Char.IsLetter(trimmed[0]) || trimmed[1] != ':' ||
                (trimmed[2] != '\\' && trimmed[2] != '/') || trimmed.IndexOf(':', 2) >= 0 ||
                trimmed.IndexOfAny(new[] { '"', '\r', '\n', '\0' }) >= 0)
                throw new ArgumentException("Executable path must be a local absolute path.", "exePath");
            string full = Path.GetFullPath(trimmed);
            if (!full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Executable path must end with .exe.", "exePath");
            return "\"" + full + "\" --resident";
        }

        internal static bool MatchesCommand(string stored, string exePath)
        {
            if (String.IsNullOrWhiteSpace(stored) || String.IsNullOrWhiteSpace(exePath))
                return false;
            try
            {
                return String.Equals(stored.Trim(), FormatCommand(exePath), StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException) { return false; }
        }

        internal static bool IsEnabled(string exePath)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (key == null) return false;
                    var stored = key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    return MatchesCommand(stored as string, exePath) && key.GetValueKind(ValueName) == RegistryValueKind.String;
                }
            }
            catch (SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }

        internal static void Set(bool enabled, string exePath)
        {
            string command = FormatCommand(exePath);
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (key == null) throw new IOException("无法打开当前用户的启动项注册表。");
                var stored = key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (stored != null && (!MatchesCommand(stored as string, exePath) ||
                    key.GetValueKind(ValueName) != RegistryValueKind.String))
                    throw new IOException("发现其他路径或程序的同名启动项，已保留原值。");
                if (enabled == (stored != null)) return;
                if (enabled) key.SetValue(ValueName, command, RegistryValueKind.String);
                else key.DeleteValue(ValueName, false);
            }
        }
    }
}
