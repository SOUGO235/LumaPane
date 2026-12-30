// Uses the desktop bridge's real stdio protocol. Only the bundled picker is
// read. Invalid calls stop before the application or wallpaper library.
import { strict as assert } from 'node:assert'
import { Readable } from 'node:stream'
import { mkdtemp, mkdir, copyFile, rm, readFile } from 'node:fs/promises'
import { join, resolve } from 'node:path'
import { pathToFileURL } from 'node:url'
import { tmpdir } from 'node:os'
import { setTimeout as delay } from 'node:timers/promises'
import vm from 'node:vm'

const source = new URL('../clients/deepseek/', import.meta.url)
const dir = await mkdtemp(join(tmpdir(), 'lp-dsh-'))
const exe = resolve(process.argv[2] ?? 'build/x64/LumaPane.exe')
let cleanup
try {
  for (const file of ['index.js', 'package.json', 'client.js', 'cordis.patch.yml'])
    await copyFile(new URL(file, source), join(dir, file))
  await mkdir(join(dir, 'bin'))
  await copyFile(exe, join(dir, 'bin/LumaPane.exe'))
  const host = await import(pathToFileURL(join(dir, 'index.js')).href)
  let route, released = false
  const ctx = {
    profileContext: { name: 'web' },
    webServer: { register(item) { assert(!route); route = item; return () => { released = true } } },
    effect(init) { cleanup = init() }
  }
  host.apply(ctx)
  assert.equal(route, undefined)
  ctx.profileContext.name = 'desktop'
  host.apply(ctx)
  assert.equal(route.auth, 'required')
  assert.equal(route.kind, 'exact')
  const controller = new AbortController()
  const owner = { principal: { kind: 'owner' }, signal: controller.signal }
  async function send(message, peer = owner, headers = {}, address = '127.0.0.1') {
    const req = Object.assign(Readable.from([Buffer.from(JSON.stringify(message))]), {
      method: 'POST', url: route.path, socket: { remoteAddress: address },
      headers: { host: '127.0.0.1:50123', 'x-lumapane': 'desktop', 'content-type': 'application/json', ...headers }
    })
    let body, cache
    const res = { setHeader(k, v) { if (k === 'Cache-Control') cache = v }, end(data) { body = JSON.parse(data) } }
    await route.handler(req, res, peer)
    assert.equal(cache, 'no-store')
    return { status: res.statusCode, body }
  }
  const open = { op: 'open' }
  assert.equal((await send(open, null)).status, 403)
  assert.equal((await send(open, { principal: { kind: 'guest' } })).status, 403)
  assert.equal((await send(open, owner, { origin: 'https://example.invalid' })).status, 403)
  assert.equal((await send(open, owner, { 'x-lumapane': '' })).status, 403)
  assert.equal((await send(open, owner, {}, '192.0.2.1')).status, 403)
  assert.equal((await send({ op: 'x'.repeat(8400) })).status, 413)
  const session = await send(open)
  assert.equal(session.status, 200)
  const { html, key } = session.body
  assert(html.includes('host="deepseek"') && html.includes('DeepSeek Harness') && html.includes('客户端文字颜色'))
  const nonce = html.match(/nonce="([a-f0-9]{64})"/)[1]
  const close = { op: 'close', key }
  assert.equal((await send(close, { ...owner })).status, 403)
  const view = args => send({ op: 'view', key, args: { nonce, ...args } })
  assert.equal((await view({ target: 'codex', action: 'status' })).status, 400)
  const forged = await view({ target: 'deepseek', action: 'status', textAllowed: true })
  assert(forged.status === 400 || forged.body.isError)
  assert.equal((await send(close)).status, 200)
  assert.equal((await send(close)).status, 403)
  controller.abort()
  assert.equal((await send(open)).status, 403)
  let client
  vm.runInNewContext(await readFile(join(dir, 'client.js'), 'utf8'), {
    window: { __ModuleLoader__: { load({ id, factory }) {
      assert.equal(id, 'dsh-plugin-lumapane')
      client = factory(name => { assert.equal(name, 'react'); return {} })
    } } }
  })
  const slots = []
  client.apply({ slots: { inject: (name, add) => add(), register: item => slots.push(item.name) } })
  assert.deepEqual(slots, ['sidebar.footer.action', 'shell.overlay'])
  cleanup()
  cleanup = null
  assert(released)
  console.log('PASS DeepSeek desktop registration, owner checks, isolated panel, cross-client denial and teardown')
} finally {
  if (cleanup) cleanup()
  await delay(100)
  // Only the private inventory created in this uniquely allocated fixture.
  for (const file of ['index.js', 'package.json', 'client.js', 'cordis.patch.yml', 'bin/LumaPane.exe'])
    await rm(join(dir, file), { force: true, maxRetries: 4 })
  const { rmdir } = await import('node:fs/promises')
  await rmdir(join(dir, 'bin')).catch(err => { if (err.code !== 'ENOENT') throw err })
  await rmdir(dir)
}
