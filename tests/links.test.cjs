const test = require('node:test')
const assert = require('node:assert/strict')
const fs = require('node:fs')
const vm = require('node:vm')

const ctx = vm.createContext({})
for (const file of ['data/DB', 'src/engine', 'src/coach', 'src/battle'])
  vm.runInContext(fs.readFileSync(file + '.js', 'utf8'), ctx)
const { DB: { heroes: H, items: I, augments: A }, Engine: E, Coach: C } =
  vm.runInContext('({DB,Engine,Coach})', ctx)
const picks = ['1022', '1322']
const flame = ['1045', '1068']
const shift = ['1328', '2010']
const armor = C.facts(C.opponents(['54'], [{ hero: '54', items: ['3075'] }]))
const magicResist = C.facts(C.opponents(['54'], [{ hero: '54', items: ['2504'] }]))
const key = (pp, own = []) => E.branch(H[222], pp, own)?.key
const hit = (id, pp, gear = [], style = 'auto') => E.advice(H[222], id, pp, gear, style)
const plain = (x) => JSON.parse(JSON.stringify(x))

test('a build needs corroboration, can change with purchases, and forgets deleted facts', () => {
  assert.equal(key([], ['3031', '6676']), undefined)
  assert.equal(key(['1022', '1022', '1237', 'unknown'], ['777777', '__proto__']), undefined)
  assert.equal(key(['1022'], ['3153']), 'hits')
  assert.equal(key(['1022'], []), undefined)
  assert.equal(key(shift, ['3153']), 'hits')
  assert.equal(key(shift, ['3031']), 'crit')
  assert.equal(key(shift, ['3036']), 'crit')
  assert.equal(key(shift, ['3031', '3153']), 'split')
  assert.equal(key(['1022', '1322', '1047', '1080']), 'split')
  assert.equal(hit('1079', ['1022', '1322', '1047', '1080']).branch, '')
  assert.deepEqual(plain(E.branch(H[222], [...shift].reverse(), ['3153', '3153'])),
    plain(E.branch(H[222], shift, ['3153'])))
  assert.equal(E.branch(H[63], ['1092', '2127']), null)
  assert.equal(E.branch(H[63], ['1092', '2127'], ['6653']).key, 'burn')
  assert.equal(E.branch(H[63], ['1092', '2127']), null)
})

test('card fit replaces weaker overlap once and respects explicit style, weak samples and conflicts', () => {
  const delta = (id) => Math.round(hit(id, picks).rank - hit(id, []).rank)
  assert.equal(delta('1036'), 34)
  assert.equal(delta('1079'), 18)
  assert.equal(delta('2009'), 36)
  assert.equal(hit('2009', picks).branch, '')
  assert.equal(hit('1036', picks).branch, '持续普攻')
  assert.equal(hit('1036', picks, [], 'spell').branch, '')
  assert.equal(hit('1036', picks).rank, hit('1036', [...picks, ...picks].reverse()).rank)
  assert.equal(hit('1336', shift, ['3031']).label, '已有装备')
  assert.equal(hit('1047', shift, ['3031', '6676']).branch, '')
  assert.equal(E.advice(H[117], '1324', ['1037', '1118'], []).branch, '')
  assert.equal(E.advice(H[117], '1324', ['1037', '1118'], ['3190']).branch, '治疗护盾')
  for (const n of [0, 2999]) {
    const hero = { ...H[222], aug: { ...H[222].aug, 1036: n } }
    const r = E.advice(hero, '1036', picks)
    assert.equal(r.branch, '')
    assert.ok(r.low)
    if (!n) assert.equal(r.rank, -200)
  }
  const clash = hit('2018', picks)
  assert.equal(clash.link, -1)
  assert.equal(clash.branch, '')
  assert.match(clash.note, /攻速/)
  const broken = [...picks, '2018']
  assert.ok(E.branch(H[222], broken).conflict)
  assert.equal(hit('1036', broken).branch, '')
  assert.equal(key(picks), 'hits')
})

test('hand preview and direct overlay calls agree across a reroll, removal and new game', () => {
  ctx.A = A
  ctx.H = H
  ctx.s = { hero: '222', rarity: '', style: 'auto', picks: ['1022'], own: [] }
  ctx.knownThreats = () => armor
  const compare = (hand) => {
    const preview = vm.runInContext('ranked()', ctx)
    const input = hand.map((id) => C.augment(H[222], id, ctx.s.picks, ctx.s.own, ctx.s.style, armor))
      .sort((a, b) => b.rank - a.rank)
    const visible = preview.filter((x) => hand.includes(x.id))
    assert.deepEqual(Array.from(visible, (x) => [x.id, x.note, x.rank]), input.map((x) => [x.id, x.note, x.rank]))
    return visible[0].id
  }
  const first = ['1077', '1079', '1080']
  assert.equal(compare(first), '1077')
  ctx.s.picks = [...picks]
  assert.equal(compare(first), '1079')
  assert.equal(compare(['1077', '1036', '1080']), '1036')
  assert.equal(compare(first), '1079')
  ctx.s.picks.pop()
  assert.equal(compare(first), '1077')
  ctx.s.picks = []
  assert.equal(compare(first), '1077')
})

test('only uncovered, confirmed opponent facts change the build hint, with one matchup bonus', () => {
  const hint = (owned, facts) => E.branch(H[222], picks, owned, 'auto', facts).hint
  assert.match(hint([], armor), /护甲/)
  assert.doesNotMatch(hint(['3036'], armor), /护甲/)
  assert.equal(hint([], []), hint([], [{ key: 'armor', examples: [{ ambiguous: true }] }]))
  const hero = H[63], own = ['6653']
  const base = E.advice(hero, '1028', ['1045'], own)
  const counter = C.augment(hero, '1028', ['1045'], own, 'auto', magicResist)
  assert.equal(base.branch, '持续灼烧')
  assert.equal(counter.rank, base.rank + 13)
  assert.equal(counter.counter, 'resist')
  assert.match(counter.note, /败魔/)
  assert.match(counter.note, /炼狱导管/)
})

test('a complementary build changes the route without stacking duplicate gear points', () => {
  const plan = (pp) => E.nextItems(H[63], pp, [], [])
  const single = plan(['1045'])
  const both = plan(flame)
  assert.equal(single.next[1].id, '6653')
  assert.equal(both.next[1].id, '6655')
  assert.equal(both.next[0].score - single.next[0].score, 64)
  assert.match(both.next[0].why, /连续施法/)
  assert.deepEqual(plain(both), plain(plan([...flame, ...flame])))
  assert.deepEqual(plain(single), plain(plan(['1045'])))
  const jinx = E.nextItems(H[222], picks, [], [])
  const blade = jinx.ranked.find((x) => x.id === '3153')
  assert.equal(blade.picks.length, 2)
  assert.ok(!blade.reasons.some((r) => r.includes('持续普攻')))
  const tank = E.nextItems(H[54], ['1088', '1112'], [], [])
  assert.ok(!tank.next.some((x) => ['3118', '6696'].includes(x.id)))
  for (const [id, tag] of [['3264', 'SpellBlock'], ['3265', 'Armor']]) {
    const full = E.nextItems(H[111], ['1001', id], [], [])
    assert.ok(full.next.some((x) => I[x.id].tags.includes(tag)))
    for (const x of full.ranked.filter((x) => x.reasons.some((r) => r.includes('双抗前排'))))
      assert.ok(I[x.id].tags.includes(tag))
  }
})

test('quantitative adjustments precede filtering but cannot outrank explicit upgrades or evade conflicts', () => {
  const ids = (rows) => Array.from(rows, (x) => x.id)
  const owned = ['3036']
  const plan = (pp, delta) => E.nextItems(H[222], pp, owned, ['heal'], [], '', {}, delta)
  const nudge = (id) => id === '3153' || id === '3033' ? 1000 : 0
  const base = plan(picks)
  const shifted = plan(picks, nudge)
  assert.equal(shifted.next[0].id, '3153')
  assert.ok(!ids(shifted.ranked).includes('3033'))
  assert.equal(plan([...picks, '1336'], nudge).next[0].id, '3031')
  assert.deepEqual(plain(base), plain(plan(picks, () => NaN)))
  assert.deepEqual(plain(base), plain(plan(picks, () => undefined)))
})

test('all ten paths leave compatible item choices across the entire roster', () => {
  const paths = {
    crit: ['1336', '1047'], hits: picks, burn: ['1045', '1092'], casts: flame, ap: ['1390', '1030'],
    mana: ['1311', '3036'], hp: ['1041', '1353'], resist: ['1001', '3264'],
    help: ['1037', '2104'], ult: ['1088', '1112'],
  }
  const bag = ['3036', '3137']
  for (const h of Object.values(H)) {
    for (const [name, pp] of Object.entries(paths)) {
      const info = E.branch(h, pp)
      assert.equal(info.key, name)
      assert.ok(info.title && info.hint && !info.conflict)
      const result = E.nextItems(h, pp, bag, ['armor', 'resist'])
      const seen = [...bag]
      for (const row of result.next) {
        assert.ok(I[row.id] && !seen.includes(row.id) && !E.conflicts(row.id, seen, pp))
        assert.ok(Number.isFinite(row.score) && row.why)
        seen.push(row.id)
      }
    }
  }
})
