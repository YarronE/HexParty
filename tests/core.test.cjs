const test = require('node:test')
const strict = require('node:assert/strict')
const fs = require('node:fs')
const vm = require('node:vm')
const ctx = vm.createContext({})
for (const f of ['data/DB', 'data/ICONS', 'src/engine', 'src/report'])
  vm.runInContext(fs.readFileSync(f + '.js', 'utf8'), ctx)
const { DB, ICONS, Engine: E, Report: R } = vm.runInContext('({DB,ICONS,Engine,Report})', ctx)
const { heroes: H, augments: A, items: I } = DB
const heroes = Object.values(H)
test('normal data-v29 sample counts, no augment outcomes', () => {
  strict.equal(DB.meta.ref, 'data-v29')
  strict.equal(DB.meta.valid, 64451257)
  strict.equal(heroes.length, 173)
  strict.equal(
    heroes.reduce((s, h) => s + h.games, 0),
    DB.meta.valid * 10,
  )
  strict.equal(
    heroes.reduce((s, h) => s + h.wins, 0),
    DB.meta.valid * 5,
  )
  strict.equal(heroes.flatMap((h) => h.builds).length, 514)
  strict.equal(heroes.filter((h) => h.fate.length).length, 172)
  strict.equal(heroes.flatMap((h) => Object.keys(h.aug)).length, 25674)
  strict.equal(Object.keys(A).length, 238)
  strict.equal(Object.keys(I).length, 108)
  for (const a of Object.values(A)) {
    strict.ok(a.text && !/[${}]/.test(a.text))
    strict.ok(['gold', 'silver', 'prismatic'].includes(a.rarity))
    strict.ok(E.matches(a, a.name))
    strict.ok(ICONS['a' + a.id])
  }
  for (const h of heroes) {
    strict.ok(ICONS['h' + h.id])
    for (const [id, n] of Object.entries(h.aug)) {
      strict.ok(A[id] && Number.isInteger(n) && n > 0 && n <= h.games)
    }
    for (const [id, n] of Object.entries(h.gear)) strict.ok(I[id] && n <= h.equipped)
    for (const b of h.builds) strict.ok(b.items.length === 3 && b.items.every((i) => I[i]) && !('wins' in b))
    for (const x of h.fate) strict.ok(I[x.item] && !('wins' in x))
  }
  for (const id of Object.keys(I)) strict.ok(ICONS['i' + id])
})
test('all descriptions preserve the full source line including skill letters and spaces', () => {
  const lines = fs.readFileSync('tools/effects.txt', 'utf8').trim().split(/\r?\n/)
  const catalog = Object.values(A).map((a) => a.id + ' ' + a.text)
  strict.deepEqual(catalog.sort(), lines.sort())
})
test('all heroes: finite recommendations, availability, alternatives and team limits', () => {
  for (const h of heroes) {
    strict.ok(E.paths[E.natural(h)])
    for (const id in A) {
      const a = E.advice(h, id, [], [])
      strict.ok(a.note && a.label && Number.isFinite(a.rank))
      strict.equal(a.low, a.n < 3000)
      if (!h.aug[id]) strict.equal(a.rank, -200)
    }
    strict.ok(E.alternatives(h, ['3081'], [], []).length >= 3)
    for (const k in E.issues) {
      for (const a of E.alternatives(h, ['1029', '1092'], ['3036', '3137'], [k])) {
        strict.ok(!['3036', '3033', '6694', '3135', '3137'].includes(a.id))
      }
    }
    strict.ok(E.team([h.id]).score <= 100)
    strict.equal(E.findHero(h.name)?.id, h.id)
  }
})
test('role preference, items, synergy and conflicting ultimates', () => {
  strict.ok(E.advice(H[222], '1022', [], [], 'attack').rank > E.advice(H[222], '1022', [], [], 'guard').rank)
  strict.equal(E.advice(H[222], '1336', [], ['3031']).label, '已有装备')
  strict.equal(E.advice(H[63], '1092', ['1045']).link, 1)
  strict.equal(E.advice(H[54], '1088', ['1004']).link, -1)
  strict.ok(E.alternatives(H[111], ['1152'], [], []).some((x) => x.id === '3084'))
  strict.ok(!E.alternatives(H[111], ['1152'], ['3084'], []).some((x) => x.id === '3084'))
})
test('boots occupy one slot without becoming a core item or consuming a quest twice', () => {
  const stock = ['6676', '3031', '3094', '3085', '3072']
  strict.ok(stock.every((i) => I[i]))
  for (const shoe of Object.keys(E.boots)) {
    strict.equal(E.occupied(stock, [], shoe), 6)
    strict.equal(E.nextItems(H['222'], [], stock, [], [], shoe).next.length, 0)
    strict.equal(E.nextItems(H['222'], [], stock.slice(1), [], [], shoe).next.length, 1)
    strict.equal(E.nextItems(H['222'], [], stock.slice(1), [], ['1156'], shoe).next.length, 0)
    strict.equal(E.nextItems(H['222'], ['1336'], [], [], [], shoe).next[0].id, '3031')
  }
  for (const unknown of ['220013', '1052', '', '__proto__', undefined]) {
    strict.equal(E.occupied(stock, [], unknown), 5)
    strict.equal(E.nextItems(H['222'], [], stock, [], [], unknown).next.length, 1)
  }
})
test('exhaustive plans honor locks, pool and shortage', () => {
  const locked = ['222', '99'],
    pool = ['54', '111', '117', '45', '67', '62']
  const plans = E.plans(locked, pool)
  strict.equal(plans.length, 3)
  strict.ok(plans[0].score >= 95)
  for (const p of plans) {
    strict.equal(p.ids.length, 5)
    strict.ok(locked.every((i) => p.ids.includes(i)))
    strict.ok(p.ids.every((i) => locked.includes(i) || pool.includes(i)))
    strict.equal(new Set(p.ids).size, 5)
  }
  strict.equal(E.plans([], ['54', '99'])[0].ids.length, 2)
  strict.throws(() => E.plans(['222'], ['222']))
  strict.throws(() => E.plans([], Object.keys(H).slice(0, 16)))
  strict.equal(E.plans([], Object.keys(H).slice(0, 15)).length, 3)
})
test('contribution breakdown is bounded and flavor does not affect scores', () => {
  const scored = R.score(R.sample, '')
  strict.equal(scored.teamKills, 46)
  strict.equal(scored.result.length, 5)
  strict.ok(scored.result[2].score >= 75)
  for (const r of scored.result) {
    const before = r.score
    const sum = Object.values(r.part).reduce((n, x) => n + x.points, 0)
    strict.equal(before, +sum.toFixed(1))
    strict.ok(before > 0 && before <= 100)
    strict.notEqual(R.quote(r, true, 0)[0], R.quote(r, false, 0)[0])
    strict.equal(before, r.score)
  }
})
test('missing optional fields, actual zeros, tiny groups and impossible results', () => {
  const rows = R.sample.map((x) => ({ ...x }))
  rows[1].save = ''
  const partial = R.score(rows)
  strict.ok(partial.result.every((r) => !r.part.save))
  strict.equal(R.score(R.sample).result[0].part.save.value, 0)
  const zero = { ...R.empty(), k: 0, d: 0, a: 0 }
  strict.equal(R.score([zero]).result[0].score, null)
  strict.equal(R.score([{ ...zero, k: 1 }]).available.fight, false)
  strict.equal(R.score([{ ...zero, k: 1 }], 2).result[0].kp, 0.5)
  strict.throws(() => R.score([{ ...zero, k: 1, a: 4 }], 4))
  strict.throws(() => R.score([{ ...zero, d: -1 }]))
  strict.throws(() => R.score([{ ...zero, d: '1.2' }]))
  strict.throws(() => R.score([{ ...zero, k: '1e2' }]))
  strict.throws(() => R.score(R.sample, 100))
  strict.throws(() => R.score([]))
})
test('pasted data accepts CN aliases and tabs but rejects ambiguous or malformed rows', () => {
  strict.equal(R.parse('小花 女枪 1 2 3')[0].hero, '21')
  strict.equal(R.parse('队友\t泰坦\t3\t7\t8\t1234')[0].hit, '1234')
  strict.throws(() => R.parse('队友 jks 1 2 3'))
  strict.throws(() => R.parse('bad data'))
  strict.throws(() => R.parse('队友 没有这个英雄 1 2 3'))
  strict.ok(E.matches(A['1048'], 'zghs'))
})
test('duo award states a lower bound and requires a team denominator', () => {
  const duo = R.score(R.sample).pair
  strict.equal(duo.minimum, 36)
  const rows = R.sample.slice(0, 2)
  strict.equal(R.score(rows).pair, null)
  strict.equal(R.score(rows, 100).pair, null)
  strict.equal(R.score(rows, 50).pair.minimum, 28)
})
