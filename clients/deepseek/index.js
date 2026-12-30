// Cordis host half. Use the desktop's authenticated HTTP carrier. No listener,
// shell, chat/session API, user-supplied executable path or model tool.
import { spawn } from 'node:child_process'
import { connect } from 'node:net'
import { homedir } from 'node:os'
import { randomUUID, createHash } from 'node:crypto'
import { fileURLToPath } from 'node:url'

export const name = 'lumapane'
export const inject = ['webServer', 'profileContext']
const endpoint = '/plugins-lumapane/v1'
const executable = fileURLToPath(new URL('./bin/LumaPane.exe', import.meta.url))
const object = v => v !== null && typeof v === 'object' && !Array.isArray(v)
const local = ip => ['127.0.0.1', '::1', '::ffff:127.0.0.1'].includes(ip)
const reject = () => { throw new Error('LumaPane request rejected') }


// No model tool, file watcher or additional server. The resident accepts
// only the same-session signed desktop host. An acknowledgement means that
// the client actually applied the token, not merely that the panel opened.
const color = s => typeof s === 'string' && /^#[a-fA-F0-9]{6}$/.test(s)
function themePoll(shown, signal) {
  if (shown !== '' && !color(shown)) reject()
  const address = '\\\\.\\pipe\\LumaPane.dsh.ink.1.' + createHash('sha256').update(homedir()).digest('hex')
  return new Promise(resolve => {
    const socket = connect(address)
    let data = '', done = false
    const end = () => {
      if (done) return
      done = true
      socket.destroy()
      signal?.removeEventListener('abort', end)
      resolve({ color: color(data) ? data : '' })
    }
    socket.setTimeout(2400, end)
    signal?.addEventListener('abort', end, { once: true })
    socket.once('error', end).once('close', end)
    socket.once('connect', () => socket.write(shown || '-------', 'ascii'))
    socket.on('data', buf => {
      data += buf.toString('latin1')
      if (data.length >= 7) end()
    })
  })
}

// A panel owns one stdio process. The same MCP session verifies the nonce,
// project revision, host, mode and single-field edits on every request.
function worker(onClose) {
  const child = spawn(executable, ['--mcp', 'deepseek'], {
    windowsHide: true, shell: false, stdio: ['pipe', 'pipe', 'ignore']
  })
  let id = 0, buffer = '', ended = false, idle
  const jobs = new Map()
  function close() {
    if (ended) return
    ended = true
    clearTimeout(idle)
    onClose()
    for (const job of jobs.values()) {
      clearTimeout(job.timer)
      job.fail(new Error('LumaPane closed'))
    }
    jobs.clear()
    child.stdin.end()
    if (child.exitCode === null) child.kill()
  }
  child.once('exit', close)
  child.on('error', close)
  child.stdin.on('error', close)
  child.stdout.on('error', close)
  child.stdout.setEncoding('utf8')
  child.stdout.on('data', block => {
    buffer += block
    if (buffer.length > 3 * 1024 * 1024) return close()
    for (let i; (i = buffer.indexOf('\n')) !== -1;) {
      let frame
      try { frame = JSON.parse(buffer.slice(0, i).trim()) } catch { return close() }
      buffer = buffer.slice(i + 1)
      const job = jobs.get(frame?.id)
      if (!job) return close()
      clearTimeout(job.timer)
      jobs.delete(frame.id)
      if (frame.error || !frame.result) job.fail(new Error('LumaPane refused'))
      else job.done(frame.result)
    }
  })
  function send(method, params, notify = false) {
    if (ended || jobs.size >= 6) reject()
    clearTimeout(idle)
    idle = setTimeout(close, 10 * 60_000)
    idle.unref()
    const request = { jsonrpc: '2.0', method, params }
    if (!notify) request.id = ++id
    const line = JSON.stringify(request)
    if (Buffer.byteLength(line) > 8192) reject()
    child.stdin.write(line + '\n')
    if (!notify) return new Promise((done, fail) => {
      const timer = setTimeout(close, 25000)
      jobs.set(request.id, { done, fail, timer })
    })
  }
  return {
    close,
    async open() {
      await send('initialize', {
        protocolVersion: '2025-06-18',
        capabilities: { extensions: { 'io.modelcontextprotocol/ui': { mimeTypes: ['text/html;profile=mcp-app'] } } },
        clientInfo: { name: 'lumapane-deepseek', version: '0.2.6' }
      })
      send('notifications/initialized', {}, true)
      const page = await send('resources/read', { uri: 'ui://lumapane/picker.html' })
      const html = page.contents?.[0]?.text
      if (typeof html !== 'string' || !html.includes('host="deepseek"')) reject()
      return html
    },
    view(args) {
      if (!object(args) || args.target !== 'deepseek' || !/^[0-9a-f]{64}$/.test(args.nonce)) reject()
      return send('tools/call', { name: 'lumapane_view', arguments: args })
    }
  }
}

function admitted(req, peer) {
  const headers = req.headers
  if (peer?.principal?.kind !== 'owner' || peer.signal?.aborted ||
      req.method !== 'POST' || req.url !== endpoint || !local(req.socket.remoteAddress) ||
      headers['x-lumapane'] !== 'desktop' || headers['content-type'] !== 'application/json' ||
      !/^(127\.0\.0\.1|localhost|\[::1\])(:\d+)?$/.test(headers.host)) return false
  // Desktop 0.3 checks dsh-app://app at the Electron boundary, then strips
  // Origin and Sec-Fetch-Site before forwarding to the authenticated host.
  // Require an admitted local owner even on that forwarding path.
  return (headers.origin === undefined && !headers['sec-fetch-site']) ||
    headers.origin === 'http://' + headers.host || headers.origin === 'https://' + headers.host
}

export function apply(ctx) {
  if (process.platform !== 'win32' || ctx.profileContext?.name !== 'desktop') return
  const sessions = new Map()
  let pendingColors = 0
  async function handle(req, res, peer) {
    res.setHeader('Cache-Control', 'no-store')
    res.setHeader('X-Content-Type-Options', 'nosniff')
    res.setHeader('Content-Type', 'application/json')
    function finish(code, body = {}) {
      if (res.destroyed || res.writableEnded) return
      res.statusCode = code
      res.end(JSON.stringify(body))
    }
    if (!admitted(req, peer)) return finish(403)
    try {
      const chunks = []
      let size = 0
      for await (const block of req) {
        size += block.length
        if (size > 8192) return finish(413)
        chunks.push(block)
      }
      const message = JSON.parse(Buffer.concat(chunks).toString('utf8'))
      if (!object(message) || peer.signal?.aborted) return finish(400)
      if (message.op === 'tone') {
        if (Object.keys(message).length !== 2 || !Object.hasOwn(message, 'shown')) return finish(400)
        if (pendingColors >= 3) return finish(429)
        ++pendingColors
        try { return finish(200, await themePoll(message.shown, peer.signal)) }
        finally { --pendingColors }
      }
      if (message.op === 'open') {
        if (sessions.size >= 3) return finish(429)
        const key = randomUUID()
        const session = worker(() => {
          peer.signal?.removeEventListener('abort', session.close)
          sessions.delete(key)
        })
        sessions.set(key, { peer, session })
        peer.signal?.addEventListener('abort', session.close, { once: true })
        try {
          const html = await session.open()
          if (res.destroyed) return session.close()
          return finish(200, { key, html })
        } catch { session.close(); return finish(503) }
      }
      const record = sessions.get(message.key)
      if (!record || record.peer !== peer) return finish(403)
      if (message.op === 'close') { record.session.close(); return finish(200) }
      if (message.op !== 'view') return finish(400)
      return finish(200, await record.session.view(message.args))
    } catch { finish(400) }
  }
  ctx.effect(() => {
    const release = ctx.webServer.register({ kind: 'exact', path: endpoint, auth: 'required', handler: handle })
    return () => {
      for (const { session } of sessions.values()) session.close()
      release()
    }
  }, 'LumaPane desktop panel')
}
