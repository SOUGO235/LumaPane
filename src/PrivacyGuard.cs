using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace LumaPane
{
    /// <summary>
    /// Detects dedicated meeting and screen-recording apps strictly by process
    /// image name. Never reads window titles, command lines, or screen contents.
    /// </summary>
    internal static class PrivacyGuard
    {
        private static readonly KeyValuePair<string, string>[] KnownApps = {
            new KeyValuePair<string, string>("obs64", "OBS Studio"),
            new KeyValuePair<string, string>("obs32", "OBS Studio"),
            new KeyValuePair<string, string>("wemeetapp", "腾讯会议"),
            new KeyValuePair<string, string>("Zoom", "Zoom"),
            new KeyValuePair<string, string>("CptHost", "Zoom"),
            new KeyValuePair<string, string>("ms-teams", "Microsoft Teams"),
            new KeyValuePair<string, string>("Teams", "Microsoft Teams"),
            new KeyValuePair<string, string>("DingTalkMeeting", "钉钉会议"),
            new KeyValuePair<string, string>("FeishuMeeting", "飞书会议"),
            new KeyValuePair<string, string>("Bandicam", "Bandicam"),
            new KeyValuePair<string, string>("bdcam", "Bandicam"),
            new KeyValuePair<string, string>("ShareX", "ShareX"),
            new KeyValuePair<string, string>("ScreenToGif", "ScreenToGif")
        };

        internal static string MatchActiveApp(IEnumerable<string> processNames)
        {
            if (processNames == null) return null;
            foreach (string name in processNames)
            {
                if (String.IsNullOrEmpty(name)) continue;
                for (int i = 0; i < KnownApps.Length; i++)
                {
                    if (String.Equals(name, KnownApps[i].Key, StringComparison.OrdinalIgnoreCase))
                        return KnownApps[i].Value;
                }
            }
            return null;
        }

        internal static string DetectActive()
        {
            return DetectActive(Process.GetProcesses);
        }

        internal static string DetectActive(Func<Process[]> enumerate)
        {
            Process[] list = null;
            try
            {
                list = enumerate();
                var names = new List<string>(list.Length);
                for (int i = 0; i < list.Length; i++)
                {
                    try { names.Add(list[i].ProcessName); }
                    catch (Exception) { }
                }
                return MatchActiveApp(names);
            }
            // Losing the whole process snapshot is not evidence a meeting ended.
            catch (Exception) { return "进程检测暂不可用"; }
            finally
            {
                if (list != null)
                {
                    for (int i = 0; i < list.Length; i++)
                    {
                        try { list[i].Dispose(); }
                        catch (Exception) { }
                    }
                }
            }
        }
    }
}
