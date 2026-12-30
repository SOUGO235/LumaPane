// Runs in one private Javascript world. Only the returned function is kept by
// the wallpaper host. It accepts bounded appearance options and JPEG bytes.
// It never looks at a conversation, account, input, history or app state.
(() => {
    "use strict";
    if (window !== window.top || !document.body || !document.head) return null;
    // The build supplies one of two constant profiles. Check the shell here,
    // before creating nodes. Never touch an embedded tab or an external page.
    const ag = __LUMAPANE_IS_ANTIGRAVITY__;
    if (!ag) {
        if (location.protocol !== "app:" || location.host !== "-" ||
            location.pathname !== "/index.html" ||
            /avatar-overlay|pet-overlay/i.test(location.search)) return null;
    } else {
        if (location.protocol !== "http:" || location.hostname !== "127.0.0.1" ||
            !location.port || !document.getElementById("root")) return null;
        // Match the bundled shell style tokens, including on initial load.
        // A localhost tab alone is not an Antigravity shell.
        let found = false;
        for (const sheet of document.styleSheets) {
            try {
                if (sheet.href && new URL(sheet.href).origin !== location.origin) continue;
                for (const rule of sheet.cssRules) {
                    if (rule.style && (rule.style.getPropertyValue("--agy-highlight-ring-stroke") ||
                        rule.style.getPropertyValue("--agy-bubble-ring"))) { found=true; break; }
                }
            } catch {}
            if (found) break;
        }
        if (!found) return null;
    }

    const root = document.documentElement;
    const canvas = document.createElement("canvas");
    const style = document.createElement("style");
    const id = crypto.randomUUID();
    canvas.id = "lumapane-wall";
    canvas.style.display = "none";
    canvas.inert = true;
    canvas.setAttribute("aria-hidden", "true");
    style.id = "lumapane-material";
    const ctx = canvas.getContext("2d", {alpha:false, desynchronized:true});
    if (!ctx || root.hasAttribute("data-lumapane")) return null;
    let css, compressed, seen = 0, present = false, generation = 0, timer = 0;
    let skippedHidden = false;
    const hidden = () => document.hidden || document.visibilityState === "hidden";
    function skipHiddenFrame() {
        // Present accepts only a completed draw (2). Remember why we skipped
        // until the host's immediate layout probe, even across a rapid restore.
        skippedHidden = true;
        compressed = null;
        return 3;
    }
    const owns = () => root.getAttribute("data-lumapane") === id;
    const drop = () => {
        generation++;
        if (owns()) root.removeAttribute("data-lumapane");
        canvas.remove();
        style.remove();
        canvas.width = canvas.height = 1;
        compressed = null;
        present = false;
        skippedHidden = false;
        if (timer) clearInterval(timer);
        timer = 0;
        return 1;
    };
    function renew() {
        seen = performance.now();
        if (!timer) timer = setInterval(() => {
            if (performance.now()-seen > 12000) drop();
        }, 2500);
    }
    // The host waits for each draw. Blob snapshots its input, so the next
    // frame can reuse this bounded decode buffer, including at 3840 x 2160.
    function decode(value) {
        if (typeof Uint8Array.prototype.setFromBase64 !== "function") return Uint8Array.fromBase64(value);
        const size = value.length / 4 * 3;
        if (!compressed || compressed.length < size)
            compressed = new Uint8Array(Math.ceil(size / 65536) * 65536);
        const { read, written } = compressed.setFromBase64(value);
        return read === value.length ? compressed.subarray(0, written) : null;
    }
    function tune(p) {
        if (!Array.isArray(p) || p.length < 6 || (p.length > 11 && p.length !== 14)) return 0;
        const [shade,main,panel,bubble,blur,fit,composer=bubble,topbar=38,tools=56,footer=0,ink="",left=0,bottom=0,protect=false] = p;
        if (![shade,main,panel,bubble,composer,topbar,tools,footer,left,bottom].every(v => Number.isInteger(v) && v >= 0 && v <= 100)
            || !Number.isInteger(blur) || blur < 0 || blur > 16 ||
            typeof protect !== "boolean" || typeof ink !== "string" || (ink !== "" && (ink.length !== 7 || !/^#[0-9a-f]{6}$/i.test(ink))) ||
            !["cover","contain","fill"].includes(fit)) return 0;
        // Gate both optional rules on our own node. With no color or footer
        // selected the application keeps its original cascade and inheritance.
        const auto = protect && !ink;
        canvas.toggleAttribute("data-lp-ink", ink !== "" || auto);
        canvas.toggleAttribute("data-lp-footer", footer > 0);
        canvas.toggleAttribute("data-lp-fade", shade < 100 && (left > 0 || bottom > 0));
        const rgb = parseInt(ink.slice(1), 16);
        const luma = ((rgb >> 16) * 54 + ((rgb >> 8) & 255) * 183 + (rgb & 255) * 19) / 256;
        const shadow = protect && ink ? "0 0 2px " + (luma >= 123 ? "#000d" : "#fffd") : "none";
        style.textContent = css + "\n:root[data-lumapane]{" +
            "--lp-dim:" + shade + "%;--lp-main:" + main + "%;--lp-panel:" + panel +
            "%;--lp-bubble:" + bubble + "%;--lp-composer:" + composer + "%;--lp-topbar:" + topbar +
            "%;--lp-tools:" + tools + "%;--lp-footer:" + footer + "%;--lp-blur:" + blur +
            "px;--lp-bleed:" + (fit==="cover" ? 2*blur : 0) + "px;--lp-fit:" + fit +
            ";--lp-left:" + (left * 0.85) + "%;--lp-bottom:" + (bottom * 0.85) + "%" +
            (auto ? "" : ";--lp-shadow:" + shadow) +
            (ink ? ";--lp-ink:" + ink : "") + "}";
        return 1;
    }
    return async function render(kind, value) {
        if (kind === 0) return drop();
        if (kind === 1) { css = value; return 1; }
        if (kind === 2) return tune(value);
        if (kind === 5) return ag ? Number(location.port) : 0;
        if (kind === 6) {
            // Report only shell presence and visibility. A hidden window still
            // has a valid session and can be probed without an active source.
            const paused = skippedHidden || hidden();
            skippedHidden = false;
            const ready = ag ? document.querySelector("#root .agy-shell .agy-inset-shell") &&
                !document.querySelector(".onboarding-shell") :
                document.querySelector("#root [data-app-shell-frame]");
            return !ready ? 1 : paused ? 3 : 2;
        }
        if (kind === 3) {
            // 3 MiB JPEG plus its base64 expansion.
            if (!css || (present && !owns()) || typeof value !== "string" ||
                !value.length || value.length % 4 || value.length > 4 * 1024 * 1024) return 0;
            if (hidden()) return skipHiddenFrame();
            const local = generation;
            const bytes = decode(value);
            if (!bytes) return 0;
            const image = await createImageBitmap(new Blob([bytes], {type:"image/jpeg"}));
            try {
                if (generation !== local || (present && !owns()) || image.width > 3840 ||
                    image.height > 3840 || image.width * image.height > 3840 * 2160) return 0;
                if (hidden()) return skipHiddenFrame();
                if (canvas.width !== image.width) canvas.width = image.width;
                if (canvas.height !== image.height) canvas.height = image.height;
                ctx.drawImage(image, 0, 0);
                if (!present) {
                    if (root.hasAttribute("data-lumapane")) return 0;
                    document.head.append(style);
                    document.body.prepend(canvas);
                    root.setAttribute("data-lumapane",id);
                    const computed = getComputedStyle(canvas);
                    if (!style.sheet || computed.position !== "fixed" || computed.pointerEvents !== "none") {
                        drop();
                        return 0;
                    }
                    present = true;
                }
                renew();
                return 2;
            } finally { image.close(); }
        }
        if (kind === 4) {
            if (present && owns() && canvas.isConnected && style.isConnected) {
                renew();
                return 2;
            }
            drop();
            return 1;
        }
        return 0;
    };
})()
