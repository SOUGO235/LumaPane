// A local Claude Code mod. No project scripts, external URLs or chat data.
const PANE = 'lumapane'
const ALIAS = 'open_lumapane'
const GLOW = 'lumapane-soft-glow'
const GLOW_LABEL = '原生柔光 · 封面配色'
const GLOW_AREAS = { user: '用户消息', reply: 'Claude 回复', glass: '玻璃底色' }
const BUBBLES = { 0: '0%', 20: '20%', 45: '45%', 70: '70%', 100: '100%' }
const GLASS = { 0: '0%', 20: '20%', 42: '42%', 70: '70%', 100: '100%' }
const glowValues = area => area === 'glass' ? GLASS : BUBBLES
const BASE_AREAS = { panelOpacity: '主区', regionSide: '侧栏', regionTop: '顶部栏', regionBottom: '输入区' }
const REGION_KEYS = ['regionSide', 'regionTop', 'regionBottom']
const OVERLAY_AREAS = { side: '侧栏', top: '顶部栏', input: '输入框' }
const EXTRA_AREAS = { footer: '底栏', tools: '右栏' }
const BOUNDS = {
  sidePercent: ['侧栏宽度', 0, 70], topPercent: ['顶部栏高度', 0, 25],
  inputPercent: ['输入框高度', 0, 45], footerPercent: ['底栏高度', 0, 15],
  inputWidth: ['输入框宽度', 20, 100], toolsPercent: ['右栏宽度', 0, 45]
}
const TEXT_COLORS = {
  '#202124': '墨黑', '#FFFFFF': '纯白', '#FFEBC2': '暖杏', '#A5D8FF': '浅蓝',
  '#98E6C3': '薄荷', '#8B2948': '莓红', '#2354A4': '深蓝'
}
const TEXT_FEEDBACK = {
  legacy: '旧版普通模式仅保存选色。请更新桌面伴侣并授权，或使用已授权的壁纸打底。',
  permission: '当前仅预选。请在 LumaPane 桌面伴侣点「允许着色」并确认，再点「刷新」。',
  default: '已允许着色。选色或开启自动对比度即可生效。',
  paused: '着色已暂停。恢复播放并显示壁纸后自动生效。',
  waiting: '正在等待 Claude 窗口、壁纸或首帧。稍后点「刷新」查看。',
  active: '文字着色已生效。',
  unavailable: '文字着色暂不可用，原壁纸不变。可重新应用颜色。',
  unknown: '无法确认文字着色状态，请点「刷新」。'
}
const validColor = text => typeof text === 'string' && /^#[0-9a-fA-F]{6}$/.test(text)
const TARGETS = { claude: 'Claude 桌面', terminal: '终端窗口' }
const KINDS = { all: '全部', desktop: '桌面在用', star: '我的收藏', scene: '场景', video: '视频', web: '网页', preset: '预设' }
const FITS = { cover: '填满', contain: '完整', stretch: '拉伸' }
const RESOLUTIONS = { 1280: '720p', 1920: '1080p', 2560: '1440p', 3840: '4K' }
const REVISION = /^[a-fA-F0-9]{64}$/
const has = (map, key) => typeof key === 'string' && Object.keys(map).includes(key)
const validId = id => typeof id === 'string' && REVISION.test(id)
const defaultOpacity = target => target === 'claude' ? 36 : 18
const validOpacity = text => /^[0-9]{1,2}$/.test(text) && Number(text) <= 85
const validPanel = text => /^(?:[0-9]{1,2}|100)$/.test(text)
const playbackAction = action => action === 'audio' || action === 'quality'
const adjusting = action => playbackAction(action) || action === 'opacity' || action === 'lighting' ||
  action === 'base' || action === 'appearance'
const completeRegions = value => REGION_KEYS.every(key => Number.isInteger(value[key]) && validPanel(value[key]))
const regionalValues = value => ({
  regionSide: value.regionSide, regionTop: value.regionTop, regionBottom: value.regionBottom
})
const baseSettings = value => ({
  baseMode: value.baseMode === true,
  panelOpacity: Number.isInteger(value.panelOpacity) && validPanel(value.panelOpacity) ? value.panelOpacity : 20,
  darkBase: value.darkBase === true,
  ...(value.baseAllowed === true && value.baseRegions === true && completeRegions(value) ? regionalValues(value) : {})
})
// The legacy base command still requires all three original regions as a group.
// Never attach geometry, text color or permissions to a base or apply request.
function baseRequest(state, base) {
  if (state.target !== 'claude' || !state.baseAllowed) return {}
  return {
    baseMode: base.baseMode, panelOpacity: base.panelOpacity, darkBase: base.darkBase,
    ...(base.baseMode && state.baseRegions && completeRegions(state.savedBase) && completeRegions(base)
      ? regionalValues(base) : {})
  }
}
const clean = text => typeof text === 'string'
  ? text.replace(/[\u0000-\u001f\u007f-\u009f\u2028-\u202e\u2066-\u2069]/g, ' ').trim() : ''
const shorten = (text, n) => {
  const chars = Array.from(text)
  return chars.length <= n ? text : chars.slice(0, n - 1).join('') + '…'
}
const safeText = (text, fallback) => {
  const value = clean(text)
  return !value || /\\|[a-zA-Z]:\/|\/\/|(?:^|\s)(?:\.\.?|~)?\/\S|%[A-Za-z_][A-Za-z_0-9]*%/.test(value)
    ? fallback : shorten(value, 144)
}
const options = map => Object.keys(map).map(value => ({ value, label: map[value] }))

// Only a complete snapshot for this active Claude window enables live edits.
// A page-layer response or an unconfirmed base grant is never a capability.
function appearanceFor(target, result) {
  const a = result.appearance
  if (target !== 'claude' || result.enabled !== true || !validId(result.active) ||
      !a || a.version !== 1 || typeof a.zones !== 'boolean' ||
      (a.textColor !== '' && !validColor(a.textColor))) return null
  if (a.mode === 'base') {
    if (result.baseAllowed !== true || result.baseMode !== true || result.baseRegions !== a.zones ||
        (a.zones && !completeRegions(result))) return null
  } else if (a.mode !== 'overlay' || result.baseMode === true) return null
  const valid = a.mode === 'overlay' ? validOpacity : validPanel
  if (!['main', 'side', 'top', 'input', 'footer', 'tools'].every(key => Number.isInteger(a[key]) && valid(a[key]))) return null
  if (!Object.keys(BOUNDS).every(key => Number.isInteger(a[key]) && a[key] >= BOUNDS[key][1] &&
      a[key] <= BOUNDS[key][2])) return null
  return a
}

// Permission is independent of the underlay. Only the companion can report
// a successful draw. Neither a saved color nor a successful edit proves it.
function inkStatus(appearance, result) {
  if (appearance?.mode !== 'overlay') return null
  const { textAllowed, textStatus } = result
  if (textAllowed === undefined && textStatus === undefined) return 'legacy'
  if (textAllowed === false || textStatus === 'permission') return 'permission'
  if (textAllowed !== true) return 'unknown'
  const selected = !!appearance.textColor || appearance.protectText === true
  if (textStatus === 'default') return selected ? 'unknown' : 'default'
  if (!selected) return 'unknown'
  if (textStatus === 'paused' || result.paused === true || result.overlayHidden === true) return 'paused'
  return ['waiting', 'active', 'unavailable'].includes(textStatus) ? textStatus : 'unknown'
}

function initial(target) {
  return {
    target, query: '', kind: 'all', page: 0, pages: 1, total: 0,
    selected: '', items: [], active: '', enabled: false, paused: false, icon: '', preview: null,
    engine: false, ready: false, busy: false, notice: '', error: false,
    playback: null, volumeDraft: null, appearance: null, appearanceField: '', overlayHidden: false, ink: null,
    strength: defaultOpacity(target), savedOpacity: defaultOpacity(target), draft: null,
    lightBoost: false, savedBoost: false, queuedBoost: null,
    baseAllowed: false, baseRegions: false, baseHidden: false,
    base: baseSettings({}), savedBase: baseSettings({}), baseArea: 'panelOpacity', panelDraft: null,
    fit: 'cover', savedFit: 'cover', focusOnly: false, savedFocusOnly: false, still: false
  }
}

// Shared playback is independent of the selected project and its draft. A
// missing capability or incomplete response never implies a default to write.
function readPlayback(state, result, resetDraft) {
  if (result.playbackSupported !== true || typeof result.muted !== 'boolean' ||
      !Number.isInteger(result.volume) || !validPanel(result.volume) ||
      !Number.isInteger(result.resolution) || !has(RESOLUTIONS, String(result.resolution))) {
    state.playback = null
    state.volumeDraft = null
    return
  }
  const previous = state.playback
  if (resetDraft || !previous || previous.volume !== result.volume || previous.muted !== result.muted) {
    state.volumeDraft = null
  }
  state.playback = {
    volume: result.volume, muted: result.muted, resolution: result.resolution,
    autoBalance: result.autoBalance === true,
    qualityStatus: safeText(result.qualityStatus, ''),
    status: safeText(result.audioStatus, '')
  }
}

function itemFrom(row) {
  return {
    id: row.id, title: safeText(row.title, '未命名壁纸'),
    category: has(KINDS, row.kind) ? KINDS[row.kind] : '其他',
    png: typeof row.png === 'string' && row.png.length <= 720000 &&
      /^iVBORw0KGgo[A-Za-z0-9+/]*={0,2}$/.test(row.png) ? row.png : '',
    hasCover: row.hasCover === true || (row.hasCover === undefined && !!row.png),
    favorite: row.favorite === true, desktop: row.desktop === true, web: row.web === true,
    canPlay: row.canPlay === true, reason: safeText(row.reason, '这张壁纸暂时无法动态播放。')
  }
}

function update(state, result, action, loadSettings) {
  if (action === 'library') {
    if (!Array.isArray(result.items) || result.items.length > 6 ||
        !Number.isInteger(result.page) || !Number.isInteger(result.pages) ||
        !Number.isInteger(result.total) || result.total < 0 ||
        result.page < 0 || result.page >= result.pages) throw new Error()
    const items = result.items.filter(row => row && validId(row.id)).map(itemFrom)
    state.icon = typeof result.brand === 'string' && result.brand.length < 40000 &&
      /^iVBORw0KGgo[A-Za-z0-9+/]*={0,2}$/.test(result.brand) ? result.brand : ''
    state.items = items
    state.page = result.page
    state.pages = result.pages
    state.total = result.total
    if (!items.some(item => item.id === state.selected)) {
      state.selected = items.some(item => item.id === result.active) ? result.active : ''
      // A filter or page change can select the live wallpaper automatically.
      // Do not let the previous card's draft become a live edit.
      if (state.selected) loadSettings = true
    }
  }
  state.engine = result.engine === true
  readPlayback(state, result, loadSettings)
  state.enabled = result.enabled === true
  state.paused = result.paused === true
  state.still = result.still === true
  const appearance = appearanceFor(state.target, result)
  if (!appearance?.zones || appearance.mode !== state.appearance?.mode || result.active !== state.active) {
    state.appearanceField = ''
  }
  state.appearance = appearance
  state.ink = inkStatus(appearance, result)
  state.overlayHidden = result.overlayHidden === true
  state.active = validId(result.active) ? result.active : ''
  // Consent belongs to the host. Absence or revocation removes all live base controls.
  const wasAllowed = state.baseAllowed, wasRegional = state.baseRegions
  state.baseAllowed = state.target === 'claude' && result.baseAllowed === true
  state.baseRegions = state.baseAllowed && result.baseRegions === true
  state.savedBase = baseSettings(state.baseAllowed ? result : {})
  // Only the host knows whether the other regions have nonzero area.
  state.baseHidden = state.savedBase.baseMode && (state.baseRegions
    ? result.baseHidden === true : state.savedBase.panelOpacity === 100)
  if (!state.baseAllowed || !wasAllowed || wasRegional !== state.baseRegions ||
      completeRegions(state.base) !== completeRegions(state.savedBase) ||
      loadSettings || action === 'base' || action === 'clear' ||
      (state.enabled && state.selected === state.active)) {
    state.base = state.savedBase
    state.panelDraft = null
  }
  if (!state.base.baseMode || !completeRegions(state.base)) state.baseArea = 'panelOpacity'
  state.savedBoost = result.lightBoost === true
  if (loadSettings || !state.ready || action === 'clear' ||
      (state.enabled && state.selected === state.active)) state.lightBoost = state.savedBoost
  state.savedOpacity = Number.isInteger(result.strength) && validOpacity(result.strength)
    ? result.strength : defaultOpacity(state.target)
  if (loadSettings || !state.ready || action === 'opacity') {
    state.strength = state.savedOpacity
    state.draft = null
  }
  state.savedFit = has(FITS, result.fit) ? result.fit : 'cover'
  state.savedFocusOnly = result.focusOnly === true
  if (loadSettings || !state.ready) {
    state.fit = state.savedFit
    state.focusOnly = state.savedFocusOnly
  }
  state.ready = true
}

// The executable path and argv are fixed. Search terms and revision IDs go via stdin.
async function send($, request) {
  const response = await $.process.run([$.plugin.root + '/bin/LumaPane.exe', '--native', 'claude'], {
    stdin: JSON.stringify(request), timeoutMs: 15000
  })
  if (response.isStdoutTruncated) throw new Error()
  const result = JSON.parse(response.stdout.trim())
  if (result.ok !== false && (response.exitCode !== 0 || result.ok !== true)) throw new Error()
  return result
}

let state = initial('claude')
let aliasRegistered = false
let desktopImages = null
// The session has a single shared theme, with no owner lookup or restore stack.
// Keep this separate from the target's form so reopening the pane cannot lose it.
const glow = { art: null, owner: 'unknown', revision: 0, levels: { user: '45', reply: '45', glass: '42' } }
const redraw = $ => $.ui.invalidate('ui.render')
const report = ($, text, error = false) => {
  state.notice = text
  state.error = error
  redraw($)
}

function forgetGlow(owner) {
  glow.revision++
  glow.owner = owner
  glow.art = null
  state.preview = null
}

function paletteArt(rgb) {
  // Only fixed-size RGB swatches can enter the drawing. Reduce the 20 x 12
  // sample to 15 broad color anchors, with no picture, URL or external markup.
  if (!Array.isArray(rgb) || rgb.length !== 240 ||
      !rgb.every(c => typeof c === 'string' && /^#[0-9a-fA-F]{6}$/.test(c))) return null
  const colors = []
  for (let y = 0; y < 12; y += 4) {
    for (let x = 0; x < 20; x += 4) {
      const sum = [0, 0, 0]
      for (let j = 0; j < 4; j++) {
        for (let i = 0; i < 4; i++) {
          const c = rgb[(y + j) * 20 + x + i]
          for (let k = 0; k < 3; k++) sum[k] += parseInt(c.slice(1 + k * 2, 3 + k * 2), 16)
        }
      }
      colors.push('#' + sum.map(v => Math.round(v / 16).toString(16).padStart(2, '0')).join(''))
    }
  }
  const gradients = colors.map((c, i) => '<radialGradient id="g' + i + '"><stop offset="0" stop-color="' + c +
    '"/><stop offset="1" stop-color="' + c + '" stop-opacity="0"/></radialGradient>').join('')
  const spots = colors.map((_, i) => '<circle cx="' + (i % 5 * 200 + 100) +
    '" cy="' + (Math.floor(i / 5) * 200 + 100) + '" r="348" fill="url(#g' + i + ')"/>').join('')
  return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1000 600" preserveAspectRatio="xMidYMid slice">' +
    '<defs>' + gradients + '</defs><rect width="1000" height="600" fill="' + colors[7] + '"/>' + spots + '</svg>'
}

async function editGlow($, surface, action, selected, area, value) {
  if (state.busy || surface !== 'desktop' || state.target !== 'claude' || glow.owner === 'other') return
  const ticket = glow.revision
  state.busy = 'glow'
  state.error = false
  state.notice = ''
  try {
    if (action === 'stop') {
      // Require a matching rendered scene, not just a successful set request.
      if (glow.owner !== 'ours' || !glow.art) return
      await $.theme.clear()
      if (ticket === glow.revision) {
        forgetGlow('none')
        state.notice = '已停用本会话的原生柔光。'
      }
      return
    }
    if (state.enabled || !state.ready) return
    if (action === 'sample') {
      if (glow.art || !selected || !validId(selected.id) || state.selected !== selected.id) return
      const result = await send($, { action: 'palette', target: 'claude', id: selected.id })
      if (ticket !== glow.revision) return
      const source = result.ok && paletteArt(result.colors)
      if (!source) {
        state.error = true
        state.notice = safeText(result.message, '无法从这张封面取色，请选择其他项目。')
        return
      }
      state.preview = { id: selected.id, source }
      return
    }
    const art = action === 'confirm' ? state.preview : glow.art
    if (!art) return
    if (action === 'confirm' ? state.selected !== art.id || glow.art : glow.owner !== 'ours') return
    // Each theme.set replaces the whole look. Preserve the other two levels
    // and commit the new selection only after the host accepts this update.
    const levels = { ...glow.levels }
    if (action === 'adjust') {
      if (!has(GLOW_AREAS, area) || !has(glowValues(area), value) || levels[area] === value) return
      levels[area] = value
    } else if (action !== 'confirm') return
    // A separate window may have enabled rendering since the preview was made.
    const status = await send($, { action: 'status', target: 'claude' })
    if (ticket !== glow.revision) return
    if (!status.ok || status.enabled !== false) {
      state.preview = null
      state.error = true
      state.notice = '请先确认 Claude 的窗口背景已清除，再刷新壁纸库。'
      if (status.ok) update(state, status, 'status', true)
      return
    }
    const previous = glow.art
    glow.art = art
    if (!previous) glow.owner = 'waiting'
    try {
      const result = await $.theme.set({
        backdrop: { scene: GLOW, glass: { blur: 14, opacity: Number(levels.glass) / 100 } },
        style: {
          UserMessage: { backgroundColor: 'rgba(161,143,130,' + Number(levels.user) / 100 + ')', radius: 12, padding: 8 },
          AssistantMessage: { backgroundColor: 'rgba(140,149,160,' + Number(levels.reply) / 100 + ')', radius: 10, padding: 6 }
        }
      })
      if (ticket !== glow.revision) return
      state.preview = null
      glow.levels = levels
      if (!result.isDrawn) state.notice = '当前客户端暂未显示背景。请检查 Code 版本和本机会话。'
    } catch {
      if (ticket === glow.revision && !previous) forgetGlow('unknown')
      throw new Error()
    }
  } catch {
    state.error = true
    state.notice = '原生柔光操作未完成。请检查本机 Code 版本及 LumaPane 插件。'
  } finally {
    state.busy = false
    redraw($)
  }
}

function library(surface) {
  const request = {
    action: 'library', target: state.target, query: state.query,
    page: state.page, count: 6, kind: state.kind
  }
  // The view receiving the response is independent of the window being decorated.
  if (surface === 'terminal' || desktopImages === false) request.thumbnails = false
  return request
}

async function run($, surface, request, loadSettings = false) {
  if (state.busy) return
  if (request.action === 'apply' && request.target === 'claude' && glow.art) {
    return report($, '请先在 Claude 桌面停用本会话的原生柔光。', true)
  }
  const playback = playbackAction(request.action)
  if (!playback) state.preview = null
  if (request.action === 'audio') state.volumeDraft = null
  state.busy = request.action
  state.notice = ''
  state.error = false
  // Keep focus and the current cards in place during display adjustments.
  if (!adjusting(request.action)) redraw($)
  let saved = false
  try {
    const result = await send($, request)
    if (!result.ok) {
      if (playback && result.playbackSupported === false) readPlayback(state, result, true)
      if (request.action === 'appearance') state.appearance = null
      state.notice = safeText(result.message, '操作未完成，请重试。')
      state.error = true
      return
    }
    if (playback) {
      // A mixer confirmation can arrive after a grant, mode or project changed.
      // Preserve the existing drafts only while the editor still belongs here.
      if (state.appearance) {
        const next = appearanceFor(state.target, result)
        if (!next || result.active !== state.active || next.mode !== state.appearance.mode ||
            next.zones !== state.appearance.zones) {
          state.appearance = null
          if (typeof result.enabled === 'boolean' && typeof result.baseAllowed === 'boolean') {
            update(state, result, request.action, false)
          }
        } else {
          state.appearance = next
          state.ink = inkStatus(next, result)
        }
      }
      readPlayback(state, result, request.action === 'audio')
      if (!state.playback) {
        state.notice = '未收到有效的播放设置，请刷新面板。'
        state.error = true
        return
      }
    } else update(state, result, request.action, loadSettings)
    if (request.action === 'appearance' && (state.active !== request.id ||
        state.appearance?.mode !== request.appearanceMode)) {
      state.notice = '壁纸或显示模式已变化，请刷新面板。'
      state.error = true
      return
    }
    state.notice = request.action === 'resume' && !state.paused
      ? '已解除全部暂停。' : safeText(result.message, '')
    // A click during an opacity request waits for the authoritative active ID.
    // Discard it if the project was cleared or changed while waiting.
    if (request.action === 'opacity' && state.queuedBoost !== null &&
        state.queuedBoost !== state.savedBoost && state.enabled && state.target === request.target &&
        state.selected === request.id && state.active === request.id) {
      state.busy = 'lighting'
      const light = await send($, {
        action: 'lighting', target: request.target, id: request.id, lightBoost: state.queuedBoost
      })
      if (light.ok) update(state, light, 'lighting', false)
      state.error = !light.ok
      state.notice = safeText(light.message, light.ok ? '' : '未能切换浅色增强，请刷新后重试。')
    }
    if (request.action === 'favorite') {
      // A favorite can move to a different page or disappear from the filter.
      saved = true
      const page = await send($, library(surface))
      if (!page.ok) throw new Error()
      update(state, page, 'library', false)
    }
  } catch {
    if (request.action === 'appearance') state.appearance = null
    state.error = true
    state.notice = saved ? '收藏已更改，请刷新壁纸库。' : '无法连接 LumaPane，请刷新或重新安装插件。'
  } finally {
    state.queuedBoost = null
    state.busy = false
    redraw($)
  }
}

async function browse($, surface, changes, loadSettings = false) {
  if (state.busy) return
  Object.assign(state, changes)
  state.items = []
  state.total = 0
  state.pages = 1
  await run($, surface, library(surface), loadSettings)
}

async function openPane($) {
  try {
    const surfaces = await $.session.surfaces()
    const surface = surfaces.find(s => s === 'terminal' || s === 'desktop')
    if (!surface) return { text: '请在本机 Claude Code 终端或桌面端 Code 标签页中使用 /lumapane。' }
    if (!state.busy) state = initial(surface === 'terminal' ? 'terminal' : 'claude')
    const opened = await $.ui.open({
      id: PANE, title: 'LumaPane', focus: true, closeOnEscape: true, rows: 24, columns: 64
    })
    if (!opened.isPlaced) {
      return { text: 'LumaPane 面板暂未显示。请加宽窗口，打开 LumaPane 标签并点“刷新”，或重新输入 /lumapane。' }
    }
    await run($, surface, library(surface), true)
    return {}
  } catch {
    return { text: 'LumaPane 面板未能打开。请在本机 Code 会话运行 /reload-plugins，再输入 /lumapane，或新建本地会话重试。' }
  }
}

export function register(on) {
  // Observe later changes, but never block or rewrite a different mod's theme.
  on('theme.set', ($, e, next) => {
    if (next.origin.plugin !== $.plugin.name) { forgetGlow('other'); redraw($) }
    return next(e)
  })
  on('theme.clear', ($, e, next) => {
    if (next.origin.plugin !== $.plugin.name) { forgetGlow('none'); redraw($) }
    return next(e)
  })
  on('ui.render', { component: 'Backdrop' }, ($, e, next) => {
    if (e.surface !== 'desktop') return next(e)
    if (e.props.plugin !== $.plugin.name || e.props.scene !== GLOW) {
      if (glow.owner !== 'other') { forgetGlow('other'); redraw($) }
      return next(e)
    }
    if (!glow.art) return next(e)
    if (glow.owner === 'waiting') { glow.owner = 'ours'; redraw($) }
    const { Svg } = $.ui.resolve(e)
    return Svg({ source: glow.art.source, alt: GLOW_LABEL })
  })
  on('session.start', async ($, e, next) => {
    await $.command.register({
      name: PANE, description: '选择并应用 Wallpaper Engine 动态壁纸', immediate: true
    })
    // An optional alias must not shadow a command that already belongs to another mod.
    try {
      await $.command.register({ name: ALIAS, description: '打开 LumaPane 壁纸面板', immediate: true })
      aliasRegistered = true
    } catch {
      aliasRegistered = false
    }
    return next(e)
  })

  on('command.run', { command: PANE }, $ => openPane($))
  on('command.run', { command: ALIAS }, ($, e, next) => aliasRegistered ? openPane($) : next(e))

  on('ui.render', { component: 'AbovePrompt' }, async ($, e, next) => {
    const existing = await next(e)
    if (e.surface !== 'desktop' && e.surface !== 'terminal') return existing
    const { Box, Button } = $.ui.resolve(e)
    const label = state.paused ? 'LumaPane · 已暂停' : state.enabled ? 'LumaPane · 已开启' : 'LumaPane 壁纸'
    const quick = Button({
      key: 'lumapane-open', label, plain: true, dimColor: !state.enabled,
      onPress: () => openPane($)
    })
    return existing
      ? Box({ flexDirection: 'row', columnGap: 2, flexWrap: 'wrap', children: [existing, quick] })
      : quick
  })

  on('ui.render', { component: 'Pane' }, ($, e, next) => {
    if (e.requestId !== PANE) return next(e)
    const { Box, Text, Image, Button, Input, Select } = $.ui.resolve(e)
    const title = text => Text({ children: [text], size: 'heading', weight: 'semibold' })
    const muted = text => Text({ children: [text], size: 'footnote', dimColor: true })
    const accent = text => Text({ children: [text], color: 'claude', weight: 'semibold' })
    const row = children => Box({ flexDirection: 'row', flexWrap: 'wrap', columnGap: 2, children })
    const column = children => Box({ flexDirection: 'column', children })
    const button = (key, label, action, props = {}) => Button({
      key, label, ...props, onPress: () => { if (!state.busy) return action() }
    })
    const select = (key, label, choices, onSelect) => Select({
      key, label, options: options(choices), value: state[key],
      onSelect: value => {
        if (!state.busy && has(choices, value) && value !== state[key]) return onSelect(value)
      }
    })
    if (e.surface !== 'desktop' && e.surface !== 'terminal') return muted('请在本机使用 LumaPane。')
    const surface = e.surface
    const desktop = surface === 'desktop'
    const desktopClient = desktop && state.target === 'claude'
    const canBase = desktopClient && state.baseAllowed
    // A terminal can select a wallpaper for Claude Desktop, but its controls
    // must reflect the actual mode without modifying the desktop's underlay.
    const readOnlyBase = !desktop && state.baseAllowed && state.savedBase.baseMode
    const inBase = readOnlyBase || (canBase && state.base.baseMode)
    const width = e.props.bodyColumns || 54
    const tight = width < 39
    const close = Button({
      key: 'close', label: '关闭', role: 'dismiss', plain: true, dimColor: true,
      onPress: () => $.ui.close({ id: PANE })
    })
    const hidden = state.savedBase.baseMode ? state.baseHidden :
      state.appearance?.zones ? state.overlayHidden : state.savedOpacity === 0
    const selection = !state.enabled ? '未选择' : hidden ? '已隐藏' : state.still ? '已选静态封面' : '已选择'
    const name = state.paused ? '全部已暂停' : selection
    if (e.props.placement === 'widget') return row([accent('LumaPane'), muted(TARGETS[state.target] + ' · ' + name)])
    // In Desktop's older embedded Code engines, Image resolves to a placeholder
    // Box. Detect that capability from a real icon or cover, independent of the
    // installed standalone CLI, and skip thumbnail transfers on subsequent pages.
    const picture = (png, columns, rows, alt) => {
      if (!desktop || !png || desktopImages === false) return null
      try {
        const image = Image({ columns, rows, alt, source: { png } })
        if (image.type === 'Image') {
          desktopImages = true
          return image
        }
        if (image.type === 'Box' && desktopImages === null) desktopImages = false
      } catch {
        // An individual cover must never prevent the rest of the list from opening.
      }
      return null
    }
    const icon = picture(state.icon, 4, 2, 'Claude')
    const brand = Text({ size: 'title', weight: 'semibold', color: 'claude', children: ['LumaPane'] })
    const nameplate = [brand, muted('Wallpaper Engine  ·  本机壁纸库')]
    const heading = desktop ? icon ? Box({
      flexDirection: 'row', alignItems: 'center', columnGap: 1,
      children: [icon, column(nameplate)]
    }) : column(nameplate) : brand
    const head = Box({
      flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap',
      children: [heading, row([muted(state.ready ? name : '壁纸库'), close])]
    })
    if (state.busy && !adjusting(state.busy)) return column([head, muted('正在连接本机壁纸库…')])

    const controls = row([
      select('target', '窗口', TARGETS, target => {
        state = initial(target)
        return run($, surface, library(surface), true)
      }),
      select('kind', '分类', KINDS, kind => browse($, surface, { kind, page: 0 })),
      button('refresh', '刷新', () => browse($, surface, {}, true), { plain: true })
    ])
    const search = Input({
      key: 'search', label: '搜索', placeholder: '壁纸名称或关键词', value: state.query, submitLabel: '查找',
      onSubmit: text => {
        if (state.busy) return
        if (text.length > 160 || /[\u0000-\u001f\u007f-\u009f]/.test(text)) {
          return report($, '请输入不超过 160 个字符的单行关键词。', true)
        }
        return browse($, surface, { query: text.trim(), page: 0 })
      }
    })
    const content = [head, column([controls, search])]
    if (state.notice) content.push(Text({ color: state.error ? 'warning' : 'success', children: [state.notice] }))
    if (state.ready && !state.engine) content.push(muted('Wallpaper Engine 未运行，请先启动。'))
    if (state.paused) content.push(muted('暂停期间只保存选择。准备好后，点“恢复全部”。'))
    if (state.playback) {
      const playback = state.playback
      const current = () => !state.busy && playback === state.playback
      const audio = patch => {
        if (current()) return run($, surface, { action: 'audio', target: state.target, ...patch })
      }
      const setVolume = (text, step) => {
        if (!current()) return
        if (!validPanel(text)) return report($, '音量需为 0 至 100 的整数。', true)
        // Zero and nonzero volume have host-defined mute semantics. Never issue
        // a separate mute command or predict a level before the host replies.
        return audio({ volume: Math.min(100, Math.max(0, Number(text) + step)) })
      }
      const volume = Input({
        key: 'volume', label: '音量 (%)', value: state.volumeDraft ?? String(playback.volume), submitLabel: '设置',
        onInput: text => { if (current()) state.volumeDraft = text.slice(0, 4) },
        onSubmit: text => setVolume(text, 0)
      })
      const step = amount => setVolume(state.volumeDraft ?? String(playback.volume), amount)
      const buttons = [
        button('volume-less', '−5', () => step(-5), { plain: true }),
        button('volume-more', '+5', () => step(5), { plain: true }),
        button('mute', playback.muted ? '解除静音' : '静音', () => audio({ muted: !playback.muted }))
      ]
      const resolution = Select({
        key: 'resolution', label: playback.autoBalance ? '画质上限' : '渲染分辨率',
        options: options(RESOLUTIONS), value: String(playback.resolution),
        onSelect: value => {
          if (current() && has(RESOLUTIONS, value) && Number(value) !== playback.resolution) {
            return run($, surface, { action: 'quality', target: state.target, resolution: Number(value) })
          }
        }
      })
      content.push(column([
        tight ? column([volume, row(buttons)]) : row([volume, ...buttons]),
        row(playback.status ? [resolution, muted(playback.status)] : [resolution]),
        ...(playback.autoBalance && playback.qualityStatus ? [muted('上次刷新 · ' + playback.qualityStatus)] : []),
        muted('声音影响整个 Wallpaper Engine（含桌面）。分辨率用于所有 LumaPane 壁纸。')
      ]))
    }
    if (desktopClient && state.ready && !canBase) {
      content.push(row([
        muted('壁纸打底需先在 LumaPane 桌面版允许，授权后点“刷新”。'),
        button('open', '打开桌面版', () => run($, surface, { action: 'open', target: 'claude' }))
      ]))
    }

    if (state.items.length) {
      const cards = []
      const count = width >= 64 ? 3 : tight ? 1 : 2
      const columns = Math.max(10, Math.min(34, Math.floor((width - 2) / count) - 3))
      const photos = state.items.map(item => picture(item.png, columns, Math.round(columns * 0.29), item.title))
      const grid = desktop && photos.some(Boolean)
      if (desktop && desktopImages === false) {
        content.push(muted('文字列表 · 点标题选择壁纸。封面预览需要桌面内置的 Claude Code 2.1.337 或更新版本。'))
      }
      state.items.forEach((item, index) => {
        const picked = state.selected === item.id
        const current = state.enabled && state.active === item.id
        const mark = (picked ? '● ' : '') + (item.favorite ? '★ ' : '')
        const label = mark + shorten(item.title, Math.max(6, Math.floor((grid ? columns : width - 16) / 2)))
        const meta = [item.category, current ? '已选择' : '', item.desktop ? '桌面' : '', item.canPlay ? '' : '不可用'].filter(Boolean).join(' · ')
        const pick = () => {
          if (state.selected !== item.id || current) state.base = state.savedBase
          if (!state.base.baseMode || !completeRegions(state.base)) state.baseArea = 'panelOpacity'
          state.selected = item.id
          state.appearanceField = ''
          state.preview = null
          state.draft = null
          state.panelDraft = null
          if (current) {
            state.strength = state.savedOpacity
            state.lightBoost = state.savedBoost
            state.fit = state.savedFit
            state.focusOnly = state.savedFocusOnly
          }
          report($, '')
        }
        const key = 'pick-' + (index + 1)
        if (!desktop) {
          cards.push(button(key, label + (tight ? '' : '  ·  ' + meta), pick,
            { plain: true, hotkey: String(index + 1), dimColor: !item.canPlay }))
        } else if (!grid) {
          cards.push(button(key, label + (tight ? '' : '  ·  ' + meta), pick, { dimColor: !item.canPlay }))
        } else {
          const photo = photos[index] || Box({
            height: Math.round(columns * 0.29), alignItems: 'center', justifyContent: 'center', children: [muted('暂无封面')]
          })
          const card = Box({
            width: columns, flexDirection: 'column',
            children: [photo, picked ? accent(label) : Text({ children: [label], weight: 'medium' }), muted(meta)]
          })
          try {
            cards.push(button(key, item.title, pick, { plain: true, children: [card] }))
          } catch {
            // Some engines draw images, but only accept text inside a Button.
            cards.push(Box({ width: columns, flexDirection: 'column', children: [photo, button(key, label, pick), muted(meta)] }))
          }
        }
      })
      content.push(grid ? Box({ flexDirection: 'row', flexWrap: 'wrap', columnGap: 2, rowGap: 1, children: cards }) : column(cards))
    } else if (!state.error) {
      content.push(muted(state.query || state.kind !== 'all' ? '没有匹配的壁纸。' : '尚未找到本机壁纸，请检查 Wallpaper Engine 壁纸库。'))
    }
    const nav = []
    if (state.page > 0) nav.push(button('prev', '上一页', () => browse($, surface, { page: state.page - 1 }), { plain: true }))
    if (state.items.length) nav.push(muted((state.page + 1) + ' / ' + state.pages + '  ·  ' + state.total + ' 张'))
    if (state.page + 1 < state.pages) nav.push(button('next', '下一页', () => browse($, surface, { page: state.page + 1 }), { plain: true }))
    if (state.query || state.kind !== 'all') nav.push(button('reset', '清空筛选', () => browse($, surface, { query: '', kind: 'all', page: 0 }), { plain: true }))
    if (nav.length) content.push(row(nav))

    const selected = state.items.find(item => item.id === state.selected)
    if (desktopClient && (glow.art || selected)) {
      const glowButton = (key, label, action) => Button({
        key, label, onPress: press => editGlow($, press.surface, action, selected)
      })
      const section = [accent(GLOW_LABEL)]
      if (glow.owner === 'other') {
        section.push(muted('已有其他主题，请先在原插件中停用。'))
      } else if (glow.art) {
        if (glow.owner === 'ours') {
          const controls = Object.keys(GLOW_AREAS).map(area => Select({
            key: 'glow-' + area, label: GLOW_AREAS[area], options: options(glowValues(area)), value: glow.levels[area],
            onSelect: (value, event) => editGlow($, event.surface, 'adjust', selected, area, value)
          }))
          section.push(row([muted('分区不透明度'), glowButton('glow-stop', '停用柔光', 'stop')]))
          section.push(width < 52 ? column(controls) : row(controls))
          section.push(muted('仅本会话使用封面配色。要应用动态壁纸，请先停用柔光。'))
        } else {
          section.push(muted('等待 Code 显示背景。未确认主题归属时不会清除主题，结束会话即可停用。'))
        }
      } else if (state.enabled) {
        section.push(muted('请先清除 Claude 窗口背景，再启用柔光。'))
      } else if (state.preview) {
        const { Svg } = $.ui.resolve(e)
        section.push(Svg({ source: state.preview.source, alt: GLOW_LABEL, width: tight ? 148 : 208, height: tight ? 88 : 124 }))
        section.push(muted('仅为封面配色。确认将替换本会话的原主题（含样式和声音），停用后无法自动还原。'))
        section.push(row([
          glowButton('glow-confirm', '确认替换主题', 'confirm'),
          button('glow-cancel', '取消', () => { state.preview = null; report($, '') })
        ]))
      } else if (selected.hasCover) {
        section.push(row([glowButton('glow-sample', '从封面取色', 'sample'), muted('仅生成配色，不显示原图或动画。')]))
      } else {
        section.push(muted('此项目没有可用封面。'))
      }
      content.push(column(section))
    }
    if (selected && !(desktopClient && (glow.art || state.preview))) {
      content.push(row([title(shorten(selected.title, 32)), button('favorite', selected.favorite ? '取消收藏' : '收藏',
        () => run($, surface, { action: 'favorite', target: state.target, id: selected.id }), { plain: true })]))
      const active = state.enabled && selected.id === state.active
      const appearance = active && desktopClient ? state.appearance : null
      const overlayZones = appearance?.mode === 'overlay' && appearance.zones
      const adjustable = selected.canPlay || active
      const change = patch => { Object.assign(state, patch); report($, '') }
      const invalidOpacity = () => report($, '壁纸不透明度需为 0 至 85 的整数。', true)
      const regions = canBase && inBase && state.baseRegions && completeRegions(state.savedBase) && completeRegions(state.base)
      const area = regions ? state.baseArea : 'panelOpacity'
      const panelLabel = state.baseRegions ? BASE_AREAS[area] + '不透明度' : '界面底色不透明度'
      const invalidPanel = () => report($, panelLabel + '需为 0 至 100 的整数。', true)
      if (adjustable && readOnlyBase) content.push(muted('Claude 桌面已启用壁纸打底。请在桌面端切换模式或调节底色。'))
      if (adjustable && canBase) {
        const editBase = patch => {
          if (state.busy || !state.baseAllowed || state.target !== 'claude' || state.selected !== selected.id) return
          if (area !== state.baseArea || (area !== 'panelOpacity' && !completeRegions(state.savedBase))) return
          const base = { ...state.base, ...patch }
          if (base.baseMode && state.panelDraft !== null && patch.darkBase !== undefined) {
            if (!validPanel(state.panelDraft)) return invalidPanel()
            base[area] = Number(state.panelDraft)
          }
          state.draft = null
          state.panelDraft = null
          if (state.enabled && selected.id === state.active) {
            return run($, surface, { action: 'base', target: 'claude', id: selected.id, ...baseRequest(state, base) })
          }
          if (!base.baseMode) state.baseArea = 'panelOpacity'
          change({ base })
        }
        const baseControls = [
          row([button('baseMode', '壁纸打底 · ' + (inBase ? '开' : '关'), () => editBase({ baseMode: !inBase }))]),
          muted('仅在本机用显卡处理窗口底色，不保存或上传画面。系统可能显示捕获边框。')
        ]
        if (inBase) {
          if (regions) {
            const chooseArea = async selectedArea => {
              if (state.selected !== selected.id || area !== state.baseArea) return
              // Switching controls while typing must neither drop an edit nor
              // commit the old value to a different region.
              if (state.panelDraft !== null) {
                if (!validPanel(state.panelDraft)) return invalidPanel()
                if (Number(state.panelDraft) !== state.base[area]) {
                  await editBase({ [area]: Number(state.panelDraft) })
                  if (state.error) return
                }
              }
              if (state.selected === selected.id && state.base.baseMode && completeRegions(state.base)) {
                change({ baseArea: selectedArea, panelDraft: null })
              }
            }
            const levels = Object.keys(BASE_AREAS).map(key =>
              (key === area ? accent : muted)(BASE_AREAS[key] + ' ' + state.base[key] + '%'))
            baseControls.push(row(levels), select('baseArea', '调节区域', BASE_AREAS, chooseArea))
          }
          const panel = Input({
            key: area, label: panelLabel + ' (%)',
            value: state.panelDraft ?? String(state.base[area]), submitLabel: active ? '更新' : '预调',
            onInput: text => {
              if (!state.busy && state.selected === selected.id && area === state.baseArea) state.panelDraft = text.slice(0, 4)
            },
            onSubmit: text => {
              if (state.busy) return
              if (!validPanel(text)) return invalidPanel()
              return editBase({ [area]: Number(text) })
            }
          })
          const option = (value, label) => button('panel-' + value, label, () => editBase({ [area]: value }),
            { plain: true, dimColor: state.base[area] !== value })
          const choices = [option(0, state.baseRegions ? '0% ' + BASE_AREAS[area] + '透出' : '0% 纯壁纸'), option(20, '20%'),
            option(45, '45%'), option(100, state.baseRegions ? '100% ' + BASE_AREAS[area] + '原色' : '100% 原界面')]
          baseControls.push(panel, width < 48
            ? column([row(choices.slice(0, 2)), row(choices.slice(2))]) : row(choices))
          if (state.baseRegions && !appearance) {
            baseControls.push(row([
              muted(regions ? '区域边界请在桌面版调整。' : '其他区域请在 LumaPane 桌面版调节。'),
              button('open-regions', '打开桌面版', () => run($, surface, { action: 'open', target: 'claude' }))
            ]))
          }
          baseControls.push(row([
            button('darkBase', '深色客户端 · ' + (state.base.darkBase ? '开' : '关'),
              () => editBase({ darkBase: !state.base.darkBase })),
            muted('Claude 使用深色主题时打开。')
          ]))
        }
        content.push(column(baseControls))
      }
      if (adjustable && !inBase) {
        const commit = text => {
          if (state.busy) return
          if (!validOpacity(text)) return invalidOpacity()
          const strength = Number(text)
          state.draft = null
          // An opacity edit never replaces a project, grants Web consent or resumes playback.
          if (state.enabled && state.selected === selected.id && state.active === selected.id) {
            return run($, surface, { action: 'opacity', target: state.target, id: selected.id, strength })
          }
          change({ strength })
        }
        const adjust = amount => {
          const value = validOpacity(state.draft) ? Number(state.draft) : state.strength
          return commit(Math.min(85, Math.max(0, value + amount)))
        }
        const strength = Input({
          key: 'strength', label: overlayZones ? '主区壁纸不透明度 (%)' : '壁纸不透明度 (%)',
          value: state.draft ?? String(state.strength),
          submitLabel: active ? '更新' : '预调',
          onInput: text => { if (!state.busy) state.draft = text.slice(0, 3) },
          onSubmit: commit
        })
        const preset = (label, value) => button('opacity-' + value, label + ' ' + value + '%',
          () => commit(value), { plain: true, dimColor: state.strength !== value })
        const presets = [preset('轻柔', 10), preset('标准', 18), preset('醒目', 36), preset('浓郁', 52)]
        content.push(column([
          row([strength, button('less', '− 2', () => adjust(-2)), button('more', '+ 2', () => adjust(2))]),
          width < 48 ? column([row(presets.slice(0, 2)), row(presets.slice(2))]) : row(presets)
        ]))
        if (state.strength === 0 && (!active || !state.appearance?.zones || state.overlayHidden)) {
          content.push(muted(active ? '壁纸已隐藏，渲染资源已释放。' : '设为 0% 后将隐藏壁纸并释放渲染资源。'))
        }
        if (state.strength > 40) content.push(muted('不透明度超过 40%，窗口中的小字可能变淡。'))
        const toggleLighting = () => {
          if (state.selected !== selected.id) return
          const live = state.enabled && state.active === selected.id
          const lightBoost = !(state.queuedBoost ?? state.lightBoost)
          if (state.busy === 'opacity' && live) {
            state.queuedBoost = lightBoost
            return redraw($)
          }
          if (state.busy) return
          if (live) return run($, surface, { action: 'lighting', target: state.target, id: selected.id, lightBoost })
          change({ lightBoost })
        }
        const lighting = state.queuedBoost !== null ? '等待更新' : state.lightBoost ? '开' : '关'
        content.push(column([
          row([Button({ key: 'lighting', label: '浅色增强 · ' + lighting, onPress: toggleLighting })]),
          muted('适合白色界面，帮助保持深色文字清晰。可能增加 GPU 占用，不支持时回到普通叠加。')
        ]))
      }
      if (appearance) {
        const { mode, zones } = appearance
        const current = () => !state.busy && state.appearance === appearance && state.target === 'claude' &&
          state.enabled && state.selected === selected.id && state.active === selected.id &&
          (mode !== 'base' || (state.baseAllowed && state.savedBase.baseMode))
        const edit = (field, value) => {
          // Reapply a saved color after a failed frame or a new desktop grant.
          const retry = field === 'textColor' && value && mode === 'overlay' && state.ink !== 'legacy'
          const clearAuto = field === 'textColor' && value === '' && appearance.protectText === true
          if (!current() || (appearance[field] === value && !retry && !clearAuto)) return
          return run($, surface, {
            action: 'appearance', target: 'claude', id: selected.id, appearanceMode: mode, field, value
          })
        }
        const section = [
          row([button('zones', '分区调节 · ' + (zones ? '开' : '关'), () => edit('zones', !zones)),
            muted(mode === 'base' ? '界面底色不透明度' : '壁纸不透明度')])
        ]
        if (zones) {
          // The original base picker already handles the sidebar, header and input.
          const areas = overlayZones ? { ...OVERLAY_AREAS, ...EXTRA_AREAS } : EXTRA_AREAS
          const fields = {}
          for (const key of Object.keys(areas)) fields[key] = areas[key] + '不透明度'
          for (const key of Object.keys(BOUNDS)) fields[key] = BOUNDS[key][0]
          const cursor = state.appearanceField
          const field = has(fields, cursor) ? cursor : Object.keys(areas)[0]
          const [, min, max] = BOUNDS[field] || ['', 0, overlayZones ? 85 : 100]
          const picker = Select({
            key: 'appearanceField', label: '分区参数', options: options(fields), value: field,
            onSelect: value => {
              if (current() && has(fields, value) && value !== field) change({ appearanceField: value })
            }
          })
          const amount = Input({
            key: 'appearance-' + field, label: min + '–' + max + '%',
            value: String(appearance[field]), submitLabel: '更新',
            onSubmit: text => {
              if (!current() || state.appearanceField !== cursor) return
              if (!validPanel(text) || Number(text) < min || Number(text) > max) {
                return report($, fields[field] + '需为 ' + min + ' 至 ' + max + ' 的整数。', true)
              }
              return edit(field, Number(text))
            }
          })
          section.push(row(Object.keys(areas).map(key => (key === field ? accent : muted)(
            areas[key] + ' ' + appearance[key] + '%'))))
          section.push(width < 54 ? column([picker, amount]) : row([picker, amount]))
          if (field === 'inputWidth') section.push(muted('输入框在两栏之间居中，两侧沿用主区。'))
          else if (field === 'tools' || field === 'toolsPercent' || field === 'sidePercent') {
            section.push(muted('右栏宽度为 0 时关闭。左右两栏总宽不超过 90%。'))
          } else section.push(muted('边界按窗口比例估算。高度或栏宽为 0 时关闭该区。'))
        }
        if (typeof appearance.protectText === 'boolean' &&
            ['leftFade', 'bottomFade'].every(k => Number.isInteger(appearance[k]) && validPanel(appearance[k]))) {
          const gradient = (field, label) => Input({
            key: 'reading-' + field, label, value: String(appearance[field]), submitLabel: '更新',
            onSubmit: text => {
              if (!current()) return
              if (!validPanel(text)) return report($, '渐变强度需为 0 至 100 的整数。', true)
              return edit(field, Number(text))
            }
          })
          section.push(row([
            button('readingPreset', '套用阅读布局', () => edit('readingPreset', true)),
            button('protectText', '自动对比度 · ' + (appearance.protectText ? '开' : '关'),
              () => edit('protectText', !appearance.protectText))
          ]))
          section.push(muted('阅读布局将重设六区边界和渐变，保留主区不透明度与字色。'))
          section.push(gradient('leftFade', '向左加深 %'), gradient('bottomFade', '向下加深 %'))
        }
        const automatic = appearance.protectText === true && !appearance.textColor
        const color = appearance.textColor.toUpperCase()
        const choices = has(TEXT_COLORS, color) ? TEXT_COLORS : {
          current: color ? '自定义' : automatic ? '跟随主题' : '默认', ...TEXT_COLORS
        }
        const presets = Select({
          key: 'textPreset', label: '文字预设', options: options(choices),
          value: has(TEXT_COLORS, color) ? color : 'current',
          onSelect: value => { if (has(TEXT_COLORS, value)) return edit('textColor', value) }
        })
        const hex = Input({
          key: 'textColor', label: '文字色 #RRGGBB', value: color, placeholder: '#202124', submitLabel: '应用',
          onSubmit: text => {
            if (!current()) return
            if (!validColor(text)) return report($, '请输入 #RRGGBB 格式的颜色，例如 #2354A4。', true)
            return edit('textColor', text.toUpperCase())
          }
        })
        const ink = mode === 'overlay' && state.ink !== 'legacy'
        section.push(accent(ink ? '普通模式文字着色' : 'Claude 客户端文字颜色'),
          row([presets, button('resetTextColor', '恢复默认', () => edit('textColor', ''), { plain: true })]),
          hex, muted(mode === 'overlay' ? (automatic && state.ink === 'active' ?
            '自动增强已生效，跟随界面深浅。' : TEXT_FEEDBACK[state.ink]) :
            state.baseHidden ? '壁纸打底已隐藏，文字暂不着色。' : '仅调整接近灰色的文字，部分同色图标也可能变色。'))
        if (ink) section.push(muted('本机 GPU 逐窗处理，仅给近灰色笔画着色，部分图标也可能变色。'))
        content.push(column(section))
      }
      if (adjustable && !active) content.push(muted('当前为预调值，确认应用后生效。'))
      if (selected.canPlay) {
        const apply = () => {
          if (state.selected !== selected.id || (canBase && area !== state.baseArea)) return
          // Desktop users can click Apply while the active field still has focus.
          if (canBase && inBase && state.panelDraft !== null) {
            if (!validPanel(state.panelDraft)) return invalidPanel()
            state.base = { ...state.base, [area]: Number(state.panelDraft) }
            state.panelDraft = null
          } else if (!inBase && state.draft !== null) {
            if (!validOpacity(state.draft)) return invalidOpacity()
            state.strength = Number(state.draft)
            state.draft = null
          }
          return run($, surface, {
            action: 'apply', target: state.target, id: selected.id,
            fit: state.fit, still: false, focusOnly: state.focusOnly,
            ...(readOnlyBase ? {} : { strength: state.strength, lightBoost: state.lightBoost }),
            ...(canBase ? baseRequest(state, state.base) : {})
          })
        }
        content.push(column([
          row([select('fit', '布局', FITS, fit => change({ fit })),
            button('focus', state.focusOnly ? '仅聚焦时显示' : '始终显示', () => change({ focusOnly: !state.focusOnly }), { plain: true })]),
          row([button('apply', state.paused ? '保存选择' : '应用动态壁纸', apply, { variant: 'primary' })])
        ]))
        if (selected.web) content.push(muted('网页壁纸可能执行脚本。请核对本机提示，确认后刷新状态。'))
        if (state.target === 'terminal') content.push(muted('首次绑定请按提示在 10 秒内切到目标终端。已绑定时沿用原窗口。'))
      } else {
        content.push(muted(selected.reason))
      }
    } else if (!selected && state.items.length) {
      content.push(muted(desktop ? '选择壁纸后调整不透明度和布局。' : '按数字键选择壁纸，再调整不透明度和布局。'))
    }

    if (state.ready) {
      const action = state.paused ? 'resume' : 'pause'
      const footer = [button(action, state.paused ? '恢复全部' : '暂停全部', () => run($, surface, { action, target: state.target }), { plain: true })]
      if (state.enabled) footer.push(button('clear', '清除当前窗口背景', () => run($, surface, { action: 'clear', target: state.target }), { plain: true }))
      content.push(row(footer))
    }
    return Box({ flexDirection: 'column', paddingX: tight ? 0 : 1, rowGap: desktop ? 1 : 0, children: content })
  })
}
