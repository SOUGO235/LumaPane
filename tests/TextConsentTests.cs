using System;
using System.IO;
using System.Linq;

namespace LumaPane.Tests
{
    internal static class TextConsentTests
    {
        private static void Check(bool ok, string note)
        {
            if (!ok) throw new InvalidOperationException("Text consent: " + note);
        }

        private static Preferences Read(string path)
        {
            string warning;
            return Preferences.Load(path, out warning);
        }

        internal static void Run(string path)
        {
            File.WriteAllText(path, "{\"Profiles\":{\"codex\":{\"TextAllowed\":true,\"TextColor\":\"#223344\"}}}");
            var first = Read(path);
            Check(!first.Profiles["codex"].TextAllowed, "profile cannot enable capture");
            bool rejected = false;
            try { first.GrantText("terminal"); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "terminal permission");
            foreach (var app in new[] { "codex", "antigravity", "claude" })
            {
                var p = first.Profiles[app];
                p.Project = "fixture";
                p.Enabled = true;
                p.TextColor = "#223344";
                first.GrantText(app);
                Check(!p.TextAllowed && !p.UseInk, "pending authorization");
            }
            first.Save(path);
            Check(!File.ReadAllText(path).Contains("TextAllowed"), "do not serialize derived grants");
            var current = Read(path);
            Check(current.Profiles.Values.Count(p => p.TextAllowed && p.UseInk) == 3 &&
                current.Profiles.Values.All(p => !p.BaseAllowed && !p.PageLayer && !p.PageOnly), "isolated grants");
            var c = current.Profiles["codex"];
            c.TextColor = "";
            Check(!c.UseInk && c.TextAllowed, "clear leaves consent");
            c.TextColor = "#223344";
            c.Strength = 0;
            Check(!c.UseInk, "hidden");
            c.Strength = 24;
            c.Enabled = false;
            Check(!c.UseInk, "off");
            c.Enabled = c.PageOnly = true;
            Check(!c.UseInk, "page only");
            c.PageOnly = false;
            c.BaseAllowed = c.BaseMode = true;
            Check(!c.UseInk, "underlay");
            c.BaseAllowed = c.BaseMode = false;
            c.LightBoost = true;
            Check(c.UseInk, "enhanced mode");
            current.RevokeText("codex");
            Check(!c.UseInk && !c.TextAllowed && current.TextRevocationPending, "immediate revoke");
            current.Save(path);
            Check(!current.TextRevocationPending && first.ObserveTextDenial("codex"), "active revocation");
            first.Save(path);
            Check(!Read(path).Profiles["codex"].TextAllowed && Read(path).Profiles["claude"].UseInk,
                "one-client scope");
            var stale = Read(path);
            first.RevokeText("claude");
            first.Save(path);
            stale.Save(path);
            Check(!Read(path).Profiles["claude"].TextAllowed, "stale write resurrected grant");
            string marker = path + ".codex.ink";
            File.WriteAllText(marker, "foreign");
            var denied = Read(path);
            denied.GrantText("codex");
            rejected = false;
            try { denied.Save(path); } catch (IOException) { rejected = true; }
            Check(rejected && !denied.Profiles["codex"].TextAllowed && File.ReadAllText(marker) == "foreign" &&
                !Read(path).Profiles["codex"].TextAllowed, "unrecognized record");
            File.WriteAllText(path, "{");
            var recovered = Read(path);
            Check(recovered.Profiles["antigravity"].TextColor == "#223344" &&
                recovered.Profiles.Values.All(p => !p.TextAllowed), "backup cannot grant");
        }
    }
}
