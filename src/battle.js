'use strict'
function ranked(t = s.rarity) {
  return Object.values(A)
    .filter((x) => !s.picks.includes(x.id) && (!t || x.rarity === t))
    .map((x) => ({ ...x, ...Engine.advice(H[s.hero], x.id, s.picks, s.own, s.style) }))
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
function teamView() {
  const { locked, pool } = s,
    base = Engine.team(locked)
  const examples = !locked.length && !pool.length
  return `<div class="sectionTitle"><h1>这局谁来补位</h1><div class="line">${locked.length ? btn('lineupReport', '带入战报', 'soft') : ''}${examples ? btn('sampleTeam', '试试示例', 'ghost') : btn('emptyTeam', '清空阵容', 'ghost')}${nav({ lock: '锁定英雄', pool: '添加备选' }, s.mode, 'mode')}</div></div>
  <section class="panel lineup"><div class="group"><b>已锁定　${locked.length}/5</b><div class="line">${teamChips(locked, true)}</div></div>
  <div class="group"><b>备选池　${pool.length}/15</b><div class="line">${teamChips(pool, false)}</div></div>
  <div class="summary"><span>阵容覆盖 <b class="gold">${base.score} / 100</b></span>${list(Object.entries(Engine.functions), ([k, v]) => `<span class="${base.count[k] ? 'good' : 'muted'}">${base.count[k] ? '✓ ' + v : '缺' + v}</span>`)}${btn('sources', '怎么算', 'quiet')}</div></section>
  ${pool.length && locked.length < 5 ? planView() : locked.length === 5 ? '<p class="notice">五人已就位。' + teamHint(base) + '</p>' : ''}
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
  const { next, alternatives } = Engine.nextItems(h, s.picks, s.own, s.flags, s.completed)
  const count = s.own.length + s.completed.length
  const builds = h.builds
    .map((b, i) => ({ ...b, i, match: b.items.filter((id) => s.own.includes(id)).length }))
    .sort((a, b) => b.match - a.match)
  const spellList = Object.entries(h.spells)
    .filter((x) => x[1][0] >= 3000)
    .sort((a, b) => b[1][0] - a[1][0])
    .slice(0, 2)
  const fate = `<details class="panel" ${s.picks.includes('3081') ? 'open' : ''}><summary>命运之武器 · 首件参考</summary><div class="plans">${list(h.fate, (x) => `<div>${itemButton(x.item)}<p>${x.style === '不拆' ? '全流派' : x.style} · ${fmt(x.games)} 人次</p></div>`) || '<p>该英雄缺少达标的首件样本。</p>'}</div></details>`
  return `<div class="sectionTitle"><h2>接下来买什么</h2><span class="muted">${s.picks.length ? '结合 ' + s.picks.length + ' 项已选强化' : '结合成装和阵容'}</span></div>
  <section class="nextGear">${list(next, (x, i) => `<article class="panel"><b class="gold">${i === 0 ? '下一件' : '再考虑'}</b>${itemButton(x.id)}<span>${x.reasons.join(' · ')}</span></article>`) || '<p class="hint">' + (count >= 6 ? '已记录六件成装。' : '没有更多适用的装备。') + '</p>'}</section>
  <div class="sectionTitle"><h2>常用三件套</h2><span class="muted">点击装备标记已买 · 再点移除</span></div>
  <section class="plans">${list(
    builds,
    (
      b,
    ) => `<article class="panel build"><div class="spread"><b>${b.match ? '已买 ' + b.match + ' 件' : '路线 ' + (b.i + 1)}</b><span>${fmt(b.games)} 人次</span></div>
    <div class="path">${list(b.items, itemButton)}</div>${b.items.some((i) => Engine.conflicts(i, s.own, s.picks)) ? '<small class="warn">与已购装备互斥，需调整路线。</small>' : ''}
    <small>${h.id === '234' || !b.ordered ? '组合统计，展示顺序供参考' : '按前三件传说装备的顺序统计'}</small></article>`,
  )}</section>
  <div class="line bag"><b>已买 ${count}/6</b>${list(s.completed, (id) => `<span class="good">${Engine.questItems[id]} · 任务完成</span>`)}${list(s.own, (id) => btn('gear:' + id, img('i', id) + I[id].name + ' ×', 'chip'))}${count < 6 ? btn('owned', '＋ 补录装备', 'ghost') : ''}</div>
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
