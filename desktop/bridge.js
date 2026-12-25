'use strict'
// This script is appended by the desktop build only. Messages are data, never code or markup.
;(() => {
  const native = window.chrome.webview,
    bar = $('desktop')
  const send = (type, payload) => native.postMessage({ type, payload })
  let mode = 'idle',
    note = '正在连接本机助手',
    warning = '',
    paused = false,
    autoRecord = true,
    observe = true,
    overlay = true
  let sample = false,
    saved = null,
    final = null,
    editing = false,
    sampleHud = '',
    sampleGear = '',
    hotkey = true,
    unavailable = [],
    gameRound = null,
    flagEdits = new Map()
  let match = null,
    hand = [],
    autoHand = false,
    previousOffer = null,
    recorded = null,
    lastAuto = '',
    inferred = new Set(),
    pending = [],
    pendingOpen = false,
    watch = '',
    staged = null,
    frame = 0,
    lastHud = '',
    prior = '',
    priorTimer = 0
  const known = (group, table) =>
    Array.isArray(group) && group.every((id) => typeof id === 'string' && Object.hasOwn(table, id))
  const control = (id, title, cls = 'quiet') =>
    `<button type="button" data-native="${id}" class="${cls}">${title}</button>`
  const toggle = (id, label, on) =>
    `<button type="button" data-native="${id}" class="hp-toggle" role="switch" aria-checked="${on ? 'true' : 'false'}">${label}</button>`
  const names = (ids) => ids.map((id) => H[id].name).join('、')
  function profile(ids, allies) {
    if (ids.length < 5) return '等候剩余英雄'
    const { count: c } = Engine.team(ids)
    if (allies) {
      if (!c.front) return '缺前排，留好退路'
      if (!c.peel) return '保护少，注意走位'
      if (!c.start) return '缺先手，适合反打'
      if (!c.ap || !c.ad) return !c.ap ? '物理输出为主' : '魔法输出为主'
      return c.front + ' 前排 · ' + c.carry + ' 持续输出'
    }
    if (c.front >= 2) return c.front + ' 前排 · 留意持续输出'
    if (c.start >= 2) return c.start + ' 个先手点 · 留意突进'
    if (c.ap >= 3) return '魔法输出多 · 留意魔抗'
    if (c.ad >= 3) return '物理输出多 · 留意护甲'
    return c.front + ' 前排 · ' + c.start + ' 个先手点'
  }
  function issues(enemies) {
    if (enemies.length < 5) return []
    const { count: c } = Engine.team(enemies)
    const flags = []
    if (c.front >= 2) flags.push('hp')
    if (c.start >= 2 || enemies.filter((i) => H[i].roles.includes('assassin')).length >= 2) flags.push('dive')
    if (c.ap >= 3) flags.push('magic')
    if (
      enemies.filter((i) => '16 50 8 266 36 19 350 267 37 31 141 420 233'.split(' ').includes(i)).length >= 2
    )
      flags.push('heal')
    return flags
  }
  function clearNotes(through = Infinity) {
    pending = pending.filter((row) => row.number > through)
    pendingOpen = false
    inferred = new Set()
    lastAuto = ''
  }
  const notesLabel = (ids) => ids.some((id) => inferred.has(id)) ? '助手记录（含画面推断）' : '助手记录'
  function canReview() {
    return (mode === 'game' && match && !hand.length) ||
      (mode === 'report' && final && !staged && !editing && s.report?.result?.[0]?.byChampion &&
        s.report.augments?.source !== '结算持有' && recorded?.round === gameRound && final.hero === recorded.hero)
  }
  function reviewMarkup() {
    if (!canReview() || !pending.length || !pendingOpen) return ''
    return `<div class="wrap hp-missed"><small>这些候选还没有计入已选。点你实际选的那张，或跳过这轮。</small>
      ${list(pending, (row) => `<div class="line">
        ${list(row.ids, (id) => control('fix/' + row.number + '/' + id, esc(A[id].name), 'soft'))}
        ${control('skip/' + row.number, '跳过')}</div>`)}</div>`
  }
  function reviewChoice(key) {
    if (!canReview()) return
    const [op, offer, id] = key.split('/')
    const row = pending.find((item) => String(item.number) === offer)
    if (!row) return
    if (op === 'fix') {
      if (!row.ids.includes(id)) return
      if (mode === 'report') {
        const ids = [...recorded.ids]
        if (ids.length >= 6 && !ids.includes(id)) return tell('已记满六项。')
        if (id === '12317' && ids.length) return tell('这张牌会替换其他强化，无法从结算还原。')
        if (!ids.includes(id)) ids.push(id)
        recorded = { ...recorded, ids }
        if (s.hero === recorded.hero && recorded.round === gameRound) s.picks = [...ids]
        s.report.augments = { hero: recorded.hero, source: notesLabel(ids), ids }
      } else {
        if (id === '12317' && s.picks.length) return tell('这张牌会替换其他强化，请先核对当前已选。')
        addPicked(id)
        if (!s.picks.includes(id)) return
      }
    }
    // A confirmed Pandora conversion invalidates earlier choices and offers.
    // A correction to an older offer must not remove later unresolved hands.
    if (op === 'fix' && id === '12317') clearNotes(row.number)
    pending = pending.filter((item) => item !== row)
    if (!pending.length) pendingOpen = false
    updateScreen()
  }
  // The client reports spendable gold every second. New frames still need
  // a HUD response, but they must not replace editors or manual corrections.
  function walletOnly(data) {
    if (mode !== 'game' || !match || data.kind !== 'live') return false
    return ['round', 'hero', 'allies', 'enemies', 'opponents', 'items', 'completed', 'boots', 'level', 'status']
      .every(key => JSON.stringify(match[key]) === JSON.stringify(data[key]))
  }
  function updateWallet(data, gold) {
    const previous = s.gold
    match = data
    frame = data.frame
    s.gold = gold
    if (gold !== previous && Engine.occupied(s.own, s.completed, s.boots) >= 6) {
      const {waiting, swap, hold} = buildAdvice()
      const trade = waiting || swap
      if (trade && s.view === 'aug') {
        const button = rootNode.querySelector('.nextBuy')
        if (button && (waiting || !button.classList.contains('exchange'))) button.outerHTML = nextBuy()
      }
      if (trade && s.view === 'items') {
        const wallet = rootNode.querySelector('[data-wallet]')
        const hint = rootNode.querySelector('.nextGear .hint')
        if (!wallet || gold === null || Boolean(waiting) !== Boolean(hint)) render()
        else {
          wallet.textContent = fmt(gold)
          if (waiting) hint.textContent = hold
        }
      }
      HexDesk.redrawn()
    }
    advice()
  }
  function advice() {
    if (!match || mode !== 'game') return
    recorded = { round: gameRound, hero: match.hero, ids: [...s.picks] }
    const hero = H[match.hero]
    const owns = s.own
    const { next, full, swap, responses, hold } = buildAdvice()
    const displayed = swap ? [swap] : next
    const build = swap ? I[swap.out].name + ' → ' + I[swap.id].name : next.map((x) => I[x.id].name).join('  /  ')
    const why = displayed[0]?.why || (full ? '六个装备格已满' : '')
    const threat = responses.find((x) => !x.muted && !x.owned && x.answer) ||
      responses.find((x) => !x.muted && (x.owned || x.suitable))
    const first = threat?.examples[0]
    const counter = first && !hold ? (first.visual ? '图标推断' : (first.manual ? '补录 · ' : '') + (H[first.hero]?.name || '对方')) + ' · ' +
      first.name + ' → ' + (threat.owned ? '已有针对装' : threat.tip) : ''
    const picks = s.picks.map((id) => A[id].name).join(' · ')
    const badge = s.picks.some((id) => inferred.has(id)) ? '推断 · ' : ''
    const pendingBadge = pending.length ? ' · 待确认 ' + pending.length : ''
    const shortPicks = picks.length + badge.length + pendingBadge.length > 17
      ? s.picks.length + ' 项 · ' + A[s.picks.at(-1)].name : picks
    const threats = knownThreats()
    const rows = hand.length >= 3 ? hand.map((id) => Coach.augment(hero, id, s.picks, owns, s.style, threats)) : []
    const top = [...rows].sort((a, b) => b.rank - a.rank)[0]
    const cards = rows.map((x) => ({
      title: A[x.id].name,
      tag: cardSignal(x, true),
      reason: x.link || x.branch || x.counter || x.label === '已有装备' || x.label === '暴击搭配'
        ? x.note
        : A[x.id].text,
      highlight: x === top && !x.low && x.link >= 0 && x.n > 0,
    }))
    const hud = {
      hero: hero.name,
      ally: profile(match.allies, true),
      enemy: profile(match.enemies, false),
      build: build || (Engine.occupied(s.own, s.completed, s.boots) >= 6 ? '装备已满' : '已覆盖常用成装'),
      cards,
      gear: displayed.map((x) => x.id),
      sell: swap?.out || '',
      tradeCost: swap?.value?.net ?? null,
      counter,
      keep: swap?.lost || hold || (full && !swap ? '装备已满 · 暂时保留' : ''),
      why,
      picks: picks ? '已选　' + badge + shortPicks + pendingBadge : pending.length ? pending.length + ' 轮待确认 · 主窗补录'
        : sample || autoRecord ? '' : '已关闭自动记牌',
    }
    const key = JSON.stringify([frame, hud])
    if (key !== lastHud) {
      if (sample) sampleHud = sampleGear = ''
      lastHud = key
      send('hud', { frame, hud })
    }
  }
  function lineup(title, ids, allies) {
    return `<div class="hp-side"><b>${title}</b>
      <div class="hp-faces" aria-label="${title} ${names(ids)}">${list(ids, (id) => `<span title="${H[id].name}" class="${allies && id === match.hero ? 'hp-self' : ''}">${img('h', id)}<span>${H[id].name}</span></span>`)}</div>
      <span class="hp-plan">${profile(ids, allies)}</span></div>`
  }
  function refresh() {
    const game = mode === 'game' && match
    const tests = sample
      ? (watch ? '' : mode === 'draft'
          ? control('play', '进入对局', 'soft') + control('watch', '自动演示', 'hp-switch')
          : game
            ? control('reroll', '重掷示例') +
              control('hudPreview', '看悬浮窗', 'ghost') +
              control('finish', '模拟结算', 'soft')
            : '') + control('exit', '退出演示', 'ghost')
      : ''
    const controls = sample
      ? tests
      : (mode === 'idle' || mode === 'report' ? control('preview', '体验一局', 'ghost') : '') +
        toggle('observe', '选人 / Tab', observe) +
        toggle('record', '自动记牌', autoRecord) +
        toggle('toggle', '悬浮窗', overlay) +
        control('pause', paused ? '恢复识别' : '暂停识别', paused ? 'soft' : 'quiet')
    if (sample && game && hand.length >= 3) {
      for (const button of document.querySelectorAll('.cards [data-go^="pick:"]'))
        if (hand.includes(button.dataset.go.split(':')[1])) button.textContent = watch ? '演示中' : '模拟点选'
    }
    const showStatus = sample ? '演示 · ' + (watch || note) : paused ? '已暂停 · 可手动查询' : note
    const roster = game
      ? `<div class="wrap hp-teams">${lineup('我方', match.allies, true)}${lineup('对方', match.enemies, false)}</div>`
      : ''
    const keysMissing =
      unavailable.length && game ? ' · 快捷键 ' + unavailable.join('、') + ' 被占用，可在主窗补录' : ''
    const extra = game && sample && hand.length >= 3 && warning.includes('未通过') ? ' · 预设示例' : ''
    const autoNotice = game && s.picks.includes(lastAuto)
      ? '<small class="good">' + (inferred.has(lastAuto) ? '画面推断' : '已自动记下') + '「' + esc(A[lastAuto].name) + '」</small>'
      : ''
    const focusedSwitch = bar.querySelector('[role=switch]:focus-visible')?.dataset.native
    bar.innerHTML = `<div class="hp-top"><div class="wrap hp-tools">
      <div class="hp-status ${sample || paused ? 'hp-off' : ''}" role="status"><i></i><span>${esc(showStatus + extra + keysMissing)}</span>
      ${autoNotice}${canReview() && pending.length ? control('review', pendingOpen ? '收起候选' : pending.length + ' 轮待确认', 'soft') : ''}${warning && game && warning !== '本机识别自检通过' ? `<small class="warn">${esc(warning)}</small>` : ''}</div>
      <div class="hp-actions">${!sample && prior && !hand.length ? control('prior', '上局战报', 'soft') : ''}${staged ? control('openReport', '查看本局战报', 'soft') : ''}${controls}${control('help', '使用说明')}</div>
      </div>${roster}${reviewMarkup()}</div>`
    if (focusedSwitch) bar.querySelector('[data-native="' + focusedSwitch + '"]')?.focus({ preventScroll: true })
    advice()
  }
  function updateScreen(top = false) {
    render(top)
    refresh()
  }
  function forgetPrior() {
    clearTimeout(priorTimer)
    prior = ''
    if (pop.querySelector('[data-old-recap]')) {
      if (pop.open) pop.close()
      pop.replaceChildren()
    }
  }
  function startNewRound() {
    if (pop.open && $('codex-body')) { HexDesk.cancel(); pop.close() }
    // Keep one already rendered, anonymous recap in this window only. No
    // identifiers, raw inputs, edited reports or history are retained.
    if (!sample && gameRound !== null) forgetPrior()
    if (!sample && final && !editing && !staged && s.anon && s.report?.result?.length === 5 &&
        s.report.result.every((r) => r.byChampion)) {
      prior = recapText()
      priorTimer = setTimeout(() => { forgetPrior(); refresh() }, 30 * 60 * 1000)
    }
    clearNotes()
    if (pop.open && pop.querySelector('#picker, #scoutQuery')) {
      pop.close()
      pop.replaceChildren()
      target = ''
      targetIndex = 0
    }
    // Do not let an automatic recap from the previous game appear on this game's tab.
    if (!editing && s.report?.result?.[0]?.byChampion) loadPlayers([])
  }
  function clearGame() {
    clearNotes()
    gameRound = null
    flagEdits = new Map()
    hand = []
    match = null
    autoHand = false
    previousOffer = null
    recorded = null
    lastAuto = ''
    warning = lastHud = ''
    sampleHud = sampleGear = ''
    final = null
    staged = null
    editing = false
  }
  function receiveReport(data, force = false) {
    const result = data.report
    if (
      result.players.length !== 5 ||
      !known(
        result.players.map((x) => x.hero),
        H,
      )
    )
      return
    const input = result.players.map((r) => ({
      ...Report.empty(),
      ...r,
      name: '',
      role: Report.roleFor(H[r.hero]),
    }))
    const report = Report.score(input, '')
    for (const row of report.result) row.byChampion = true
    const held = result.augments
    const verified = known(held, A) && held.length > 0 && held.length <= 6 && new Set(held).size === held.length
    const observed = recorded?.round === data.round && recorded.hero === data.hero ? recorded.ids : []
    if (verified) clearNotes()
    const ids = verified ? held : observed
    if (data.hero === input[0].hero && ids.length && known(ids, A))
      report.augments = { hero: data.hero, source: verified ? '结算持有' : notesLabel(ids), ids: [...ids] }
    const source = {
      history: '本局战绩',
      result: '本局结算',
      event: '局末快照',
      recent: '最近完整快照 · 可能缺少末段数据',
      interrupted: '游戏已关闭 · 暂存战报',
    }[result.source]
    mode = 'report'
    match = null
    hand = []
    warning = ''
    note = source + (result.source === 'interrupted' ? ' · 未收到胜负' : '')
    if (!force && editing) {
      staged = data
      refresh()
      return
    }
    if (pop.open) pop.close()
    const upgrade = final && !sample
    const wasFun = s.fun,
      wasSeed = s.seed
    loadPlayers(input, sample)
    const win = result.win === true ? '胜利' : result.win === false ? '失败' : '胜负未知'
    const suffix =
      result.source === 'interrupted'
        ? ' · 暂存'
        : ['event', 'recent'].includes(result.source)
          ? ' · 快照'
          : ''
    Object.assign(s, {
      view: 'recap',
      win: win + suffix,
      report,
      anon: true,
      fun: upgrade ? wasFun : true,
      seed: upgrade ? wasSeed : 0,
    })
    staged = null
    editing = false
    final = data
    updateScreen(!upgrade)
  }
  let rankRound = null, rankBanning = false
  function rankHud() {
    if (rankRound === null) return
    const result = RankPage.plan()
    const tips = (rankBanning ? result.banTips : result.picks)
      .map(row => ({ id: row.id, reason: row.short || row.reason }))
    send('rankHud', { frame, role: result.role, style: result.fallback && !rankBanning ? 'auto' : result.style,
      ban: rankBanning, tips, ignored: RankPage.corrections() })
  }
  RankPage.connect(prefs => { if (!sample) send('rankSave', prefs) }, rankHud)
  function leaveRanked() {
    if (rankRound === null) return
    rankRound = null
    rankBanning = false
    RankPage.receive(null)
    mode = 'idle'
    if (s.view === 'ranked') render()
  }
  function readRanked(data) {
    const fresh = rankRound !== data.round
    const wasSearching = !fresh && rootNode.ownerDocument.activeElement === $('bpQuery')
    const caret = wasSearching ? $('bpQuery').selectionStart : null
    if (fresh) {
      const inProgress = editing
      startNewRound()
      clearGame()
      editing = inProgress
      s.view = 'ranked'
    }
    mode = 'ranked'
    frame = data.frame
    rankRound = data.round
    rankBanning = data.ranked.phase === 'ban' && !data.visual
    const queue = data.ranked.queue === 420 ? '单双排' : data.ranked.queue === 440 ? '灵活组排' : '排位'
    note = data.status.replace(/^排位 · /, queue + ' · ')
    RankPage.receive(data.ranked, fresh)
    if (s.view === 'ranked') render(fresh)
    if (wasSearching) {
      $('bpQuery').focus({ preventScroll: true })
      $('bpQuery').setSelectionRange(caret, caret)
    }
    refresh()
    rankHud()
  }
  function receive(data) {
    if (HexDesk.receive(data)) return
    if (data.kind === 'rankPrefs') {
      RankPage.restore(data.prefs)
      if (s.view === 'ranked') render()
      return
    }
    if (data.kind === 'rankSaveFailed') return tell('本机偏好保存失败，本次仍然有效。')
    if (data.kind === 'settings') {
      overlay = data.overlay
      autoRecord = data.autoRecord
      observe = data.observe
      if (!observe || data.paused) s.board = []
      if (data.paused && !sample) leaveRanked()
      hotkey = data.hotkey
      unavailable = data.unavailable || []
      paused = data.paused
      if (paused && !sample) forgetPrior()
      if (paused && !sample && (mode !== 'idle' || match)) {
        if (autoHand) s.offer = []
        const inProgress = editing
        clearGame()
        editing = inProgress
        mode = 'idle'
        render()
      }
      refresh()
      return
    }
    if (data.kind === 'demoStart') {
      if (sample) return
      leaveRanked()
      RankPage.demo(true)
      saved = { state: structuredClone(s), mode, note, final, editing, staged, gameRound, flagEdits, recorded, pending, inferred, pendingOpen }
      clearGame()
      if (pop.open) pop.close()
      sample = true
      mode = 'idle'
      loadPlayers([])
      return
    }
    if (data.kind === 'demoExit') {
      if (!sample) return
      leaveRanked()
      RankPage.demo(false)
      watch = ''
      if (pop.open) pop.close()
      clearGame()
      sample = false
      Object.assign(s, saved.state)
      ;({ mode, note, final, editing, staged, gameRound, flagEdits, recorded, pending, inferred, pendingOpen } = saved)
      saved = null
      updateScreen(true)
      return
    }
    if (data.kind === 'previewImage') {
      if (sample && data.frame === frame) {
        sampleHud = data.image
        sampleGear = data.gear
      }
      return
    }
    if (sample !== !!data.preview || (paused && !sample)) return
    if (data.kind === 'draft' && data.ranked) return readRanked(data)
    if (['status','draft','start','live'].includes(data.kind)) leaveRanked()
    if (data.kind === 'report' && (mode === 'ranked' || mode === 'draft' || (gameRound !== null && data.round !== gameRound))) return
    if (['status', 'report', 'draft', 'start'].includes(data.kind)) previousOffer = null
    if (data.kind === 'watch' && sample) {
      watch = data.status
      refresh()
      return
    }
    if (data.kind === 'watchItems' && sample && watch && mode === 'game') {
      s.view = 'items'
      updateScreen(true)
      return
    }
    if (data.kind === 'vision') {
      warning = data.status
      refresh()
      return
    }
    if (data.kind === 'status') {
      if (mode === 'report' && final && !data.status.includes('无法评分')) return
      note = data.status
      if (mode === 'draft' || mode === 'game') {
        if (mode === 'draft') Object.assign(s, { draftCurrent: '', draftOffers: [], locked: [], pool: [] })
        s.board = []
        mode = 'idle'
        match = null
        hand = []
        if (autoHand) s.offer = []
        render()
      }
      refresh()
      return
    }
    if (data.kind === 'report') {
      gameRound = data.round
      return receiveReport(data)
    }
    if (data.kind === 'draft') {
      const choices = data.offers || []
      if (!known(data.allies, H) || !known(data.bench, H) || !known(choices, H) ||
          (!H[data.hero] && !(data.hero === '' && [2, 3].includes(choices.length)))) return
      const current = H[data.hero] ? data.hero : ''
      const available = current ? [current, ...data.bench] : choices
      const selected = Coach.shortlist(data.allies, available, current)
      if (!selected.length) return
      const first = mode !== 'draft'
      frame = data.frame
      if (first) startNewRound()
      mode = 'draft'
      recorded = null
      lastAuto = ''
      staged = final = gameRound = null
      note = data.status + (current ? ' · 当前 ' + H[current].name : '')
      Object.assign(s, {
        ...emptyScouting(),
        draftCurrent: current,
        draftOffers: current ? [] : [...available],
        hero: current || selected[0].id,
        locked: data.allies,
        pool: [...available],
        mode: 'pool',
        offer: [],
        own: [],
        completed: [],
        boots: '',
        picks: [],
        flags: [],
        teamFilter: '',
        role: '',
      })
      if (first) s.view = 'team'
      updateScreen(first)
      send('draftHud', { frame, tips: selected.map((row, index) => ({
        id: row.id, reason: (row.current && index ? '当前 · ' : '') + row.reason,
      })) })
      return
    }
    if (data.kind === 'start' || data.kind === 'live') {
      if (!H[data.hero] || !known(data.allies, H) || !known(data.enemies, H) || !known(data.items, I)) return
      const first = gameRound !== data.round || s.hero !== data.hero
      const gold = Number.isInteger(data.gold) && data.gold >= 0 && data.gold <= 999999 ? data.gold : null
      if (!first && walletOnly(data)) return updateWallet(data, gold)
      const sameRoster = !first && match && JSON.stringify(match.allies) === JSON.stringify(data.allies)
      const sameItems = !first && match && JSON.stringify(match.items) === JSON.stringify(data.items) &&
        match.boots === data.boots && JSON.stringify(match.completed) === JSON.stringify(data.completed)
      if (first) {
        startNewRound()
        gameRound = data.round
        flagEdits = new Map()
        lastAuto = ''
        staged = null
        hand = []
        lastHud = warning = ''
        final = null
        autoHand = false
        Object.assign(s, {
          ...emptyScouting(),
          view: 'aug',
          hero: data.hero,
          offer: [],
          picks: [],
          style: 'auto',
          role: '',
          rarity: '',
          filter: '',
          page: 0,
          flags: issues(data.enemies),
        })
      }
      const flags = new Set(issues(data.enemies))
      for (const [id, on] of flagEdits) on ? flags.add(id) : flags.delete(id)
      s.flags = [...flags]
      s.enemies = [...data.enemies]
      s.snapshots = Array.isArray(data.opponents) ? data.opponents : []
      s.level = Number.isInteger(data.level) && data.level > 0 && data.level <= 30 ? data.level : null
      s.gold = gold
      // Once confirmed, a manual purchase is no longer a persistent override.
      // Selling the item must remove its effect even if it was typed earlier.
      for (const row of opponents()) {
        const note = s.observations.find((x) => x.hero === row.hero)
        if (note) note.items = note.items.filter((id) => !row.liveItems.includes(id))
      }
      if (pop.open && pop.querySelector('#scoutQuery') && !s.enemies.includes(observedHero)) pop.close()
      if (mode === 'report' && !editing) {
        s.view = 'aug'
        final = staged = null
        loadPlayers([])
      }
      mode = 'game'
      match = data
      frame = data.frame
      note = data.status
      s.boots = Object.hasOwn(Engine.boots, data.boots) ? data.boots : ''
      s.completed = known(data.completed || [], Engine.questItems) ? [...(data.completed || [])] : []
      s.firstLegendary = Coach.firstPurchase(s.firstLegendary, data.items, s.completed)
      if (!sameRoster) Object.assign(s, { locked: [...data.allies], pool: [] })
      if (!sameItems) s.own = [...data.items]
      if (first || ['items', 'aug', 'team'].includes(s.view)) render(first)
      refresh()
      return
    }
    if (mode !== 'game') return
    if (data.kind === 'board' && data.round === gameRound && Array.isArray(data.board)) {
      frame = data.frame
      s.board = data.board
      if (s.view === 'items' || s.view === 'aug') render()
      refresh()
      return
    }
    if (data.kind === 'cards' && known(data.cards, A) && [0, 3, 4].includes(data.cards.length)) {
      if (data.round !== gameRound || new Set(data.cards).size !== data.cards.length) return
      hand = data.cards
      if (hand.length) {
        previousOffer = { number: data.offer, ids: hand }
        pending = pending.filter((item) => item.ids.length !== hand.length ||
          item.ids.filter((id, i) => id === hand[i]).length < hand.length - 1)
        pendingOpen = false
      }
      if (sample) sampleHud = sampleGear = ''
      frame = data.frame
      warning = ''
      if (autoHand || hand.length) s.offer = hand.filter((id) => !s.picks.includes(id))
      autoHand = hand.length >= 3
      if (autoHand && !pop.open && s.view !== 'recap') s.view = 'aug'
      if (s.view === 'aug' && (!pop.open || $('codex-body'))) render(autoHand && !pop.open)
      else HexDesk.redrawn()
      refresh()
    }
    if (data.kind === 'unconfirmed' || (data.kind === 'chosen' && data.visual && data.cards?.[data.slot] === '12317')) {
      if (data.round !== gameRound || !previousOffer || data.offer !== previousOffer.number ||
        hand.length || !Array.isArray(data.cards) || data.cards.length !== previousOffer.ids.length ||
        !data.cards.every((id, i) => previousOffer.ids[i] === id)) return
      frame = data.frame
      pending = [...pending, previousOffer].slice(-6)
      previousOffer = null
      refresh()
      return
    }
    if (data.kind === 'chosen' || data.kind === 'remember') {
      if (data.round !== gameRound || !previousOffer || data.offer !== previousOffer.number) return
      const auto = data.kind === 'chosen'
      const index = auto ? data.slot : data.index
      const deck = auto ? data.cards : hand
      if (!known(deck, A) || ![3, 4].includes(deck.length) || deck.length !== previousOffer.ids.length || !Number.isInteger(index) || !deck[index] ||
        !deck.every((id, i) => previousOffer.ids[i] === id)) return
      if (auto) frame = data.frame
      const id = deck[index]
      previousOffer = null
      if (!s.picks.includes(id)) {
        addPicked(id)
        if (id === '12317' && s.picks.includes(id)) clearNotes()
        if (auto && s.picks.includes(id)) {
          lastAuto = id
          if (data.visual) inferred.add(id)
        }
      }
      hand = []
      s.offer = []
      autoHand = false
      sampleHud = sampleGear = ''
      updateScreen()
    }
  }
  function showPreview(gear) {
    const src = gear ? sampleGear : sampleHud
    if (!sample || !src) return tell('正在绘制示例浮窗，请稍候')
    const selector = sampleHud && sampleGear
      ? '<div class="hp-view-switch">' + control('seeCards', '选牌', gear ? 'ghost' : 'soft') +
        control('seeGear', '出装', gear ? 'soft' : 'ghost') + '</div>' : ''
    modal('浮窗预览', selector +
      `<img class="hp-preview" alt="${gear ? '选牌后的出装推荐' : '选牌提示'}" src="data:image/png;base64,${src}">`)
  }
  bar.addEventListener('click', (event) => {
    const id = event.target.closest('[data-native]')?.dataset.native
    if (!id) return
    if (id === 'prior' && !sample && prior) {
      return modal('上局战报', '<article data-old-recap><p class="hp-previous">' + esc(prior) +
        '</p><button type="button" id="dropPrior" class="ghost">清除上局战报</button></article>')
    }
    if (id === 'review') {
      pendingOpen = !pendingOpen
      return refresh()
    }
    if (id.startsWith('fix/') || id.startsWith('skip/')) return reviewChoice(id)
    if (id === 'help')
      return modal(
        '自动识别与隐私',
        `<article>
      <h3>排位 BP</h3><p>单／双排与灵活组排时，按分路、打法和可见阵容推荐。禁用阶段看禁用建议，选人阶段看三名候选。锁定后收起。选人接口不可用时，只在客户端前台核对两侧头像和顶部禁用栏，可能误认或漏掉，也无法仅凭画面区分排位和普通征召。分路未识别时可自行选择。点星标和切换打法会更新浮窗。</p>
      <h3>海克斯选英雄</h3><p>看客户端右侧，先比较手上两三张卡，再比较当前英雄和公共备选。接口可用时同步本人和队友，否则先核对前台客户端五处头像边框颜色，再尝试识别选人区域。仅靠画面可能无法区分普通大乱斗。进入海克斯大乱斗后，助手同步双方公开阵容、成装和自己的鞋子，不显示强化胜率。</p>
      <h3>按 Tab 看对手</h3><p>前台游戏中按住 Tab，会尝试核对两次对方计分板图标。图标推断按行显示，同图的牌只考虑共同效果。没再确认时最多沿用 75 秒。移动或改变计分板布局、遮挡都可能误判。可在「出装」里补充、忽略或移除。关闭「选人 / Tab」会停止这两类画面读取和 Tab 检测。</p>
      <h3>满装后</h3><p>根据新强化、已购装备和对手变化比较换装。确认的首件命运装、强化指定装备、鞋和合成奖励会保留。显示的是整件总价，先看商店差价再决定。没有明显收益就保留现装。</p>
      <h3>游戏悬浮窗</h3><p>用无边框或窗口模式。游戏在前台时，读取三选一和四选一的候选标题区域，连续两次认出同一组才显示。选牌时看每张牌上方的建议。选完后，屏幕上方自动显示「下一件」、总价和理由。买入后更新，满装后有明确收益才显示换装。主窗的海克斯页也能看到下一件，点击可看完整出装。浮窗可直接点穿，切出游戏自动隐藏。独占全屏、遮挡或非标准布局可能无法显示。</p>
      <h3>怎么记住你选的牌</h3><p>候选稳定出现后，助手才会检测鼠标主键。按下和松开都落在同一张牌上，且面板持续消失，才会记录。未检测到点击时，助手会在标题消失时核对一次指针所在卡位。如果该位置连续亮起后变暗，且选牌面板持续消失，就标注为「画面推断」。证据不足的候选不计入推荐，可在「待确认」里补录。重掷会重新比较，切出会取消待确认的点击。连续快速点击、遮挡或随机获得的结果可能漏记。可在已选强化中点图标移除或用加号补录。关闭「自动记牌」会停止检测鼠标，仍能看到推荐。</p>
      <p>${hotkey ? '按 Ctrl + Shift + H 开关悬浮窗。' : '开关快捷键已被占用，请用上方按钮。'} 需要手动记录时，在点牌前按 Ctrl + Shift 加数字 1 至 4，对应从左到右的卡位。${unavailable.length ? '当前不可用的数字键有 ' + unavailable.join('、') + '。' : ''}也可以回主窗补录。助手不会替你操作游戏。</p>
      <h3>赛后战报</h3><p>优先获取本局结算。没有详细结果时显示局末快照，连接中断后暂存的快照可能缺最后几秒。用「我」标出你，默认隐藏昵称。「结算持有」来自核对过的本人强化栏，「助手记录」来自局内判断或补录，可能有遗漏。新局开始后，上局的匿名自动战报可在本窗口回看，最多保留 30 分钟。可随时清除，暂停或退出也会清除上局副本。只在你保存或复制时导出。</p>
      <h3>本机权限</h3><p>只读本机游戏接口与客户端连接文件。截图在内存中识别，不保存原图、指针轨迹、昵称、连接凭据或战绩。更新数据只访问公共数据源。只有在你主动确认后，Codex 才会联网分析预览中的匿名信息。暂停会停止读取，关闭浮窗只隐藏提示。独立项目，未完成官方登记或审核。国服实测仍可能漏记选牌或收不到胜负。</p></article>`,
      )
    if (id === 'hudPreview') return showPreview(!hand.length)
    if (id === 'openReport' && staged && mode === 'report' && staged.round === gameRound) {
      if (confirm('用自动生成的本局战报替换当前战绩表？')) receiveReport(staged, true)
      return
    }
    send(id)
  })
  pop.addEventListener('click', (event) => {
    const id = event.target.closest('[data-native]')?.dataset.native
    if (id === 'seeCards' || id === 'seeGear') return showPreview(id === 'seeGear')
    if (!event.target.closest('#dropPrior')) return
    forgetPrior()
    refresh()
  })
  document.addEventListener('input', (event) => {
    if (event.target.matches('[data-field],#total,[data-player]')) editing = true
  })
  document.addEventListener(
    'click',
    (event) => {
      const a = event.target.closest('a')
      if (a && a.protocol === 'https:') {
        event.preventDefault()
        tell('桌面版不打开外部链接，资料地址见随包说明。')
      }
      const action = event.target.closest('[data-go]')?.dataset.go
      if (!action) return
      const [id, value] = action.split(':')
      if (watch && id !== 'close') {
        event.preventDefault()
        event.stopImmediatePropagation()
        return tell('正在自动演示，退出后可自行体验。')
      }
      if (sample && mode === 'game' && id === 'pick' && hand.includes(value)) {
        event.preventDefault()
        event.stopImmediatePropagation()
        send('take', { slot: hand.indexOf(value), frame })
        return
      }
      if (['edit', 'score', 'demo', 'import', 'lineupReport', 'player', 'clearPlayer'].includes(id))
        editing = true
      if (mode === 'game' && (['heroPick', 'use', 'reset'].includes(id) || (id === 'choose' && target === 'hero'))) {
        event.preventDefault()
        event.stopPropagation()
        return tell('正在跟随本局英雄。先暂停识别即可手动切换。')
      }
    },
    true,
  )
  // The page's root and dialog actions run before the document bubble listener.
  // A capture-phase microtask can run too early with physical mouse clicks.
  document.addEventListener('click', (event) => {
    const action = event.target.closest('[data-go]')?.dataset.go
    if (!action) return
    const [id, value] = action.split(':')
    if ((id === 'reset' || id === 'clearForm') && !s.report && !s.players.some((r) => r.hero || r.name))
      editing = false
    if (!['pick', 'unpick', 'style', 'issue', 'choose', 'gear', 'tab', 'nextBuy', 'observe', 'forgetFact', 'dismissMark', 'restoreMarks', 'muteThreat'].includes(id)) return
    if (id === 'issue' && mode === 'game') flagEdits.set(value, s.flags.includes(value))
    if ((id === 'pick' || (id === 'choose' && target === 'pick')) && s.picks.includes(value)) {
      if (value === '12317') clearNotes()
      previousOffer = null
      hand = []
      autoHand = false
    }
    if (!s.picks.includes(lastAuto)) lastAuto = ''
    if (mode === 'game') {
      inferred = new Set([...inferred].filter((id) => s.picks.includes(id)))
      if (id === 'pick' || (id === 'choose' && target === 'pick'))
        pending = pending.filter((item) => !item.ids.includes(value))
    }
    refresh()
  })
  native.addEventListener('message', (event) => {
    try {
      receive(event.data)
    } catch {
      note = '数据不完整，保留当前页面'
      refresh()
      send('invalid')
    }
  })
  HexDesk.connect(send)
  render()
  refresh()
  send('ready')
})()
