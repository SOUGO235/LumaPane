"""Exercise the panel handshake, region and playback controls in an isolated, offline MCP host.

Run python tools/CheckPanelRegions.py [--chromium PATH] with Python 3,
Playwright and a locally installed Chromium-family browser. The fake host
uses in-memory fixtures. It never connects to the desktop clients, reads
a wallpaper library, opens a saved browser profile, records images or changes audio.

离线自检需 Python 3、Playwright 和本机 Chromium、Chrome 或 Edge。
运行 python tools/CheckPanelRegions.py，可用 --chromium 指定浏览器程序。
测试在临时浏览器环境内模拟面板，不读取已有配置、壁纸库或会话，不截图或更改音量。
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
# two pages, a dropped handshake and delayed acknowledgements for race tests.
HOST = r"""
({doc, scenario}) => {
    const pixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNQW3oPAAKeAaow63h1AAAAAElFTkSuQmCC";
    const items = Array.from({length: 12}, (_, i) => ({
        id: (i + 1).toString(16).repeat(64), title: "Item" + (i + 1),
        kind: "scene", png: pixel, canPlay: true
    }));
    const regions = ["regionSide", "regionTop", "regionBottom"];
    const fields = [...regions, "baseMode", "panelOpacity", "darkBase", "strength", "fps", "sidebar"];
    const profile = window.profile = {
        ok: true, enabled: true, total: items.length, paused: false, still: false,
        engine: true, active: items[0].id, fit: "cover", strength: 52, lightBoost: true,
        focusOnly: false, baseAllowed: true, baseMode: true, baseRegions: true,
        regionSide: 13, regionTop: 24, regionBottom: 90, darkBase: false,
        panelOpacity: 44, baseHidden: false
    };
    if (scenario === "playback") Object.assign(profile, {
        playbackSupported: true, volume: 28, muted: true, resolution: 1920,
        audioStatus: "模拟音频，未连接实际引擎"
    });
    if (scenario === "queue") profile.baseMode = false;
    const frame = document.createElement("iframe");
    window.calls = [];
    window.events = [];
    window.commits = [];
    window.dropMetadata = false;
    window.rejectNext = false;
    window.delayNext = false;
    window.holdAction = "";
    addEventListener("message", event => {
        const d = event.data;
        if (event.source !== frame.contentWindow) return;
        if (d.commitMarker) return commits.push(calls.length);
        if (d.method === "ui/notifications/initialized") return events.push(d.method);
        if (!d.method && d.id === 300) {
            window.tornDown = !!d.result;
            return;
        }
        if (!d.id) return;
        const send = result => event.source.postMessage({jsonrpc: "2.0", id: d.id, result}, "*");
        if (d.method === "ui/initialize") {
            window.hello = d.params;
            events.push(d.method);
            const result = {
                protocolVersion: scenario === "alternate" ? "other-version" : d.params.protocolVersion,
                hostInfo: {name: "fixture", version: "1"}, hostCapabilities: {serverTools: {}},
                hostContext: {theme: "light"}
            };
            if (events.length === 1 && scenario === "delay") {
                window.replyLate = () => send(result);
                return;
            }
            if (events.length === 1 && scenario === "empty") return send({});
            return send(result);
        }
        if (d.method !== "tools/call" || d.params.name !== "lumapane_view")
            throw new Error("Unexpected panel request");
        const arg = d.params.arguments;
        calls.push(arg);
        events.push(arg.action);
        if (window.dropMetadata) {
            window.dropMetadata = false;
            return send({content: []});
        }
        if (calls.length === 1 && scenario === "incomplete")
            return send({_meta: {lumapane: {ok: true}}});
        if (window.rejectNext) {
            window.rejectNext = false;
            return send({_meta: {lumapane: {ok: false, message: "TEST-DECLINED"}}});
        }
        const terminal = arg.target === "terminal";
        if (arg.action === "quality") profile.resolution = arg.resolution;
        if (arg.action === "audio") {
            if ("volume" in arg) {
                profile.volume = arg.volume;
                profile.muted = arg.volume === 0;
            } else profile.muted = arg.muted;
        }
        if (arg.action === "pause" || arg.action === "resume")
            profile.paused = arg.action === "pause";
        if (arg.action === "clear") Object.assign(profile, {enabled: false, active: ""});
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
        if (calls.length === 1 && scenario === "hold") {
            window.releaseStatus = reply;
            return;
        }
        if (window.holdAction === arg.action || (window.delayNext && arg.action === "base")) {
            window.holdAction = "";
            window.delayNext = false;
            window.flush = patch => send({_meta: {lumapane: {...data, ...patch}}});
            window.failDeferred = () => send({content: []});
        } else reply();
    });
    frame.style = "width:100vw;height:1120px;border:0";
    frame.sandbox = "allow-scripts";
    frame.srcdoc = scenario === "blocked" ? doc.replace("<head>",
        '<head><meta http-equiv="Content-Security-Policy" content="script-src \'none\'">') : doc;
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
    def __init__(self, page, host, scenario="normal"):
        self.host = host
        self.page = page
        page.set_default_timeout(5000)
        page.goto("data:text/html,<!doctype html><body></body>")
        page.evaluate(HOST, {"doc": panel_html(host), "scenario": scenario})
        self.frame = page.locator("iframe").element_handle().content_frame()
        if scenario == "normal":
            self.element("browse").click()
            expect(self.element("region-sliders")).to_be_visible()

    def element(self, name):
        return self.frame.locator("#" + name)

    def count(self):
        return self.page.evaluate("calls.length")

    def next_call(self, previous):
        self.page.wait_for_function("count => calls.length > count", arg=previous)

    def hold(self, action):
        self.page.evaluate("action => { window.flush = null; window.holdAction = action; }", action)

    def wait_held(self):
        self.page.wait_for_function("!!window.flush")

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

    def release(self, key, value, action):
        # Both messages are posted to the same parent in one event loop turn.
        # The edit must arrive before the marker, without relying on timing.
        before = self.count()
        marker = self.page.evaluate("commits.length")
        self.element(key).evaluate("""
            (slider, value) => {
                slider.value = value;
                for (const type of ["input", "change", "change"])
                    slider.dispatchEvent(new Event(type, {bubbles: true}));
                parent.postMessage({commitMarker: true}, "*");
            }
        """, value)
        self.page.wait_for_function("n => commits.length > n", arg=marker)
        check(self.page.evaluate("commits.at(-1)") == before + 1, "Release did not flush exactly once")
        request = self.page.evaluate("calls.at(-1)")
        check(request["action"] == action, f"Wrong release action for {key}")
        self.page.wait_for_timeout(250)
        check(self.count() == before + 1, "Debounce resent a committed edit")
        return request

    def check_fields(self, request, expected=None):
        if expected is None:
            check(not set(request).intersection(REGIONS), "Inapplicable region fields were sent")
            return
        check(request["baseMode"] and request["target"] == self.host, "Wrong base target")
        check(request["action"] in ("base", "apply"), "Region fields attached to another action")
        actual = tuple(request.get(key) for key in REGIONS)
        check(actual == expected, f"Region values expected {expected}, received {actual}")


def check_connection(context, host, scenario):
    page = context.new_page()
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    try:
        if scenario == "delay" and hasattr(page, "clock"):
            page.clock.install()
        panel = Picker(page, host, scenario)
        browse = panel.element("browse")
        status = panel.element("status")
        fallback = panel.element("fallback")
        if scenario == "blocked":
            expect(fallback).to_be_visible()
            expect(fallback).to_contain_text("LumaPane.exe")
            expect(browse).to_be_disabled()
            check(not page.evaluate("events"), "Blocked script contacted the host")
            return
        if scenario == "hold":
            page.wait_for_function("!!window.releaseStatus")
            # A response sent by the iframe itself must not unlock the panel.
            panel.frame.evaluate("""window.postMessage({
                jsonrpc: "2.0", id: 2, result: {_meta: {lumapane: {
                    ok: true, enabled: false, total: 0, engine: true
                }}}
            }, "*")""")
            expect(status).to_have_text("正在检查插件")
            expect(browse).to_be_disabled()
            expect(panel.element("open")).to_be_disabled()
            page.evaluate("releaseStatus()")
        if scenario == "delay":
            page.wait_for_function("!!window.replyLate")
            if hasattr(page, "clock"):
                page.clock.fast_forward(7000)
            expect(browse).to_have_text("重新连接", timeout=9000)
            page.evaluate("replyLate()")
        if scenario in ("delay", "empty", "incomplete"):
            expect(browse).to_have_text("重新连接")
            expect(fallback).to_be_visible()
            expect(panel.element("pause")).to_be_disabled()
            check(panel.count() == int(scenario == "incomplete"), "Premature panel request")
            browse.click()
        expect(status).to_have_text("引擎已连接")
        expect(fallback).to_be_hidden()
        expect(panel.element("open")).to_be_enabled()
        init = page.evaluate("hello")
        check(init["appCapabilities"]["availableDisplayModes"] == ["inline", "fullscreen"],
              "The panel must support both advertised display modes")
        expected = ["ui/initialize"] * (2 if scenario in ("delay", "empty") else 1)
        expected += ["ui/notifications/initialized", "status"]
        if scenario == "incomplete":
            expected.append("status")
        check(page.evaluate("events") == expected, "Unexpected handshake or premature gallery request")

        if scenario == "alternate":
            browse.click()
            expect(panel.element("region-sliders")).to_be_visible()
            page.evaluate("window.dropMetadata = true")
            panel.element("apply").click()
            expect(browse).to_have_text("重新连接")
            expect(panel.element("wall")).to_be_hidden()
            expect(panel.element("cards").locator(".tile")).to_have_count(0)
            expect(panel.element("pause")).to_be_disabled()
            browse.click()
            expect(status).to_have_text("引擎已连接")
            check(page.evaluate("events") == expected + ["library", "apply", "status"],
                  "Reconnect replayed a write or reopened the gallery")
            page.evaluate("""document.querySelector("iframe").contentWindow.postMessage({
                jsonrpc: "2.0", id: 300, method: "ui/resource-teardown", params: {}
            }, "*")""")
            expect(status).to_have_text("面板已关闭")
            page.wait_for_function("!!window.tornDown")
            expect(browse).to_be_disabled()
            expect(panel.element("open")).to_be_disabled()
        check(not errors, f"Bridge errors: {errors}")
    finally:
        page.close()


def check_layout(panel):
    expect(panel.element("playback")).to_be_hidden()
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
    panel.check_fields(panel.release("regionSide", 67, "base"), (67, 24, 90))
    check(panel.release("panelOpacity", 33, "base")["panelOpacity"] == 33, "Main area not committed")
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
        if not enabled:
            check(panel.release("level", 51, "opacity")["strength"] == 51, "Opacity not committed")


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
    expect(panel.element("surface-state")).not_to_contain_text("同步")
    check(panel.release("sidebar", 78, "surface")["sidebar"] == 78, "Page slider not committed")


def check_playback(panel):
    page, el = panel.page, panel.element
    expect(el("playback-summary")).to_have_text("静音 · 1080p")
    el("playback").locator("summary").click()
    expect(el("playback-info")).to_contain_text("包括桌面壁纸")
    expect(el("audio-status")).to_contain_text("模拟音频")
    expect(el("volume")).to_have_value("28")
    check(panel.count() == 1, "Showing global controls must not open the library")
    for width in (275, 320, 760):
        page.set_viewport_size({"width": width, "height": 900})
        check(panel.frame.evaluate("document.documentElement.scrollWidth <= innerWidth"),
              f"Playback controls overflow at {width}px")

    def check_call(action, key, value, target=panel.host):
        request = page.evaluate("calls.at(-1)")
        check(set(request) == {"target", "action", "nonce", key}, "Unexpected global playback fields")
        check(request["action"] == action and request["target"] == target and request[key] == value,
              "Incorrect playback request")

    panel.adjust(volume=47)
    panel.adjust(volume=71)
    expect(el("volume-value")).to_have_text("71%")
    check(panel.count() == 1, "Dragging volume changed audio before release")
    panel.hold("audio")
    el("volume").dispatch_event("change")
    panel.wait_held()
    expect(el("quality")).to_be_disabled()
    expect(el("mute")).to_be_disabled()
    el("volume").dispatch_event("change")
    page.evaluate("flush()")
    expect(el("mute")).to_have_text("静音")
    check(panel.count() == 2, "Volume release was sent twice")
    check_call("audio", "volume", 71)
    for muted in (True, False):
        el("mute").click()
        expect(el("mute")).to_have_attribute("aria-pressed", str(muted).lower())
        check_call("audio", "muted", muted)
    for volume in (0, 100):
        panel.release("volume", volume, "audio")
        check_call("audio", "volume", volume)
        expect(el("mute")).to_have_attribute("aria-pressed", str(volume == 0).lower())
    for width in (1280, 1920, 2560, 3840):
        previous = panel.count()
        el("quality").select_option(str(width))
        panel.next_call(previous)
        expect(el("quality")).to_be_enabled()
        check_call("quality", "resolution", width)
    expect(el("playback-summary")).to_have_text("100% · 4K")
    # Only a fresh status updates the displayed tier. Neither a reduced tier
    # nor a restored one should change the user's selected rendering limit.
    expect(el("quality-status")).to_be_hidden()
    # A slow read-back is polled with status only. A newer gesture always wins.
    before = panel.count()
    panel.hold("audio")
    el("mute").click()
    panel.wait_held()
    page.evaluate("""() => {
        profile.audioState = 'verified'; profile.audioStatus = 'Mixer confirmed';
        profile.autoBalance = true; profile.qualityStatus = '当前 1440p，负载降低后恢复';
        flush({audioState: 'pending', audioStatus: 'Waiting for mixer'});
    }""")
    expect(el("audio-status")).to_have_text("Waiting for mixer")
    expect(el("audio-status")).to_have_text("Mixer confirmed")
    expect(el("quality-label")).to_have_text("全局画质上限")
    expect(el("quality-status")).to_have_text("当前 1440p，负载降低后恢复")
    expect(el("quality")).to_have_value("3840")
    expect(el("playback-summary")).to_have_text("静音 · 上限 4K")
    check(page.evaluate("n => calls.slice(n).map(c => c.action)", before) == ["audio", "status"],
          "A pending mixer change was replayed")
    page.evaluate("profile.qualityStatus = '当前 4K'")
    el("mute").click()
    expect(el("mute")).to_have_text("静音")
    expect(el("volume")).to_have_value("100")
    expect(el("quality-status")).to_have_text("当前 4K")
    expect(el("quality")).to_have_value("3840")
    page.evaluate("window.rejectNext = true")
    panel.release("volume", 61, "audio")
    expect(el("volume")).to_have_value("100")
    expect(el("volume-value")).to_have_text("100%")
    page.evaluate("window.rejectNext = true")
    el("quality").select_option("1280")
    expect(el("quality")).to_have_value("3840")
    el("mode").select_option("terminal")
    expect(el("mute")).to_be_enabled()
    el("mute").click()
    expect(el("mute")).to_have_text("取消静音")
    check_call("audio", "muted", True, "terminal")
    # Missing metadata after a write must never cause a replay on reconnect.
    before = panel.count()
    page.evaluate("window.dropMetadata = true")
    el("mute").click()
    expect(el("browse")).to_have_text("重新连接")
    expect(el("playback")).to_be_hidden()
    el("browse").click()
    expect(el("playback")).to_be_visible()
    check(page.evaluate("n => calls.slice(n).map(c => c.action)", before) == ["audio", "status"],
          "Reconnecting replayed an audio change")
    el("browse").click()
    expect(el("wall")).to_be_visible()
    panel.refresh("profile.playbackSupported = false")
    expect(el("playback")).to_be_hidden()


def check_delayed_edits(panel):
    page, el = panel.page, panel.element
    el("browse").click()
    expect(el("opacity-controls")).to_be_visible()

    def drag(value):
        el("level").evaluate("""(e,value) => {
            e.value = value;
            for (const event of ["input", "change"]) e.dispatchEvent(new Event(event, {bubbles: true}));
        }""", value)

    def queue_edit():
        before = panel.count()
        panel.hold("opacity")
        drag(30)
        panel.wait_held()
        drag(52)
        return before

    def inspect(before, expected, values):
        calls = page.evaluate("n => calls.slice(n)", before)
        check([c["action"] for c in calls] == expected, f"Unexpected delayed sequence: {calls}")
        edits = [c for c in calls if c["action"] == "opacity"]
        check([c["strength"] for c in edits] == values and all(c["id"] == "1" * 64 for c in edits),
              "Lost, duplicated or misdirected slider update")

    for trigger, follow in (("pause", ["pause"]), ("favorite", ["favorite", "library"]),
                            ("refresh", ["library"]), ("card", []), ("hide", ["status"])):
        before = queue_edit()
        if trigger == "card":
            el("cards").locator(".tile").nth(1).click()
        elif trigger == "favorite":
            el("cards").locator(".heart").nth(1).click()
        else:
            el(trigger).click()
        if trigger == "pause":
            page.wait_for_timeout(500)
        inspect(before, ["opacity"], [30])
        page.evaluate("flush()")
        page.wait_for_function("n => calls.length >= n", arg=before + 2 + len(follow))
        expect(el("pause")).to_be_enabled()
        expect(el("cards")).to_have_attribute("aria-busy", "false")
        inspect(before, ["opacity", "opacity", *follow], [30, 52])
        if trigger == "pause":
            el("pause").click()
            expect(el("pause")).to_have_text("暂停全部")
        if trigger == "card":
            expect(el("chosen")).to_have_text("Item2")
            el("cards").locator(".tile").first.click()
        if trigger == "hide":
            el("browse").click()
            expect(el("wall")).to_be_visible()

    # An outstanding library response belongs to the previous gallery. It
    # cannot mark the new connection as stale, even when metadata is missing.
    panel.hold("library")
    el("refresh").click()
    panel.wait_held()
    el("hide").click()
    expect(el("status")).to_have_text("引擎已连接")
    expect(el("browse")).to_be_enabled()
    page.evaluate("failDeferred()")
    el("browse").click()
    expect(el("wall")).to_be_visible()
    expect(el("status")).to_have_text("引擎已连接")

    # Overriding operations carry their own values and cancel pending edits.
    for trigger in ("apply", "reset"):
        before = queue_edit()
        el(trigger).click()
        page.evaluate("flush()")
        page.wait_for_function("n => calls.length >= n", arg=before + 3)
        expect(el("cards")).to_have_attribute("aria-busy", "false")
        inspect(before, ["opacity", "apply" if trigger == "apply" else "clear", "library"], [30])
    panel.refresh("Object.assign(profile, {enabled: true, active: '1'.repeat(64)})")
    for patch in ("{active: '2'.repeat(64)}", "{baseAllowed: false}", "{enabled: false}"):
        before = queue_edit()
        el("pause").click()
        page.evaluate(f"flush({patch})")
        expect(el("pause")).to_be_enabled()
        inspect(before, ["opacity"], [30])
        panel.refresh("profile.baseAllowed = true")
    before = queue_edit()
    el("pause").click()
    page.evaluate("failDeferred()")
    expect(el("browse")).to_have_text("重新连接")
    inspect(before, ["opacity"], [30])
    el("browse").click()
    expect(el("status")).to_have_text("引擎已连接")
    el("browse").click()
    expect(el("wall")).to_be_visible()
    before = queue_edit()
    el("pause").click()
    page.evaluate("""document.querySelector("iframe").contentWindow.postMessage({
        jsonrpc: "2.0", id: 300, method: "ui/resource-teardown", params: {}
    }, "*")""")
    page.wait_for_function("!!window.tornDown")
    page.evaluate("flush()")
    inspect(before, ["opacity"], [30])


def exercise(context, host, scenario="normal"):
    page = context.new_page()
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    try:
        panel = Picker(page, host, scenario)
        if scenario == "playback":
            check_playback(panel)
        elif scenario == "queue":
            check_delayed_edits(panel)
        else:
            check_layout(panel)
            check_live(panel)
            check_draft(panel)
            check_fallback(panel)
            check_page_mode(panel)
        for request in page.evaluate("calls"):
            check(READ_ONLY.isdisjoint(request), "Panel tried to change a desktop-only setting")
        check(not errors, f"Panel errors: {errors}")
        print(f"PASS {host} {scenario} ({panel.count()} simulated calls)")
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
                for scenario in ("blocked", "delay", "empty", "hold", "incomplete", "alternate"):
                    check_connection(context, host, scenario)
                print(f"PASS {host} handshake, fallback, timeout and reconnect")
                for scenario in ("normal", "playback", "queue"):
                    exercise(context, host, scenario)
                check(not requests, "The panel attempted a network request")
            context.close()
        finally:
            browser.close()


if __name__ == "__main__":
    main()
