import { expect, test } from 'claude-code/testing'

const PANE = {
  plugin: 'lumapane', component: 'Pane', requestId: 'lumapane',
  viewport: { columns: 110, rows: 40 },
  props: {
    title: 'LumaPane', isFocused: true, bodyColumns: 68, placement: 'inline',
    scroll: { offset: 0, bodyRows: 24 }, view: {}
  }
} as const

const ID = 'ab'.repeat(32)
const PNG = 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQI12P4//8/AwAI/AL+IzmNAAAAAElFTkSuQmCC'
// Synthetic 2 x 2 PNG. Keep the local app icon out of the source tree.
const BRAND = 'iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAFklEQVR4nGO4WR7+/05FxH8GEAHiAABfKQqjeQ5kagAAAABJRU5ErkJggg=='
const ITEM = {
  id: ID, title: '山间云', kind: 'scene', png: PNG, favorite: false, desktop: true,
  canPlay: true, web: false, reason: ''
}
const STATUS = {
  ok: true, message: '', engine: true, enabled: false, active: '', paused: false,
  strength: 18, fit: 'cover', still: false, focusOnly: false, lightBoost: false,
  baseAllowed: false, baseMode: false, baseRegions: false, panelOpacity: 20, darkBase: false
}
const PAGE = { ...STATUS, page: 0, pages: 2, total: 7, items: [ITEM] }
const REGIONS = { regionSide: 56, regionTop: 38, regionBottom: 54 }
const PLAYBACK = { playbackSupported: true, volume: 35, muted: false, resolution: 1920, audioStatus: '引擎已连接' }
const APPEARANCE = {
  version: 1, mode: 'overlay', zones: false, textColor: '',
  main: 18, side: 18, top: 18, input: 18, footer: 18, tools: 18,
  sidePercent: 24, topPercent: 8, inputPercent: 18, footerPercent: 4, inputWidth: 100, toolsPercent: 0
}
const liveEdit = (appearanceMode: string, field: string, value: any) =>
  ({ action: 'appearance', target: 'claude', id: ID, appearanceMode, field, value })

function reply(data: unknown) {
  return { value: {
    exitCode: 0, stdout: JSON.stringify(data) + '\r\n', stderr: '',
    isStdoutTruncated: false, isStderrTruncated: false
  } }
}

test('register only at startup, query only on /lumapane, Desktop cards and full controls', async ($, on) => {
  let pane = '', closed = '', favorite = false, enabled = false, paused = false
  const commands: string[] = []
  const requests: any[] = []
  const launches: any[] = []
  on('session.start', () => ({ cwd: '/test' }))
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('command.register', ($, e) => { commands.push(e.name); return { value: undefined } })
  on('ui.open', ($, e) => { pane = e.title; return { value: { isPlaced: true } } })
  on('ui.close', ($, e) => { closed = e.id; return { value: undefined } })
  on('process.run', ($, e) => {
    launches.push([e.argv, e.init.timeoutMs, Object.keys(e.init).sort()])
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    if (req.action === 'favorite') favorite = !favorite
    if (req.action === 'apply') enabled = true
    if (req.action === 'clear') enabled = false
    if (req.action === 'pause') paused = true
    if (req.action === 'resume') paused = false
    const status = { ...STATUS, enabled, active: enabled ? ID : '', paused }
    return req.action === 'library' ? reply({ ...PAGE, ...status, page: req.page, items: [{ ...ITEM, favorite }] }) : reply(status)
  })

  await $.session.start({ cwd: '/test', surface: null, isInteractive: false })
  expect(commands).toEqual(['lumapane', 'open_lumapane'])
  expect(requests).toEqual([])
  const result = await $.command.run({ command: 'lumapane', args: '' })
  expect(result.text).toBeUndefined()
  expect(result.context).toBeUndefined()
  expect(pane).toBe('LumaPane')
  expect(requests).toEqual([{ action: 'library', target: 'claude', query: '', page: 0, count: 6, kind: 'all' }])
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  const compact = !!(await ui.find({ type: 'Text', text: /文字列表/ }))
  expect((await ui.findAll({ type: 'Image' })).length).toBe(compact ? 0 : 1)
  if (compact) expect((await ui.find({ key: 'pick-1' }))?.text.includes(ITEM.title)).toBe(true)
  expect(await ui.find({ key: 'apply' })).toBeUndefined()
  const query = '山间 "云" & | $(test) 😀'
  await ui.input({ key: 'search', text: query })
  await ui.select({ key: 'kind', value: 'scene' })
  await ui.press({ key: 'next' })
  const thumbnails = compact ? { thumbnails: false } : {}
  expect(requests[3]).toEqual({ action: 'library', target: 'claude', query, page: 1, count: 6, kind: 'scene', ...thumbnails })
  await ui.press({ key: 'prev' })
  await ui.press({ key: 'pick-1' })
  await ui.input({ key: 'strength', text: '32' })
  await ui.press({ key: 'more' })
  await ui.select({ key: 'fit', value: 'contain' })
  await ui.press({ key: 'focus' })
  await ui.press({ key: 'favorite' })
  expect(requests[5]).toEqual({ action: 'favorite', target: 'claude', id: ID })
  expect(requests[6]).toEqual({ action: 'library', target: 'claude', query, page: 0, count: 6, kind: 'scene', ...thumbnails })
  await ui.press({ key: 'apply' })
  expect(requests[7]).toEqual({
    action: 'apply', target: 'claude', id: ID,
    strength: 34, fit: 'contain', still: false, focusOnly: true, lightBoost: false
  })
  await ui.press({ key: 'pause' })
  await ui.press({ key: 'resume' })
  await ui.press({ key: 'clear' })
  expect(requests.slice(8)).toEqual([
    { action: 'pause', target: 'claude' }, { action: 'resume', target: 'claude' }, { action: 'clear', target: 'claude' }
  ])
  await ui.press({ key: 'close' })
  expect(closed).toBe('lumapane')
  for (const [argv, timeout, keys] of launches) {
    expect(argv.length).toBe(3)
    expect(argv[0].endsWith('/bin/LumaPane.exe')).toBe(true)
    expect(argv.slice(1)).toEqual(['--native', 'claude'])
    expect(timeout).toBe(15000)
    expect(keys).toEqual(['stdin', 'timeoutMs'])
  }
  await ui.unmount()
})

test('terminal default, keyboard rows, Web consent hint, opacity bounds and target switch', async ($, on) => {
  const requests: any[] = []
  on('session.surfaces', () => ({ value: ['terminal'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    return reply(req.action === 'library'
      ? { ...PAGE, items: [{ ...ITEM, png: '', hasCover: true, web: true, kind: 'web' }] }
      : STATUS)
  })
  await $.command.run({ command: 'lumapane', args: 'ignored' })
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal', props: { ...PANE.props, bodyColumns: 30 } })
  expect(requests[0]).toEqual({
    action: 'library', target: 'terminal', query: '', page: 0, count: 6, kind: 'all', thumbnails: false
  })
  expect(await ui.find({ type: 'Image' })).toBeUndefined()
  await ui.press({ key: 'pick-1' })
  expect(await ui.find({ type: 'Text', text: /10 秒内切到目标终端.*已绑定时沿用原窗口/ })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /网页壁纸/ })).toBeDefined()
  expect((await ui.find({ key: 'opacity-52' }))?.text).toBe('浓郁 52%')
  await ui.press({ key: 'opacity-52' })
  expect((await ui.find({ key: 'strength' }))?.props.value).toBe('52')
  expect(await ui.find({ type: 'Text', text: /小字可能变淡/ })).toBeDefined()
  expect(requests.length).toBe(1)
  await ui.input({ key: 'strength', text: '86' })
  expect(await ui.find({ type: 'Text', text: /壁纸不透明度需为/ })).toBeDefined()
  await ui.input({ key: 'strength', text: '2' })
  await ui.press({ key: 'less' })
  await ui.press({ key: 'apply' })
  expect(requests[1]).toEqual({
    action: 'apply', target: 'terminal', id: ID, strength: 0, fit: 'cover', still: false, focusOnly: false, lightBoost: false
  })
  await ui.select({ key: 'target', value: 'claude' })
  expect(requests[2].target).toBe('claude')
  await ui.select({ key: 'kind', value: 'star' })
  expect(requests[3].kind).toBe('star')
  await ui.press({ key: 'reset' })
  expect(requests[4].kind).toBe('all')
  await ui.input({ key: 'search', text: '云' })
  await ui.press({ key: 'next' })
  await ui.press({ key: 'refresh' })
  await ui.press({ key: 'pick-1' })
  await ui.press({ key: 'favorite' })
  expect(requests[8]).toEqual({ action: 'favorite', target: 'claude', id: ID })
  expect(requests[9].action).toBe('library')
  for (const req of requests.filter(req => req.action === 'library')) expect(req.thumbnails).toBe(false)
  await ui.unmount()
})

test('desktop renders the local brand PNG independently of covers and target selection', async ($, on) => {
  const requests: any[] = []
  let brand = BRAND
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const request = JSON.parse(e.init.stdin)
    requests.push(request)
    return reply({ ...PAGE, brand })
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  const images = await ui.findAll({ type: 'Image' })
  if (await ui.find({ type: 'Text', text: /文字列表/ })) {
    expect(images.length).toBe(0)
    await ui.select({ key: 'target', value: 'terminal' })
    expect(requests[1]).toEqual({ action: 'library', target: 'terminal', query: '', page: 0, count: 6,
      kind: 'all', thumbnails: false })
    await ui.press({ key: 'pick-1' })
    expect(await ui.find({ key: 'apply' })).toBeDefined()
    await ui.unmount()
    return
  }
  expect(images.length).toBe(2)
  expect(images[0].props.alt).toBe('Claude')
  expect(images[0].props.source).toEqual({ png: BRAND })
  expect(images[1].props.source).toEqual({ png: PNG })
  await ui.select({ key: 'target', value: 'terminal' })
  expect(requests[1]).toEqual({ action: 'library', target: 'terminal', query: '', page: 0, count: 6, kind: 'all' })
  expect((await ui.findAll({ type: 'Image' }))[0].props.source).toEqual({ png: BRAND })
  brand = 'file:///invalid-local-logo.png'
  await ui.press({ key: 'refresh' })
  expect((await ui.findAll({ type: 'Image' })).length).toBe(1)
  expect((await ui.find({ type: 'Image' }))?.props.source).toEqual({ png: PNG })
  brand = BRAND + 'x'.repeat(40000)
  await ui.press({ key: 'refresh' })
  expect((await ui.findAll({ type: 'Image' })).length).toBe(1)
  await ui.unmount()
})

test('invalid revisions, blocked wallpaper, malformed replies and oversized search cannot launch playback', async ($, on) => {
  let runs = 0
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', () => {
    runs++
    if (runs === 1) return reply({ ...PAGE, items: [
      { ...ITEM, id: 'not-a-revision' }, { ...ITEM, title: 'C:\\private\\file', canPlay: false, reason: '不可播放' }
    ] })
    if (runs === 2) return reply({ ok: false, message: '请刷新后重试。' })
    return { value: { exitCode: 1, stdout: 'invalid', stderr: 'private shell error' } }
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ key: 'pick-2' })).toBeUndefined()
  await ui.press({ key: 'pick-1' })
  expect(await ui.find({ type: 'Text', text: '不可播放' })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /private/ })).toBeUndefined()
  expect(await ui.find({ key: 'apply' })).toBeUndefined()
  await ui.input({ key: 'search', text: 'a'.repeat(161) })
  expect(runs).toBe(1)
  await ui.press({ key: 'refresh' })
  expect(await ui.find({ type: 'Text', text: '请刷新后重试。' })).toBeDefined()
  await ui.press({ key: 'refresh' })
  expect(await ui.find({ type: 'Text', text: /无法连接/ })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /private/ })).toBeUndefined()
  expect(await ui.find({ key: 'apply' })).toBeUndefined()
  await ui.unmount()
})

test('headless invocations never open a library or launch a process', async ($, on) => {
  on('session.surfaces', () => ({ value: [] }))
  const result = await $.command.run({ command: 'lumapane', args: '' })
  expect(result.text.includes('本机')).toBe(true)
})

test('paused apply saves without resuming, and a saved choice does not assert playback', async ($, on) => {
  const requests: any[] = []
  const status = { ...STATUS, engine: false, enabled: true, active: ID, paused: true }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    if (req.action === 'resume') {
      status.paused = false
      status.message = '已恢复播放。'
    }
    return reply(req.action === 'library' ? { ...PAGE, ...status } : status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ key: 'apply' }))?.text).toBe('保存选择')
  expect(await ui.find({ type: 'Text', text: /暂停期间只保存选择/ })).toBeDefined()
  await ui.input({ key: 'strength', kind: 'change', text: '86' })
  await ui.press({ key: 'apply' })
  expect(requests.length).toBe(1)
  await ui.input({ key: 'strength', kind: 'change', text: '85' })
  await ui.press({ key: 'apply' })
  expect(requests[1].strength).toBe(85)
  expect(requests.map(req => req.action)).toEqual(['library', 'apply'])
  expect(await ui.find({ key: 'resume' })).toBeDefined()
  await ui.press({ key: 'resume' })
  expect(requests[2]).toEqual({ action: 'resume', target: 'claude' })
  expect(await ui.find({ type: 'Text', text: '已选择' })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /Wallpaper Engine 未运行/ })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: '已解除全部暂停。' })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: /正在播放|已恢复播放|已应用/ })).toBeUndefined()
  await ui.unmount()
})

test('six desktop cards, missing cover, removing the last favorite and an empty search', async ($, on) => {
  const items = Array.from({ length: 6 }, (_, i) => ({
    ...ITEM, id: String(i).repeat(64), favorite: i === 5, png: i ? PNG : '', title: '壁纸 ' + i
  }))
  let favorite = true
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'favorite') {
      favorite = false
      return reply(STATUS)
    }
    const list = req.kind === 'star' ? (favorite ? [items[5]] : []) : items
    return reply({ ...PAGE, pages: 1, items: list, total: list.length })
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  if (await ui.find({ type: 'Text', text: /文字列表/ })) {
    expect((await ui.findAll({ type: 'Image' })).length).toBe(0)
    expect((await ui.find({ key: 'pick-1' }))?.text.includes('壁纸 0')).toBe(true)
  } else {
    expect((await ui.findAll({ type: 'Image' })).length).toBe(5)
    expect(await ui.find({ type: 'Text', text: '暂无封面' })).toBeDefined()
  }
  expect(await ui.find({ key: 'pick-6' })).toBeDefined()
  await ui.select({ key: 'kind', value: 'star' })
  await ui.press({ key: 'pick-1' })
  expect((await ui.find({ key: 'favorite' }))?.text).toBe('取消收藏')
  await ui.press({ key: 'favorite' })
  expect(await ui.find({ key: 'apply' })).toBeUndefined()
  expect(await ui.find({ type: 'Text', text: /没有匹配/ })).toBeDefined()
  await ui.unmount()
})

test('an unplaced panel and an unrelated pane never query local data', async ($, on) => {
  let runs = 0
  on('session.surfaces', () => ({ value: ['terminal'] }))
  on('ui.open', () => ({ value: { isPlaced: false, reason: 'narrow' } }))
  on('process.run', () => { runs++; return reply(PAGE) })
  const replyText = await $.command.run({ command: 'lumapane', args: '' })
  expect(replyText.text.includes('加宽窗口')).toBe(true)
  expect(replyText.text.includes('/lumapane')).toBe(true)
  expect(runs).toBe(0)
  const ui = await $.ui.mount({ ...PANE, requestId: 'other-pane', surface: 'terminal' })
  expect(await ui.find({ key: 'search' })).toBeUndefined()
  expect(runs).toBe(0)
  await ui.unmount()
})

test('the alternate command opens the same panel and never launches the desktop companion', async ($, on) => {
  const requests: any[] = []
  on('session.start', () => ({ cwd: '/test' }))
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('command.register', () => ({ value: undefined }))
  on('ui.open', ($, e) => {
    expect(e.id).toBe('lumapane')
    return { value: { isPlaced: true } }
  })
  on('process.run', ($, e) => { requests.push(JSON.parse(e.init.stdin)); return reply(PAGE) })
  await $.session.start({ cwd: '/test', surface: null, isInteractive: false })
  const answer = await $.command.run({ command: 'open_lumapane', args: '' })
  expect(answer.text).toBeUndefined()
  expect(requests.map(r => r.action)).toEqual(['library'])
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await ui.press({ key: 'pick-1' })
  expect(await ui.find({ key: 'apply' })).toBeDefined()
  await ui.unmount()
})

test('pane placement failure gives actionable instructions and starts no process', async ($, on) => {
  let runs = 0
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => { throw new Error('private diagnostic') })
  on('process.run', () => { runs++; return reply(PAGE) })
  const answer = await $.command.run({ command: 'lumapane', args: '' })
  expect(answer.text.includes('/reload-plugins')).toBe(true)
  expect(answer.text.includes('private diagnostic')).toBe(false)
  expect(runs).toBe(0)
})

test('current desktop project updates only opacity, does not resume or switch wallpapers', async ($, on) => {
  const requests: any[] = []
  const status = { ...STATUS, strength: 36, active: ID, enabled: true, paused: true }
  const other = { ...ITEM, id: 'cd'.repeat(32), title: '另一张' }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    if (req.action === 'library') return reply({ ...PAGE, ...status, items: [ITEM, other] })
    if (req.action === 'opacity') status.strength = req.strength
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ key: 'strength' }))?.props.value).toBe('36')
  expect((await ui.find({ key: 'strength' }))?.props.label).toBe('壁纸不透明度 (%)')
  for (const value of [10, 18, 36, 52]) {
    await ui.press({ key: 'opacity-' + value })
    expect((await ui.find({ key: 'strength' }))?.props.value).toBe(String(value))
  }
  expect(await ui.find({ type: 'Text', text: /小字可能变淡/ })).toBeDefined()
  await ui.press({ key: 'more' })
  await ui.press({ key: 'less' })
  await ui.input({ key: 'strength', text: '40' })
  expect(await ui.find({ type: 'Text', text: /小字可能变淡/ })).toBeUndefined()
  await ui.input({ key: 'strength', text: '41' })
  expect(await ui.find({ type: 'Text', text: /小字可能变淡/ })).toBeDefined()
  await ui.input({ key: 'strength', text: '0' })
  expect(await ui.find({ type: 'Text', text: /渲染资源已释放/ })).toBeDefined()
  for (const text of ['86', '-1', '2.5', ' ', '1e1']) await ui.input({ key: 'strength', text })
  expect(requests.slice(1)).toEqual([10, 18, 36, 52, 54, 52, 40, 41, 0].map(strength => ({
    action: 'opacity', target: 'claude', id: ID, strength
  })))
  expect(await ui.find({ key: 'resume' })).toBeDefined()
  await ui.press({ key: 'pick-2' })
  await ui.press({ key: 'opacity-36' })
  await ui.input({ key: 'strength', text: '85' })
  await ui.press({ key: 'more' })
  expect((await ui.find({ key: 'strength' }))?.props.value).toBe('85')
  expect(requests.length).toBe(10)
  await ui.press({ key: 'pick-1' })
  expect((await ui.find({ key: 'strength' }))?.props.value).toBe('0')
  await ui.press({ key: 'pick-2' })
  await ui.press({ key: 'opacity-18' })
  await ui.press({ key: 'apply' })
  expect(requests[10]).toEqual({
    action: 'apply', target: 'claude', id: other.id, strength: 18, fit: 'cover', still: false, focusOnly: false, lightBoost: false
  })
  await ui.unmount()
})

test('terminal opacity errors keep the saved selection, disabled projects are drafts only', async ($, on) => {
  const requests: any[] = []
  const status = { ...STATUS, strength: 18, active: ID, enabled: true }
  on('session.surfaces', () => ({ value: ['terminal'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    if (req.action === 'library') return reply({ ...PAGE, ...status, items: [{ ...ITEM, png: '', hasCover: true }] })
    if (req.action === 'opacity') {
      if (req.strength === 85) return reply({ ok: false, message: '项目已变化。' })
      status.strength = req.strength
    }
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  expect((await ui.find({ key: 'strength' }))?.props.value).toBe('18')
  await ui.input({ key: 'strength', text: '85' })
  expect((await ui.find({ key: 'strength' }))?.props.value).toBe('18')
  expect(await ui.find({ type: 'Text', text: '项目已变化。' })).toBeDefined()
  await ui.press({ key: 'opacity-10' })
  expect(requests[2]).toEqual({ action: 'opacity', target: 'terminal', id: ID, strength: 10 })
  status.enabled = false
  await ui.press({ key: 'refresh' })
  await ui.press({ key: 'opacity-36' })
  expect((await ui.find({ key: 'strength' }))?.props.value).toBe('36')
  expect(requests.map(req => req.action)).toEqual(['library', 'opacity', 'opacity', 'library'])
  await ui.unmount()
})

test('light boost is opt-in, independent of opacity, and cannot bring back a cleared wallpaper', async ($, on) => {
  const requests: any[] = []
  const status = { ...STATUS, enabled: true, active: ID, strength: 52, paused: true }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    if (req.action === 'lighting') status.lightBoost = req.lightBoost
    if (req.action === 'opacity') status.strength = req.strength
    if (req.action === 'clear') { status.enabled = false; status.active = '' }
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ key: 'lighting' }))?.text).toBe('浅色增强 · 关')
  expect(await ui.find({ type: 'Text', text: /白色界面.*深色文字.*GPU.*普通叠加/ })).toBeDefined()
  await ui.press({ key: 'lighting' })
  expect(requests[1]).toEqual({ action: 'lighting', target: 'claude', id: ID, lightBoost: true })
  expect((await ui.find({ key: 'lighting' }))?.text).toBe('浅色增强 · 开')
  expect((await ui.find({ key: 'strength' }))?.props.value).toBe('52')
  await ui.press({ key: 'opacity-36' })
  expect(requests[2]).toEqual({ action: 'opacity', target: 'claude', id: ID, strength: 36 })
  expect((await ui.find({ key: 'lighting' }))?.text).toBe('浅色增强 · 开')
  await ui.press({ key: 'lighting' })
  expect(requests[3]).toEqual({ action: 'lighting', target: 'claude', id: ID, lightBoost: false })
  expect(await ui.find({ key: 'resume' })).toBeDefined()
  await ui.press({ key: 'clear' })
  await ui.press({ key: 'lighting' })
  expect(requests.map(req => req.action)).toEqual(['library', 'lighting', 'opacity', 'lighting', 'clear'])
  expect((await ui.find({ key: 'lighting' }))?.text).toBe('浅色增强 · 开')
  expect(await ui.find({ type: 'Text', text: /当前为预调值/ })).toBeDefined()
  await ui.unmount()
})

test('terminal keeps light boost as a draft until apply and reports a rejected live change', async ($, on) => {
  const requests: any[] = []
  const status = { ...STATUS }
  on('session.surfaces', () => ({ value: ['terminal'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    if (req.action === 'apply') { status.enabled = true; status.active = req.id; status.lightBoost = req.lightBoost }
    if (req.action === 'lighting') return reply({ ok: false, message: '当前项目已变更。' })
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal', props: { ...PANE.props, bodyColumns: 28 } })
  await ui.press({ key: 'pick-1' })
  await ui.press({ key: 'lighting' })
  expect(requests.length).toBe(1)
  await ui.press({ key: 'apply' })
  expect(requests[1]).toEqual({
    action: 'apply', target: 'terminal', id: ID, strength: 18, fit: 'cover',
    still: false, focusOnly: false, lightBoost: true
  })
  await ui.press({ key: 'refresh' })
  expect((await ui.find({ key: 'lighting' }))?.text).toBe('浅色增强 · 开')
  await ui.press({ key: 'lighting' })
  expect(requests[3]).toEqual({ action: 'lighting', target: 'terminal', id: ID, lightBoost: false })
  expect((await ui.find({ key: 'lighting' }))?.text).toBe('浅色增强 · 开')
  expect(await ui.find({ type: 'Text', text: '当前项目已变更。' })).toBeDefined()
  await ui.unmount()
})

test('near-simultaneous opacity and lighting requests are serialized', async ($, on) => {
  const requests: any[] = []
  const status = { ...STATUS, enabled: true, active: ID }
  let pending = 0, peak = 0
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', async ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    requests.push(req)
    peak = Math.max(peak, ++pending)
    await Promise.resolve()
    if (req.action === 'opacity') status.strength = req.strength
    if (req.action === 'lighting') status.lightBoost = req.lightBoost
    pending--
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await Promise.all([ui.press({ key: 'opacity-52' }), ui.press({ key: 'lighting' })])
  expect(peak).toBe(1)
  expect(requests).toEqual([
    { action: 'opacity', target: 'claude', id: ID, strength: 52 },
    { action: 'lighting', target: 'claude', id: ID, lightBoost: true }
  ])
  expect((await ui.find({ key: 'strength' }))?.props.value).toBe('52')
  expect((await ui.find({ key: 'lighting' }))?.text).toBe('浅色增强 · 开')
  await ui.unmount()
})

test('a clear observed in an opacity reply cancels a concurrent live lighting edit', async ($, on) => {
  const actions: string[] = []
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', async ($, e) => {
    const req = JSON.parse(e.init.stdin)
    actions.push(req.action)
    if (req.action === 'library') return reply({ ...PAGE, enabled: true, active: ID })
    await Promise.resolve()
    return reply({ ...STATUS, enabled: false, active: '', strength: 52 })
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await Promise.all([ui.press({ key: 'opacity-52' }), ui.press({ key: 'lighting' })])
  expect(actions).toEqual(['library', 'opacity'])
  expect(await ui.find({ key: 'clear' })).toBeUndefined()
  await ui.unmount()
})

test('base controls require a host grant, preview locally and apply authorized values together', async ($, on) => {
  const requests: any[] = []
  const status = { ...STATUS, strength: 36 }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    if (req.action === 'apply') Object.assign(status, {
      enabled: true, active: req.id, baseMode: req.baseMode, panelOpacity: req.panelOpacity, darkBase: req.darkBase
    })
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop', props: { ...PANE.props, bodyColumns: 32 } })
  await ui.press({ key: 'pick-1' })
  expect(await ui.find({ type: 'Text', text: /桌面版允许/ })).toBeDefined()
  expect(await ui.find({ key: 'baseMode' })).toBeUndefined()
  expect(await ui.find({ key: 'panelOpacity' })).toBeUndefined()
  expect(await ui.find({ key: 'darkBase' })).toBeUndefined()
  expect(requests.length).toBe(1)
  await ui.press({ key: 'open' })
  expect(requests[1]).toEqual({ action: 'open', target: 'claude' })
  expect(await ui.find({ key: 'baseMode' })).toBeUndefined()
  status.baseAllowed = true
  await ui.press({ key: 'refresh' })
  expect(await ui.find({ key: 'open' })).toBeUndefined()
  expect((await ui.find({ key: 'baseMode' }))?.text).toBe('壁纸打底 · 关')
  expect(await ui.find({ type: 'Text', text: /显卡.*不保存.*上传.*捕获边框/ })).toBeDefined()
  await ui.press({ key: 'baseMode' })
  expect((await ui.find({ key: 'panelOpacity' }))?.props.value).toBe('20')
  expect((await ui.find({ key: 'panelOpacity' }))?.props.label).toBe('界面底色不透明度 (%)')
  expect(await ui.find({ key: 'lighting' })).toBeUndefined()
  expect(await ui.find({ key: 'strength' })).toBeUndefined()
  expect(await ui.find({ key: 'opacity-52' })).toBeUndefined()
  expect((await ui.find({ key: 'panel-0' }))?.text).toBe('0% 纯壁纸')
  expect((await ui.find({ key: 'panel-100' }))?.text).toBe('100% 原界面')
  await ui.press({ key: 'panel-45' })
  await ui.press({ key: 'darkBase' })
  expect((await ui.find({ key: 'darkBase' }))?.text).toBe('深色客户端 · 开')
  await ui.input({ key: 'panelOpacity', kind: 'change', text: '101' })
  await ui.press({ key: 'apply' })
  expect(await ui.find({ type: 'Text', text: /底色不透明度需为/ })).toBeDefined()
  expect(requests.length).toBe(3)
  await ui.input({ key: 'panelOpacity', kind: 'change', text: '63' })
  await ui.press({ key: 'apply' })
  expect(requests[3]).toEqual({
    action: 'apply', target: 'claude', id: ID, strength: 36, fit: 'cover',
    still: false, focusOnly: false, lightBoost: false, baseMode: true, panelOpacity: 63, darkBase: true
  })
  status.baseAllowed = false
  await ui.press({ key: 'refresh' })
  expect(await ui.find({ key: 'open' })).toBeDefined()
  expect(await ui.find({ key: 'baseMode' })).toBeUndefined()
  expect(await ui.find({ key: 'panelOpacity' })).toBeUndefined()
  expect(await ui.find({ key: 'strength' })).toBeDefined()
  await ui.unmount()
})

test('active desktop base edits use only base fields, never resume, and restore normal controls', async ($, on) => {
  const requests: any[] = []
  const status = { ...STATUS, enabled: true, active: ID, paused: true, strength: 52, lightBoost: true, baseAllowed: true }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    requests.push(req)
    if (req.action === 'base') Object.assign(status, {
      baseMode: req.baseMode, panelOpacity: req.panelOpacity, darkBase: req.darkBase
    })
    if (req.action === 'clear') Object.assign(status, { enabled: false, active: '' })
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await ui.press({ key: 'baseMode' })
  await ui.press({ key: 'darkBase' })
  for (const value of [0, 20, 45, 100]) {
    await ui.press({ key: 'panel-' + value })
    expect((await ui.find({ key: 'panelOpacity' }))?.props.value).toBe(String(value))
  }
  await ui.input({ key: 'panelOpacity', text: '8' })
  for (const text of ['101', '999', '1.5', '-1', '', '1e1']) await ui.input({ key: 'panelOpacity', text })
  expect(requests.length).toBe(7)
  await ui.press({ key: 'baseMode' })
  expect(requests).toEqual([
    [true, 20, false], [true, 20, true], [true, 0, true], [true, 20, true],
    [true, 45, true], [true, 100, true], [true, 8, true], [false, 8, true]
  ].map(([baseMode, panelOpacity, darkBase]) => ({
    action: 'base', target: 'claude', id: ID, baseMode, panelOpacity, darkBase
  })))
  expect(await ui.find({ key: 'resume' })).toBeDefined()
  expect((await ui.find({ key: 'strength' }))?.props.value).toBe('52')
  expect((await ui.find({ key: 'lighting' }))?.text).toBe('浅色增强 · 开')
  expect(await ui.find({ key: 'darkBase' })).toBeUndefined()
  await ui.press({ key: 'clear' })
  await ui.press({ key: 'baseMode' })
  await ui.press({ key: 'panel-0' })
  expect(requests.length).toBe(9)
  expect(requests[8]).toEqual({ action: 'clear', target: 'claude' })
  await ui.unmount()
})

test('returning to the live wallpaper discards draft edits on filters and clicks', async ($, on) => {
  const writes: any[] = []
  const alternate = { ...ITEM, id: '79'.repeat(32), kind: 'video', title: '其他项目' }
  const status = { ...STATUS, enabled: true, active: ID, strength: 36 }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') {
      const items = req.kind === 'scene' ? [ITEM] : [ITEM, alternate]
      return reply({ ...PAGE, ...status, pages: 1, total: items.length, items })
    }
    writes.push(req)
    if (req.action === 'opacity') status.strength = req.strength
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  for (const choice of ['click', 'filter']) {
    await ui.press({ key: 'pick-2' })
    await ui.press({ key: 'opacity-10' })
    await ui.select({ key: 'fit', value: 'contain' })
    await ui.press({ key: 'focus' })
    await ui.press({ key: 'lighting' })
    await ui.input({ key: 'strength', kind: 'change', text: '7' })
    if (choice === 'click') await ui.press({ key: 'pick-1' })
    else await ui.select({ key: 'kind', value: 'scene' })
    expect((await ui.find({ key: 'strength' }))?.props.value).toBe('36')
    expect((await ui.find({ key: 'fit' }))?.props.value).toBe('cover')
    expect((await ui.find({ key: 'focus' }))?.text).toBe('始终显示')
    expect((await ui.find({ key: 'lighting' }))?.text).toBe('浅色增强 · 关')
  }
  expect(writes.length).toBe(0)
  await ui.press({ key: 'more' })
  expect(writes).toEqual([{ action: 'opacity', target: 'claude', id: ID, strength: 38 }])
  await ui.unmount()
})

test('neither a terminal target nor a terminal UI sends or shows base controls', async ($, on) => {
  const requests: any[] = []
  let surface: 'desktop' | 'terminal' = 'desktop'
  on('session.surfaces', () => ({ value: [surface] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    return reply({ ...PAGE, ...REGIONS, enabled: true, active: ID, baseAllowed: true, baseMode: true,
      baseRegions: true, baseHidden: false, panelOpacity: 45, darkBase: true })
  })
  for (const view of ['desktop', 'terminal'] as const) {
    surface = view
    await $.command.run({ command: 'lumapane', args: '' })
    const ui = await $.ui.mount({ ...PANE, surface })
    await ui.select({ key: 'target', value: surface === 'desktop' ? 'terminal' : 'claude' })
    await ui.press({ key: 'pick-1' })
    for (const key of ['open', 'baseMode', 'baseArea', 'panelOpacity', 'darkBase']) expect(await ui.find({ key })).toBeUndefined()
    if (surface === 'terminal') {
      for (const key of ['strength', 'lighting', 'opacity-52']) expect(await ui.find({ key })).toBeUndefined()
      expect(await ui.find({ type: 'Text', text: /Claude 桌面已启用壁纸打底/ })).toBeDefined()
    } else {
      expect(await ui.find({ key: 'strength' })).toBeDefined()
      expect(await ui.find({ key: 'lighting' })).toBeDefined()
    }
    await ui.press({ key: 'apply' })
    await ui.unmount()
  }
  expect(requests.filter(r => r.action === 'apply').map(r => r.target)).toEqual(['terminal', 'claude'])
  expect(requests.find(r => r.action === 'apply' && r.target === 'claude')).toEqual({
    action: 'apply', target: 'claude', id: ID, still: false, fit: 'cover', focusOnly: false
  })
  expect(requests.some(r => r.action === 'base' || 'baseMode' in r || 'panelOpacity' in r || 'darkBase' in r)).toBe(false)
  expect(requests.some(r => Object.keys(REGIONS).some(key => key in r))).toBe(false)
})

const GLOW_SITE = {
  plugin: 'lumapane', component: 'Backdrop', requestId: 'backdrop', surface: 'desktop',
  viewport: PANE.viewport, props: { plugin: 'lumapane', scene: 'lumapane-soft-glow', glass: { blur: 14, opacity: 0.42 } }
} as const
const PALETTE = { ok: true, colors: Array.from({length: 240}, (_, i) => i < 120 ? '#1d496a' : '#F4ADA6') }

test('desktop glow needs an explicit palette preview and confirmation, and clears only a verified scene', async ($, on) => {
  const requests: any[] = [], themes: any[] = []
  let clears = 0
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    return reply(req.action === 'palette' ? PALETTE : req.action === 'status' ? STATUS : PAGE)
  })
  on('theme.set', ($, theme) => { themes.push(theme); return { value: { isDrawn: true, requestId: 'backdrop' } } })
  on('theme.clear', () => { clears++; return { value: { isDrawn: false, reason: 'cleared' } } })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await ui.press({ key: 'pick-1' })
  expect((await ui.find({ key: 'glow-sample' }))?.text).toBe('从封面取色')
  expect(requests.length).toBe(1)
  await ui.press({ key: 'glow-sample' })
  expect(requests[1]).toEqual({ action: 'palette', target: 'claude', id: ID })
  expect(await ui.find({ type: 'Text', text: /无法自动还原/ })).toBeDefined()
  expect(await ui.find({ type: 'Svg' })).toBeDefined()
  await ui.press({ key: 'glow-cancel' })
  expect(themes.length).toBe(0)
  await ui.press({ key: 'glow-sample' })
  await ui.press({ key: 'glow-confirm' })
  expect(requests[3]).toEqual({ action: 'status', target: 'claude' })
  expect(themes.length).toBe(1)
  expect(themes[0].backdrop).toEqual({ scene: 'lumapane-soft-glow', glass: { blur: 14, opacity: 0.42 } })
  expect(themes[0].style.UserMessage.backgroundColor).toBe('rgba(161,143,130,0.45)')
  expect(await ui.find({ key: 'glow-stop' })).toBeUndefined()
  expect(await ui.find({ key: 'apply' })).toBeUndefined()
  const layer = await $.ui.mount(GLOW_SITE)
  const svg = await layer.find({ type: 'Svg' })
  expect(svg?.props.alt).toBe('原生柔光 · 封面配色')
  const source = String(svg?.props.source)
  expect(source.split('<radialGradient ').length - 1).toBe(15)
  expect(source.includes('#1d496a')).toBe(true)
  expect(source.includes('#f4ada6')).toBe(true)
  expect(/data:|href=|base64|file:|<image|<script|foreignObject/i.test(source)).toBe(false)
  expect(source.length < 5000).toBe(true)
  expect((await ui.find({ key: 'glow-user' }))?.props.label).toBe('用户消息')
  expect((await ui.find({ key: 'glow-reply' }))?.props.label).toBe('Claude 回复')
  expect((await ui.find({ key: 'glow-glass' }))?.props.label).toBe('玻璃底色')
  await ui.select({ key: 'glow-user', value: '20' })
  await ui.select({ key: 'glow-reply', value: '70' })
  await ui.select({ key: 'glow-glass', value: '0' })
  await ui.select({ key: 'glow-glass', value: '100' })
  await ui.select({ key: 'glow-user', value: '0' })
  await ui.select({ key: 'glow-reply', value: '100' })
  const levels = [[0.45,0.45,0.42], [0.2,0.45,0.42], [0.2,0.7,0.42], [0.2,0.7,0],
    [0.2,0.7,1], [0,0.7,1], [0,1,1]]
  expect(themes.length).toBe(levels.length)
  for (const [index, [user, assistant, glass]] of levels.entries()) {
    const theme = themes[index]
    expect(theme.style.UserMessage.backgroundColor).toBe('rgba(161,143,130,' + user + ')')
    expect(theme.style.AssistantMessage.backgroundColor).toBe('rgba(140,149,160,' + assistant + ')')
    expect(theme.backdrop).toEqual({ scene: 'lumapane-soft-glow', glass: { blur: 14, opacity: glass } })
  }
  await $.command.run({ command: 'lumapane', args: '' })
  expect((await ui.find({ key: 'glow-user' }))?.props.value).toBe('0')
  expect((await ui.find({ key: 'glow-reply' }))?.props.value).toBe('100')
  expect((await ui.find({ key: 'glow-glass' }))?.props.value).toBe('100')
  expect(clears).toBe(0)
  await layer.unmount()
  await ui.press({ key: 'glow-stop' })
  expect(clears).toBe(1)
  expect(await ui.find({ key: 'glow-stop' })).toBeUndefined()
  await ui.unmount()
})

test('invalid swatches, URL markup, activation conflicts and a later enabled window cannot set a theme', async ($, on) => {
  let response: any
  let sets = 0
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('theme.set', () => { sets++; return { value: { isDrawn: true, requestId: 'backdrop' } } })
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'palette') return reply(response)
    if (req.action === 'status') return reply({ ...STATUS, enabled: true, active: ID })
    return reply(PAGE)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await ui.press({ key: 'pick-1' })
  for (const bad of [
    { ok: false, message: '没有封面' }, { ok: true, colors: PALETTE.colors.slice(1) },
    ...['file:/x', 'data:image/png;base64,a', '<image/>', '#FFFFFF00', '#123', 1].map(c =>
      ({ ok: true, colors: [c, ...PALETTE.colors.slice(1)] }))
  ]) {
    response = bad
    await ui.press({ key: 'glow-sample' })
    expect(await ui.find({ key: 'glow-confirm' })).toBeUndefined()
    expect(await ui.find({ type: 'Svg' })).toBeUndefined()
  }
  response = PALETTE
  await ui.press({ key: 'glow-sample' })
  await ui.press({ key: 'glow-confirm' })
  expect(sets).toBe(0)
  expect(await ui.find({ key: 'glow-sample' })).toBeUndefined()
  expect(await ui.find({ key: 'clear' })).toBeDefined()
  await ui.unmount()
})

test('an overlapping theme from another mod takes precedence and disables our clear', {
  plugins: [{
    name: 'other-theme',
    register(on) {
      on('command.run', { command: 'other-theme' }, async $ => {
        await $.theme.set({ backdrop: { color: '#123456' } })
        return {}
      })
    }
  }]
}, async ($, on) => {
  let clears = 0, sets = 0
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => reply(JSON.parse(e.init.stdin).action === 'palette' ? PALETTE : PAGE))
  on('theme.set', () => { sets++; return { value: { isDrawn: true, requestId: 'backdrop' } } })
  on('theme.clear', () => { clears++; return { value: { isDrawn: false, reason: 'cleared' } } })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await ui.press({ key: 'pick-1' })
  await ui.press({ key: 'glow-sample' })
  await ui.press({ key: 'glow-confirm' })
  const layer = await $.ui.mount(GLOW_SITE)
  expect(await ui.find({ key: 'glow-stop' })).toBeDefined()
  await layer.unmount()
  await $.command.run({ command: 'other-theme', args: '' })
  expect(sets).toBe(2)
  expect(clears).toBe(0)
  expect(await ui.find({ key: 'glow-stop' })).toBeUndefined()
  expect(await ui.find({ key: 'glow-sample' })).toBeUndefined()
  expect(await ui.find({ type: 'Text', text: /已有其他主题/ })).toBeDefined()
  await ui.unmount()
})

test('no native glow controls in a terminal UI or on a terminal target', async ($, on) => {
  let surface: 'terminal' | 'desktop' = 'terminal'
  const requests: string[] = []
  on('session.surfaces', () => ({ value: [surface] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    requests.push(JSON.parse(e.init.stdin).action)
    return reply(PAGE)
  })
  for (const view of ['terminal', 'desktop'] as const) {
    surface = view
    await $.command.run({ command: 'lumapane', args: '' })
    const ui = await $.ui.mount({ ...PANE, surface })
    await ui.select({ key: 'target', value: surface === 'terminal' ? 'claude' : 'terminal' })
    await ui.press({ key: 'pick-1' })
    expect(await ui.find({ key: 'glow-sample' })).toBeUndefined()
    expect(await ui.find({ type: 'Text', text: /原生柔光/ })).toBeUndefined()
    await ui.unmount()
  }
  expect(requests.every(action => action === 'library')).toBe(true)
})

test('GPU regional mode labels only the main area, keeps the base request strict and links to desktop on demand', async ($, on) => {
  const requests: any[] = []
  const status = { ...STATUS, enabled: true, active: ID, baseAllowed: true, baseMode: true, baseRegions: true }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    if (req.action === 'base') status.panelOpacity = req.panelOpacity
    return reply(req.action === 'library' ? { ...PAGE, ...status } : status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop', props: { ...PANE.props, bodyColumns: 32 } })
  expect((await ui.find({ key: 'panelOpacity' }))?.props.label).toBe('主区不透明度 (%)')
  expect(await ui.find({ key: 'baseArea' })).toBeUndefined()
  expect((await ui.find({ key: 'panel-100' }))?.text).toBe('100% 主区原色')
  expect(await ui.find({ type: 'Text', text: /其他区域请在 LumaPane 桌面版调节/ })).toBeDefined()
  await ui.input({ key: 'panelOpacity', text: '102' })
  expect(await ui.find({ type: 'Text', text: /主区不透明度需为/ })).toBeDefined()
  await ui.press({ key: 'panel-100' })
  expect(await ui.find({ type: 'Text', text: '已隐藏' })).toBeUndefined()
  expect(requests[1]).toEqual({ action: 'base', target: 'claude', id: ID, baseMode: true, panelOpacity: 100, darkBase: false })
  await ui.press({ key: 'open-regions' })
  expect(requests[2]).toEqual({ action: 'open', target: 'claude' })
  // Older hosts omit baseHidden. New hosts account for the area and opacity
  // of every region before declaring the complete underlay hidden.
  Object.assign(status, { baseHidden: true })
  await ui.press({ key: 'refresh' })
  expect(await ui.find({ type: 'Text', text: '已隐藏' })).toBeDefined()
  Object.assign(status, { baseHidden: false })
  await ui.press({ key: 'refresh' })
  expect(await ui.find({ type: 'Text', text: '已隐藏' })).toBeUndefined()
  status.baseRegions = false
  await ui.press({ key: 'refresh' })
  expect((await ui.find({ key: 'panelOpacity' }))?.props.label).toBe('界面底色不透明度 (%)')
  expect(await ui.find({ type: 'Text', text: '已隐藏' })).toBeDefined()
  expect(await ui.find({ key: 'open-regions' })).toBeUndefined()
  await ui.unmount()
})

test('desktop underlay edits all four regions live, preserves other levels and never grants access', async ($, on) => {
  const writes: any[] = []
  const status = { ...STATUS, ...REGIONS, enabled: true, active: ID, paused: true,
    baseAllowed: true, baseMode: true, baseRegions: true }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    writes.push(req)
    Object.assign(status, req)
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop', props: { ...PANE.props, bodyColumns: 32 } })
  expect((await ui.find({ key: 'baseArea' }))?.props.value).toBe('panelOpacity')
  expect(await ui.find({ type: 'Text', text: '侧栏 56%' })).toBeDefined()
  await ui.select({ key: 'baseArea', value: 'regionSide' })
  expect((await ui.find({ key: 'regionSide' }))?.props.label).toBe('侧栏不透明度 (%)')
  for (const text of ['101', '-1', '3.5', '1e2', '', '1000']) await ui.input({ key: 'regionSide', text })
  await ui.input({ key: 'regionSide', kind: 'change', text: '999' })
  await ui.select({ key: 'baseArea', value: 'regionTop' })
  expect(await ui.find({ type: 'Text', text: /侧栏不透明度需为/ })).toBeDefined()
  expect((await ui.find({ key: 'baseArea' }))?.props.value).toBe('regionSide')
  expect(writes.length).toBe(0)
  await ui.press({ key: 'panel-0' })
  await ui.select({ key: 'baseArea', value: 'regionTop' })
  expect((await ui.find({ key: 'panel-100' }))?.text).toBe('100% 顶部栏原色')
  await ui.input({ key: 'regionTop', text: '100' })
  await ui.select({ key: 'baseArea', value: 'regionBottom' })
  await ui.input({ key: 'regionBottom', kind: 'change', text: '77' })
  await ui.press({ key: 'darkBase' })
  await ui.select({ key: 'baseArea', value: 'panelOpacity' })
  await ui.input({ key: 'panelOpacity', kind: 'change', text: '8' })
  await ui.select({ key: 'baseArea', value: 'regionSide' })
  expect((await ui.find({ key: 'regionSide' }))?.props.value).toBe('0')
  expect(await ui.find({ key: 'resume' })).toBeDefined()
  await ui.press({ key: 'baseMode' })
  expect(await ui.find({ key: 'baseArea' })).toBeUndefined()
  await ui.press({ key: 'baseMode' })
  const base = { action: 'base', target: 'claude', id: ID, baseMode: true, darkBase: false, panelOpacity: 20 }
  const side = { ...base, ...REGIONS, regionSide: 0 }
  const top = { ...side, regionTop: 100 }
  const bottom = { ...top, regionBottom: 77, darkBase: true }
  const main = { ...bottom, panelOpacity: 8 }
  expect(writes).toEqual([side, top, bottom, main,
    { ...base, baseMode: false, panelOpacity: 8, darkBase: true }, main])
  await ui.unmount()
})

test('region drafts stay on their own card and apply together, including an unsubmitted input', async ($, on) => {
  const writes: any[] = []
  const status = { ...STATUS, ...REGIONS, enabled: true, active: ID, baseAllowed: true, baseRegions: true }
  const second = { ...ITEM, id: 'a7'.repeat(32) }
  const third = { ...ITEM, id: 'e4'.repeat(32) }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...status, items: [ITEM, second, third] })
    writes.push(req)
    return reply({ ...status, ...req, active: req.id })
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await ui.press({ key: 'pick-2' })
  await ui.press({ key: 'baseMode' })
  await ui.select({ key: 'baseArea', value: 'regionSide' })
  await ui.input({ key: 'regionSide', text: '99' })
  await ui.press({ key: 'pick-3' })
  expect(await ui.find({ key: 'baseArea' })).toBeUndefined()
  await ui.press({ key: 'baseMode' })
  await ui.select({ key: 'baseArea', value: 'regionSide' })
  expect((await ui.find({ key: 'regionSide' }))?.props.value).toBe('56')
  await ui.input({ key: 'regionSide', kind: 'change', text: '27' })
  await ui.select({ key: 'baseArea', value: 'regionTop' })
  await ui.press({ key: 'panel-45' })
  await ui.select({ key: 'baseArea', value: 'regionBottom' })
  await ui.input({ key: 'regionBottom', kind: 'change', text: '101' })
  await ui.press({ key: 'apply' })
  expect(await ui.find({ type: 'Text', text: /输入区不透明度需为/ })).toBeDefined()
  expect(writes.length).toBe(0)
  await ui.input({ key: 'regionBottom', kind: 'change', text: '100' })
  await ui.press({ key: 'apply' })
  expect(writes).toEqual([{
    action: 'apply', target: 'claude', id: third.id, strength: 18, lightBoost: false, still: false, fit: 'cover',
    focusOnly: false, baseMode: true, panelOpacity: 20, darkBase: false, regionSide: 27, regionTop: 45, regionBottom: 100
  }])
  await ui.unmount()
})

test('partial, invalid, disabled or revoked region settings never escape into a request', async ($, on) => {
  const writes: any[] = []
  const status = { ...STATUS, enabled: true, active: ID, baseAllowed: true, baseMode: true, baseRegions: true }
  let source: any = { ...status, ...REGIONS }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...source })
    writes.push(req)
    return reply(source)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await ui.select({ key: 'baseArea', value: 'regionBottom' })
  for (const malformed of [{ regionBottom: undefined }, { regionTop: -1 }, { regionSide: 101 },
    { regionTop: 3.2 }, { regionSide: '42' }, { regionBottom: null }, { baseRegions: false }]) {
    source = { ...status, ...REGIONS, ...malformed }
    await ui.press({ key: 'refresh' })
    expect(await ui.find({ key: 'baseArea' })).toBeUndefined()
    expect(await ui.find({ key: 'panelOpacity' })).toBeDefined()
    await ui.press({ key: 'panel-45' })
    expect(writes[writes.length - 1]).toEqual({
      action: 'base', target: 'claude', id: ID, baseMode: true, panelOpacity: 45, darkBase: false
    })
  }
  source = { ...status, ...REGIONS, baseAllowed: false }
  await ui.press({ key: 'refresh' })
  expect(await ui.find({ key: 'baseMode' })).toBeUndefined()
  await ui.press({ key: 'apply' })
  expect(writes[writes.length - 1]).toEqual({
    action: 'apply', target: 'claude', id: ID, strength: 18, lightBoost: false, still: false, fit: 'cover', focusOnly: false
  })
  await ui.unmount()
})

test('AbovePrompt quick button opens panel without running LumaPane during startup or render', async ($, on) => {
  let runs = 0
  let opened = ''
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', ($, e) => { opened = e.id; return { value: { isPlaced: true } } })
  on('process.run', ($, e) => {
    runs++
    const req = JSON.parse(e.init.stdin)
    return req.action === 'library' ? reply(PAGE) : reply(STATUS)
  })
  const bar = await $.ui.mount({
    plugin: 'lumapane', component: 'AbovePrompt', requestId: 'lumapane',
    surface: 'desktop', viewport: { columns: 100, rows: 30 }, props: {}
  })
  expect(runs).toBe(0)
  const trigger = await bar.find({ key: 'lumapane-open' })
  expect(trigger).toBeDefined()
  await bar.press({ key: 'lumapane-open' })
  expect(opened).toBe('lumapane')
  expect(runs).toBe(1)
  await bar.unmount()
})

test('desktop playback controls work without an active wallpaper and apply only explicit global changes', async ($, on) => {
  const requests: any[] = []
  const playback = { ...PLAYBACK, autoBalance: true, qualityStatus: '当前 720p，负载降低后恢复' }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    requests.push(req)
    if (req.action === 'library') return reply({ ...PAGE, ...playback, pages: 1, total: 0, items: [] })
    if (req.action === 'audio') {
      if ('muted' in req) {
        playback.muted = req.muted
        if (!req.muted && playback.volume === 0) playback.volume = 61
      } else {
        playback.volume = req.volume
        playback.muted = req.volume === 0
      }
      playback.audioStatus = playback.muted ? '已静音' : '引擎已连接'
    }
    if (req.action === 'quality') playback.resolution = req.resolution
    return reply({ ok: true, ...playback })
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ key: 'volume' }))?.props.value).toBe('35')
  expect((await ui.find({ key: 'mute' }))?.text).toBe('静音')
  expect((await ui.find({ key: 'resolution' }))?.props.value).toBe('1920')
  expect((await ui.find({ key: 'resolution' }))?.props.label).toBe('画质上限')
  expect(await ui.find({ type: 'Text', text: '上次刷新 · 当前 720p，负载降低后恢复' })).toBeDefined()
  expect((await ui.find({ key: 'resolution' }))?.props.options.map(o => o.label)).toEqual(['720p', '1080p', '1440p', '4K'])
  expect(await ui.find({ type: 'Text', text: /整个 Wallpaper Engine.*桌面.*所有 LumaPane 壁纸/ })).toBeDefined()
  expect(await ui.find({ type: 'Text', text: '引擎已连接' })).toBeDefined()
  expect(await ui.find({ key: 'apply' })).toBeUndefined()
  await ui.input({ key: 'volume', kind: 'change', text: '72' })
  expect(requests.map(req => req.action)).toEqual(['library'])
  await ui.input({ key: 'volume', text: '0' })
  expect((await ui.find({ key: 'mute' }))?.text).toBe('解除静音')
  expect(await ui.find({ type: 'Text', text: '已静音' })).toBeDefined()
  await ui.press({ key: 'mute' })
  expect((await ui.find({ key: 'volume' }))?.props.value).toBe('61')
  await ui.press({ key: 'volume-more' })
  await ui.press({ key: 'mute' })
  expect((await ui.find({ key: 'volume' }))?.props.value).toBe('66')
  await ui.press({ key: 'volume-less' })
  expect((await ui.find({ key: 'mute' }))?.text).toBe('静音')
  await ui.input({ key: 'volume', kind: 'change', text: '98' })
  await ui.press({ key: 'volume-more' })
  expect((await ui.find({ key: 'volume' }))?.props.value).toBe('100')
  const widths = [3840, 1280, 2560, 1920]
  for (const width of widths) {
    await ui.select({ key: 'resolution', value: String(width) })
    expect((await ui.find({ key: 'resolution' }))?.props.value).toBe(String(width))
  }
  expect(requests.slice(1)).toEqual([
    ...[{ volume: 0 }, { muted: false }, { volume: 66 }, { muted: true }, { volume: 61 }, { volume: 100 }]
      .map(patch => ({ action: 'audio', target: 'claude', ...patch })),
    ...widths.map(resolution => ({ action: 'quality', target: 'claude', resolution }))
  ])
  await ui.unmount()
})

test('narrow terminals retain wallpaper edits, pause and the selected target during audio and 4K changes', async ($, on) => {
  const writes: any[] = []
  const playback = { ...PLAYBACK }
  const status = { ...STATUS, enabled: true, active: ID, paused: true }
  on('session.surfaces', () => ({ value: ['terminal'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...status, ...playback })
    writes.push(req)
    if (req.action === 'audio') {
      playback.volume = req.volume
      playback.muted = req.volume === 0
    }
    if (req.action === 'quality') playback.resolution = req.resolution
    return reply({ ...status, ...playback })
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal', props: { ...PANE.props, bodyColumns: 28 } })
  await ui.input({ key: 'strength', kind: 'change', text: '42' })
  await ui.input({ key: 'volume', kind: 'change', text: '3' })
  await ui.select({ key: 'resolution', value: '3840' })
  await ui.press({ key: 'volume-less' })
  expect((await ui.find({ key: 'strength' }))?.props.value).toBe('42')
  expect((await ui.find({ key: 'mute' }))?.text).toBe('解除静音')
  expect(await ui.find({ key: 'resume' })).toBeDefined()
  await ui.select({ key: 'target', value: 'claude' })
  expect((await ui.find({ key: 'resolution' }))?.props.value).toBe('3840')
  expect((await ui.find({ key: 'volume' }))?.props.value).toBe('0')
  await ui.input({ key: 'volume', text: '25' })
  expect(writes).toEqual([
    { action: 'quality', target: 'terminal', resolution: 3840 },
    { action: 'audio', target: 'terminal', volume: 0 },
    { action: 'audio', target: 'claude', volume: 25 }
  ])
  await ui.unmount()
})

test('invalid playback data and unconfirmed requests never display invented host settings', async ($, on) => {
  let host: any = {}
  const writes: any[] = []
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...host })
    writes.push(req)
    if (req.action === 'quality') return reply({ ok: true, playbackSupported: true })
    return reply({ ok: false, message: '无法调节引擎音量' })
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ key: 'mute' })).toBeUndefined()
  for (const malformed of [{ playbackSupported: false }, { playbackSupported: 1 }, { muted: 0 },
    { volume: '30' }, { volume: -1 }, { volume: 101 }, { volume: 3.5 }, { resolution: '3840' }, { resolution: 4000 }]) {
    host = { ...PLAYBACK, ...malformed }
    await ui.press({ key: 'refresh' })
    for (const key of ['volume', 'mute', 'resolution']) expect(await ui.find({ key })).toBeUndefined()
  }
  host = { ...PLAYBACK, audioStatus: 'file:///private' }
  await ui.press({ key: 'refresh' })
  expect(await ui.find({ type: 'Text', text: /private/ })).toBeUndefined()
  for (const text of ['-1', '101', '10.5', '1e2', '', '90%']) await ui.input({ key: 'volume', text })
  expect(await ui.find({ type: 'Text', text: /音量需为 0 至 100/ })).toBeDefined()
  expect(writes).toEqual([])
  await ui.input({ key: 'volume', text: '20' })
  expect(await ui.find({ type: 'Text', text: '无法调节引擎音量' })).toBeDefined()
  expect((await ui.find({ key: 'volume' }))?.props.value).toBe('35')
  await ui.press({ key: 'mute' })
  expect((await ui.find({ key: 'mute' }))?.text).toBe('静音')
  await ui.select({ key: 'resolution', value: '3840' })
  expect(await ui.find({ type: 'Text', text: /未收到有效的播放设置/ })).toBeDefined()
  expect(await ui.find({ key: 'resolution' })).toBeUndefined()
  expect(writes.length).toBe(3)
  await ui.unmount()
})

test('reading controls validate native input and cannot modify desktop capture permissions', async ($, on) => {
  const writes: any[] = []
  const appearance = { ...APPEARANCE, leftFade: 0, bottomFade: 0, protectText: true }
  const status = { ...STATUS, active: ID, enabled: true, appearance }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    writes.push(req)
    if (req.field === 'readingPreset') appearance.zones = true
    else Object.assign(appearance, { [req.field]: req.value })
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop', props: { ...PANE.props, bodyColumns: 30 } })
  expect(await ui.find({ key: 'borderless' })).toBeUndefined()
  await ui.input({ key: 'reading-leftFade', text: '101' })
  await ui.input({ key: 'reading-bottomFade', text: '-5' })
  expect(writes).toEqual([])
  await ui.input({ key: 'reading-leftFade', text: '88' })
  await ui.input({ key: 'reading-bottomFade', text: '100' })
  await ui.press({ key: 'protectText' })
  await ui.press({ key: 'readingPreset' })
  expect(writes).toEqual([liveEdit('overlay', 'leftFade', 88), liveEdit('overlay', 'bottomFade', 100),
    liveEdit('overlay', 'protectText', false), liveEdit('overlay', 'readingPreset', true)])
})

test('overlay zones use bounded single edits on a narrow desktop and retain the original main opacity action', async ($, on) => {
  const writes: any[] = []
  const appearance = { ...APPEARANCE }
  const status = { ...STATUS, active: ID, enabled: true, paused: true, overlayHidden: false, appearance }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    writes.push(req)
    if (req.action === 'appearance') {
      Object.assign(appearance, { [req.field]: req.value })
      appearance.toolsPercent = Math.min(appearance.toolsPercent, 90 - appearance.sidePercent)
    }
    if (req.action === 'opacity') status.strength = appearance.main = req.strength
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop', props: { ...PANE.props, bodyColumns: 30 } })
  expect(await ui.find({ key: 'baseMode' })).toBeUndefined()
  expect(await ui.find({ key: 'appearanceField' })).toBeUndefined()
  expect(writes).toEqual([])
  await ui.press({ key: 'zones' })
  expect((await ui.find({ key: 'strength' }))?.props.label).toBe('主区壁纸不透明度 (%)')
  await ui.input({ key: 'strength', text: '0' })
  expect(await ui.find({ type: 'Text', text: '已隐藏' })).toBeUndefined()
  expect(await ui.find({ type: 'Text', text: /渲染资源已释放/ })).toBeUndefined()
  const expected: any[] = [liveEdit('overlay', 'zones', true), { action: 'opacity', target: 'claude', id: ID, strength: 0 }]
  const bounds = { side: 85, top: 85, input: 85, footer: 85, tools: 85,
    sidePercent: 70, topPercent: 25, inputPercent: 45, footerPercent: 15, inputWidth: 100, toolsPercent: 45 }
  for (const [field, maximum] of Object.entries(bounds)) {
    if (field !== 'side') await ui.select({ key: 'appearanceField', value: field })
    const key = 'appearance-' + field
    await ui.input({ key, text: String(maximum + 1) })
    await ui.input({ key, text: field === 'inputWidth' ? '19' : '-1' })
    expect(writes.length).toBe(expected.length)
    const value = field === 'inputWidth' ? 20 : maximum
    await ui.input({ key, text: String(value) })
    expected.push(liveEdit('overlay', field, value))
    expect((await ui.find({ key }))?.props.value).toBe(String(field === 'toolsPercent' ? 20 : value))
  }
  await ui.select({ key: 'appearanceField', value: 'footer' })
  for (const text of ['', '4.5', ' 2', '2e1']) await ui.input({ key: 'appearance-footer', text })
  await ui.input({ key: 'appearance-footer', kind: 'change', text: '39' })
  await ui.select({ key: 'appearanceField', value: 'input' })
  expect((await ui.find({ key: 'appearance-input' }))?.props.value).toBe('85')
  expect(await ui.find({ key: 'resume' })).toBeDefined()
  await ui.press({ key: 'zones' })
  expect(await ui.find({ key: 'appearanceField' })).toBeUndefined()
  expect(await ui.find({ type: 'Text', text: '已隐藏' })).toBeDefined()
  expect(writes).toEqual([...expected, liveEdit('overlay', 'zones', false)])
  await ui.unmount()
})

test('automatic contrast works and resets without a custom colour', async ($, on) => {
  const writes: any[] = []
  const appearance = { ...APPEARANCE, leftFade: 0, bottomFade: 0, protectText: false }
  const status = { ...STATUS, active: ID, enabled: true, appearance, textAllowed: true, textStatus: 'default' }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    writes.push(req)
    appearance.protectText = req.field === 'protectText' && req.value
    status.textStatus = appearance.protectText ? 'active' : 'default'
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await ui.press({ key: 'protectText' })
  expect(await ui.find({ type: 'Text', text: /自动增强已生效/ })).toBeDefined()
  await ui.press({ key: 'resetTextColor' })
  expect(await ui.find({ type: 'Text', text: /已允许着色/ })).toBeDefined()
  expect(writes).toEqual([liveEdit('overlay', 'protectText', true), liveEdit('overlay', 'textColor', '')])
  await ui.unmount()
})

test('ordinary tint reports active, unavailable, and revoked states without changing permissions', async ($, on) => {
  const writes: any[] = []
  const appearance = { ...APPEARANCE }
  const status = { ...STATUS, active: ID, enabled: true, appearance, textAllowed: true, textStatus: 'default' }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    writes.push(req)
    appearance.textColor = req.value
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: /已允许着色/ })).toBeDefined()
  status.textStatus = 'active'
  await ui.select({ key: 'textPreset', value: '#FFFFFF' })
  expect(await ui.find({ type: 'Text', text: /文字着色已生效/ })).toBeDefined()
  status.textStatus = 'unavailable'
  await ui.input({ key: 'textColor', text: '#112233' })
  expect(await ui.find({ type: 'Text', text: /暂不可用/ })).toBeDefined()
  status.textAllowed = false
  status.textStatus = 'permission'
  await ui.press({ key: 'resetTextColor' })
  expect(await ui.find({ type: 'Text', text: /当前仅预选/ })).toBeDefined()
  expect(writes).toEqual(['#FFFFFF', '#112233', ''].map(c => liveEdit('overlay', 'textColor', c)))
  await ui.unmount()
})

test('client text presets, custom RGB and reset are explicit and do not grant capture or touch the session theme', async ($, on) => {
  const writes: any[] = []
  const appearance = { ...APPEARANCE }
  const status = { ...STATUS, active: ID, enabled: true, appearance }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('theme.set', () => { throw new Error('unexpected theme write') })
  on('theme.clear', () => { throw new Error('unexpected theme reset') })
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    writes.push(req)
    if (req.field === 'textColor') appearance.textColor = req.value
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ type: 'Text', text: /普通模式仅保存选色.*授权/ })).toBeDefined()
  await ui.press({ key: 'resetTextColor' })
  for (const text of ['', '#abc', 'AABBCC', '#FFFFFFFF', '#12zz56', '#123456 ', 'var(--ink)', 'rgb(0,0,0)']) {
    await ui.input({ key: 'textColor', text })
  }
  expect(await ui.find({ type: 'Text', text: /请输入 #RRGGBB/ })).toBeDefined()
  expect(writes).toEqual([])
  await ui.select({ key: 'textPreset', value: '#FFFFFF' })
  expect((await ui.find({ key: 'textColor' }))?.props.value).toBe('#FFFFFF')
  await ui.input({ key: 'textColor', text: '#12aBef' })
  expect((await ui.find({ key: 'textColor' }))?.props.value).toBe('#12ABEF')
  await ui.press({ key: 'resetTextColor' })
  expect((await ui.find({ key: 'textColor' }))?.props.value).toBe('')
  expect(writes).toEqual(['#FFFFFF', '#12ABEF', ''].map(value => liveEdit('overlay', 'textColor', value)))
  await ui.unmount()
})

test('authorized underlay keeps three legacy region edits separate from the footer, tools, bounds and text', async ($, on) => {
  const writes: any[] = []
  const appearance = { ...APPEARANCE, mode: 'base', main: 20, side: 56, top: 38, input: 54 }
  const status = { ...STATUS, ...REGIONS, active: ID, enabled: true, baseAllowed: true, baseMode: true,
    baseHidden: false, appearance }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...status })
    writes.push(req)
    if (req.action === 'appearance') {
      Object.assign(appearance, { [req.field]: req.value })
      status.baseRegions = appearance.zones
    }
    if (req.action === 'base') appearance.input = status.regionBottom = req.regionBottom
    return reply(status)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await ui.press({ key: 'zones' })
  expect(await ui.find({ key: 'open-regions' })).toBeUndefined()
  expect((await ui.find({ key: 'appearanceField' }))?.props.options.map(o => o.value)).toEqual([
    'footer', 'tools', 'sidePercent', 'topPercent', 'inputPercent', 'footerPercent', 'inputWidth', 'toolsPercent'
  ])
  await ui.select({ key: 'baseArea', value: 'regionBottom' })
  await ui.input({ key: 'regionBottom', text: '82' })
  await ui.input({ key: 'appearance-footer', text: '100' })
  await ui.select({ key: 'appearanceField', value: 'tools' })
  await ui.input({ key: 'appearance-tools', text: '0' })
  await ui.select({ key: 'appearanceField', value: 'inputWidth' })
  await ui.input({ key: 'appearance-inputWidth', text: '68' })
  expect((await ui.find({ key: 'regionBottom' }))?.props.value).toBe('82')
  expect(await ui.find({ type: 'Text', text: /部分同色图标/ })).toBeDefined()
  status.baseHidden = true
  await ui.input({ key: 'textColor', text: '#000000' })
  expect(await ui.find({ type: 'Text', text: /文字暂不着色/ })).toBeDefined()
  await ui.press({ key: 'zones' })
  expect(await ui.find({ key: 'baseArea' })).toBeUndefined()
  expect(writes).toEqual([liveEdit('base', 'zones', true),
    { action: 'base', target: 'claude', id: ID, baseMode: true, darkBase: false, panelOpacity: 20, ...REGIONS, regionBottom: 82 },
    liveEdit('base', 'footer', 100), liveEdit('base', 'tools', 0), liveEdit('base', 'inputWidth', 68),
    liveEdit('base', 'textColor', '#000000'), liveEdit('base', 'zones', false)])
  await ui.unmount()
})

test('only a complete current desktop snapshot exposes the editor, never another card, target or terminal', async ($, on) => {
  let surface: 'desktop' | 'terminal' = 'desktop'
  const requests: any[] = []
  const second = { ...ITEM, id: '7c'.repeat(32), title: '第二张' }
  const status = { ...PAGE, enabled: true, active: ID, items: [ITEM, second], appearance: APPEARANCE }
  let host: any = status
  on('session.surfaces', () => ({ value: [surface] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    requests.push(JSON.parse(e.init.stdin))
    return reply(host)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface })
  expect(await ui.find({ key: 'textColor' })).toBeDefined()
  await ui.press({ key: 'pick-2' })
  expect(await ui.find({ key: 'zones' })).toBeUndefined()
  expect(await ui.find({ key: 'textColor' })).toBeUndefined()
  await ui.press({ key: 'pick-1' })
  expect(await ui.find({ key: 'zones' })).toBeDefined()
  const invalid = [
    { version: 2 }, { mode: 'surface' }, { mode: 'base' }, { zones: 1 }, { footer: 86 }, { main: 2.5 },
    { tools: -1 }, { sidePercent: '12' }, { inputWidth: 19 }, { toolsPercent: 46 }, { footerPercent: 16 },
    { textColor: 'file:///secret' }, { textColor: '#000' }, { textColor: null }, { input: undefined }
  ]
  for (const patch of [{ enabled: false }, { active: '' }, { appearance: undefined },
    ...invalid.map(data => ({ appearance: { ...APPEARANCE, ...data } })),
    { baseAllowed: false, baseMode: true, appearance: { ...APPEARANCE, mode: 'base' } },
    { baseAllowed: true, baseMode: true, baseRegions: true, appearance: { ...APPEARANCE, mode: 'base', zones: true } }]) {
    host = { ...status, ...patch }
    await ui.press({ key: 'refresh' })
    expect(await ui.find({ key: 'zones' })).toBeUndefined()
    expect(await ui.find({ key: 'textColor' })).toBeUndefined()
  }
  host = status
  await ui.select({ key: 'target', value: 'terminal' })
  expect(await ui.find({ key: 'textPreset' })).toBeUndefined()
  expect(await ui.find({ key: 'zones' })).toBeUndefined()
  await ui.unmount()
  surface = 'terminal'
  await $.command.run({ command: 'lumapane', args: '' })
  const terminal = await $.ui.mount({ ...PANE, surface, props: { ...PANE.props, bodyColumns: 28 } })
  await terminal.select({ key: 'target', value: 'claude' })
  expect(await terminal.find({ key: 'zones' })).toBeUndefined()
  expect(await terminal.find({ key: 'textColor' })).toBeUndefined()
  expect(await terminal.find({ key: 'strength' })).toBeDefined()
  expect(requests.every(req => req.action === 'library')).toBe(true)
  await terminal.unmount()
})

test('delayed changes never retarget a different wallpaper or carry appearance values into apply', async ($, on) => {
  const writes: any[] = []
  const second = { ...ITEM, id: '1d'.repeat(32) }
  const host = { ...STATUS, enabled: true, active: ID, appearance: { ...APPEARANCE, zones: true } }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', async ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...host, items: [ITEM, second] })
    writes.push(req)
    await Promise.resolve()
    host.active = second.id
    if (req.field === 'textColor') return reply({ ok: false, message: '已撤销，请刷新。' })
    return reply(host)
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  await Promise.all([ui.press({ key: 'zones' }), ui.press({ key: 'pick-2' })])
  expect(writes).toEqual([liveEdit('overlay', 'zones', false)])
  expect(await ui.find({ key: 'zones' })).toBeUndefined()
  expect(await ui.find({ type: 'Text', text: /已变化，请刷新/ })).toBeDefined()
  await ui.press({ key: 'pick-2' })
  await ui.input({ key: 'textColor', text: '#cceeff' })
  expect(await ui.find({ type: 'Text', text: /已撤销/ })).toBeDefined()
  expect(await ui.find({ key: 'textColor' })).toBeUndefined()
  await ui.press({ key: 'apply' })
  expect(writes).toEqual([liveEdit('overlay', 'zones', false),
    { ...liveEdit('overlay', 'textColor', '#CCEEFF'), id: second.id },
    { action: 'apply', target: 'claude', id: second.id, fit: 'cover', still: false,
      focusOnly: false, strength: 18, lightBoost: false }])
  await ui.unmount()
})

test('a mixer reply drops a revoked underlay and keeps adaptive quality as a read-only snapshot', async ($, on) => {
  const writes: any[] = []
  const host = { ...STATUS, ...PLAYBACK, enabled: true, active: ID, baseMode: true, baseAllowed: true,
    resolution: 3840, autoBalance: true, qualityStatus: '自动平衡 · 当前 1080p · 上限 4K',
    appearance: { ...APPEARANCE, mode: 'base', main: 20 } }
  on('session.surfaces', () => ({ value: ['desktop'] }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('process.run', ($, e) => {
    const req = JSON.parse(e.init.stdin)
    if (req.action === 'library') return reply({ ...PAGE, ...host })
    writes.push(req)
    return reply({ ...host, baseMode: false, baseAllowed: false, appearance: undefined, muted: true, audioStatus: '已静音' })
  })
  await $.command.run({ command: 'lumapane', args: '' })
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect(await ui.find({ key: 'zones' })).toBeDefined()
  expect((await ui.find({ key: 'resolution' }))?.props.label).toBe('画质上限')
  expect(await ui.find({ type: 'Text', text: /上次刷新.*当前 1080p.*上限 4K/ })).toBeDefined()
  await ui.press({ key: 'mute' })
  expect((await ui.find({ key: 'resolution' }))?.props.value).toBe('3840')
  expect(await ui.find({ type: 'Text', text: '已静音' })).toBeDefined()
  for (const key of ['zones', 'textColor', 'baseMode']) expect(await ui.find({ key })).toBeUndefined()
  expect(writes).toEqual([{ action: 'audio', target: 'claude', muted: true }])
  await ui.unmount()
})
