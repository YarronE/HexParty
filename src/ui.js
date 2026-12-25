'use strict'
const { heroes: H, augments: A, items: I, meta } = DB
const $ = (id) => rootNode.ownerDocument.getElementById(id)
const rootNode = document.getElementById('root'),
  pop = document.getElementById('dialog'),
  toast = document.getElementById('status')
const emptyScouting = () => ({
  enemies: [], snapshots: [], observations: [], muted: [], explicit: [], board: [], dismissed: [],
  draftCurrent: '', draftOffers: [], firstLegendary: null, level: null, gold: null,
})
const state = {
  ...emptyScouting(),
  style: 'auto',
  view: 'aug',
  hero: '222',
  picks: [],
  boots: '',
  completed: [],
  offer: [],
  own: [],
  flags: [],
  locked: [],
  pool: [],
  mode: 'lock',
  teamFilter: '',
  role: '',
  rarity: '',
  filter: '',
  sort: 'fit',
  page: 0,
  players: Array.from({ length: 5 }, Report.empty),
  total: '',
  win: '胜利',
  demo: false,
  report: null,
  fun: true,
  anon: true,
  seed: 0,
}
const s = state
const tabs = { team: '选人组队', ranked: '排位BP', aug: '海克斯', items: '出装', recap: '赛后战报' }
const tier = { silver: '白银', gold: '黄金', prismatic: '棱彩' }
const spells = {
  1: '净化',
  4: '闪现',
  6: '疾跑',
  7: '治疗术',
  13: '清晰术',
  14: '引燃',
  21: '屏障',
  32: '雪球',
}
const esc = (v) =>
  String(v ?? '').replace(
    /[&<>"']/g,
    (x) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[x],
  )
const fmt = (n) => Number(n).toLocaleString('zh-CN')
const pct = (v) => (v == null ? '—' : (100 * v).toFixed(1) + '%')
const list = (x, fn) => x.map(fn).join('')
const img = (kind, id, cls = '') =>
  `<img class="${cls}" alt="" src="data:image/webp;base64,${ICONS[kind + id]}">`
const btn = (go, title, cls = '', extra = '') =>
  `<button type="button" data-go="${go}" class="${cls}" ${extra}>${title}</button>`
const nav = (items, current, go) =>
  `<div class="seg">${list(Object.entries(items), ([k, v]) => btn(go + ':' + k, v, k === current ? 'on' : '', `aria-pressed="${k === current}"`))}</div>`
const abbr = (role) => Engine.labels[role] || role
const searchBox = (id, place, val = '') =>
  `<label class="search"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><circle cx="10" cy="10" r="6.6"/><path d="m15 15 6 6"/></svg><input type="search" autocomplete="off" id="${id}" aria-label="${place}" placeholder="${place}" value="${esc(val)}"></label>`
const mark = `<svg class="mark" viewBox="0 0 50 50" fill="none" aria-hidden="true"><path d="M25 2 45 13.5v23L25 48 5 36.5v-23Z" stroke="currentColor" stroke-width="2"/><path d="m25 8 4 12 12 5-12 4-4 13-4-13-12-4 12-5Z" fill="currentColor"/><path d="m25 18 5 7-5 7-5-7Z" fill="#083448"/></svg>`
let timer
function tell(t) {
  toast.textContent = t
  toast.classList.add('show')
  clearTimeout(timer)
  timer = setTimeout(() => toast.classList.remove('show'), 3100)
}
function modal(title, html, focusId) {
  pop.innerHTML = `<header><h2 id="modalTitle">${esc(title)}</h2>${btn('close', '×', 'close', 'aria-label="关闭"')}</header><div class="inside">${html}</div>`
  if (!pop.open) pop.showModal()
  if (focusId) $(focusId)?.focus()
}
const legal =
  'HexParty is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc.'
const source = () => `<a href="https://github.com/czgreat/aramhex-data/tree/${esc(meta.ref)}" target="_blank" rel="noopener noreferrer">czgreat / AramHex 数据</a>`
function sources() {
  modal(
    '数据来源与计算方法',
    `<article>
  ${globalThis.HexDesk ? '<section id="feedInfo">' + HexDesk.data.view() + '</section>' : ''}
  <h3>常规海克斯大乱斗 · ${esc(meta.patch)}</h3><p>${source()}，${esc(meta.ref)}。截至 ${esc(meta.at.slice(0,10))}，收录 ${fmt(meta.valid)} 局有效样本，未涵盖全部大区和活动模式。${globalThis.HexDesk ? '打开助手后在局外核对国服版本和数据源，校验通过再使用。' : '此单页使用内置快照，断网可用。'}</p>
  <p>强化只统计结算持有人次，同一人同一项去重。少于 3,000 人次标注样本少，未收录的组合放在末尾。持有人次不等于出现次数，也不能说明胜负。</p>
  <h3>推荐排序</h3><p>基础顺序结合持有人次、打法、装备需求和已有强化。流派判断至少需要两项依据，其中一项为已选强化。优先补足触发条件或关键效果，已有搭配避免重复加分。发生冲突或样本少时不加流派分。</p>
  <h3>排位 BP</h3><p>按内置 16.24 分路和少量兼任位置筛选。只比较当前分路，避开禁用、已锁、队友预选与已知不可选的英雄。结合伤害类型、控制衔接、前后期、开团、反开与常玩排序。仅当可见英雄的合理分路指向同一对手时提示可能的对位。禁用建议还会避开自己的预选和常玩。使用技能和配合规则，不代表胜率。</p>
  <p>点星标设为常玩。只在本机保存主动设置的分路、打法和常玩，在常玩英雄里可重置。示例不会写入偏好。阵容随页面关闭清空。手动补录和建议都不会操作游戏。</p>
  <h3>选人和出装</h3><p>阵容按前排 22、开团 16、保护 12、物理和魔法输出各 13、持续输出 14 计分。双前排和双持续输出各加 5。比较阵容时，英雄平均胜率每高于或低于 50% 一个百分点，排序加或减 1.6 分，最多 8 分。职责按常见打法估计。</p>
  <p>下一件优先考虑强化要求，再结合属性、阵容、已购装备和收益估算。估算只比较给定条件下的数值，未计入全部技能、被动及模式调整，详见出装页。已完成任务的材料、互斥和已购装备会跳过。三件套沿用来源的推荐顺序，优先采用来源定义的高分组，也包括全体或人工复核的路线。普通成装统计仅看至少 300 秒且排除干扰强化后的样本。顺风更容易完成大件，持有次数不能直接说明购买收益。</p>
  <h3>离线与许可</h3><p>${globalThis.HexDesk ? '本机计算。更新只请求公共数据。主动确认 Codex 分析才会通过已登录的本机 Codex 联网处理所列内容。' : '本机运行，刷新会清空本局。点击外部资料才会联网。'}原创代码 MIT，统计经筛选、压缩，沿用 <a target="_blank" rel="noopener" href="https://creativecommons.org/licenses/by-nc/4.0/">CC BY-NC 4.0</a>，须署名、限非商业使用。英雄、装备和强化资料来自 Riot Data Dragon、CommunityDragon 和腾讯，图标经压缩，效果为内置简述。具体以游戏为准。</p>
  <p>独立爱好者项目，未完成官方登记或审核。<a target="_blank" rel="noopener" href="https://github.com/YarronE/HexParty">查看源码</a></p><small>${legal}</small></article>`,
  )
}
const opponents = () => Coach.opponents(s.enemies, s.snapshots, s.observations)
const shownMarks = () => Coach.visibleMarks(s.board, s.dismissed)
const knownThreats = () => Coach.facts(opponents(), shownMarks()).filter((fact) => !s.muted.includes(fact.key))
const buildAdvice = () => Coach.plan(H[s.hero], s.picks, s.own, s.flags, s.completed, s.boots,
  opponents(), s.muted, s.explicit, shownMarks(), s.firstLegendary, { level: s.level, gold: s.gold })
function nextBuy() {
  if (s.view !== 'aug') return ''
  const { next, swap, hold } = buildAdvice()
  const first = swap || next[0]
  const title = swap ? esc(I[swap.out].name) + ' →' : '下一件'
  const label = swap
    ? ' aria-label="建议将' + esc(I[swap.out].name) + '换成' + esc(I[swap.id].name) + '，' + esc(swap.why) + '"'
    : ''
  const content = first
    ? img('i', first.id) + `<span><small>${title}</small><b>${esc(I[first.id].name)}</b>${first.why && first.why !== '常用路线' ? '<em>' + esc(first.why) + '</em>' : ''}</span>`
    : '<span><small>出装</small><b>' + (hold || (Engine.occupied(s.own, s.completed, s.boots) >= 6 ? '装备已满' : '已覆盖常用成装')) + '</b></span>'
  return btn('nextBuy', content + '<i aria-hidden="true"></i>', swap ? 'nextBuy exchange' : 'nextBuy', 'title="查看完整出装建议"' + label)
}
function banner() {
  const h = H[s.hero]
  return `<section class="banner"><div class="wrap ribbon"><div class="hero">${btn('heroPick', img('h', h.id), 'portrait', 'aria-label="切换英雄" tabindex="-1"')}<div><h1>${btn('heroPick', esc(h.name), 'hero-name', 'aria-label="切换英雄，当前' + esc(h.name) + '" title="切换英雄"')}</h1>
  <div class="sub" title="样本 ${fmt(h.games)} 人次">${h.roles.map(abbr).join(' / ')}　胜率 <strong>${pct(h.wins / h.games)}</strong></div></div></div>
  ${nextBuy()}
  <div class="selected"><span>已选 <b>${s.picks.length}</b> / 6</span><div class="line slots">${list(s.picks, (id) => btn('unpick:' + id, img('a', id) + '<i>×</i>', 'slot', `aria-label="移除${A[id].name}" title="移除${A[id].name}"`))}${s.picks.length < 6 ? btn('addPick', '＋', 'slot empty', 'aria-label="补录已选强化"') : ''}</div></div></div></section>`
}
function render(top = false) {
  const math = rootNode.querySelector('.value-math')
  const keep = !top && s.view === 'items' && math?.open
  const focused = keep && math.contains(rootNode.ownerDocument.activeElement)
  rootNode.innerHTML = `<div class="bar"><div class="wrap barRow"><div class="brand">${mark}海克斯开黑局</div>
    <nav aria-label="主菜单">${list(Object.entries(tabs), ([id, name]) => btn('tab:' + id, name, id === s.view ? 'active' : '', id === s.view ? 'aria-current="page"' : ''))}</nav>
    <div class="tools">${globalThis.HexDesk ? HexDesk.tools() : btn('sources', '国服 ' + meta.patch + ' ⓘ', 'quiet')}${window.documentPictureInPicture ? btn('pip', rootNode.ownerDocument === document ? '置顶小窗' : '回到主窗', 'ghost') : ''}</div></div></div>
    ${['aug', 'items'].includes(s.view) ? banner() : ''}
    <main class="wrap">${{ aug: augmentView, team: teamView, ranked: RankPage.view, items: itemView, recap: recapView }[s.view]()}</main>
    <footer class="wrap"><div>${s.view === 'ranked' ? btn('sources', '推荐规则与数据来源', 'quiet') : `<span>统计来自 ${source()} · CC BY-NC 4.0 · ${esc(meta.at.slice(0,10))}</span>${btn('sources', '数据说明', 'quiet')}${btn('reset', '新的一局', 'quiet')}`}</div><small>${legal}</small></footer>`
  const updated = rootNode.querySelector('.value-math')
  if (keep && updated) {
    updated.open = true
    if (focused) updated.querySelector('summary')?.focus({preventScroll:true})
  }
  globalThis.HexDesk?.redrawn()
  if (top) rootNode.ownerDocument.defaultView.scrollTo(0, 0)
}
function switchHero(id, view = 'aug') {
  if (id !== s.hero) {
    if (
      (s.picks.length || s.own.length || s.boots || s.offer.length) &&
      !rootNode.ownerDocument.defaultView.confirm('换英雄将清空当前强化、候选与已购装备。继续吗？')
    )
      return
    Object.assign(s, {
      hero: id,
      ...emptyScouting(),
      style: 'auto',
      picks: [],
      boots: '',
      completed: [],
      offer: [],
      own: [],
      filter: '',
      rarity: '',
      page: 0,
    })
  }
  s.view = view
  pop.close()
  render(true)
}
let target = '',
  targetIndex = 0
function picker(kind, i) {
  target = kind
  targetIndex = i
  const hero = kind === 'hero' || kind === 'player'
  modal(
    hero ? '选择英雄' : kind === 'owned' ? '记录已购装备' : kind === 'pick' ? '补录已选强化' : '选择候选强化',
    searchBox(
      'picker',
      hero ? '英雄、外号或首字母' : kind === 'owned' ? '输入装备名' : '名称、效果或首字母',
    ) +
      (kind === 'offer' ? '<p class="hint" id="fast">可连续选择，或用空格分隔两到四个名字后按回车。</p>' : '') +
      '<div id="choices" class="choices"></div>',
    'picker',
  )
  pickerRows('')
}
function pickerRows(q) {
  const isHero = target === 'hero' || target === 'player',
    isItem = target === 'owned'
  if (target === 'offer' && cardTokens(q).length > 1) {
    const found = resolveCards(q)
    $('choices').innerHTML = found
      ? btn('batch', found.map((id) => A[id].name).join(' / ') + ' · 比较', 'primary')
      : '<p class="warn">请填两到四个不同的强化，重名时用完整名称。</p>'
    return
  }
  const items = isHero
    ? Object.values(H).sort((a, b) => a.rank - b.rank)
    : isItem
      ? Object.values(I)
      : ranked('')
  const html = list(
    items
      .filter((x) => (isItem ? x.name.includes(q) : Engine.matches(x, q, isHero)))
      .sort((a, b) => Number(b.name === q) - Number(a.name === q)),
    (x) => {
      const used = isItem
        ? s.own.includes(x.id)
        : !isHero && (s.picks.includes(x.id) || (target === 'offer' && s.offer.includes(x.id)))
      return btn(
        'choose:' + x.id,
        img(isHero ? 'h' : isItem ? 'i' : 'a', x.id) + esc(x.name),
        'option',
        used ? 'disabled' : '',
      )
    },
  )
  $('choices').innerHTML = html || '<p>没有匹配项，换个关键词试试。</p>'
}
const splitInput = (q) =>
  q
    .trim()
    .split(/[\s,，、/]+/)
    .filter(Boolean)
const spacedNames = Object.values(A).map((a) => a.name).filter((name) => /\s/.test(name))
function cardTokens(q) {
  for (const name of spacedNames) q = q.replaceAll(name, name.replace(/\s/g, ''))
  return splitInput(q)
}
function resolveCards(q) {
  const parts = cardTokens(q)
  const ids = parts.map((part) => {
    const exact = Object.values(A).filter((x) => x.name === part)
    const all = Object.values(A).filter((x) => Engine.keys(x, false).includes(Engine.norm(part)))
    return exact[0]?.id || (all.length === 1 ? all[0].id : null)
  })
  return ids.length >= 2 &&
    ids.length <= 4 &&
    ids.every((i) => i && !s.picks.includes(i)) &&
    new Set(ids).size === ids.length
    ? ids
    : null
}
async function smallWindow() {
  try {
    if (rootNode.ownerDocument !== document) {
      rootNode.ownerDocument.defaultView.close()
      return
    }
    const win = await window.documentPictureInPicture.requestWindow({ width: 478, height: 720 })
    document.querySelectorAll('style,link[rel="stylesheet"]').forEach((el) => {
      const copy = el.cloneNode(true)
      if (el.href) copy.href = el.href
      win.document.head.append(copy)
    })
    win.document.documentElement.lang = 'zh-CN'
    win.document.body.classList.add('pip')
    win.document.body.append(rootNode, pop, toast)
    const back = document.createElement('button')
    back.textContent = '助手已置顶 · 点击收回'
    back.className = 'return'
    back.onclick = () => win.close()
    document.body.append(back)
    win.addEventListener(
      'pagehide',
      () => {
        back.remove()
        document.body.append(rootNode, pop, toast)
        render()
      },
      { once: true },
    )
    render()
  } catch {
    tell('当前浏览器未允许小窗，可用新版 Edge 或 Chrome 打开。')
  }
}
