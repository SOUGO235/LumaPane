"""Offline browser regression test for the two LumaPane wallpaper stylesheets.

Run python tools/CheckLayers.py [--chromium PATH]. Requires playwright and
a locally installed Chromium-family browser. No client, account or server is
used. The only images sampled are in-memory color swatches on about:blank.
"""

import argparse
import base64
import os
from pathlib import Path
import re
import shutil

from playwright.sync_api import sync_playwright


SRC = Path(__file__).resolve().parents[1] / "src"
WALL = (31, 147, 232)
STRIPE = (245, 166, 46)
FORMATS = ("cover", "contain", "fill")

# Paint every intervening wrapper before loading the real stylesheet. A
# missed wrapper or an extra translucent sheet will change the sampled pixels.
BASE = """
<style>
  * {box-sizing:border-box}
  html,body {margin:0; width:100%; height:100%; font:16px sans-serif}
  html {--color-surface:#fff; --color-surface-secondary:#f7f7f9;
        --color-surface-elevated-secondary:#f1f2f5; --color-background-user-message:#d2e5ff}
  html[data-theme=dark] {--color-surface:#181818; --color-surface-secondary:#292931;
        --color-surface-elevated-secondary:#353543; --color-background-user-message:#275987}
  body {background:var(--color-surface); color:#223146}
  body.dark {color:#e4f0ff}
  #root, .wrap, .frame, .back, .back::before, .viewport, .scroll, .nav,
  [data-thread-scroll-footer]::before, [data-thread-scroll-footer]::after {
      position:absolute; inset:0; background:var(--color-surface)}
  .frame {background-image:linear-gradient(#766677,#353535)}
  .back::before, [data-thread-scroll-footer]::before, [data-thread-scroll-footer]::after {
      content:""; pointer-events:none}
  #side, #main {position:absolute; top:0; bottom:0}
  #side {left:0; width:160px; background:var(--color-surface-secondary)}
  #main {left:160px; right:0; background:var(--color-surface)}
  #label, #click, #bubble, .foot, #guard {position:absolute; left:34px}
  #label {top:34px}
  #click {top:280px; background:#3460db; color:white; padding:6px; border:0}
  #icon {fill:currentColor; width:12px; height:12px}
  #bubble {top:140px; height:48px; width:244px; background:var(--color-background-user-message)}
  .foot {top:202px; height:54px; width:292px}
  #border {background:#9a859f; --composer-layout-surface-fill:#f2e6d0}
  #input {position:relative; height:54px; background:var(--composer-layout-surface-fill,#f2e6d0)}
  #input [contenteditable] {min-height:22px}
  #guard {left:315px; top:140px}
  #title, #tools {position:absolute; z-index:2; left:384px; width:90px; height:24px;
       background:var(--color-surface)}
  #title {top:0; -webkit-app-region:drag}
  #title > div {height:100%; background:var(--color-surface)}
  #tools {top:292px; background:var(--color-surface-secondary)}
  #tools > div {height:100%; background:var(--app-shell-panel-background,var(--color-surface))}
  #footer {position:absolute; bottom:0; left:0; width:100%; height:28px;
           background:linear-gradient(#756873,#584364)}
  #nav-copy,#body-copy,[contenteditable] {color:#855029}
  #body-copy {position:absolute; left:34px; top:58px; margin:0}
  #controls {position:absolute; top:4px; left:170px; display:flex}
  #controls input, #controls textarea {width:42px; height:24px}
  #guards {position:absolute; top:28px; left:318px; width:120px; height:88px;
           overflow:hidden; font-size:9px; color:#537c04}
  #guards pre, #guards p {margin:0}
  #guards .token, #guards a {color:#c9bbd2}
  #guards svg {width:10px; height:10px; fill:currentColor}
  .safe, .safe::before, .safe::after {background-color:#7b4e63; color:white}
  .safe {--composer-layout-surface-fill:#7b4e63}
  .login {padding:40px; color:white; background-color:#156573}
</style>
"""

# Only stable layout markers. Antigravity currently exposes a verified input
# surface but no independently verified user-message marker.
CODEX = """
<div class="wrap"><div class="frame" data-app-shell-frame data-app-shell-page-surface="true">
  <div class="back" data-app-shell-surface-backing></div>
  <header id="title" data-app-shell-titlebar="true"><div data-app-shell-main-titlebar="true"></div></header>
  <aside id="tools" data-app-shell-focus-area="right-panel"><div></div></aside>
  <div id="side" class="app-shell-left-panel" data-app-shell-leading-sidebar>
    <div class="nav" data-sidebar-navigation-root><span id="nav-copy">Navigation</span></div>
  </div>
  <div id="main" data-app-shell-main-surface="chat" data-app-shell-main-pane>
    <div class="viewport" data-app-shell-pane-content-viewport>
      <div class="scroll thread-scroll-container">
        <div id="bubble" data-user-message-bubble></div>
        <div class="foot" data-thread-scroll-footer>
          <div data-composer-surface-variant="default" style="--composer-layout-surface-fill:#f2e6d0">
            <div id="input">{editor}</div>
          </div>
        </div>
        {controls}
      </div>
    </div>
    <footer id="footer" data-thread-scroll-footer></footer>
  </div>
</div></div>
"""

ANTIGRAVITY = """
<div class="wrap {theme}"><div class="frame agy-shell bg-background">
  <div class="viewport agy-inset-shell">
    <div id="side" class="bg-sidebar" role="navigation"><span id="nav-copy">Navigation</span></div>
    <div id="title" data-main-content-header></div>
    <div id="main" data-main-content-body>
      <div class="foot">
        <div id="border" class="surface-composer bg-card-border">
          <div id="input" class="surface-composer-card bg-card" data-chat-mention-drop-target>
            {editor}
          </div>
        </div>
      </div>
      {controls}
      <footer id="footer" data-main-content-footer></footer>
    </div>
  </div>
</div></div>
"""

EDITOR = """
<div contenteditable="true"></div>
<div id="controls"><input type="text"><textarea></textarea></div>
"""

CONTROLS = """
<span id="label">Sample</span>
<p id="body-copy">Plain paragraph</p>
<button id="click"><svg id="icon" viewBox="0 0 12 12"><rect width="12" height="12"/></svg> Test</button>
<div id="guards">
  <p><a href="#here"><span>Link</span></a> <button><span>Button</span></button>
    <svg><rect width="9" height="9"/></svg><img alt="Sample"></p>
  <pre><code><span class="token">Code</span><span>Plain code</span></code></pre>
  <div class="monaco-editor"><span>Syntax</span></div>
  <div role="alert"><span>Warning</span></div>
  <div role="dialog"><p>Dialog</p><input type="text"><footer data-main-content-footer data-app-shell-footer></footer></div>
  <div class="text-destructive"><span>Danger</span></div>
  <div data-composer-request-card><span>Approval</span></div>
</div>
<div id="guard">
  <div role="menu" class="safe"><div class="safe" data-user-message-bubble data-main-content-body>Menu</div></div>
  <div role="dialog" aria-modal="true" class="safe">
    <div class="surface-composer bg-card-border safe">
      <div class="surface-composer-card bg-card safe" data-chat-mention-drop-target
           data-composer-surface-variant="default">Dialog</div>
    </div>
  </div>
  <div role="alertdialog" class="safe"><div class="safe" data-user-message-bubble>Permission</div></div>
  <div role="alert" class="safe" data-user-message-bubble data-composer-surface-variant="default">Notice</div>
  <div class="safe" data-composer-request-card><div class="safe" data-user-message-bubble>Review</div></div>
</div>
"""

LOGIN = """
<div class="onboarding-shell">
  <section role="dialog" class="login" aria-modal="true">
    <button id="click">Continue</button>
  </section>
</div>
"""

# This isolated fixture recreates the decoration contract. It does not execute
# the production bootstrap or override the client-specific origin checks.
DECORATE = """
css => {
    const wall = document.createElement("canvas");
    wall.id = "lumapane-wall";
    wall.inert = true;
    wall.style.display = "none";
    wall.width = 320;
    wall.height = 160;
    const paint = wall.getContext("2d", {alpha:false});
    paint.fillStyle = "#1f93e8";
    paint.fillRect(0, 0, 320, 160);
    paint.fillStyle = "#f5a62e";
    paint.fillRect(240, 0, 80, 160);
    const style = document.createElement("style");
    style.id = "lumapane-material";
    style.textContent = css;
    document.head.append(style);
    document.body.prepend(wall);
    const settings = document.createElement("style");
    settings.id = "fixture-controls";
    document.head.append(settings);
    document.documentElement.setAttribute("data-lumapane", "fixture");
    const count = rules => [...rules].reduce((n, rule) =>
        n + 1 + (rule.cssRules ? count(rule.cssRules) : 0), 0);
    return count(style.sheet.cssRules);
}
"""

TUNE = """
([dim, main, panel, bubble, blur, fit, editor = bubble, top = 38, tools = 56, footer = 0, ink = "", left = 0, bottom = 0, protect = false]) => {
    document.getElementById("lumapane-wall").toggleAttribute("data-lp-ink", ink !== "" || protect);
    document.getElementById("lumapane-wall").toggleAttribute("data-lp-footer", footer > 0);
    document.getElementById("lumapane-wall").toggleAttribute("data-lp-fade", left > 0 || bottom > 0);
    document.getElementById("fixture-controls").textContent =
        ":root[data-lumapane]{--lp-dim:" + dim + "%;--lp-main:" + main +
        "%;--lp-panel:" + panel + "%;--lp-bubble:" + bubble +
        "%;--lp-composer:" + editor + "%;--lp-topbar:" + top + "%;--lp-tools:" + tools +
        "%;--lp-footer:" + footer + "%;--lp-blur:" + blur + "px;--lp-fit:" + fit +
        ";--lp-left:" + left + "%;--lp-bottom:" + bottom + "%" + (ink ? ";--lp-shadow:0 0 2px #000d" : "") +
        (ink ? ";--lp-ink:" + ink : "") + "}";
}
"""

# Keep foreground styles and protected surfaces identical to the native fixture.
SNAPSHOT = """
() => {
    const styles = (query, properties) => [...document.querySelectorAll(query)].map(node => {
        const style = getComputedStyle(node);
        return properties.map(prop => style.getPropertyValue(prop));
    });
    const ink = ["color","fill","opacity","filter","font","pointer-events"];
    const surface = [...ink,"background-color","background-image","--composer-layout-surface-fill"];
    return {
        ink: styles("#label,#body-copy,#nav-copy,[contenteditable],#controls input,#controls textarea", ink),
        protected: styles("#click,#icon,#guards *", [...ink,"background-color","background-image"]),
        safety: styles(".safe,.login", surface),
        base: styles("body,#root,.wrap,.frame,.back,#main,#side,#bubble,#input", surface)
    };
}
"""

WALL_STATE = """
() => {
    const s = getComputedStyle(document.getElementById("lumapane-wall"));
    return [s.position,s.pointerEvents,s.zIndex,s.display,s.objectFit,s.filter,Number(s.opacity)];
}
"""

# A PNG of the synthetic blank tab stays in memory. Decode it in Chromium
# itself to keep the test independent of Python image-processing packages.
PIXELS = """
async png => {
    const bytes = Uint8Array.from(atob(png), c => c.charCodeAt(0));
    const bitmap = await createImageBitmap(new Blob([bytes], {type:"image/png"}));
    const pad = new OffscreenCanvas(bitmap.width, bitmap.height);
    const context = pad.getContext("2d");
    context.drawImage(bitmap, 0, 0);
    bitmap.close();
    const points = [[65,100],[302,100],[302,157],[302,237],[620,100],[302,8],[418,12],[418,305],[302,386],[302,374],[320,360]];
    return points.map(([x,y]) => Array.from(context.getImageData(x,y,1,1).data).slice(0,3));
}
"""


def check(condition, reason):
    if not condition:
        raise AssertionError(reason)


def chromium_path(chromium, supplied):
    if supplied:
        path = Path(supplied).expanduser().resolve()
        if not path.is_file():
            raise FileNotFoundError("Provide a local Chromium executable with --chromium")
        return str(path)
    if Path(chromium.executable_path).is_file():
        return chromium.executable_path
    for key in ("PROGRAMFILES", "PROGRAMFILES(X86)"):
        if key not in os.environ:
            continue
        for app in ("Google/Chrome/Application/chrome.exe", "Microsoft/Edge/Application/msedge.exe"):
            path = Path(os.environ[key]) / app
            if path.is_file():
                return str(path)
    return shutil.which("chromium") or shutil.which("google-chrome")


def blend(base, tint, percent):
    return [round(x + (y-x)*percent/100) for x, y in zip(base, tint)]


def pixel(actual, expected, name):
    check(max(abs(x-y) for x, y in zip(actual, expected)) <= 3,
          f"{name} expected {expected}, got {actual}")


def palette(codex, dark):
    if codex:
        if dark:
            return (24, 24, 24), (41, 41, 49), (53, 53, 67), (39, 89, 135)
        return (255, 255, 255), (247, 247, 249), (241, 242, 245), (210, 229, 255)
    if dark:
        return (7, 7, 8), (17, 17, 20), (32, 32, 36), None
    return (255, 255, 255), (247, 247, 249), (241, 242, 245), None


def click(page):
    count = page.evaluate("window.clickCount")
    page.locator("#click").click()
    check(page.evaluate("window.clickCount") == count + 1, "Button did not receive the real mouse click")


def samples(page):
    check(page.url == "about:blank", "Only the synthetic document may be sampled")
    png = base64.b64encode(page.screenshot()).decode("ascii")
    return page.evaluate(PIXELS, png)


def exercise(page, client, theme, css, login):
    codex = client == "Codex"
    fixture = LOGIN if login else (CODEX if codex else ANTIGRAVITY)
    markup = fixture.format(controls=CONTROLS, editor=EDITOR, theme=theme)
    page.set_content(f'<!doctype html><html data-theme="{theme}"><head>{BASE}</head>'
                     f'<body class="{theme}"><div id="root">{markup}</div></body></html>')
    page.evaluate("""() => {
        window.clickCount = 0;
        document.querySelector("#click").onclick = () => window.clickCount++;
    }""")
    native = page.evaluate(SNAPSHOT)
    click(page)
    rules = page.evaluate(DECORATE, css)
    check(rules == css.count("{"), "Browser rejected a stylesheet rule")
    state = page.evaluate(WALL_STATE)
    check(state[:3] == ["fixed", "none", "-1"], "Canvas must stay behind controls")
    check(state[3] == ("none" if login else "block"), "Unexpected canvas visibility")
    neutral = [0, 0, 0, 0, 0, "cover", 0, 0, 0, 0, ""]
    page.evaluate(TUNE, neutral + [80, 80])
    pseudo = page.evaluate("""() => {
        const s = getComputedStyle(document.body, '::after');
        return [s.content, s.pointerEvents, s.display];
    }""")
    if login:
        check(pseudo[0] == "none" or pseudo[2] == "none", "Gradient on a login page")
    else:
        check(pseudo[1:] == ["none", "block"], "Gradient is missing or blocking clicks")
        colors = samples(page)
        check(colors[0][2] < 130 and colors[10][2] < 110, "Sidebar and bottom gradient directions")
        pixel(colors[1], WALL, "reading gradient obscured the middle")
        page.evaluate(TUNE, neutral + [0, 80])
        pixel(samples(page)[0], WALL, "bottom gradient altered left edge")
        page.evaluate(TUNE, neutral + [80, 0])
        pixel(samples(page)[10], WALL, "left gradient altered bottom edge")
    page.evaluate(TUNE, neutral)
    if login:
        page.evaluate(TUNE, [0, 0, 0, 0, 0, "cover", 50, 15, 25, 76, "#922345"])
        after = page.evaluate(SNAPSHOT)
        check(all(after[key] == native[key] for key in ("safety", "ink", "protected")), "Login UI changed")
        if not codex:
            check(after == native, "Antigravity onboarding must not change")
    else:
        paper, side, editor, bubble = palette(codex, theme == "dark")
        # Vary one plane at a time. The final mixed case detects stacked alpha.
        cases = [(0, 0, 0, 0), (18, 18, 18, 18), (100, 100, 100, 100), (18, 37, 61, 79)]
        for field in range(4):
            for level in (18, 100):
                cases.append(tuple(level if i == field else 0 for i in range(4)))
        for dim, main, panel, card in cases:
            page.evaluate(TUNE, [dim, main, panel, card, 0, "cover"])
            now = page.evaluate(SNAPSHOT)
            check(now["ink"] == native["ink"], "Foreground or click behavior changed")
            check(now["safety"] == native["safety"], "Menu, modal or safety surface changed")
            state = page.evaluate(WALL_STATE)
            check(abs(state[-1] - (100-dim)/100) < .001, "Wrong wallpaper opacity")
            colors = samples(page)
            base = blend(WALL, paper, dim)
            chat = blend(base, paper, main)
            pixel(colors[0], blend(base, side, panel), "sidebar")
            pixel(colors[1], chat, "conversation")
            if codex:
                pixel(colors[2], blend(chat, bubble, card), "user bubble")
            pixel(colors[3], blend(chat, editor, card), "input card")
            pixel(colors[4], blend(blend(STRIPE, paper, dim), paper, main), "second swatch")
        bar = page.locator("#footer")
        background = "el => [getComputedStyle(el).backgroundColor, getComputedStyle(el).backgroundImage]"
        idle_bar = bar.evaluate(background)
        for message, composer, header, tools, footer in [(0, 100, 41, 62, 0), (54, 27, 0, 100, 74), (100, 0, 100, 0, 100)]:
            page.evaluate(TUNE, [0, 0, 0, message, 0, "cover", composer, header, tools, footer])
            colors = samples(page)
            if codex:
                pixel(colors[2], blend(WALL, bubble, message), "independent message")
                pixel(colors[7], blend(WALL, side, tools), "independent tool pane")
            pixel(colors[3], blend(WALL, editor, composer), "independent composer")
            pixel(colors[6], blend(WALL, paper, header), "independent title bar")
            if footer:
                pixel(colors[8], blend(WALL, paper, footer), "independent bottom bar")
                pixel(colors[9], colors[8], "native bar tinted twice or not fully covered")
            else:
                check(bar.evaluate(background) == idle_bar, "disabled footer changed its native fill")
            check(page.locator("#title").evaluate(
                "e => getComputedStyle(e).getPropertyValue('-webkit-app-region')") == "drag",
                "Title bar lost drag handling")
        page.evaluate(TUNE, [0, 0, 0, 0, 0, "cover"])
        check(bar.evaluate(background) == idle_bar, "clearing footer did not restore the native fill")
        # Older layouts put an editor at the bottom with no separate footer.
        bar.evaluate("node => { window.bar = node; node.remove(); }")
        for level in (0, 36, 100):
            page.evaluate(TUNE, [0, 18, 0, 0, 0, "cover", 34, 0, 0, level])
            colors = samples(page)
            chat = blend(WALL, paper, 18)
            pixel(colors[8], blend(chat, paper, level), "workspace bottom strip")
            pixel(colors[9], chat, "bottom strip exceeded its 4% limit")
            pixel(colors[3], blend(chat, editor, 34), "bottom strip changed input opacity")
        page.evaluate("document.getElementById('main').append(window.bar)")
        for fit in FORMATS:
            page.evaluate(TUNE, [0, 0, 0, 0, 0, fit])
            check(page.evaluate(WALL_STATE)[4] == fit, "Object fit was ignored")
            pixel(samples(page)[5], paper if fit == "contain" else WALL, "fit / letterbox")
        for blur in (0, 3, 16):
            page.evaluate(TUNE, [18, 18, 18, 18, blur, "cover"])
            check(page.evaluate(WALL_STATE)[5] == f"blur({blur}px)", "Wallpaper blur changed")
            check(page.evaluate(SNAPSHOT)["ink"] == native["ink"], "Blur affected foreground")
        page.evaluate(TUNE, neutral + [0, 0, True])
        automatic = page.evaluate(SNAPSHOT)
        expected = "rgb(255, 255, 255)" if theme == "dark" else "rgb(19, 23, 29)"
        check(all(entry[0] == expected for entry in automatic["ink"]), "Automatic ink did not follow the theme")
        check(all(automatic[key] == native[key] for key in ("safety", "protected")),
              "Automatic mode recoloured a protected element")
        check(page.locator("#body-copy").evaluate("el => getComputedStyle(el).textShadow") != "none",
              "Automatic text backing missing")
        page.evaluate(TUNE, [0, 0, 0, 0, 0, "cover", 54, 24, 35, 64, "#922345"])
        tinted = page.evaluate(SNAPSHOT)
        check(page.locator("#body-copy").evaluate("el => getComputedStyle(el).textShadow") != "none",
              "Adaptive text backing missing")
        check(len(tinted["ink"]) == 6 and all(item[0] == "rgb(146, 35, 69)" for item in tinted["ink"]),
              f"Custom body, navigation or input color missing: {tinted['ink']}")
        check(all(tinted[key] == native[key] for key in ("safety", "protected")),
              "Custom color changed a link, image, button, code, dialog or warning")
        click(page)
        field = page.locator("#input [contenteditable]")
        for draft in ("ni", "你好", "你好，窗口", "你", "Test"):
            field.fill(draft)
            check(field.inner_text() == draft, "Editor did not accept input")
        page.evaluate(TUNE, [0, 0, 0, 0, 0, "cover", 54, 24, 35, 64, ""])
        check(page.evaluate(SNAPSHOT)["ink"] == native["ink"], "Clearing custom color did not restore the theme")
        if codex:
            # Put the pane and surface markers on adjacent elements instead
            # of one node. An opaque inner pane must not obscure the swatch.
            page.evaluate(TUNE, [0, 18, 0, 0, 0, "cover"])
            page.evaluate("""() => {
                const main = document.getElementById("main");
                const pane = main.querySelector(".viewport");
                main.removeAttribute("data-app-shell-main-pane");
                pane.removeAttribute("data-app-shell-pane-content-viewport");
                pane.setAttribute("data-app-shell-main-pane", "");
            }""")
            pixel(samples(page)[1], blend(WALL, paper, 18), "nested conversation")
            page.locator("#main").evaluate("n => n.setAttribute('data-app-shell-main-surface','browser')")
            page.evaluate(TUNE, [0, 18, 0, 0, 0, "cover", 34, 0, 0, 96, "#922345"])
            pixel(samples(page)[1], paper, "embedded browser")
            check(page.evaluate(SNAPSHOT)["ink"][1:] == native["ink"][1:], "Embedded browser text changed")
        else:
            page.locator("#side").evaluate("node => node.removeAttribute('role')")
            check(page.evaluate(WALL_STATE)[3] == "block", "Collapsed navigation hid wallpaper")
            page.locator("#side").evaluate("node => node.setAttribute('role','navigation')")
            shell = page.locator(".agy-shell")
            page.evaluate(TUNE, [0, 18, 0, 0, 0, "cover", 34, 0, 0, 96, "#922345"])
            shell.evaluate("node => node.classList.add('onboarding-shell')")
            check(page.evaluate(WALL_STATE)[3] == "none", "Onboarding transition exposed canvas")
            check(page.evaluate(SNAPSHOT)["ink"] == native["ink"], "Onboarding inherited custom text")
            check(bar.evaluate(background) == idle_bar, "Onboarding inherited custom footer")
            shell.evaluate("node => node.classList.remove('onboarding-shell')")
            check(page.evaluate(WALL_STATE)[3] == "block", "Canvas failed to resume")
    click(page)
    page.evaluate("document.documentElement.removeAttribute('data-lumapane')")
    check(page.evaluate(WALL_STATE)[3] == "none", "Disabled canvas remained visible")
    check(page.evaluate(SNAPSHOT) == native, "Styles leaked outside the root switch")
    page.evaluate("""() => {
        for (const id of ["lumapane-wall","lumapane-material","fixture-controls"])
            document.getElementById(id).remove();
    }""")
    check(page.evaluate(SNAPSHOT) == native, "Removing decorations failed to restore original styles")
    click(page)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--chromium", help="Path to a locally installed Chromium, Chrome or Edge executable")
    args = parser.parse_args()
    with sync_playwright() as playwright:
        engine = playwright.chromium
        browser = engine.launch(executable_path=chromium_path(engine, args.chromium),
                                headless=True, chromium_sandbox=True,
                                args=["--disable-background-networking", "--disable-component-update",
                                      "--disable-sync", "--force-color-profile=srgb"])
        try:
            context = browser.new_context(offline=True, service_workers="block", accept_downloads=False,
                                          viewport={"width": 640, "height": 400}, device_scale_factor=1)
            requests = []

            def reject(route):
                requests.append(route.request.resource_type)
                route.abort()

            context.route("**/*", reject)
            print("Chromium", browser.version)
            for client in ("Codex", "Antigravity"):
                css = (SRC / (client + "Layer.css")).read_text(encoding="utf-8-sig")
                check(not re.search(r"@import\b|url\s*\(", css, re.I), "Unexpected external CSS reference")
                for theme in ("light", "dark"):
                    for login in (False, True):
                        label = f"{client} {theme} {'login' if login else 'workspace'}"
                        page = context.new_page()
                        page.set_default_timeout(4000)
                        try:
                            exercise(page, client, theme, css, login)
                            check(not requests, "Fixture attempted a network request")
                            print("PASS", label)
                        except Exception as error:
                            raise RuntimeError(label) from error
                        finally:
                            page.close()
            context.close()
        finally:
            browser.close()


if __name__ == "__main__":
    main()
