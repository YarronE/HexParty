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
    overlay = true
  let sample = false,
    saved = null,
    final = null,
    editing = false,
    sampleHud = '',
    hotkey = true,
    unavailable = [],
    gameRound = null,
    flagEdits = new Map()
  let match = null,
    hand = [],
    autoHand = false,
    staged = null,
    frame = 0,
    lastHud = ''
  const known = (group, table) =>
    Array.isArray(group) && group.every((id) => typeof id === 'string' && Object.hasOwn(table, id))
  const control = (id, title, cls = 'quiet') =>
    `<button type="button" data-native="${id}" class="${cls}">${title}</button>`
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
  function advice() {
    if (!match || mode !== 'game') return
    const hero = H[match.hero],
      owns = match.items
    const gear = Engine.alternatives(hero, s.picks, owns, s.flags)
    const core = (hero.builds[0]?.items ?? []).filter(
      (i) => !owns.includes(i) && !Engine.conflicts(i, owns, s.picks),
    )
    const specific = gear.find(
      (x) => x.n > 0 && x.reasons.some((r) => r !== '常见成装') && !core.includes(x.id),
    )
    const primary = core[0] ?? gear[0]?.id
    const secondary =
      specific?.id !== primary && specific?.id && !Engine.conflicts(specific.id, [...owns, primary], s.picks)
        ? specific.id
        : (core[1] ??
          gear.find((x) => x.id !== primary && !Engine.conflicts(x.id, [...owns, primary], s.picks))?.id)
    const build = [primary, secondary]
      .filter(Boolean)
      .map((id) => I[id].name)
      .join('  /  ')
    const rows = hand.length === 3 ? hand.map((id) => Engine.advice(hero, id, s.picks, owns, s.style)) : []
    const top = [...rows].sort((a, b) => b.rank - a.rank)[0]
    const cards = rows.map((x) => ({
      title: A[x.id].name,
      tag: !x.n
        ? '暂无样本'
        : x.low
          ? '样本少'
          : x.label + ' · ' + (x.n >= 10000 ? (x.n / 10000).toFixed(1) + ' 万' : fmt(x.n)) + '人次',
      reason:
        x.link || x.label === '已有装备'
          ? x.note
          : A[x.id].text +
            (x.note &&
            !x.note.startsWith('按触发条件') &&
            x.note.length + A[x.id].text.length < 34 &&
            !A[x.id].text.includes('适合')
              ? x.note
              : ''),
      highlight: x === top && !x.low && x.link >= 0 && x.n > 0,
    }))
    const hud = {
      hero: hero.name,
      ally: profile(match.allies, true),
      enemy: profile(match.enemies, false),
      build: build || '已覆盖常用成装',
      cards,
    }
    const key = JSON.stringify([frame, hud])
    if (key !== lastHud) {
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
      ? (mode === 'draft'
          ? control('play', '进入对局', 'soft')
          : game
            ? control('reroll', '重掷示例') +
              control('hudPreview', '看悬浮窗', 'ghost') +
              control('finish', '模拟结算', 'soft')
            : '') + control('exit', '退出演示', 'ghost')
      : ''
    const controls = sample
      ? tests
      : (mode === 'idle' || mode === 'report' ? control('preview', '体验一局', 'ghost') : '') +
        control('toggle', '悬浮窗 ' + (overlay ? '开' : '关'), overlay ? 'hp-switch' : 'ghost') +
        control('pause', paused ? '恢复识别' : '暂停识别', paused ? 'soft' : 'quiet')
    const showStatus = sample ? '演示 · ' + note : paused ? '已暂停 · 可手动查询' : note
    const roster = game
      ? `<div class="wrap hp-teams">${lineup('我方', match.allies, true)}${lineup('对方', match.enemies, false)}</div>`
      : ''
    const keysMissing =
      unavailable.length && game ? ' · 快捷键 ' + unavailable.join('、') + ' 被占用，可在主窗补录' : ''
    const extra =
      game && hand.length === 3
        ? sample && warning.includes('未通过')
          ? ' · 预设三张'
          : ' · 已识别三张'
        : ''
    bar.innerHTML = `<div class="hp-top"><div class="wrap hp-tools">
      <div class="hp-status ${sample || paused ? 'hp-off' : ''}" role="status"><i></i><span>${esc(showStatus + extra + keysMissing)}</span>
      ${warning && game ? `<small class="${warning === '本机识别自检通过' ? 'good' : 'warn'}">${esc(warning)}</small>` : ''}</div>
      <div class="hp-actions">${staged ? control('openReport', '查看本局战报', 'soft') : ''}${controls}${control('help', '使用说明')}</div>
      </div>${roster}</div>`
    advice()
  }
  function updateScreen(top = false) {
    render(top)
    refresh()
  }
  function clearGame() {
    gameRound = null
    flagEdits = new Map()
    hand = []
    match = null
    autoHand = false
    warning = lastHud = ''
    sampleHud = ''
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
    const source = {
      history: '本局战绩',
      result: '本局结算',
      event: '局末快照',
      recent: '最近完整快照 · 可能缺少末段数据',
      interrupted: '连接中断 · 暂存快照',
    }[result.source]
    mode = 'report'
    match = null
    hand = []
    warning = ''
    note = source + (result.source === 'interrupted' ? ' · 还未确认结束' : ' · 已生成战报')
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
  function receive(data) {
    if (data.kind === 'settings') {
      overlay = data.overlay
      hotkey = data.hotkey
      unavailable = data.unavailable || []
      paused = data.paused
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
      saved = { state: structuredClone(s), mode, note, final, editing, staged, gameRound, flagEdits }
      clearGame()
      if (pop.open) pop.close()
      sample = true
      mode = 'idle'
      loadPlayers([])
      return
    }
    if (data.kind === 'demoExit') {
      if (!sample) return
      if (pop.open) pop.close()
      clearGame()
      sample = false
      Object.assign(s, saved.state)
      ;({ mode, note, final, editing, staged, gameRound, flagEdits } = saved)
      saved = null
      updateScreen(true)
      return
    }
    if (data.kind === 'previewImage') {
      if (sample && data.frame === frame) sampleHud = data.image
      return
    }
    if (sample !== !!data.preview || (paused && !sample)) return
    if (data.kind === 'vision') {
      warning = data.status
      refresh()
      return
    }
    if (data.kind === 'status') {
      if (mode === 'report' && final && !data.status.includes('无法评分')) return
      note = data.status
      if (mode === 'draft' || mode === 'game') {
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
      if (gameRound !== null && data.round !== gameRound) return
      gameRound = data.round
      return receiveReport(data)
    }
    if (data.kind === 'draft') {
      if (!H[data.hero] || !known(data.allies, H) || !known(data.bench, H)) return
      const first = mode !== 'draft'
      mode = 'draft'
      staged = final = gameRound = null
      note = data.status + ' · 当前 ' + H[data.hero].name
      Object.assign(s, {
        hero: data.hero,
        locked: data.allies,
        pool: [data.hero, ...data.bench],
        mode: 'pool',
        offer: [],
        own: [],
        picks: [],
        flags: [],
        teamFilter: '',
        role: '',
      })
      if (first) s.view = 'team'
      updateScreen(first)
      return
    }
    if (data.kind === 'start' || data.kind === 'live') {
      if (!H[data.hero] || !known(data.allies, H) || !known(data.enemies, H) || !known(data.items, I)) return
      const first = gameRound !== data.round || s.hero !== data.hero
      if (first) {
        gameRound = data.round
        flagEdits = new Map()
        staged = null
        hand = []
        lastHud = warning = ''
        final = null
        autoHand = false
        Object.assign(s, {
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
      if (mode === 'report' && !editing) {
        s.view = 'aug'
        final = staged = null
        loadPlayers([])
      }
      mode = 'game'
      match = data
      frame = data.frame
      note = data.status
      Object.assign(s, { locked: [...data.allies], pool: [], own: [...data.items] })
      if (first || ['items', 'aug', 'team'].includes(s.view)) render(first)
      refresh()
      return
    }
    if (mode !== 'game') return
    if (data.kind === 'cards' && known(data.cards, A) && [0, 3].includes(data.cards.length)) {
      hand = data.cards
      if (sample) sampleHud = ''
      frame = data.frame
      warning = ''
      if (autoHand || hand.length) s.offer = hand.filter((id) => !s.picks.includes(id))
      autoHand = hand.length === 3
      if (autoHand && !pop.open && s.view !== 'recap') s.view = 'aug'
      if (s.view === 'aug' && !pop.open) render(autoHand)
      refresh()
    }
    if (data.kind === 'remember' && hand[data.index]) {
      addPicked(hand[data.index])
      hand = []
      autoHand = false
      updateScreen()
    }
  }
  bar.addEventListener('click', (event) => {
    const id = event.target.closest('[data-native]')?.dataset.native
    if (!id) return
    if (id === 'help')
      return modal(
        '自动识别与隐私',
        `<article>
      <h3>开始一局</h3><p>客户端可用时，选人页会同步队友和备选。进入海克斯大乱斗后，助手读取本人英雄、双方公开阵容和已有成装。推荐来自离线资料，不显示强化胜率。</p>
      <h3>游戏悬浮窗</h3><p>用无边框或窗口模式。游戏在前台时，只读取三张牌的标题区域，连续两次认出同一组才显示。浮窗可直接点穿，切出游戏自动隐藏。独占全屏、遮挡或四选一可能无法显示。</p>
      <p>${hotkey ? '按 Ctrl + Shift + H 开关悬浮窗。' : '开关快捷键已被占用，请用上方按钮。'} 选牌时可按 Ctrl + Shift + 1、2、3 记录左、中、右的选择，按键只记在助手里。${unavailable.length ? '当前不可用的数字键有 ' + unavailable.join('、') + '。' : ''}也可以回主窗补录。助手不会替你操作游戏。</p>
      <h3>赛后战报</h3><p>优先获取本局结算。没有详细结果时显示局末快照，连接中断后暂存的快照可能缺最后几秒。第一位是你，默认隐藏昵称。只有主动保存或复制才会导出。</p>
      <h3>本机权限</h3><p>只读本机游戏接口与客户端连接文件。截图在内存中识别，不保存原图、昵称、连接凭据或战绩，不上传。暂停会停止读取。独立项目，尚未通过官方登记或国服实战验证。</p></article>`,
      )
    if (id === 'hudPreview') {
      if (!sampleHud) return tell('正在绘制示例浮窗，请稍候')
      modal(
        '游戏悬浮窗预览 · 模拟对局',
        `<img class="hp-preview" alt="示例阵容、装备和三张强化的悬浮窗" src="data:image/png;base64,${sampleHud}"><p>左上角看阵容和出装，三张提示与选牌顺序一致。按 Ctrl + Shift + H 隐藏。</p>`,
      )
      return
    }
    if (id === 'openReport' && staged && mode === 'report' && staged.round === gameRound) {
      if (confirm('用自动生成的本局战报替换当前战绩表？')) receiveReport(staged, true)
      return
    }
    send(id)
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
      const [id] = action.split(':')
      if (['edit', 'score', 'demo', 'import', 'lineupReport', 'player', 'clearPlayer'].includes(id))
        editing = true
      if (id === 'reset' || id === 'clearForm')
        queueMicrotask(() => {
          if (!s.report && !s.players.some((r) => r.hero || r.name)) editing = false
        })
      if (mode === 'game' && ['heroPick', 'use', 'reset'].includes(id)) {
        event.preventDefault()
        event.stopPropagation()
        return tell('正在跟随本局英雄。先暂停识别即可手动切换。')
      }
      if (['pick', 'unpick', 'style', 'issue', 'choose', 'gear'].includes(id))
        queueMicrotask(() => {
          if (id === 'issue' && mode === 'game') {
            const key = action.split(':')[1]
            flagEdits.set(key, s.flags.includes(key))
          }
          if (id === 'pick' && s.picks.includes(action.split(':')[1])) {
            hand = []
            autoHand = false
          }
          refresh()
        })
    },
    true,
  )
  native.addEventListener('message', (event) => {
    try {
      receive(event.data)
    } catch {
      note = '数据不完整，保留当前页面'
      refresh()
      send('invalid')
    }
  })
  refresh()
  send('ready')
})()
