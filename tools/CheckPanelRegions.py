"""Exercise the embedded region controls in an isolated, offline MCP host.

Run python tools/CheckPanelRegions.py [--chromium PATH] with Python 3,
Playwright and a locally installed Chromium-family browser. The fake host
uses in-memory fixtures. It never connects to the desktop clients, reads
a wallpaper library, opens a saved browser profile or records images.

离线自检需 Python 3、Playwright 和本机 Chromium、Chrome 或 Edge。
运行 python tools/CheckPanelRegions.py，可用 --chromium 指定浏览器程序。
测试在临时浏览器环境内模拟面板，不读取已有配置、壁纸库或会话，不截图。
"""

import argparse
import base64
import html
from pathlib import Path

from playwright.sync_api import expect, sync_playwright

from CheckLayers import check, chromium_path


ROOT = Path(__file__).resolve().parents[1]
REGIONS = ("regionSide", "regionTop", "regionBottom")
READ_ONLY = {
    "baseAllowed", "baseHidden", "baseRegions", "sidePercent", "topPercent",
    "bottomPercent", "pageLayer", "pagePending",
}

# This page emulates the host side of the iframe's postMessage protocol.
# A one-pixel blue PNG supplies every synthetic cover. The fixtures include
# two pages, a rejected edit and a delayed acknowledgement for race tests.
HOST = r"""
doc => {
    const pixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNQW3oPAAKeAaow63h1AAAAAElFTkSuQmCC";
    const items = Array.from({length: 12}, (_, i) => ({
        id: (i + 1).toString(16).repeat(64), title: "Item" + (i + 1),
        kind: "scene", png: pixel, canPlay: true
    }));
    const regions = ["regionSide", "regionTop", "regionBottom"];
    const fields = [...regions, "baseMode", "panelOpacity", "darkBase", "fps", "sidebar"];
    const profile = window.profile = {
        ok: true, enabled: true, total: items.length, paused: false, still: false,
        engine: true, active: items[0].id, fit: "cover", strength: 52, lightBoost: true,
        focusOnly: false, baseAllowed: true, baseMode: true, baseRegions: true,
        regionSide: 13, regionTop: 24, regionBottom: 90, darkBase: false,
        panelOpacity: 44, baseHidden: false
    };
    const frame = document.createElement("iframe");
    window.calls = [];
    window.rejectNext = false;
    window.delayNext = false;
    addEventListener("message", event => {
        const d = event.data;
        if (event.source !== frame.contentWindow || !d.id) return;
        const send = result => event.source.postMessage({jsonrpc: "2.0", id: d.id, result}, "*");
        if (d.method === "ui/initialize") return send({hostContext: {theme: "light"}});
        if (d.method !== "tools/call" || d.params.name !== "lumapane_view")
            throw new Error("Unexpected panel request");
        const arg = d.params.arguments;
        calls.push(arg);
        if (window.rejectNext) {
            window.rejectNext = false;
            return send({_meta: {lumapane: {ok: false, message: "TEST-DECLINED"}}});
        }
        const terminal = arg.target === "terminal";
        if (!terminal) {
            if (arg.action === "apply") profile.active = arg.id;
            for (const key of fields) if (key in arg) profile[key] = arg[key];
            profile.baseHidden = profile.baseMode && profile.panelOpacity === 100 &&
                (!profile.baseRegions || regions.every(k => profile[k] === 100));
        }
        const data = {...profile};
        if (terminal) Object.assign(data, {
            baseAllowed: false, baseMode: false, baseRegions: false,
            baseHidden: false, pageLayer: false, pagePending: false
        });
        if (arg.action === "library") {
            const sorted = items.slice().sort((a, b) =>
                (b.id === profile.active) - (a.id === profile.active));
            data.page = arg.page;
            data.pages = Math.ceil(items.length / arg.count);
            data.items = sorted.slice(arg.page * arg.count, (arg.page + 1) * arg.count);
        }
        const reply = () => send({_meta: {lumapane: data}});
        if (window.delayNext && arg.action === "base") {
            window.delayNext = false;
            window.flush = reply;
        } else reply();
    });
    frame.style = "width:100vw;height:1120px;border:0";
    frame.sandbox = "allow-scripts";
    frame.srcdoc = doc;
    document.body.style.margin = "0";
    document.body.append(frame);
}
"""

PREVIEW = """
node => {
    const color = (selector, pseudo) =>
        getComputedStyle(node.querySelector(selector), pseudo).backgroundColor;
    return [
        color(".prism-rail"), color(".prism-caption"),
        color(".prism-composer"), color(".prism", "::before")
    ].map(css => Number(css.split(",").pop().replace(")", "")));
}
"""


def panel_html(host):
    fonts = ROOT / "assets" / "fonts"
    panel = (ROOT / "src" / "Picker.html").read_text(encoding="utf-8-sig")
    values = {
        "HOST": host,
        "LABEL": host.title(),
        "NONCE": "ab" * 32,
        "ICON": "",
        "OFL": html.escape((fonts / "OFL.txt").read_text(encoding="utf-8-sig")),
        "GOOGLE_SANS": base64.b64encode((fonts / "GoogleSans-Latin.woff2").read_bytes()).decode(),
    }
    for key, value in values.items():
        panel = panel.replace(f"__LUMAPANE_{key}__", value)
    check("__LUMAPANE_" not in panel, "Unfilled panel template")
    return panel


class Picker:
    def __init__(self, page, host):
        self.host = host
        self.page = page
        page.set_default_timeout(5000)
        page.goto("data:text/html,<!doctype html><body></body>")
        page.evaluate(HOST, panel_html(host))
        self.frame = page.locator("iframe").element_handle().content_frame()
        self.element("browse").click()
        expect(self.element("region-sliders")).to_be_visible()

    def element(self, name):
        return self.frame.locator("#" + name)

    def count(self):
        return self.page.evaluate("calls.length")

    def next_call(self, previous):
        self.page.wait_for_function("count => calls.length > count", arg=previous)

    def refresh(self, change):
        previous = self.count()
        self.page.evaluate(change)
        self.element("refresh").click()
        self.next_call(previous)
        expect(self.element("cards")).to_have_attribute("aria-busy", "false")

    def apply(self):
        previous = self.count()
        self.element("apply").click()
        self.page.wait_for_function(
            "count => calls.slice(count).some(x => x.action === 'apply')", arg=previous)
        expect(self.element("apply")).to_be_enabled()
        expect(self.element("cards")).to_have_attribute("aria-busy", "false")
        return self.page.evaluate("calls.filter(x => x.action === 'apply').at(-1)")

    def adjust(self, **values):
        # One event loop turn models a burst of slider changes.
        self.frame.evaluate("""
            values => {
                for (const [key, value] of Object.entries(values)) {
                    const control = document.getElementById(key);
                    control.value = value;
                    control.dispatchEvent(new Event("input", {bubbles: true}));
                }
            }
        """, values)

    def commit(self, **values):
        previous = self.count()
        self.adjust(**values)
        self.next_call(previous)
        expect(self.element("base-state")).not_to_contain_text("同步")
        check(self.count() == previous + 1, "Slider edits were not coalesced")
        return self.page.evaluate("calls.at(-1)")

    def check_fields(self, request, expected=None):
        if expected is None:
            check(not set(request).intersection(REGIONS), "Inapplicable region fields were sent")
            return
        check(request["baseMode"] and request["target"] == self.host, "Wrong base target")
        check(request["action"] in ("base", "apply"), "Region fields attached to another action")
        actual = tuple(request.get(key) for key in REGIONS)
        check(actual == expected, f"Region values expected {expected}, received {actual}")


def check_layout(panel):
    for key, value in zip(REGIONS, (13, 24, 90)):
        expect(panel.element(key)).to_have_value(str(value))
        expect(panel.element(key + "-value")).to_have_text(f"{value}%")
    expect(panel.element("preview-art").locator("img")).to_be_visible()
    check(panel.element("preview-art").locator("img").evaluate("img => img.naturalWidth === 1"),
          "Synthetic cover could not be decoded")
    for width in (275, 320, 450, 760, 1180):
        panel.page.set_viewport_size({"width": width, "height": 900})
        check(panel.frame.evaluate("document.documentElement.scrollWidth <= innerWidth"),
              f"Panel overflow at {width}px")
        check(panel.element("region-sliders").evaluate(
            "el => Array.from(el.querySelectorAll('input')).every(x => x.clientWidth > 40)"),
            f"Slider collapsed at {width}px")
        alphas = panel.element("preview").evaluate(PREVIEW)
        check(alphas == [0.13, 0.24, 0.90, 0.44], f"Wrong preview at {width}px: {alphas}")


def check_live(panel):
    first = panel.commit(regionSide=0, regionTop=31, regionBottom=100, panelOpacity=68)
    panel.check_fields(first, (0, 31, 100))
    check(first["panelOpacity"] == 68, "Main area did not retain its own opacity")
    full = panel.commit(regionTop=100, regionSide=100, panelOpacity=100)
    panel.check_fields(full, (100, 100, 100))
    expect(panel.element("base-state")).to_contain_text("所有分区")
    panel.check_fields(panel.commit(regionBottom=12), (100, 100, 12))
    expect(panel.element("base-state")).not_to_contain_text("所有分区")

    panel.page.evaluate("window.rejectNext = true")
    rejected = panel.commit(regionSide=12, regionTop=45, regionBottom=77)
    panel.check_fields(rejected, (12, 45, 77))
    expect(panel.element("notice")).to_contain_text("TEST-DECLINED")
    for key, value in zip(REGIONS, (100, 100, 12)):
        expect(panel.element(key)).to_have_value(str(value))

    panel.page.evaluate("window.delayNext = true")
    panel.adjust(regionSide=4, regionTop=5)
    panel.page.wait_for_function("!!window.flush")
    panel.adjust(regionSide=47, regionBottom=88)
    panel.page.evaluate("flush()")
    expect(panel.element("base-state")).not_to_contain_text("同步")
    panel.check_fields(panel.page.evaluate("calls.at(-1)"), (47, 5, 88))

    for enabled in (False, True):
        previous = panel.count()
        panel.element("baseMode").click()
        panel.next_call(previous)
        panel.element("region-sliders").wait_for(state="visible" if enabled else "hidden")
        request = panel.page.evaluate("calls.at(-1)")
        check(request["baseMode"] is enabled, "Unexpected base toggle")
        panel.check_fields(request, (47, 5, 88) if enabled else None)


def check_draft(panel):
    panel.element("next").click()
    expect(panel.element("chosen")).to_have_text("Item7")
    previous = panel.count()
    panel.adjust(regionSide=28, regionTop=12, regionBottom=11, panelOpacity=25)
    # Exceed the 210 ms slider debounce. A draft must not mutate the live item.
    panel.page.wait_for_timeout(300)
    check(panel.count() == previous, "Unapplied draft sent a live change")
    panel.check_fields(panel.apply(), (28, 12, 11))
    expect(panel.element("pageno")).to_have_text("1 / 2")
    expect(panel.element("chosen")).to_have_text("Item7")
    panel.element("mode").select_option("terminal")
    expect(panel.element("opacity-controls")).to_be_visible()
    expect(panel.element("region-sliders")).to_be_hidden()
    panel.check_fields(panel.apply())
    panel.element("mode").select_option("desktop")
    expect(panel.element("region-sliders")).to_be_visible()


def check_fallback(panel):
    # Partial responses must not inherit old slider values, even when a host
    # still advertises the legacy split-mode flag.
    for change in ("delete profile.regionTop", "profile.regionTop = 1.25",
                   "profile.regionTop = 101", "profile.regionTop = -1",
                   "profile.regionTop = '30'", "profile.regionTop = null"):
        panel.refresh(change)
        expect(panel.element("region-sliders")).to_be_hidden()
        panel.check_fields(panel.commit(panelOpacity=15))
        panel.refresh("profile.regionTop = 12")
        expect(panel.element("region-sliders")).to_be_visible()
    panel.refresh("profile.baseRegions = false")
    expect(panel.element("region-sliders")).to_be_hidden()
    panel.check_fields(panel.commit(panelOpacity=28))
    panel.refresh("profile.baseAllowed = false")
    expect(panel.element("base-controls")).to_be_hidden()
    request = panel.apply()
    panel.check_fields(request)
    check("baseMode" not in request, "Unapproved base fields were sent")


def check_page_mode(panel):
    panel.refresh("Object.assign(profile, {baseRegions: true, baseAllowed: true, pagePending: true})")
    expect(panel.element("page-wait")).to_be_visible()
    expect(panel.element("base-controls")).to_be_hidden()
    check(set(panel.apply()) == {"action", "nonce", "target", "id", "fit", "focusOnly", "still"},
          "A disconnected page can save only its selection and playback options")
    panel.refresh("""Object.assign(profile, {
        pagePending: false, pageLayer: true, shade: 28, sidebar: 56, bubble: 54,
        composer: 54, topbar: 38, area: 18, blur: 3, fps: 30
    })""")
    panel.element("fps").select_option("60")
    panel.page.wait_for_function("calls.at(-1).action === 'surface'")
    request = panel.page.evaluate("calls.at(-1)")
    panel.check_fields(request)
    check(request["fps"] == 60 and request["id"] == "7" * 64, "FPS update changed the wrong item")


def exercise(context, host):
    page = context.new_page()
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    try:
        panel = Picker(page, host)
        check_layout(panel)
        check_live(panel)
        check_draft(panel)
        check_fallback(panel)
        check_page_mode(panel)
        for request in page.evaluate("calls"):
            check(READ_ONLY.isdisjoint(request), "Panel tried to change a desktop-only setting")
        check(not errors, f"Panel errors: {errors}")
        print(f"PASS {host} ({panel.count()} simulated calls)")
    finally:
        page.close()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--chromium", help="Path to a locally installed Chromium, Chrome or Edge executable")
    args = parser.parse_args()
    with sync_playwright() as playwright:
        engine = playwright.chromium
        browser = engine.launch(
            executable_path=chromium_path(engine, args.chromium),
            headless=True, chromium_sandbox=True,
            args=["--disable-background-networking", "--disable-component-update", "--disable-sync"],
        )
        try:
            context = browser.new_context(offline=True, service_workers="block", accept_downloads=False)
            requests = []

            def reject(route):
                requests.append(route.request.resource_type)
                route.abort()

            context.route("**/*", reject)
            print("Chromium", browser.version)
            for host in ("codex", "antigravity"):
                exercise(context, host)
                check(not requests, "The panel attempted a network request")
            context.close()
        finally:
            browser.close()


if __name__ == "__main__":
    main()
