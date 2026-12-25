'use strict'
function ranked(t = s.rarity) {
  const threats = knownThreats()
  return Object.values(A)
    .filter((x) => !s.picks.includes(x.id) && (!t || x.rarity === t))
    .map((x) => ({ ...x, ...Coach.augment(H[s.hero], x.id, s.picks, s.own, s.style, threats) }))
    .sort((a, b) => b.rank - a.rank || b.n - a.n)
}
function cardSignal(a, compact = false) {
  return [
    !a.n ? '暂无样本' : a.low ? '样本少' : '',
    a.link < 0 || (!compact && !a.branch && (a.link || a.counter || a.label === '已有装备' || a.label === '暴击搭配')) ? a.label : '',
  ].filter(Boolean).join(' · ')
}
function card(a, idx, best, preview) {
  if (!a) return btn('offer:' + idx, '<span>＋</span>添加第 ' + (idx + 1) + ' 张', 'blankCard')
  const highlight = a.id === best && a.n > 0 && !a.low && a.link >= 0 && (preview || s.offer.length > 1)
  const sample = a.n ? fmt(a.n) + ' 人次' : '暂无样本'
  const signal = cardSignal(a)
  const explained = a.link || a.counter || !['已有装备', '暴击搭配'].includes(a.label)
  const note = explained && (a.specific || a.counter) ? a.note : ''
  return `<article class="card ${a.rarity} ${highlight ? 'best' : ''}" aria-label="${highlight ? '首选，' : ''}${a.name}，${tier[a.rarity]}，${sample}">
    <div class="cardHead"><div class="sigil" title="${tier[a.rarity]} · ${sample}">${img('a', a.id)}</div><div>
    <h3${a.tooltip ? ' title="' + esc(a.tooltip) + '"' : ''}>${a.name}</h3><div class="card-meta"><span class="tier">${tier[a.rarity]}</span>${signal ? `<b class="${a.low || a.link < 0 ? 'warn' : 'good'}">${signal}</b>` : ''}</div></div>
    ${!preview ? btn('removeOffer:' + a.id, '×', 'close', `aria-label="移除候选${a.name}"`) : ''}</div>
    <div class="detail"${!explained ? ` title="${esc(a.note)}"` : ''}><p>${a.text}</p>${note ? `<p class="${a.link < 0 ? 'warn' : a.link > 0 || a.branch || a.counter ? 'good' : 'muted'}">${note}</p>` : ''}</div>
    <div class="actions">${btn('pick:' + a.id, '记为已选', highlight ? 'primary' : 'soft', s.picks.length >= 6 ? 'disabled' : '')}${btn(preview ? 'compare:' + a.id : 'offer:' + idx, preview ? '加入比较' : '换一张', 'ghost')}</div></article>`
}
function augmentView() {
  const path = Engine.branch(H[s.hero], s.picks, s.own, s.style, knownThreats())
  const sources = path && [...path.cards.map((id) => A[id].name), ...path.items.map((id) => I[id].name)]
  const preview = !s.offer.length
  const ranks = ranked(),
    all = ranked('')
  const cards = preview ? ranks.slice(0, 3) : Array.from({ length: Math.max(3, s.offer.length) }, (_, i) => i).map((i) => all.find((x) => x.id === s.offer[i]))
  const best = [...cards].filter(Boolean).sort((a, b) => b.rank - a.rank)[0]
  return `<div class="sectionTitle augHead"><div class="line"><h2>${preview ? '推荐强化' : '本轮候选'}</h2>${nav({ attack: '普攻', spell: '技能', guard: '前排', help: '保护' }, s.style === 'auto' ? Engine.natural(H[s.hero]) : s.style, 'style')}</div>
  <div class="line">${s.offer.length ? btn('clearOffer', '清空候选', 'quiet') : ''}${s.offer.length < 4 ? btn('offer:' + s.offer.length, preview ? '＋ 输入候选' : s.offer.length === 3 ? '＋ 第四张' : '＋ 添加候选', s.offer.length === 3 ? 'ghost' : 'primary') : ''}</div></div>
  ${path ? `<p class="hint branch" title="${esc(sources.join(' · '))}"><b class="${path.conflict ? 'warn' : 'good'}">${esc(path.title)}</b>　${esc(path.hint)}</p>` : ''}
  <section class="cards${cards.length === 4 ? ' four' : ''}">${list(cards, (a, i) => card(a, i, best?.id, preview))}</section>
  ${!preview && s.offer.length >= 3 && (!best?.n || best.low || best.link < 0) ? '<p class="warn">样本不足或搭配冲突，可考虑重掷。</p>' : ''}
  ${s.picks.some((i) => ['12317', '1237', '1238', '1243'].includes(i)) ? '<p class="notice">随机结果待确认，可补录实际强化。</p>' : ''}
  <div class="sectionTitle tableHead"><div class="line"><h2>强化一览</h2>${searchBox('filter', '名称、效果或首字母', s.filter)}</div>${nav({ '': '全部', silver: '白银', gold: '黄金', prismatic: '棱彩' }, s.rarity, 'tier')}</div>
  <div id="augRows">${augRows()}</div>`
}
function augRows() {
  const rows = ranked().filter((x) => Engine.matches(x, s.filter))
  if (s.sort === 'count') rows.sort((a, b) => b.n - a.n)

  const per = 12,
    pages = Math.ceil(rows.length / per)
  const head = (id, label) =>
    btn('sort:' + id, label + (s.sort === id ? ' ↓' : ''), s.sort === id ? 'good' : 'quiet')
  return `<div class="table">
  <div class="arow th">${head('fit', '推荐顺序')}<span>效果</span><span>适合打法</span>${head('count', '持有人次')}<span>本轮候选</span></div>
  ${list(
    rows.slice(s.page * per, s.page * per + per),
    (
      a,
    ) => `<div class="arow"><div class="line ${a.rarity}">${img('a', a.id, 'mini')}<div><b>${a.name}</b><small class="tier">${tier[a.rarity]}</small></div></div>
  <div class="meaning"${a.tooltip ? ' title="' + esc(a.tooltip) + '"' : ''}>${a.text}${a.specific || a.counter ? `<small class="${a.link < 0 ? 'warn' : 'good'}">${a.note}</small>` : ''}</div><b class="${a.link < 0 ? 'warn' : ''}">${a.label}</b><span class="muted">${a.n ? fmt(a.n) : '—'}${a.n && a.low ? '<small class="warn">样本少</small>' : ''}</span>
  ${s.offer.includes(a.id) ? btn('removeOffer:' + a.id, '已加入', 'soft') : btn('compare:' + a.id, '＋ 比较', 'ghost', s.offer.length >= 4 ? 'disabled' : '')}</div>`,
  )}
  ${!rows.length ? '<div class="nothing">没有匹配的强化。' + btn('resetFilter', '清空筛选', 'ghost') + '</div>' : ''}</div>
  <div class="spread pagination"><small>共 ${rows.length} 项 · 按结算持有次数统计 · 含随机获得</small><div class="line">${btn('page:-1', '上一页', 'ghost', s.page ? '' : 'disabled')}${pages ? s.page + 1 : 0} / ${pages}${btn('page:1', '下一页', 'ghost', s.page + 1 < pages ? '' : 'disabled')}</div></div>`
}
function teamChips(ids) {
  return (
    list(ids, (id) => btn('drop:' + id, img('h', id) + H[id].name + ' ×', 'chip')) ||
    '<span class="muted" aria-hidden="true">—</span>'
  )
}
function draftChoices() {
  const offered = s.draftOffers.length ? s.draftOffers : s.pool
  if (!offered.length || s.locked.length >= 5) return ''
  const current = s.draftCurrent && offered.includes(s.draftCurrent) ? s.draftCurrent : ''
  const shown = Coach.shortlist(s.locked, offered, current)
  if (!shown.length) return ''
  const heading = s.draftOffers.length ? '这轮选谁' : current ? '留谁，换谁' : '从备选里选谁'
  return `<section class="draft-advice"><div class="spread"><h2>${heading}</h2>
    ${s.locked.length ? '' : '<small>队友未定，按样本胜率排序</small>'}</div>
    <div class="draft-list">${list(shown, (row, i) => {
      const status = row.current ? i === 0 ? '保留' : '当前' : i === 0 ? '优先考虑' : ''
      const reason = s.locked.length ? row.reason : H[row.id].roles.map(abbr).join(' / ')
      return `<article class="draft-option ${!i ? 'leading' : ''}">${img('h', row.id)}
        <div><div class="line"><b>${H[row.id].name}</b>${status ? '<strong>' + status + '</strong>' : ''}</div>
        <span>${reason}</span>${row.trade ? '<small>' + row.trade + '</small>' : ''}</div>
        <span class="draft-rate" title="样本胜率" aria-label="样本胜率 ${pct(row.pct)}">${pct(row.pct)}</span></article>`
    })}</div></section>`
}

let observedHero = ''
function scoutDialog(hero) {
  if (!opponents().some((r) => r.hero === hero)) return
  observedHero = hero
  modal((H[hero]?.name || '对方') + ' · 补录',
    searchBox('scoutQuery', '搜索装备或强化', '') +
    '<p class="hint">补录保留至本局结束，售出或转换后请移除。</p><div id="scoutChoices" class="choices"></div>', 'scoutQuery')
  scoutRows('')
}
function scoutRows(q) {
  const row = opponents().find((r) => r.hero === observedHero)
  if (!row) return
  const candidates = [['augments', A, '强化', 'a'], ['items', I, '装备', 'i']]
    .flatMap(([kind, table, label, icon]) => Object.values(table).filter((x) => Engine.matches(x, q))
      .map((x) => ({ ...x, kind, label, icon })))
    .sort((a, b) => Number(b.name === q) - Number(a.name === q) || Number(b.name.startsWith(q)) - Number(a.name.startsWith(q)))
  $('scoutChoices').innerHTML = list(candidates.slice(0, 50), (x) =>
    btn('observe:' + row.hero + ':' + x.kind + ':' + x.id,
      img(x.icon, x.id) + '<span>' + esc(x.name) + '<small>' + x.label + '</small></span>',
      'pickHero', row[x.kind].includes(x.id) ? 'disabled' : '')) || '<p class="muted">没有匹配项。</p>'
}

function boardView() {
  const marks = shownMarks()
  if (!marks.length && !s.dismissed.length) return ''
  return `<div class="seen-marks"><b>图标推断</b>
    ${list(marks, ({ row, ids, key }) => {
      const label = ids.length === 1 ? A[ids[0]].name : '同图 ' + ids.length + ' 项'
      const title = '对方第' + (row + 1) + '行，' + ids.map((id) => A[id].name).join(' / ') +
        (ids.length > 1 ? '，只计共同效果' : '')
      return btn('dismissMark:' + key, img('a', ids[0]) + '第' + (row + 1) + '行 · ' + esc(label) + ' ×',
        'chip', 'title="' + esc(title) + '" aria-label="忽略' + esc(title) + '"')
    })}${s.dismissed.length ? btn('restoreMarks', '恢复忽略的图标', 'quiet') : ''}</div>`
}
function counterView(responses) {
  const rows = opponents()
  const haveRoster = rows.some((r) => r.hero)
  const observed = rows.some((r) => r.items.length || r.augments.length) || shownMarks().length
  const chips = (row, kind, added) => list(added, (id) => {
    const table = kind === 'items' ? I : A
    return btn('forgetFact:' + row.hero + ':' + kind + ':' + id, esc(table[id].name) + ' ×', 'chip',
      'title="移除补录" aria-label="移除补录的' + esc(table[id].name) + '"')
  })
  return `<section class="counter-view">
    <div class="spread"><h2>对手</h2>
      ${haveRoster ? (observed ? '' : '<small>暂无装备或强化记录</small>') : btn('inspect:', '＋ 补录装备或强化', 'ghost')}</div>
    ${haveRoster || observed ? `<div class="opponents${haveRoster ? '' : ' anonymous'}">${list(rows, (r) => {
      const auto = r.liveItems.length || r.knownCards.length
      const manual = r.addedCards.length || r.addedItems.length
      return `<div>${r.hero ? btn('inspect:' + r.hero, img('h', r.hero) + '<b>' + H[r.hero].name + '</b><span aria-hidden="true">＋</span>', 'inspect',
        'aria-label="补录' + H[r.hero].name + '的装备或强化" title="补录装备或强化"') : ''}
        ${auto ? `<div class="foe-icons">${list(r.liveItems, (id) => '<span title="' + esc(I[id].name) + '" role="img" aria-label="' + esc(I[id].name) + '">' + img('i', id) + '</span>')}
        ${list(r.knownCards, (id) => '<span title="' + esc(A[id].name) + '" role="img" aria-label="' + esc(A[id].name) + '">' + img('a', id) + '</span>')}</div>` : ''}
        ${manual ? '<div class="foe-manual"><small>补录</small>' + chips(r, 'augments', r.addedCards) + chips(r, 'items', r.addedItems) + '</div>' : ''}</div>`
    })}</div>` : ''}
    ${boardView()}
    ${responses.length ? '<div class="answers">' + list(responses, (r) => {
      const examples = r.examples.slice(0, 3).map((e) => (e.visual ? '图标推断 · 第' + (e.row + 1) + '行' : H[e.hero]?.name || '对方') +
        ' · ' + esc(e.name) + (e.manual ? '（补录）' : '')).join('、')
      const action = r.owned ? '已有' + I[r.owned].name : r.answer ? I[r.answer].name : r.suitable ? r.tip : '保留现装'
      return `<div class="answer ${r.muted ? 'dimmed' : ''}"><b>${r.label}</b><div title="${esc(Engine.issues[r.key][1])}">${examples}</div>
        <span>${r.muted ? '已忽略' : action}</span>${btn('muteThreat:' + r.key, r.muted ? '恢复' : '忽略', 'quiet', 'aria-label="' + (r.muted ? '恢复' : '忽略') + r.label + '建议"')}</div>`
    }) + '</div>' : ''}
    </section>`
}
function swapView(move) {
  const old = I[move.out]
  const fresh = I[move.id]
  return `<article class="panel swap"><div class="swap-pair" role="group" aria-label="建议将${old.name}换成${fresh.name}">
    <div>${img('i', move.out)}<b>${old.name}</b></div>
    <span class="gold" aria-hidden="true">→</span><div>${img('i', move.id)}<span><b>${fresh.name}</b>
    <small>总价 ${fmt(fresh.price)} 金币</small></span></div></div>
    <div><strong>${esc(move.why)}</strong>${move.lost ? '<small class="warn">' + esc(move.lost) + '</small>' : ''}</div></article>`
}

function teamView() {
  const { locked, pool } = s,
    base = Engine.team(locked)
  const examples = !locked.length && !pool.length
  return `${draftChoices()}<div class="sectionTitle"><h1>阵容</h1><div class="line">${locked.length ? btn('lineupReport', '带入战报', 'soft') : ''}${examples ? btn('sampleTeam', '试试示例', 'ghost') : btn('emptyTeam', '清空阵容', 'ghost')}${nav({ lock: '锁定英雄', pool: '添加备选' }, s.mode, 'mode')}</div></div>
  <section class="panel lineup"><div class="group"><b>已锁定　${locked.length}/5</b><div class="line">${teamChips(locked)}</div></div>
  <div class="group"><b>备选池　${pool.length}/15</b><div class="line">${teamChips(pool)}</div></div>
  <div class="summary"><span>阵容覆盖 <b class="gold">${base.score} / 100</b></span>${list(Object.entries(Engine.functions), ([k, v]) => `<span class="${base.count[k] ? 'good' : 'muted'}">${base.count[k] ? '✓ ' + v : '缺' + v}</span>`)}${btn('sources', '怎么算', 'quiet')}</div></section>
  ${!s.draftOffers.length && pool.length && locked.length < 5 ? planView() : locked.length === 5 ? '<p class="notice">' + teamHint(base) + '</p>' : ''}
  <div class="sectionTitle tableHead"><div class="line"><h2>英雄推荐</h2>${searchBox('heroes', '英雄、外号或首字母', s.teamFilter)}</div>
  ${nav({ '': '全部', ...Engine.labels }, s.role, 'role')}</div>
  <div id="heroesList" class="heroList">${heroRows()}</div>`
}
function teamHint(team) {
  if (!team.count.front) return '缺少稳定前排，先靠远程技能消耗，等对面交位移。'
  if (!team.count.start) return '主动开团手段少，留控制打反手。'
  if (!team.count.ad || !team.count.ap) return '伤害类型单一，留意对方集中堆抗性。'
  if (!team.count.carry) return '持续输出较少，别跟对面前排打持久战。'
  if (!team.count.peel) return '缺少保护，前排留一个控制给切后排的人。'
  const name = (k) => H[team.ids.find((id) => Engine.profile[id][k])].name
  const starter = name('start')
  const back = team.ids.find((id) => Engine.profile[id].carry && H[id].name !== starter)
  return starter + '找机会先手，' + (back ? H[back].name + '跟进持续输出。' : '队友留控制接第二轮。')
}
function planView() {
  const plans = Engine.plans(s.locked, s.pool)
  return `<div class="sectionTitle"><h2>${plans[0].ids.length < 5 ? '现有英雄组合' : '五人搭配'}</h2></div><div class="plans">${list(
    plans,
    (
      p,
      i,
    ) => `<article class="panel"><div class="spread"><b>${i ? '备选 ' + i : '优先考虑'}</b><strong class="gold">覆盖 ${p.score} 分</strong></div>
  <div class="squad">${list(p.ids, (id) => btn('use:' + id, img('h', id) + '<small>' + H[id].name + '</small>', s.locked.includes(id) ? '' : 'added'))}</div>
  <p>${teamHint(p)}</p>${btn('plan:' + i, '采用组合', 'soft')}</article>`,
  )}</div>`
}
function heroRows() {
  const q = s.teamFilter
  const heroes = Object.values(H)
    .filter((h) => (!s.role || h.roles.includes(s.role)) && Engine.matches(h, q, true))
    .map((h) => {
      const picked = s.locked.includes(h.id) || s.pool.includes(h.id)
      const gain = Engine.gain(s.locked, h.id)
      const rank =
        (q && Engine.keys(h, true).includes(Engine.norm(q)) ? 500 : 0) +
        (picked ? -100 : 0) +
        (h.wins / h.games) * 100 +
        (s.locked.length && s.locked.length < 5 ? gain.gain * 0.63 : 0)
      return { ...h, picked, gain, rank }
    })
    .sort((a, b) => b.rank - a.rank)
  return (
    list(heroes, (h) => {
      const label = h.picked
        ? s.pool.includes(h.id)
          ? '备选中'
          : '已锁定'
        : s.mode === 'lock'
          ? '锁定'
          : '备选'
      return `<article class="heroRow">${btn('use:' + h.id, img('h', h.id), 'face', `aria-label="查看${h.name}的强化和出装" title="查看强化和出装"`)}
    <div><b>${h.name}</b><small title="样本 ${fmt(h.games)} 人次">${h.roles.map(abbr).join(' / ')} · ${pct(h.wins / h.games)}</small>
    ${s.locked.length && s.locked.length < 5 && !h.picked && h.gain.adds.length
      ? '<small class="good">' + h.gain.adds.slice(0, 2).join('、') + '</small>' : ''}</div>
    ${btn((h.picked ? 'drop:' : 'include:') + h.id, label, h.picked ? 'soft' : 'ghost', !h.picked && ((s.mode === 'lock' && s.locked.length >= 5) || (s.mode === 'pool' && s.pool.length >= 15)) ? 'disabled' : '')}</article>`
    }) || '<div class="nothing">没有匹配的英雄。' + btn('resetHeroes', '清空筛选', 'ghost') + '</div>'
  )
}
const types = {
  Damage: '攻击力',
  CriticalStrike: '暴击',
  AttackSpeed: '攻速',
  SpellDamage: '法强',
  Armor: '护甲',
  SpellBlock: '魔抗',
  Health: '生命值',
  Mana: '法力值',
  AbilityHaste: '技能急速',
  ArmorPenetration: '穿甲',
  MagicPenetration: '法穿',
  LifeSteal: '生命偷取',
  NonbootsMovement: '移速',
  OnHit: '攻击特效',
  HealthRegen: '生命回复',
  HealAndShieldPower: '治疗和护盾',
}
function itemButton(id) {
  const x = I[id],
    got = s.own.includes(id)
  return btn(
    'gear:' + id,
    img('i', id) +
      `<div><b>${x.name}</b><small>${got ? '✓ 已买' : x.price ? fmt(x.price) + ' 金币' : '查看装备'}</small></div>`,
    'item ' + (got ? 'owned' : ''),
    `aria-pressed="${got}" title="${got ? '移除' : '记为已买'}${x.name}"`,
  )
}
function itemView() {
  const h = H[s.hero]
  const { next, alternatives, swap, responses, hold, waiting, estimate } = buildAdvice()
  const trade = swap || waiting
  const values = {dps: '普攻秒伤', hit: '单次普攻', spell: '模拟魔伤', shield: '模拟护盾', haste: '技能急速',
    targetArmor: '穿透后护甲', targetMr: '穿透后魔抗', physicalHp: '物理承伤', magicHp: '魔法承伤', mixedHp: '混合承伤'}
  const number = n => fmt(Math.round(n))
  const sample = row => {
    if (!estimate || !row) return ''
    const {before, focus} = estimate
    const keys = focus === 'mixedHp' ? ['physicalHp', 'magicHp'] :
      focus === 'shield' ? ['shield', 'haste'] : [focus, 'mixedHp']
    const display = keys.filter(k => Number.isFinite(before[k]) && Math.round(before[k]) !== Math.round(row.next[k]))
    if (!display.length) return ''
    return `<div class="value-line">${list(display, k => {
      const up = row.next[k] > before[k]
      return `<span>${values[k]} ${number(before[k])} → <b class="${up ? 'good' : 'gold'}">${number(row.next[k])}</b></span>`
    })}</div>`
  }
  function comparison() {
    if (!estimate) return ''
    const {before, level, assumed, targets, gold, limited, partial, focus} = estimate
    const choices = trade ? [trade.value].filter(Boolean) : next.map(x => estimate.measure(x.id)).filter(Boolean)
    const cost = trade?.value
    const amount = cost?.net < 0 ? '找回 ' + fmt(-cost.net) : '需补 ' + fmt(cost?.net || 0)
    const metrics = Object.keys(values).filter(k => Number.isFinite(before[k]) && (k === focus ||
      (k === 'hit' && focus === 'dps') || (focus === 'mixedHp' && ['physicalHp', 'magicHp'].includes(k)) ||
      (k === 'haste' && focus === 'shield') || choices.some(c => Math.round(c.next[k]) !== Math.round(before[k]))))
    const formula = [
      metrics.includes('hit') || metrics.includes('dps') ? '普攻取暴击期望。' : '',
      metrics.includes('spell') ? '魔伤按 200 + 70% 法强。' : '',
      metrics.includes('shield') ? '护盾按 100 + 40% 法强。' : '',
      metrics.includes('mixedHp') ? '承伤为满血可承受的减伤前伤害，混合按物理和魔法各半。' : '',
    ].join('')
    const model = targets.map(t => (t.hero ? H[t.hero].name + (t.assumed ? '按 ' : ' ') + t.level + ' 级' : '参考目标') +
      ' · 护甲 ' + number(t.armor) + ' / 魔抗 ' + number(t.mr)).join('，')
    const target = targets.length > 1 ? '对方 ' + targets.length + ' 人均值' : model
    return `${cost ? `<div class="value-trade">
      <span>${I[cost.out].name}卖价 ${fmt(cost.sale)} · <b>${amount} 金币</b>${gold === null ? '' : ' · 现有 <span data-wallet>' + fmt(gold) + '</span>'}</span>
      ${sample(cost)}</div>` : ''}
      <details class="value-math"><summary>${assumed ? '按自身 ' : '自身 '}${level} 级估算 · ${target}</summary>
      <table aria-label="装备收益对比"><thead><tr><th>估算项目</th><th>现装</th>${list(choices, row => `<th>${I[row.id].name}</th>`)}</tr></thead>
      <tbody>${list(metrics, key =>
        `<tr><th scope="row">${values[key]}</th><td>${number(before[key])}</td>${list(choices, row => {
          const d = (Math.round(row.next[key]) - Math.round(before[key])) * (key.startsWith('target') ? -1 : 1)
          return `<td class="${d > 0 ? 'good' : d < 0 ? 'gold' : ''}">${number(row.next[key])}</td>`
        })}</tr>`)}</tbody></table>
      ${targets.length > 1 ? '<p>' + model + '。</p>' : ''}
      <p>${choices.length > 1 ? '每件都与现装单独比较。' : ''}${formula}</p>
      <p>计入可见成装、鞋子和穿透，不含散件、任务奖励、被动、强化及模式修正。价格按整件计算。${partial ? '当前版本成长资料不全，已隐藏普攻估算，沿用原排序。' : limited ? '特殊机制未折算，沿用原排序。' : ''}</p></details>`
  }
  const count = Engine.occupied(s.own, s.completed, s.boots)
  const shoe = Object.hasOwn(Engine.boots, s.boots) ? Engine.boots[s.boots] : ''
  const builds = h.builds
    .map((b, i) => ({ ...b, i, match: b.items.filter((id) => s.own.includes(id)).length }))
    .sort((a, b) => b.match - a.match)
  const spellList = Object.entries(h.spells)
    .filter((x) => x[1][0] >= 3000)
    .sort((a, b) => b[1][0] - a[1][0])
    .slice(0, 2)
  const fate = `<details class="panel" ${s.picks.includes('3081') ? 'open' : ''}><summary>命运之武器 · 首件参考</summary><div class="plans">${list(h.fate, (x) => `<div>${itemButton(x.item)}<p>${x.style === '不拆' ? '全流派' : x.style} · ${fmt(x.games)} 人次</p></div>`) || '<p>该英雄缺少达标的首件样本。</p>'}</div></details>`
  return `<div class="sectionTitle"><h2>${count >= 6 ? '满装调整' : '下一件'}</h2></div>
  <section class="nextGear">${swap ? swapView(swap) : list(next, (x, i) => `<article class="panel">
    ${i ? '<small>备选</small>' : ''}${itemButton(x.id)}${x.why && x.why !== '常用路线' ? `<span title="${esc(x.reasons.join(' · '))}">${esc(x.why)}</span>` : ''}${sample(estimate?.measure(x.id))}</article>`) ||
    '<p class="hint">' + (hold || (count >= 6 ? '保留现装' : '没有更多适用的装备。')) + '</p>'}</section>
  ${comparison()}
  <div class="line bag"><b>已买 ${count}/6</b>${shoe ? '<span class="good">' + shoe + '</span>' : ''}${list(s.completed, (id) => `<span class="good">${Engine.questItems[id]} · 任务</span>`)}${list(s.own, (id) => btn('gear:' + id, img('i', id) + I[id].name + ' ×', 'chip', `aria-label="移除已买的${I[id].name}"`))}${count < 6 ? btn('owned', '＋ 补录装备', 'ghost') : ''}</div>
  ${counterView(responses)}
  <div class="sectionTitle"><h2>常用三件套</h2></div>
  <section class="plans">${list(
    builds,
    (
      b,
    ) => `<article class="panel build"><div class="spread"><b>${b.match ? '已买 ' + b.match + ' 件' : '路线 ' + (b.i + 1)}</b><span>${fmt(b.games)} 人次</span></div>
    <div class="path">${list(b.items, itemButton)}</div>${b.items.some((i) => Engine.conflicts(i, s.own, s.picks)) ? '<small class="warn">与已购装备互斥，需调整路线。</small>' : ''}
    ${h.id === '234' || !b.ordered ? '<small>组合统计，顺序不限</small>' : ''}</article>`,
  )}</section>
  ${fate}
  <div class="sectionTitle"><h2>局势装备</h2><div class="seg">${list(Object.entries(Engine.issues), ([id, [name]]) => btn('issue:' + id, name, s.flags.includes(id) ? 'on' : '', `aria-pressed="${s.flags.includes(id)}"`))}</div></div>
  ${s.flags.length ? `<p class="notice">${s.flags.map((i) => Engine.issues[i][1]).join(' ')}</p>` : ''}
  <section class="gearGrid">${list(
    alternatives,
    (x) => `<article class="panel">${itemButton(x.id)}<p class="good">${x.reasons.join(' · ')}</p>
  <small>${I[x.id].tags
    .map((t) => types[t])
    .filter(Boolean)
    .slice(0, 3)
    .join(' / ')}</small>
  <small>${x.n ? '结算持有 ' + fmt(x.n) + ' 人次' + (x.n < 3000 ? ' · 样本少' : '') : '暂无普通持有统计'}</small></article>`,
  )}</section>
  <div class="sectionTitle"><h2>召唤师技能</h2></div><div class="plans">${list(
    spellList,
    ([k, [n, w]]) =>
      `<div class="panel"><b>${k
        .split('+')
        .map((i) => spells[i])
        .join(' + ')}</b><p>${pct(w / n)} 胜率 · ${fmt(n)} 人次</p></div>`,
  )}</div>`
}
