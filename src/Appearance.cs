using System;
using System.Collections.Generic;

namespace LumaPane
{
    // Profile values are per client. Never use an appearance edit to select
    // another app, enable a renderer, start a page session or grant capture.
    internal static class Appearance
    {
        private static readonly string[] RegionKeys = {
            "zones", "main", "side", "top", "input", "tools", "sidePercent", "topPercent",
            "inputPercent", "footerPercent", "inputWidth", "toolsPercent"
        };

        internal static string Mode(Profile p)
        {
            return p.PageLayer || p.PageOnly ? "surface" : p.UseBase ? "base" : "overlay";
        }

        // A color can reach both a stylesheet and GPU constants. No CSS syntax,
        // names, alpha channels or whitespace are accepted.
        internal static bool ValidColor(string color)
        {
            if (color == null) return false;
            if (color.Length == 0) return true;
            if (color.Length != 7 || color[0] != '#') return false;
            for (int i = 1; i < 7; ++i) if (!Uri.IsHexDigit(color[i])) return false;
            return true;
        }

        internal static string Color(string color)
        {
            return ValidColor(color) ? color.ToUpperInvariant() : "";
        }

        internal static bool AnyVisible(Profile p, bool underlay)
        {
            // The limits on the margins guarantee a nonempty main area.
            if (underlay)
                return p.PanelOpacity < 100 || (p.SidePercent > 0 && p.RegionSide < 100) ||
                    (p.TopPercent > 0 && p.RegionTop < 100) ||
                    (p.BottomPercent > 0 && p.RegionBottom < 100) ||
                    (p.FooterPercent > 0 && p.RegionFooter < 100) ||
                    (p.ToolsPercent > 0 && p.RegionTools < 100);
            return p.Strength > 0 || (p.SidePercent > 0 && p.OverlaySide > 0) ||
                (p.TopPercent > 0 && p.OverlayTop > 0) ||
                (p.BottomPercent > 0 && p.OverlayBottom > 0) ||
                (p.FooterPercent > 0 && p.OverlayFooter > 0) ||
                (p.ToolsPercent > 0 && p.OverlayTools > 0);
        }

        private static bool Range(object value, int min, int max)
        {
            return value is int && (int)value >= min && (int)value <= max;
        }

        internal static bool Valid(string mode, string field, object value)
        {
            if (mode != "base" && mode != "overlay" && mode != "surface") return false;
            if (field == "textColor") return ValidColor(value as string);
            if (mode == "surface") return field == "footer" && Range(value, 0, 100);
            switch (field)
            {
                case "zones": return value is bool;
                case "main": case "side": case "top": case "input": case "footer": case "tools":
                    return Range(value, 0, mode == "overlay" ? 85 : 100);
                case "sidePercent": return Range(value, 0, 70);
                case "topPercent": return Range(value, 0, 25);
                case "inputPercent": case "toolsPercent": return Range(value, 0, 45);
                case "footerPercent": return Range(value, 0, 15);
                case "inputWidth": return Range(value, 20, 100);
                default: return false;
            }
        }

        internal static bool Editable(Profile p, string mode, string field, object value)
        {
            if (Mode(p) != mode || !Valid(mode, field, value)) return false;
            if (mode == "surface" || field == "textColor" || field == "main" || field == "zones") return true;
            return mode == "base" ? p.BaseRegions : p.OverlayRegions;
        }

        internal static object Get(Profile p, string mode, string field)
        {
            if (field == "textColor") return Color(p.TextColor);
            if (mode == "surface")
            {
                if (field == "footer") return p.Footer;
                throw new ArgumentException("Unknown page appearance field.");
            }
            bool b = mode == "base";
            if (!b && mode != "overlay") throw new ArgumentException("Unknown display mode.");
            switch (field)
            {
                case "zones": return b ? p.BaseRegions : p.OverlayRegions;
                case "main": return b ? p.PanelOpacity : p.Strength;
                case "side": return b ? p.RegionSide : p.OverlaySide;
                case "top": return b ? p.RegionTop : p.OverlayTop;
                case "input": return b ? p.RegionBottom : p.OverlayBottom;
                case "footer": return b ? p.RegionFooter : p.OverlayFooter;
                case "tools": return b ? p.RegionTools : p.OverlayTools;
                case "sidePercent": return p.SidePercent;
                case "topPercent": return p.TopPercent;
                case "inputPercent": return p.BottomPercent;
                case "footerPercent": return p.FooterPercent;
                case "inputWidth": return p.InputWidth;
                case "toolsPercent": return p.ToolsPercent;
                default: throw new ArgumentException("Unknown appearance field.");
            }
        }

        internal static Dictionary<string, object> Snapshot(Profile p, string mode)
        {
            var result = new Dictionary<string, object> {
                { "version", 1 }, { "mode", mode }, { "textColor", Color(p.TextColor) },
                { "footer", Get(p, mode, "footer") }
            };
            if (mode != "surface")
                foreach (string field in RegionKeys) result.Add(field, Get(p, mode, field));
            return result;
        }

        internal static void Set(Profile p, string mode, string field, object value)
        {
            if (!Editable(p, mode, field, value)) throw new ArgumentException("显示模式、分区或参数已变化。");
            if (field == "textColor") { p.TextColor = Color((string)value); return; }
            if (mode == "surface") { p.Footer = (int)value; return; }
            bool b = mode == "base";
            if (field == "zones")
            {
                if (b) p.BaseRegions = (bool)value;
                else
                {
                    if ((bool)value && !p.OverlayConfigured && !p.OverlayRegions)
                        p.OverlaySide = p.OverlayTop = p.OverlayBottom = p.OverlayFooter = p.OverlayTools = p.Strength;
                    if (p.OverlayRegions || (bool)value) p.OverlayConfigured = true;
                    p.OverlayRegions = (bool)value;
                }
                return;
            }
            int n = (int)value;
            switch (field)
            {
                case "main": if (b) p.PanelOpacity = n; else p.Strength = n; break;
                case "side": if (b) p.RegionSide = n; else p.OverlaySide = n; break;
                case "top": if (b) p.RegionTop = n; else p.OverlayTop = n; break;
                case "input": if (b) p.RegionBottom = n; else p.OverlayBottom = n; break;
                case "footer": if (b) p.RegionFooter = n; else p.OverlayFooter = n; break;
                case "tools": if (b) p.RegionTools = n; else p.OverlayTools = n; break;
                case "sidePercent":
                    p.SidePercent = n;
                    p.ToolsPercent = Math.Min(p.ToolsPercent, 90 - n);
                    break;
                case "topPercent": p.TopPercent = n; break;
                case "inputPercent": p.BottomPercent = n; break;
                case "footerPercent": p.FooterPercent = n; break;
                case "inputWidth": p.InputWidth = n; break;
                case "toolsPercent": p.ToolsPercent = Math.Min(n, 90 - p.SidePercent); break;
            }
        }
    }
}
