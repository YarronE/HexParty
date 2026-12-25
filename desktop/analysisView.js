'use strict'
globalThis.HexDesk = (() => {
  let send, session = null, sequence = 0
  const actions = {
    ranked:'排位 BP', team:'选人组队', items:'出装', aug:'海克斯', recap:'赛后复盘', patch:'版本变化',
  }
  const errors = {
    missing:'没有找到签名有效的 Codex。请安装或更新 Windows 版 Codex。',
    login:'请先在本机 Codex 选择用 ChatGPT 登录。',
    version:'请更新本机 Codex，再试一次。',
    limit:'当前订阅额度不足，稍后再试。', timeout:'分析超时，已停止等待。',
    busy:'还有一次分析正在结束，请稍后再试。', invalid:'未能验证分析内容，已忽略这次结果。',
    expired:'预览已过期，请重新打开解读。', input:'缺少可比较的数据。', unavailable:'暂时无法连接 Codex，请检查登录和网络。'
  }
  const tools = () => '<button type="button" data-service="analysis" class="ghost codex-open">Codex 解读</button>' +
    btn('sources',HotData.heading(),'quiet' + (HotData.heading().includes('⚠') ? ' warn' : ''))
  function context(view) {
    if (view === 'patch') return { view }
    if (view === 'ranked') {
      const data = RankPage.snapshot(), plan = RankPage.plan()
      const banning = data.phase === 'ban' && !data.visual
      const candidates = (banning ? plan.banTips : plan.picks).map(x => x.id)
      if (!data.role || !candidates.length) return null
      return { view, role:data.role, style:plan.fallback ? 'auto' : data.style, allies:data.allies, enemies:data.enemies,
        bans:data.bans, candidates, banning }
    }
    if (view === 'recap') {
      if (!s.report?.result?.length) return null
      return {view, outcome:['胜利','失败'].find(w => s.win.startsWith(w)) || '未知',
        rows:s.report.result.map(({hero,k,d,a,hit,tank,save,cc}) => ({hero,k,d,a,hit,tank,save,cc}))}
    }
    if (view === 'team') {
      const pool = s.draftOffers.length ? s.draftOffers : s.pool
      if (!s.locked.length && !pool.length) return null
      return {view, allies:s.locked, pool, candidates:Coach.shortlist(s.locked,pool,s.draftCurrent).map(x => x.id)}
    }
    const build = buildAdvice()
    const gear = build.swap ? [build.swap.id] : build.next.map(x => x.id)
    const opposing = opponents().filter(r => r.hero && (r.items.length || r.augments.length || r.boots))
      .map(({hero,items,augments,boots}) => ({hero,items:items.slice(0,boots ? 5 : 6),augments:augments.slice(0,6),boots}))
    return {view, hero:s.hero, allies:s.locked.filter(i => i !== s.hero), enemies:s.enemies, opposing,
      owned:s.own, boots:s.boots, picked:s.picks, offer:s.offer, gear, sell:build.swap?.out || ''}
  }
  const key = (view, facts) => JSON.stringify([meta.ref,meta.patch,view === 'patch' ? meta.static : null,facts])
  function cancel() {
    if (session) send('analysisCancel',{id:session.id})
    session = null
  }
  function content(text) {
    const el = $('codex-body')
    if (el && pop.open) el.innerHTML = text
  }
  function redrawn() {
    if (!session) return
    if (!pop.open || !$('codex-body')) return cancel()
    const {view, snapshot} = session
    if ((view !== 'patch' && view !== s.view) || key(view, context(view)) !== snapshot) {
      cancel()
      content('<p role="status">当前选择已变化，上一份分析已停用。</p>' +
        '<button type="button" class="ghost" data-service="analysis">查看新选择</button>')
    }
  }
  function begin(view) {
    const facts = context(view)
    if (!facts) return tell(view === 'recap' ? '先生成一份战报。' : view === 'ranked' ? '先选择分路和可选英雄。' : '先加入队友或备选英雄。')
    cancel()
    session = { id:++sequence, view, snapshot:key(view,facts), state:'preview' }
    modal('Codex · ' + actions[view],'<section id="codex-body" aria-live="polite">正在整理本机数据…</section>')
    send('analysisPreview', { id:session.id, context:facts })
  }
  function caption(row) {
    if (row.team) return (row.result || '') + ' · ' + row.team.map(r => r.champion || '队友').join('、')
    if (row.examples) return '对比 ' + row.basePatch + ' · ' + row.examples.length + ' 项属性变化'
    const title = [row.role,row.style,row.hero,row.stage].filter(Boolean).join(' · ')
    const names = row.candidates?.length ? row.candidates : row.choices?.length ? row.choices : row.gear
    return [title,(names || []).join('、')].filter(Boolean).join('　') || '当前阵容'
  }
  function preview(raw) {
    const details = JSON.parse(raw)
    const note = session.view === 'recap' ? '本局英雄和战报数值' : session.view === 'patch' ? '列出的版本差异' :
      session.view === 'ranked' ? '本局分路、打法、阵容、禁用和候选' :
      session.view === 'team' ? '阵容和候选英雄' : '英雄、装备、强化和可见阵容'
    content('<h3>' + esc(caption(details.facts)) + '</h3>' +
      '<p>确认后，本机 Codex 将联网分析' + note + '，使用你的 ChatGPT 订阅额度。</p>' +
      '<details class="fact-preview"><summary>查看发送内容</summary><pre>' + esc(JSON.stringify(details,null,2)) + '</pre></details>' +
      '<div class="analysis-actions">' + btn('close','取消','quiet') +
      '<button type="button" class="primary" data-service="send">用 Codex 分析</button></div>')
  }
  function receive(msg) {
    if (msg.kind === 'feedStatus') { HotData.status(msg); return true }
    if (msg.kind === 'dataPack') {
      const ok = HotData.apply(msg.pack, msg.changes)
      send('dataApplied',{revision:msg.revision,ok})
      if (ok) {
        render()
        if (pop.open && $('feedInfo')) sources()
      }
      return true
    }
    if (msg.kind !== 'analysisPreview' && msg.kind !== 'analysis') return false
    redrawn()
    if (!session || session.id !== msg.id) return true
    if (msg.kind === 'analysisPreview' && session.state === 'preview') {
      session.state = 'confirm'
      preview(msg.facts)
    } else if (msg.kind === 'analysis') {
      session.state = 'complete'
      if (msg.status === 'ok' && msg.text) {
        content('<article class="analysis-note"><h3>' + esc(msg.text.headline) + '</h3><p>' +
          esc(msg.text.why) + '</p><p>' + esc(msg.text.alternative) + '</p></article>' +
          '<small>由 Codex 生成，可能有误。未改变本地推荐。</small>')
      } else content('<p class="warn">' + esc(errors[msg.status] || errors.unavailable) +
        ' 本地推荐仍可用。</p>' + btn('close','返回助手','ghost'))
    }
    return true
  }
  function connect(post) {
    send = post
    document.addEventListener('click', e => {
      const target = e.target.closest('[data-service]')
      if (!target || target.disabled) return
      const command = target.dataset.service
      if (command === 'sync') { target.disabled = true; return send('checkData') }
      if (command === 'auto') return send('toggleData', !HotData.state.autoUpdate)
      if (command === 'analysis' || command === 'patch') return begin(command === 'patch' ? 'patch' : s.view)
      if (command !== 'send') return
      redrawn()
      if (session?.state !== 'confirm' || !pop.open) return
      session.state = 'running'
      content('<div class="spread"><strong>Codex 正在分析…</strong>' + btn('close','取消分析','ghost') + '</div>')
      send('analysisSend', {id:session.id})
    })
    pop.addEventListener('close', () => {
      if (!pop.open) {
        cancel()
        $('codex-body')?.replaceChildren()
      }
    })
  }
  return {connect,receive,tools,redrawn,data:HotData,cancel}
})()
