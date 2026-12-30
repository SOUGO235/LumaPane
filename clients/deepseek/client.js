// DSH's web client loader supplies React and the two layout slots.
window.__ModuleLoader__.load({
  id: 'dsh-plugin-lumapane',
  factory(require) {
    const { createElement: h, useEffect, useRef, useState, useSyncExternalStore } = require('react')
    const endpoint = '/plugins-lumapane/v1'
    async function request(body, signal) {
      const res = await fetch(endpoint, {
        signal, method: 'POST', mode: 'same-origin', credentials: 'same-origin', redirect: 'error', cache: 'no-store',
        headers: { 'Content-Type': 'application/json', 'X-LumaPane': 'desktop' },
        body: JSON.stringify(body)
      })
      if (!res.ok) throw new Error('LumaPane unavailable')
      return res.json()
    }
    // Set only DSH's neutral label tokens. The renderer keeps its own glyphs,
    // shaping, caret and scrolling. No query or observer touches app content.
    const isColor = s => typeof s === 'string' && /^#[a-fA-F0-9]{6}$/.test(s)
    function useLabelColor() {
      useEffect(() => {
        const style = document.createElement('style')
        let visible = '', stopped = false, timer, watchdog, controller
        function reset() {
          visible = ''
          style.remove()
        }
        function apply(value) {
          if (!isColor(value)) return reset()
          const root = document.getElementById('root')
          const key = '--dsw-alias-label-primary'
          if (!root || !getComputedStyle(root).getPropertyValue(key).trim()) return reset()
          if (visible === value && style.isConnected &&
              getComputedStyle(root).getPropertyValue(key).trim() === value) return
          // Do not set foreground, status, brand, code or inverted-button colours.
          style.textContent = '#root{' +
            '--dsw-alias-label-primary:' + value + '!important;' +
            '--dsw-alias-label-secondary:' + value + 'e0!important;' +
            '--dsw-alias-label-tertiary:' + value + 'bf!important;' +
            '--dsw-alias-label-quaternary:' + value + 'a6!important;' +
            '--dsw-alias-label-dimmed:' + value + 'a6!important;}'
          if (!style.isConnected) document.head.appendChild(style)
          if (getComputedStyle(root).getPropertyValue(key).trim() !== value)
            return reset()
          visible = value
        }
        async function poll() {
          if (stopped || document.hidden) return
          const shown = visible
          const current = controller = new AbortController()
          const timeout = setTimeout(() => current.abort(), 2800)
          try {
            const result = await request({ op: 'tone', shown }, current.signal)
            if (stopped || current !== controller) return
            clearTimeout(watchdog)
            apply(result.color)
            if (visible) watchdog = setTimeout(reset, 3700)
          } catch {
            if (current === controller) reset()
          } finally { clearTimeout(timeout) }
          if (!stopped && current === controller)
            timer = setTimeout(poll, visible ? (visible === shown ? 80 : 0) : 850)
        }
        function resume() {
          clearTimeout(timer)
          clearTimeout(watchdog)
          controller?.abort()
          controller = undefined
          reset()
          if (!stopped && !document.hidden) poll()
        }
        document.addEventListener('visibilitychange', resume)
        poll()
        return () => {
          stopped = true
          document.removeEventListener('visibilitychange', resume)
          resume()
        }
      }, [])
    }

    function Picker({ close }) {
      const frame = useRef(null)
      const [html, show] = useState('')
      const [error, fail] = useState(false)
      useEffect(() => {
        let valid = true, key
        function release() {
          if (key) void request({ op: 'close', key }).catch(() => {})
          key = undefined
        }
        async function receive(event) {
          const child = frame.current?.contentWindow
          if (!valid || !key || !child || event.source !== child || event.origin !== 'null') return
          const packet = event.data
          if (!packet || packet.jsonrpc !== '2.0' || !Number.isSafeInteger(packet.id)) return
          const reply = { jsonrpc: '2.0', id: packet.id }
          if (packet.method === 'ui/initialize') {
            reply.result = {
              protocolVersion: '2026-01-26',
              hostInfo: { name: 'DeepSeek Harness', version: '0.2.5' },
              hostCapabilities: { serverTools: {} },
              hostContext: { displayMode: 'inline' }
            }
          } else if (packet.method === 'tools/call' && packet.params?.name === 'lumapane_view' &&
                     packet.params.arguments?.target === 'deepseek') {
            try { reply.result = await request({ op: 'view', key, args: packet.params.arguments }) }
            catch { if (valid) fail(true); release(); return }
          } else return
          if (valid && frame.current?.contentWindow === child) child.postMessage(reply, '*')
        }
        window.addEventListener('message', receive)
        request({ op: 'open' }).then(page => {
          key = page.key
          if (!valid) release()
          else if (!key || !page.html) fail(true)
          else show(page.html)
        }).catch(() => { if (valid) fail(true) })
        return () => {
          valid = false
          window.removeEventListener('message', receive)
          release()
        }
      }, [])
      return h('section', {
        role: 'dialog', 'aria-label': 'LumaPane', onKeyDown: e => { if (e.key === 'Escape') close() },
        style: {
          position: 'fixed', zIndex: 500, top: 52, bottom: 16, right: 16,
          width: 'min(424px, calc(100vw - 32px))', display: 'flex', flexDirection: 'column',
          borderRadius: 18, background: 'Canvas', color: 'CanvasText', border: '1px solid #858c9b44',
          boxShadow: '0 12px 48px #10172830', overflow: 'hidden', pointerEvents: 'auto',
          font: '14px "Google Sans", system-ui, sans-serif'
        }
      },
      h('div', { style: { display: 'flex', alignItems: 'center', gap: 10, padding: '9px 14px', borderBottom: '1px solid #858c9b33' } },
        h('strong', { style: { flex: 1 } }, 'LumaPane'),
        h('span', { style: { fontSize: 12, opacity: 0.7 } }, 'DeepSeek Harness'),
        h('button', { type: 'button', 'aria-label': '关闭 LumaPane', onClick: close,
          style: { cursor: 'pointer', color: 'inherit', fontSize: 19, width: 28 } }, '×')),
      error ? h('div', { role: 'alert', style: { padding: 20, lineHeight: 1.7 } },
        '面板未连接或已过期。请重新打开 LumaPane。如仍未连接，请在桌面伴侣中检查 DeepSeek 插件。') :
        html ? h('iframe', { ref: frame, title: 'LumaPane 壁纸设置', srcDoc: html, sandbox: 'allow-scripts',
          referrerPolicy: 'no-referrer', style: { flex: 1, minHeight: 0, width: '100%', border: 0 } }) :
          h('div', { role: 'status', style: { padding: 20 } }, '正在连接本机壁纸…'))
    }
    function apply(ctx) {
      const listeners = new Set()
      let open = false
      const snapshot = () => open
      const subscribe = fn => { listeners.add(fn); return () => listeners.delete(fn) }
      const toggle = next => { open = next; for (const fn of listeners) fn() }
      function Button({ wide }) {
        const active = useSyncExternalStore(subscribe, snapshot)
        return h('button', {
          type: 'button', title: 'LumaPane · Wallpaper Engine', 'aria-label': 'LumaPane',
          'aria-expanded': active, onClick: () => toggle(!open),
          style: { color: 'inherit', display: 'flex', alignItems: 'center', justifyContent: wide ? 'flex-start' : 'center',
            width: '100%', cursor: 'pointer', padding: '8px', gap: 9, fontSize: 13, borderRadius: 10,
            background: active ? '#5083ed24' : 'transparent' }
        }, h('svg', { width: 18, height: 18, viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor',
          strokeWidth: 1.7, strokeLinejoin: 'round', 'aria-hidden': true },
          h('rect', { x: 2, y: 4, width: 20, height: 16, rx: 4 }),
          h('circle', { cx: 8, cy: 9, r: 1.6 }), h('path', { d: 'm3 17 5-4 4 3 5-6 5 6' })),
        wide ? 'LumaPane' : null)
      }
      function Overlay() {
        useLabelColor()
        return useSyncExternalStore(subscribe, snapshot) ? h(Picker, { close: () => toggle(false) }) : null
      }
      for (const [name, Component] of [['sidebar.footer.action', Button], ['shell.overlay', Overlay]]) {
        ctx.slots.inject(name, () => ctx.slots.register({ name, id: 'lumapane', order: 45 }, Component))
      }
    }
    return { inject: ['slots'], apply }
  }
})
