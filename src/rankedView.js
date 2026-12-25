'use strict'
// Draft state never shares ARAM slots, equipment, or player records.
const RankPage = (() => {
  const roles = Ranked.roleNames, styles = Ranked.styleNames
  const groups = { allies: '我方', enemies: '对方', bans: '禁用', stars: '常玩' }
  const limits = { allies: 4, enemies: 5, bans: 10 }
  const fields = Object.keys(limits)
  const storage = 'hexparty.ranked.v1'
  const native = !!window.chrome?.webview
  const empty = () => ({ allies: [], enemies: [], bans: [] })
  let prefs = Ranked.preferences()
  let manual = empty(), sample = null, live = null
  let overrides = empty(), ignored = empty(), lane = '', group = 'allies', query = ''
  let publish, sync, demoState
  if (!native) {
    try { prefs = Ranked.preferences(JSON.parse(localStorage.getItem(storage))) } catch { /* Private browsing. */ }
  }
  const profile = () => sample?.prefs ?? prefs
  const valid = (list, n) => Ranked.preferences({ stars: list }).stars.slice(0, n)
  function save(update) {
    if (sample) {
      sample.prefs = Ranked.preferences({ ...sample.prefs, ...update })
      return
    }
    prefs = Ranked.preferences({ ...prefs, ...update })
    if (demoState) return
    try {
      if (native) publish(prefs)
      else if (!prefs.role && !prefs.stars.length && prefs.style === 'auto') localStorage.removeItem(storage)
      else localStorage.setItem(storage, JSON.stringify(prefs))
    } catch { tell('无法保存偏好，本次仍然有效。') }
  }

  function snapshot() {
    if (!live) return { ...(sample?.board ?? manual), ...profile() }
    const draft = { ...live, ...prefs, role: lane || live.role || prefs.role }
    // Reconcile local corrections with new observations. A confirmed client pick always wins.
    const fixed = [draft.mine, ...fields.flatMap(k => live[k])]
    for (const k of fields) {
      draft[k] = live[k].filter(id => !live.visual || live.fixed.includes(id) || !ignored[k].includes(id))
      const extras = overrides[k].filter(id => live.visual ? !live.fixed.includes(id) : !fixed.includes(id))
      draft[k] = [...new Set([...draft[k], ...extras])].slice(0, limits[k])
    }
    draft.intents = draft.intents.filter(id => !fields.some(k => draft[k].includes(id)))
    draft.allies = draft.allies.slice(0, limits.allies - draft.intents.length)
    return draft
  }
  const plan = () => Ranked.plan(snapshot())
  function resetEdits() {
    overrides = empty()
    ignored = empty()
    lane = ''
    group = 'allies'
    query = ''
  }
  function receive(data, fresh) {
    if (!data) {
      if (live) resetEdits()
      live = null
      return
    }
    if (!live || fresh) resetEdits()
    else if (live.role !== data.role) lane = ''
    sample = null
    const known = id => valid([id], 1)[0] || ''
    const pool = v => Array.isArray(v) ? valid(v, 500) : null
    live = {
      ...Object.fromEntries(fields.map(k => [k, valid(data[k], limits[k])])),
      verifying: !!data.verifying, fixed: valid(data.fixed, 19), queue: data.queue, role: Ranked.preferences(data).role, visual: !!data.visual,
      mine: known(data.mine), intent: known(data.intent), intents: valid(data.intents, 4),
      pickable: pool(data.pickable), bannable: pool(data.bannable), phase: data.phase,
    }
    // A correction lasts only while the same icon remains in the same group.
    // A later enemy pick must still block a champion previously misread as a ban.
    for (const k of fields) ignored[k] = ignored[k].filter(id =>
      live.visual && !live.fixed.includes(id) && live[k].includes(id))
    for (const k of fields) overrides[k] = overrides[k].filter(id =>
      id !== live.mine && !fields.some(key => live[key].includes(id) && !ignored[key].includes(id)))
  }
  function canEdit(k, id) {
    return k === 'stars' || !live || live.visual && !live.fixed.includes(id) || overrides[k].includes(id)
  }
  function change(ids, removeOnly = false) {
    const draft = snapshot()
    if (group === 'stars') {
      const stars = [...profile().stars]
      for (const id of ids) {
        if (ids.length === 1) toggle(stars, id)
        else if (!stars.includes(id)) stars.push(id)
      }
      save({stars})
      return true
    }
    const board = live ? overrides : sample?.board ?? manual
    if (removeOnly) {
      const id = ids[0]
      if (!canEdit(group, id)) return false
      remove(board[group], id)
      if (live?.visual && live[group].includes(id) && !ignored[group].includes(id)) ignored[group].push(id)
      return true
    }
    const occupied = [draft.mine, ...(draft.intents || []), ...fields.flatMap(k => draft[k])]
    if (new Set(ids).size !== ids.length || ids.some(id => occupied.includes(id))) return tell('有英雄已在阵容或禁用栏中。')
    if (draft[group].length + (group === 'allies' ? draft.intents?.length || 0 : 0) + ids.length > limits[group])
      return tell(`${groups[group]}已没有足够的空位。`)
    board[group].push(...ids)
    return true
  }

  const paths = {
    top: 'M3 3h18l-4 4H7v10l-4 4ZM10 10h5v5h-5Z',
    jungle: 'M12 22 10 12 12 2l2 10Zm0 0L4 15 2 6l6 6Zm0 0 8-7 2-9-6 6Z',
    middle: 'M3 16 16 3h5v5L8 21H3Zm0-5V3h8Zm10 10 8-8v8Z',
    bottom: 'M21 21H3l4-4h10V7l4-4ZM9 9h5v5H9Z',
    utility: 'M8 3h8l-4 5ZM1 6l9 4-3 6-2-5Zm22 0-9 4 3 6 2-5ZM12 10l3 9-3 3-3-3Z',
  }
  const glyph = (k) => `<svg viewBox="0 0 24 24" aria-hidden="true"><path fill="currentColor" d="${paths[k]}"/></svg>`
  const star = (on) => `<svg viewBox="0 0 24 24" aria-hidden="true"><path fill="${on ? 'currentColor' : 'none'}" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round" d="m12 2 3.1 6.4L22 9.5l-5 4.9 1.2 7L12 18l-6.2 3.4 1.2-7-5-4.9 6.9-1.1Z"/></svg>`
  const name = id => esc(H[id].name)
  const label = text => `title="${text}" aria-label="${text}"`
  const plus = k => btn('bpGroup:' + k, '＋', 'bpPlus', label('添加' + (k === 'allies' ? '队友' : groups[k] + '英雄')))
  function portrait(k, id, badge = '') {
    const editable = !badge && canEdit(k, id)
    const title = badge ? badge + ' ' + name(id) : (editable ? '移除' : '') + name(id)
    const icon = img('h', id)
    const inner = k === 'bans' || k === 'stars' ? icon :
      `${icon}<span>${name(id)}${badge ? `<small>${badge}</small>` : ''}</span>`
    if (!editable) return `<div class="bpChip" ${label(title)}>${inner}</div>`
    return btn('bpDrop:' + k + '-' + id, inner, 'bpChip bpEditable', label(title))
  }
  function team(k, draft) {
    const own = k === 'allies'
    const intents = own ? draft.intents || [] : []
    const slots = limits[k] - draft[k].length - intents.length
    const mine = draft.mine || draft.intent
    return `<section class="bpTeam ${k}" aria-label="${groups[k]}">
      <h2>${groups[k]}</h2><div>${list(draft[k], id => portrait(k, id))}
      ${list(intents, id => portrait(k, id, '预选'))}
      ${slots > 0 ? plus(k) + '<i aria-hidden="true"></i>'.repeat(slots - 1) : ''}
      ${own && mine ? portrait(k, mine, draft.mine || draft.visual ? '我' : '我预选') : ''}</div></section>`
  }
  function candidate({id, favorite, reason}) {
    const title = (favorite ? '取消常玩' : '设为常玩') + name(id)
    return `<div class="bpChoice">${img('h',id)}
      <div><div class="bpName"><h3>${name(id)}</h3>
      ${btn('bpStar:' + id, star(favorite), 'bpStar', label(title) + ` aria-pressed="${favorite}"`)}</div>
      <p>${esc(reason)}</p></div></div>`
  }
  function threat({id, reason}) {
    return `<div class="bpChoice">${img('h',id)}
      <div><div class="bpName"><h3>${name(id)}</h3></div><p>${esc(reason)}</p></div></div>`
  }
  function matches() {
    const draft = snapshot()
    const stars = draft.stars, role = draft.role
    const used = new Set([draft.mine, ...(draft.intents || []), ...fields.flatMap(k => draft[k])])
    const exact = Engine.findHero(query)?.id
    const weight = id => (id === exact ? 100 : 0) + (stars.includes(id) ? 5 : 0) +
      (group === 'stars' && role && Ranked.roles(id).includes(role) ? 3 : 0)
    const found = Object.values(H).filter(h => Engine.matches(h, query, true))
      .sort((x,y) => weight(y.id) - weight(x.id) || x.name.localeCompare(y.name,'zh-CN'))
    if (!found.length) return '<p>没找到这个英雄</p>'
    return list(found, ({id}) => {
      const active = group === 'stars' && stars.includes(id)
      const disabled = group !== 'stars' && used.has(id)
      const text = active ? '取消常玩' : '添加到' + groups[group]
      return btn('bpAdd:' + id, img('h',id) + `<span>${name(id)}</span>`, active ? 'bpMarked' : '',
        label((disabled ? '已在场上或禁用栏' : text) + ' ' + name(id)) + (disabled ? ' disabled' : '') +
        (group === 'stars' ? ` aria-pressed="${active}"` : ''))
    })
  }

  function view() {
    const draft = snapshot()
    const result = Ranked.plan(draft)
    const mine = draft.mine
    const banning = draft.phase === 'ban' && !draft.visual
    const choices = banning ? result.banTips : result.picks
    const message = draft.verifying ? '正在核对可选英雄' : banning && result.role ? '暂无合适的禁用建议' : result.message
    const edited = live ? lane || fields.some(k => overrides[k].length || ignored[k].length) : fields.some(k => draft[k].length)
    const tools = [
      btn('bpGroup:stars', star(draft.stars.length > 0) + '常玩英雄', 'ghost'),
      live ? '' : btn('bpExample', sample ? '退出示例' : '试试示例', sample ? 'bpBack' : 'ghost'),
      !edited ? '' : btn('bpClear', live ? '撤销补录' : '清空阵容', 'quiet'),
    ].join('')
    return `<div class="bp">
      <div class="bpTools">
        <div class="bpLanes" role="group" aria-label="分路">${nav(Object.fromEntries(Object.entries(roles)
          .map(([k,v]) => [k, glyph(k) + v])), draft.role, 'bpRole')}</div>
        <div class="bpStyles" role="group" aria-label="打法">${nav(styles, draft.style, 'bpStyle')}</div>
        <div class="bpActions">${tools}</div>
        ${!banning && choices.length && result.read.length
          ? `<ul class="bpRead" aria-label="阵容分析">${list(result.read, line => `<li>${esc(line)}</li>`)}</ul>` : ''}
      </div>
      <div class="bpBoard">
        ${team('allies',draft)}
        <section class="bpRecs${banning ? ' bpBanPhase' : ''}" aria-label="${banning ? '建议禁用' : '选人建议'}" aria-live="polite">
          ${!choices.length ? `<div class="bpPrompt">${mine ? img('h',mine) : mark}<h2>${esc(message)}</h2></div>` :
            banning ? '<h2>建议禁用</h2>' + list(choices, threat) :
            (result.message ? `<div class="bpWarning">${esc(result.message)}</div>` : '') + list(choices,candidate)}
        </section>
        ${team('enemies',draft)}
      </div>
      <div class="bpStrip bpBans">
        <div class="bpSlots"><h3>禁用</h3>${list(draft.bans, id => portrait('bans',id))}${draft.bans.length < 10 ? plus('bans') : ''}</div>
        ${!banning && result.banTips.length ? `<div class="bpTips"><h3>建议禁用</h3>${list(result.banTips, t =>
          `<span title="${esc(t.reason)}">${img('h', t.id)}${name(t.id)}</span>`)}</div>` : ''}
      </div>
      <div class="bpLibrary">
        <div class="bpFilter">${nav(groups, group, 'bpGroup')}${searchBox('bpQuery', '搜索英雄', query)}
          ${group === 'stars' && !sample ? btn('bpReset','重置偏好','quiet') : ''}</div>
        ${group === 'stars' && draft.stars.length ? `<div class="bpSlots bpStars">${list(draft.stars, id => portrait('stars',id))}</div>` : ''}
        <div id="bpMatches">${matches()}</div>
      </div>
    </div>`
  }

  function focusSearch() {
    const input = $('bpQuery')
    if (!input) return
    input.focus({ preventScroll: true })
    const panel = $('bpMatches')
    if (panel.getBoundingClientRect().top + 95 > rootNode.ownerDocument.defaultView.innerHeight)
      input.closest('.bpLibrary').scrollIntoView({ block: 'nearest' })
  }
  function redraw(toSearch = false) {
    render()
    sync?.()
    if (toSearch) focusSearch()
  }
  function search(value) {
    query = value
    $('bpMatches').innerHTML = matches()
    $('bpMatches').scrollTop = 0
  }
  function submit() {
    const exact = Engine.findHero(query)?.id
    const parts = exact ? [exact] : splitInput(query).map(x => Engine.findHero(x)?.id)
    if (parts.length < 2 && !exact) {
      const buttons = $('bpMatches').querySelectorAll('button:enabled')
      if (query.trim() && buttons.length === 1) buttons[0].click()
      else tell('请输入完整名称，或点选英雄。')
      return
    }
    if (parts.some(x => !x)) return tell('有名称无法识别，请改用全名。')
    if (change(parts)) {
      query = ''
      redraw(true)
    }
  }
  function action(go, value) {
    let toSearch = false
    switch (go) {
      case 'bpRole':
        if (live?.role) lane = value
        else save({role:value})
        break
      case 'bpStyle': save({style:value}); break
      case 'bpStar': {
        const stars = [...profile().stars]
        toggle(stars, value)
        save({stars})
        break
      }
      case 'bpExample':
        if (live) return
        sample = sample ? null : {
          prefs: Ranked.preferences({ role:'top', style:'tank' }),
          board: { allies:['222','61','117','64'], enemies:['157','24','51','107'], bans:['89','238','111','67','126'] },
        }
        resetEdits()
        break
      case 'bpClear':
        if (sample) sample.board = empty()
        else if (!live) manual = empty()
        resetEdits()
        break
      case 'bpGroup':
        group = value
        query = ''
        toSearch = true
        break
      case 'bpDrop': {
        const [target,id] = value.split('-')
        group = target
        if (!change([id],true)) return
        break
      }
      case 'bpAdd':
        if (!change([value])) return
        query = ''
        toSearch = true
        break
      case 'bpReset':
        return modal('重置本机偏好？',
          `<p>清除常玩英雄、分路和打法，保留当前阵容。</p><div class="line">${btn('close','取消','ghost')}${btn('bpConfirm','重置','primary')}</div>`)
      case 'bpConfirm':
        pop.close()
        lane = ''
        save({ role:'', style:'auto', stars:[] })
        break
      default: return
    }
    redraw(toSearch)
    if (!toSearch) {
      const control = go + (value ? ':' + value : '')
      rootNode.querySelector('[data-go="' + CSS.escape(control) + '"]')?.focus({preventScroll:true})
    }
  }
  return {
    view, action, search, submit, receive, plan, snapshot,
    corrections() { return live?.visual ? ignored : empty() },
    demo(on) {
      if (on && !demoState) {
        demoState = { prefs, manual, sample, group, query }
        prefs = Ranked.preferences()
        manual = empty()
        sample = null
        resetEdits()
      } else if (!on && demoState) {
        resetEdits()
        ;({ prefs, manual, sample, group, query } = demoState)
        demoState = null
      }
    },
    connect(savePrefs, updateHud) { publish = savePrefs; sync = updateHud },
    restore(input) { prefs = Ranked.preferences(input) },
  }
})()
