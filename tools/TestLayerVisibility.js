// Run with Node.js 18+ using synthetic shell markers and a deferred decoder.
// 离线测试两种页面外壳，无需启动客户端或读取用户配置。
"use strict";

const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const source = fs.readFileSync(path.join(__dirname, "../src/CodexLayer.js"), "utf8");

async function exercise(ag) {
    const attributes = new Map();
    const nodes = {};
    let workspace = true, decoded = 0, drawn = 0, closed = 0, finish = null;
    const document = {
        hidden: false, visibilityState: "visible",
        documentElement: {
            hasAttribute: key => attributes.has(key),
            getAttribute: key => attributes.get(key),
            setAttribute: (key, value) => attributes.set(key, value),
            removeAttribute: key => attributes.delete(key)
        },
        head: { append(node) { node.isConnected = true; } },
        body: { prepend(node) { node.isConnected = true; } },
        styleSheets: [{ cssRules: [{ style: {
            getPropertyValue: key => key === "--agy-bubble-ring" ? "fixture" : ""
        } }] }],
        getElementById: id => id === "root" ? {} : null,
        querySelector(selector) {
            if (selector === ".onboarding-shell") return workspace ? null : {};
            assert.equal(selector, ag ? "#root .agy-shell .agy-inset-shell" : "#root [data-app-shell-frame]");
            return ag || workspace ? {} : null;
        },
        createElement: tag => nodes[tag] = ({
            style: {}, sheet: tag === "style" ? {} : null,
            setAttribute() {}, remove() { this.isConnected = false; },
            toggleAttribute(key, value) {
                assert.equal(tag, "canvas");
                if (key === "data-lp-fade") this.fade = value;
                else if (key === "data-lp-ink") this.customColor = value;
                else {
                    assert.equal(key, "data-lp-footer");
                    this.customFooter = value;
                }
            },
            getContext: () => ({ drawImage() { drawn++; } })
        })
    };
    class Bytes extends Uint8Array {
        setFromBase64(value) {
            decoded++;
            const data = Buffer.from(value, "base64");
            this.set(data);
            return { read: value.length, written: data.length };
        }
    }
    const window = {};
    window.top = window;
    const render = vm.runInNewContext(source.replace("__LUMAPANE_IS_ANTIGRAVITY__", String(ag)), {
        window, document, Blob, Uint8Array: Bytes,
        location: ag ? { protocol: "http:", hostname: "127.0.0.1", port: "1" } :
            { protocol: "app:", host: "-", pathname: "/index.html", search: "" },
        crypto: { randomUUID: () => "fixture" },
        performance: { now: () => 1 }, setInterval: () => 1, clearInterval() {},
        getComputedStyle: () => ({ position: "fixed", pointerEvents: "none" }),
        createImageBitmap: () => new Promise(resolve => {
            finish = () => resolve({ width: 3840, height: 2160, close() { closed++; } });
        })
    });
    const packet = "/9j/"; // Only a marker. The mock never parses a real image.
    assert.equal(await render(1, "fixture"), 1);
    const legacy = [28, 18, 56, 54, 3, "cover"];
    const zones = [...legacy, 27, 45, 73];
    assert.equal(await render(2, legacy), 1);
    assert.match(nodes.style.textContent, /--lp-composer:54%;.*--lp-footer:0%;/);
    assert.equal(nodes.canvas.customColor, false);
    assert.equal(nodes.canvas.customFooter, false);
    assert.equal(await render(2, [...zones, 81, "#a0B2ff"]), 1);
    const themed = nodes.style.textContent;
    assert.match(themed, /--lp-composer:27%;.*--lp-footer:81%;.*--lp-ink:#a0B2ff}/);
    assert.equal(nodes.canvas.customColor, true);
    for (const color of ["red", "#fff", "#ff00ff00", " #112233", "#112233\n", "#00XX00",
        "#123456}*{display:none", "var(--accent)", null, false, 123456, ["#abcdef"]]) {
        assert.equal(await render(2, [...zones, 30, color]), 0);
    }
    for (const footer of [-1, 101, 13.5, "8", null, NaN])
        assert.equal(await render(2, [...zones, footer, ""]), 0);
    assert.equal(await render(2, [...zones, 8, "", "extra"]), 0);
    assert.equal(await render(2, null), 0);
    assert.equal(nodes.style.textContent, themed, "invalid options changed the stylesheet");
    assert.equal(nodes.canvas.customColor, true);
    assert.equal(nodes.canvas.customFooter, true);
    assert.equal(await render(2, [...zones, 0, "#FFFFFF", 80, 100, true]), 1);
    assert.equal(nodes.canvas.fade, true);
    assert.match(nodes.style.textContent, /--lp-left:68%;--lp-bottom:85%;--lp-shadow:0 0 2px #000d/);
    assert.equal(await render(2, [...zones, 0, "", 0, 0, true]), 1);
    assert.equal(nodes.canvas.customColor, true, "automatic ink needs no fixed color");
    assert.doesNotMatch(nodes.style.textContent, /--lp-ink:|--lp-shadow:/);
    assert.equal(await render(2, [...zones, 0, "", 0, 0, false]), 1);
    assert.equal(nodes.canvas.customColor, false);
    assert.equal(await render(2, [...zones, 0, "", -1, 0, true]), 0);
    assert.equal(await render(2, [...zones, 0, "", 0, 101, true]), 0);
    assert.equal(await render(2, [...zones, 0, "", 0, 0, "true"]), 0);
    assert.equal(await render(2, [100, ...zones.slice(1), 0, "#FFFFFF", 80, 100, true]), 1);
    assert.equal(nodes.canvas.fade, false, "fully hidden wallpaper must leave no page gradient");
    assert.equal(await render(2, [...zones, 100, ""]), 1);
    assert.equal(nodes.canvas.fade, false);
    assert.equal(nodes.canvas.customColor, false);
    assert.doesNotMatch(nodes.style.textContent, /--lp-ink:/);
    assert.match(nodes.style.textContent, /--lp-footer:100%;/);
    assert.equal(await render(2, zones), 1);
    assert.match(nodes.style.textContent, /--lp-footer:0%;/);
    assert.equal(nodes.canvas.customFooter, false);
    assert.equal(await render(6), 2);
    document.hidden = true;
    assert.equal(await render(6), 3);
    assert.equal(await render(3, packet), 3);
    assert.equal(decoded, 0);
    document.hidden = false;
    assert.equal(await render(6), 3, "the immediate probe must explain a skipped frame");
    assert.equal(await render(6), 2, "a visible page recovers without a new frame");

    const interrupted = render(3, packet);
    document.visibilityState = "hidden";
    finish();
    assert.equal(await interrupted, 3);
    assert.deepEqual([decoded, drawn, closed], [1, 0, 1]);
    assert.equal(await render(6), 3);
    assert.equal(await render(0), 1);
    assert.equal(await render(6), 3);
    workspace = false;
    assert.equal(await render(6), 1, "onboarding still suppresses the wallpaper");
    workspace = true;
    document.visibilityState = "visible";
    assert.equal(await render(6), 2);

    for (let round = 0; round < 2; ++round) {
        const visible = render(3, packet);
        finish();
        assert.equal(await visible, 2);
        assert.equal(await render(4), 2);
        document.hidden = true;
        assert.equal(await render(6), 3);
        assert.equal(await render(0), 1);
        assert.equal(attributes.size, 0);
        document.hidden = false;
        assert.equal(await render(6), 2);
    }
    assert.deepEqual([decoded, drawn, closed], [3, 2, 3]);
    console.log("PASS", ag ? "Antigravity" : "Codex", "appearance, hidden, decode race, restore and cleanup");
}

exercise(false).then(() => exercise(true)).catch(error => {
    console.error(error);
    process.exitCode = 1;
});
