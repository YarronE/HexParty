'use strict'
function ranked(t = s.rarity) {
  const threats = knownThreats()
  return Object.values(A)
    .filter((x) => !s.picks.includes(x.id) && (!t || x.rarity === t))
    .map((x) => ({ ...x, ...Coach.augment(H[s.hero], x.id, s.picks, s.own, s.style, threats) }))
    .sort((a, b) => b.rank - a.rank || b.n - a.n)
}
function card(a, idx, best, preview) {
  if (!a) return btn('offer:' + idx, '<span>＋</span>添加第 ' + (idx + 1) + ' 张', 'blankCard')
  const highlight = a.id === best && a.n > 0 && !a.low && a.link >= 0 && (preview || s.offer.length > 1)
  const note = a.note
  return `<article class="card ${a.rarity} ${highlight ? 'best' : ''}">
    <div class="spread"><span class="tier">${tier[a.rarity]}</span>
    ${!preview ? btn('removeOffer:' + a.id, '×', 'close', `aria-label="移除候选${a.name}"`) : ''}
    ${highlight ? '<span class="hot">' + '更契合' + '</span>' : ''}</div>
    <div class="cardHead"><div class="sigil">${img('a', a.id)}</div><div><h3>${a.name}</h3><div class="numbers"><b class="${a.link < 0 ? 'warn' : 'good'}">${a.label}</b></div>
    <span class="${a.low ? 'warn' : 'muted'}">${a.n ? (a.low ? '样本少 · ' : '') + fmt(a.n) + ' 人次' : '暂未收录'}</span></div></div>
    <div class="detail"><p>${a.text}</p>${note ? `<p class="${a.link < 0 ? 'warn' : a.link > 0 ? 'good' : 'muted'}">${note}</p>` : ''}</div>
    <div class="actions">${btn('pick:' + a.id, '记为已选', highlight ? 'primary' : 'soft', s.picks.length >= 6 ? 'disabled' : '')}${btn(preview ? 'compare:' + a.id : 'offer:' + idx, preview ? '加入比较' : '换一张', 'ghost')}</div></article>`
}
function augmentView() {
  const preview = !s.offer.length
  const ranks = ranked(),
    all = ranked('')
  const cards = preview ? ranks.slice(0, 3) : Array.from({ length: Math.max(3, s.offer.length) }, (_, i) => i).map((i) => all.find((x) => x.id === s.offer[i]))
  const best = [...cards].filter(Boolean).sort((a, b) => b.rank - a.rank)[0]
  return `<div class="sectionTitle augHead"><div class="line"><h2>${preview ? '推荐强化' : '这轮怎么选'}</h2>${nav({ attack: '普攻', spell: '技能', guard: '前排', help: '保护' }, s.style === 'auto' ? Engine.natural(H[s.hero]) : s.style, 'style')}</div>
  <div class="line">${s.offer.length ? btn('clearOffer', '清空候选', 'quiet') : ''}${s.offer.length < 4 ? btn('offer:' + s.offer.length, preview ? '＋ 输入候选' : s.offer.length === 3 ? '＋ 第四张' : '＋ 添加候选', s.offer.length === 3 ? 'ghost' : 'primary') : ''}</div></div>
  <section class="cards${cards.length === 4 ? ' four' : ''}">${list(cards, (a, i) => card(a, i, best?.id, preview))}</section>
  ${!preview && s.offer.length >= 3 && (!best?.n || best.low || best.link < 0) ? '<p class="warn">这组有样本不足或搭配冲突的情况。还有刷新次数时可以再看一组。</p>' : ''}
  ${s.picks.some((i) => ['12317', '1237', '1238', '1243'].includes(i)) ? '<p class="notice">随机强化按选中的牌记录。实际获得的结果还未确认，可在已选强化中补录。</p>' : ''}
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
    ) => `<div class="arow"><div class="line ${a.rarity}">${img('a', a.id, 'mini')}<div><b>${a.name}</b><small class="tier">${tier[a.rarity]}${a.link > 0 ? ' · 有联动' : a.link < 0 ? ' · 注意冲突' : ''}</small></div></div>
  <div class="meaning">${a.text}${a.note ? `<small class="${a.link < 0 ? 'warn' : 'good'}">${a.note}</small>` : ''}</div><b class="${a.link < 0 ? 'warn' : ''}">${a.label}</b><span class="muted">${a.n ? fmt(a.n) : '—'}${a.n && a.low ? '<small class="warn">样本少</small>' : ''}</span>
  ${s.offer.includes(a.id) ? btn('removeOffer:' + a.id, '已加入', 'soft') : btn('compare:' + a.id, '＋ 比较', 'ghost', s.offer.length >= 4 ? 'disabled' : '')}</div>`,
  )}
  ${!rows.length ? '<div class="nothing">没有匹配的强化。' + btn('resetFilter', '清空筛选', 'ghost') + '</div>' : ''}</div>
  <div class="spread pagination"><small>共 ${rows.length} 项 · 按结算持有次数统计 · 含随机获得</small><div class="line">${btn('page:-1', '上一页', 'ghost', s.page ? '' : 'disabled')}${pages ? s.page + 1 : 0} / ${pages}${btn('page:1', '下一页', 'ghost', s.page + 1 < pages ? '' : 'disabled')}</div></div>`
}
function teamChips(ids, lock) {
  return (
    list(ids, (id) => btn('drop:' + id, img('h', id) + H[id].name + ' ×', 'chip')) ||
    `<span class="muted">${lock ? '添加朋友已确定的英雄' : '把能换的英雄放在这里'}</span>`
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
    <small>${s.locked.length ? '根据 ' + s.locked.length + ' 位队友补位' : '队友尚未确定，先看英雄样本'} · 尚未计入敌方</small></div>
    <div class="draft-list">${list(shown, (row, i) =>
      `<div class="draft-option ${!i ? 'leading' : ''}">${img('h', row.id)}
      <div><small>${row.current ? i === 0 ? '可保留' : '当前' : i === 0 ? '优先考虑' : '备选'} · 样本胜率 ${pct(row.pct)}</small>
      <div class="line"><b>${H[row.id].name}</b><span>${row.reason}</span></div>${row.trade ? '<small>' + row.trade + '</small>' : ''}</div></div>`)}</div></section>`
}

let observedHero = ''
function scoutDialog(hero) {
  if (!opponents().some((r) => r.hero === hero)) return
  observedHero = hero
  modal((H[hero]?.name || '对方') + ' · 补充已看见的内容',
    searchBox('scoutQuery', '输入装备或强化名称，按回车添加第一项', '') +
    '<p class="hint">手动记录会保留到本局结束。对方出售装备或转换强化后，可点记录旁边的 × 移除。</p><div id="scoutChoices" class="choices"></div>', 'scoutQuery')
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
  return `<div class="seen-marks"><div class="spread"><b>计分板 · 图标推断</b>
    ${s.dismissed.length ? btn('restoreMarks', '恢复忽略的图标', 'quiet') : ''}</div>
    <small>按对方计分板行号记录。相同图案只考虑共同效果，悬停可看候选。点 × 纠错。</small>
    <div class="line">${list(marks, ({ row, ids, key }) => {
      const label = ids.length === 1 ? A[ids[0]].name : '同图 ' + ids.length + ' 项'
      const title = ids.map((id) => A[id].name).join(' / ')
      return btn('dismissMark:' + key, '第' + (row + 1) + '行 · ' + esc(label) + ' ×',
        'chip', 'title="' + esc(title) + '"')
    })}</div></div>`
}
function counterView(responses) {
  const rows = opponents()
  const automatic = rows.some((r) => r.liveItems.length)
  const cards = rows.some((r) => r.knownCards.length) || shownMarks().length
  const chips = (row, kind, added) => list(added, (id) => {
    const table = kind === 'items' ? I : A
    return btn('forgetFact:' + row.hero + ':' + kind + ':' + id, esc(table[id].name) + ' ×', 'chip',
      'title="移除手动记录"')
  })
  return `<section class="counter-view">
    <div class="spread"><h2>对面怎么打</h2><small>${automatic ? '已同步成装' : '暂无对手成装数据'} · ${cards ? '已识别可见强化' : '未读到对方强化'}</small></div>
    <div class="opponents">${list(rows, (r) =>
      `<div><div class="spread"><b>${r.hero ? img('h', r.hero) + H[r.hero].name : '对方阵容'}</b>${btn('inspect:' + r.hero, '＋ 补充', 'quiet')}</div>
      <div class="foe-icons">${list(r.liveItems, (id) => '<span title="' + esc(I[id].name) + '">' + img('i', id) + '</span>')}
      ${list(r.knownCards, (id) => '<span title="' + esc(A[id].name) + '">' + img('a', id) + '</span>')}
      ${!r.items.length && !r.augments.length ? '<small>暂无记录</small>' : ''}</div>
      ${r.addedCards.length || r.addedItems.length ? '<div class="foe-manual"><small>补录</small>' + chips(r, 'augments', r.addedCards) + chips(r, 'items', r.addedItems) + '</div>' : ''}</div>`)}</div>
    ${boardView()}
    ${responses.length ? '<div class="answers">' + list(responses, (r) => {
      const examples = r.examples.slice(0, 3).map((e) => (e.visual ? '图标推断 · 第' + (e.row + 1) + '行' : H[e.hero]?.name || '对方') +
        ' · ' + esc(e.name) + (e.manual ? '（补录）' : '')).join('、')
      const action = r.owned ? '已有' + I[r.owned].name : r.answer ? '可考虑' + I[r.answer].name : r.suitable ? r.tip : '保持现有路线'
      return `<div class="answer ${r.muted ? 'dimmed' : ''}"><b>${r.label}</b><div>${examples}<small>${Engine.issues[r.key][1]}</small></div>
        <span>${r.muted ? '已忽略' : action}</span>${btn('muteThreat:' + r.key, r.muted ? '恢复' : '忽略', 'quiet')}</div>`
    }) + '</div>' : '<p class="hint">看到明确的回复、双抗、暴击等信息后，这里会列出原因与应对选择。也可补充对方已选的强化。</p>'}
    </section>`
}
function swapView(move) {
  return `<article class="panel swap"><div class="swap-pair">
    <div>${img('i', move.out)}<span><small>可换下</small><b>${I[move.out].name}</b></span></div>
    <span class="gold">→</span><div>${img('i', move.id)}<span><small>可换入 · 总价 ${fmt(I[move.id].price)}</small><b>${I[move.id].name}</b></span></div></div>
    <div><strong>${esc(move.why)}</strong><small>${move.lost ? move.lost + '。' : ''}保留现装也可以。先看商店里的实际差价，再决定是否出售。</small></div></article>`
}

function teamView() {
  const { locked, pool } = s,
    base = Engine.team(locked)
  const examples = !locked.length && !pool.length
  return `${draftChoices()}<div class="sectionTitle"><h1>这局谁来补位</h1><div class="line">${locked.length ? btn('lineupReport', '带入战报', 'soft') : ''}${examples ? btn('sampleTeam', '试试示例', 'ghost') : btn('emptyTeam', '清空阵容', 'ghost')}${nav({ lock: '锁定英雄', pool: '添加备选' }, s.mode, 'mode')}</div></div>
  <section class="panel lineup"><div class="group"><b>已锁定　${locked.length}/5</b><div class="line">${teamChips(locked, true)}</div></div>
  <div class="group"><b>备选池　${pool.length}/15</b><div class="line">${teamChips(pool, false)}</div></div>
  <div class="summary"><span>阵容覆盖 <b class="gold">${base.score} / 100</b></span>${list(Object.entries(Engine.functions), ([k, v]) => `<span class="${base.count[k] ? 'good' : 'muted'}">${base.count[k] ? '✓ ' + v : '缺' + v}</span>`)}${btn('sources', '怎么算', 'quiet')}</div></section>
  ${!s.draftOffers.length && pool.length && locked.length < 5 ? planView() : locked.length === 5 ? '<p class="notice">五人已就位。' + teamHint(base) + '</p>' : ''}
  <div class="sectionTitle tableHead"><div class="line"><h2>英雄推荐</h2>${searchBox('heroes', '名称、外号或首字母', s.teamFilter)}</div>
  ${nav({ '': '全部', ...Engine.labels }, s.role, 'role')}</div>
  <div class="hint">按补位能力和样本胜率排列。点头像查强化与出装，支持用空格分隔多个英雄后按回车。</div><div id="heroesList" class="heroList">${heroRows()}</div>`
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
  return `<div class="sectionTitle"><h2>${plans[0].ids.length < 5 ? '现有英雄组合' : '五人搭配'}</h2><span class="muted">只从备选池补位 · 覆盖分不代表胜率</span></div><div class="plans">${list(
    plans,
    (
      p,
      i,
    ) => `<article class="panel"><div class="spread"><b>${i ? '备选 ' + i : '优先考虑'}</b><strong class="gold">${p.score} 分</strong></div>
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
      return `<article class="heroRow">${btn('use:' + h.id, img('h', h.id), 'face', `aria-label="查看${h.name}的强化"`)}
    <div><b>${h.name}</b><small>${h.roles.map(abbr).join(' / ')} · ${pct(h.wins / h.games)}</small>
    <small class="good">${s.locked.length && s.locked.length < 5 && !h.picked ? h.gain.adds.slice(0, 2).join('、') || '已有相近职责' : fmt(h.games) + ' 人次'}</small></div>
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
  const { next, alternatives, swap, responses, hold } = buildAdvice()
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
  return `<div class="sectionTitle"><h2>${count >= 6 ? '满装以后怎么换' : '接下来买什么'}</h2><span class="muted">${s.picks.length ? '结合 ' + s.picks.length + ' 项已选强化' : '结合成装和阵容'}</span></div>
  <section class="nextGear">${swap ? swapView(swap) : list(next, (x, i) => `<article class="panel"><b class="gold">${i === 0 ? '下一件' : '再考虑'}</b>${itemButton(x.id)}<span>${x.reasons.join(' · ')}</span></article>`) || '<p class="hint">' + (hold || (count >= 6 ? '六个装备格已满。目前没有明显更合适的替换，建议先保留现装。' : '没有更多适用的装备。')) + '</p>'}</section>
  ${counterView(responses)}
  <div class="sectionTitle"><h2>常用三件套</h2><span class="muted">点击装备标记已买 · 再点移除</span></div>
  <section class="plans">${list(
    builds,
    (
      b,
    ) => `<article class="panel build"><div class="spread"><b>${b.match ? '已买 ' + b.match + ' 件' : '路线 ' + (b.i + 1)}</b><span>${fmt(b.games)} 人次</span></div>
    <div class="path">${list(b.items, itemButton)}</div>${b.items.some((i) => Engine.conflicts(i, s.own, s.picks)) ? '<small class="warn">与已购装备互斥，需调整路线。</small>' : ''}
    <small>${h.id === '234' || !b.ordered ? '组合统计，展示顺序供参考' : '按前三件传说装备的顺序统计'}</small></article>`,
  )}</section>
  <div class="line bag"><b>已买 ${count}/6</b>${shoe ? '<span class="good">' + shoe + ' · 已穿戴</span>' : ''}${list(s.completed, (id) => `<span class="good">${Engine.questItems[id]} · 任务完成</span>`)}${list(s.own, (id) => btn('gear:' + id, img('i', id) + I[id].name + ' ×', 'chip'))}${count < 6 ? btn('owned', '＋ 补录装备', 'ghost') : ''}</div>
  ${fate}
  <div class="sectionTitle"><h2>按局势选装备</h2><div class="seg">${list(Object.entries(Engine.issues), ([id, [name]]) => btn('issue:' + id, name, s.flags.includes(id) ? 'on' : '', `aria-pressed="${s.flags.includes(id)}"`))}</div></div>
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
  <p class="hint">普通成装样本 ${fmt(h.equipped)} 人次，已排除部分改变出装的强化。装备持有受经济和时长影响。</p>
  <div class="sectionTitle"><h2>常用召唤师技能</h2></div><div class="plans">${list(
    spellList,
    ([k, [n, w]]) =>
      `<div class="panel"><b>${k
        .split('+')
        .map((i) => spells[i])
        .join(' + ')}</b><p>${pct(w / n)} 胜率 · ${fmt(n)} 人次</p></div>`,
  )}</div>`
}
