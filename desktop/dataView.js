'use strict'
// The desktop host owns the downloads. Stage *all* conversions before changing
// the objects already shared by the UI, recommendation engines and overlay.
const HotData = (() => {
  const state = { state: 'bundled', busy: false, autoUpdate: true, cached: false, region: '' }
  const labels = {
    bundled: '使用内置数据', checking: '正在检查国服数据…', current: '已是匹配版本',
    cached: '已加载上次更新', updated: '数据已更新', stopped: '已关闭自动更新',
    recovered: '缓存损坏，已恢复可用版本', game: '本局结束后再检查',
    offline: '暂时连不上数据源，继续使用本地数据', rejected: '数据不兼容或校验失败，已保留原版',
    mismatch: '国服和数据源尚未同步，继续使用本地数据', settingError: '无法保存更新设置',
    unsaved: '当前数据已生效，缓存写入失败'
  }
  const basePatch = meta.patch
  let differences = []
  const stats = ['hp', 'hpperlevel', 'armor', 'armorperlevel', 'spellblock', 'spellblockperlevel',
    'attackdamage', 'attackdamageperlevel', 'attackspeed', 'attackspeedperlevel']
  const integer = (x, min, max) => Number.isSafeInteger(x) && x >= min && x <= max
  const pairs = map => Object.entries(map)
  const known = (key, map) => typeof key === 'string' && Object.hasOwn(map, key)
  const same = (a, b) => Object.keys(a).length === Object.keys(b).length && Object.keys(a).every(id => known(id,b))
  const valid = yes => { if (!yes) throw new Error('Invalid update') }
  function normalize(pack) {
    valid(/^[1-9]\d?\.[1-9]\d?$/.test(pack.patch) && /^\d+\.\d+\.\d+$/.test(pack.version) &&
      pack.version.startsWith(pack.patch + '.') && integer(pack.seq, Number(meta.ref.slice(6)), 999999) &&
      integer(pack.valid, 1, 999999999) && Date.parse(pack.at) >= Date.parse(meta.at) && Date.parse(pack.window) < Date.parse(pack.at))
    valid(same(H, pack.heroes) && same(Combat.items, pack.items) && same(A, pack.tips))
    const heroes = {}, gear = {}, combat = {}, tips = {}, prices = {}
    let games = 0, wins = 0
    for (const id of Object.keys(H)) {
      const h = pack.heroes[id]
      valid(integer(h.games, 1, pack.valid) && integer(h.wins, 0, h.games) && integer(h.rank, 1, Object.keys(H).length) &&
        integer(h.equipped, 0, h.games) && integer(h.range, 50, 1500) &&
        stats.every(k => Number.isFinite(h.stats[k]) && h.stats[k] >= 0 && h.stats[k] <= 2000))
      valid(Object.keys(h.aug).length && pairs(h.aug).every(([i, n]) => known(i, A) && integer(n, 1, h.games)))
      valid(Object.keys(h.gear).length && pairs(h.gear).every(([i, n]) => known(i, I) && integer(n, 1, h.equipped)))
      valid(h.builds.length && h.builds.every(b => b.items.length === 3 && b.items.every(i => known(i, I)) &&
        typeof b.ordered === 'boolean' && integer(b.games, 1, h.games)))
      valid(h.fate.every(b => known(b.item, I) && ['AD', 'AP', '坦克', '不拆'].includes(b.style) && integer(b.games, 1, h.games)))
      valid(pairs(h.spells).every(([k,v]) => /^(1|4|6|7|13|14|21|32)\+(1|4|6|7|13|14|21|32)$/.test(k) &&
        v.length === 3 && integer(v[0], 1, h.games) && integer(v[1], 0, v[0]) && [0,1].includes(v[2])))
      heroes[id] = { games:h.games, wins:h.wins, rank:h.rank, equipped:h.equipped, range:h.range,
        aug:h.aug, gear:h.gear, builds:h.builds, fate:h.fate, spells:h.spells }
      combat[id] = Object.fromEntries(stats.map(k => [k, h.stats[k]]))
      games += h.games
      wins += h.wins
    }
    valid(games === pack.valid * 10 && wins === pack.valid * 5)
    for (const [id, row] of pairs(pack.items)) {
      const parsed = GearValue.parseItem({stats:row.stats, gold:{sell:row.sell}, description:row.description})
      valid(parsed && integer(row.price,1,19999) && parsed.sell <= row.price)
      gear[id] = parsed
      if (known(id, I)) prices[id] = row.price
    }
    for (const [id, tip] of pairs(pack.tips)) {
      valid(typeof tip === 'string' && tip.length <= 512 && !/[<>\0@]/.test(tip))
      tips[id] = tip
    }
    return { heroes, combat, gear, prices, tips, version:pack.version, meta: {
      patch:pack.patch, ref:'data-v' + pack.seq, at:pack.at, window:pack.window, valid:pack.valid,
      checks:Object.fromEntries(pairs(pack.checks).filter(([name]) => name.endsWith('.json'))),
      static:{ heroes:pack.checks.heroes, augments:pack.checks.augments, champions:pack.checks.champions, items:pack.checks.items }
    }}
  }
  function apply(pack, changes = []) {
    let next
    try {
      next = normalize(pack)
      valid(Array.isArray(changes) && changes.length <= 6000 && changes.every(row =>
        (row.kind === 'hero' && known(row.id,H) || row.kind === 'item' && (known(row.id,I) || known(row.id,Engine.boots))) &&
        typeof row.stat === 'string' && /^[\u4e00-\u9fff]{1,16}%?$/.test(row.stat) &&
        Number.isFinite(row.from) && Number.isFinite(row.to) && row.from >= 0 && row.to >= 0))
    } catch { return false }
    differences = changes
    for (const [id, row] of pairs(next.heroes)) Object.assign(H[id], row)
    for (const [id, tip] of pairs(next.tips)) A[id].tooltip = tip
    for (const [id, price] of pairs(next.prices)) I[id].price = price
    Object.assign(Combat,{heroes: next.combat, items: next.gear, version: next.version})
    Object.assign(meta, next.meta)
    Engine.refreshData()
    return true
  }
  function changed() {
    const ids = kind => [...new Set(differences.filter(row => row.kind === kind).map(row => row.id))]
    return {heroes:ids('hero'),items:ids('item')}
  }
  const warning = () => ['mismatch','rejected','unsaved','recovered'].includes(state.state) ||
    (state.region && state.region !== meta.patch)
  function heading() {
    return (warning() ? '本地 ' : '国服 ') + meta.patch + (warning() ? ' ⚠' : ' ⓘ')
  }
  function view() {
    const changes = changed()
    const rows = differences.map(({kind,id,stat,from,to}) => {
      const name = kind === 'hero' ? H[id].name : I[id]?.name || Engine.boots[id]
      const unit = stat.endsWith('%') ? '%' : ''
      return '<tr><th scope="row">' + esc(name) + '</th><td>' + esc(stat.replace('%','')) + '</td><td>' +
        from + unit + ' → <b>' + to + unit + '</b></td></tr>'
    }).join('')
    const note = state.region && state.region !== meta.patch ? '国服 ' + state.region + ' · ' : ''
    return '<div class="spread"><strong>本地 ' + esc(meta.patch) + ' · ' + esc(meta.ref) + '</strong>' +
      '<div class="line"><button type="button" data-service="auto" class="quiet feed-switch" role="switch" aria-checked="' +
      state.autoUpdate + '">自动更新</button><button type="button" class="ghost" data-service="sync" ' +
      (state.busy ? 'disabled' : '') + '>检查更新</button></div></div>' +
      '<p role="status" class="' + (warning() ? 'warn' : 'muted') + '">' + esc(note + labels[state.state]) + '</p>' +
      (changes.heroes.length || changes.items.length ? '<details class="feed-changes"><summary>与内置 ' + basePatch +
        ' 比较 · 英雄 ' + changes.heroes.length + ' · 装备 ' + changes.items.length + '</summary>' +
        '<div class="change-list"><table aria-label="版本数值变化"><tbody>' + rows + '</tbody></table></div>' +
        '<button type="button" class="ghost" data-service="patch">Codex 解读变化</button></details>' : '')
  }
  function status(message) {
    Object.assign(state, message)
    const field = $('feedInfo')
    if (field) field.innerHTML = view()
    const header = rootNode.querySelector('.tools [data-go="sources"]')
    if (header) {
      header.textContent = heading()
      header.classList.toggle('warn', Boolean(warning()))
    }
  }
  return { apply, heading, view, status, state, changed }
})()
