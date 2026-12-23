const test = require('node:test')
const assert = require('node:assert/strict')
const fs = require('node:fs')
const vm = require('node:vm')
const context = vm.createContext({})
for (const file of ['data/DB.js', 'src/engine.js'])
  vm.runInContext(fs.readFileSync(file, 'utf8'), context)
const { DB: { heroes: H, items: I, augments: A }, Engine: E } = vm.runInContext('({DB, Engine})', context)
const forecast = (hero, picked, owned = [], flags = [], completed = []) =>
  E.nextItems(H[hero], picked, owned, flags, completed)
const ids = (rows) => Array.from(rows, (x) => x.id)

test('an actual selection changes subsequent augment ranking and the first item', () => {
  const style = ['hp', 'dive', 'heal']
  const before = forecast(222, [], ['6676'], style)
  const after = forecast(222, ['1336'], ['6676'], style)
  assert.notEqual(before.next[0].id, '3031')
  assert.equal(after.next[0].id, '3031')
  assert.ok(after.next[0].reason.includes('无尽'))
  const score = (p) => E.advice(H[222], '2010', p, ['6676'])
  assert.ok(score(['1336']).rank > score([]).rank)
  assert.ok(score(['1336']).note.includes('无尽'))
  const bought = forecast(222, ['1336', '2010'], ['6676', '3031'], style)
  assert.ok(!ids(bought.next).includes('3031'))
  assert.ok(bought.next[0].reason.includes('双发快射'))
  assert.ok(!forecast(222, ['1336'], ['6676', '3031'], style).next[0].reason.includes('双发快射'))
})

test('every selected interaction is considered once, and conflicts take precedence', () => {
  const hit = (items) => E.advice(H[222], '1022', items, [])
  assert.ok(hit(['1170', '1051']).rank > hit(['1170']).rank)
  assert.equal(hit(['1170', '1170']).rank, hit(['1170']).rank)
  const conflict = hit(['1170', '1051', '2018'])
  assert.equal(conflict.link, -1)
  assert.equal(conflict.links.length, 3)
  assert.ok(conflict.rank < hit([]).rank)
  assert.equal(conflict.rank, hit(['2018', '1051', '1170']).rank)
  for (const id of ['1353', '1375', '1152']) {
    for (const [a, b] of [[id, '1013'], ['1013', id]]) {
      const note = E.advice(H[54], a, [b]).note
      assert.match(note, /降低输出/)
      assert.doesNotMatch(note, /额外输出/)
    }
  }
})

test('each interaction is symmetric, and situational gear follows the current pick', () => {
  const cards = Object.keys(A)
  const link = (id, other) => E.advice(H[222], id, [other]).link
  for (let i = 0; i < cards.length; i++) {
    assert.equal(link(cards[i], cards[i]), 0)
    for (const id of cards.slice(i + 1))
      assert.equal(link(cards[i], id), link(id, cards[i]))
  }
  for (const [a, b] of [['1329', '2088'], ['1116', '1187'], ['1057', '1314'], ['3036', '1056'], ['2133', '1996']])
    assert.equal(link(a, b), 1)
  for (const [a, b] of [['1332', '3051'], ['1195', '1041'], ['1004', '1088']])
    assert.equal(link(a, b), -1)
  for (const [id, tag] of [['3265', 'Armor'], ['3264', 'SpellBlock']]) {
    const item = forecast(111, [id]).next[0]
    assert.ok(item.picks.includes(id) && I[item.id].tags.includes(tag))
  }
  assert.equal(forecast(63, ['1044']).next[0].id, '3116')
  assert.equal(forecast(86, ['2157']).next[0].id, '6333')
})

test('single-choice upgrades, multi-piece recipes and consumed items have different requirements', () => {
  for (const picks of [['1361', '1319'], ['1319', '1361']])
    assert.deepEqual(ids(forecast(54, picks).next).sort(), ['3068', '6664'])
  assert.equal(forecast(111, ['1361'], ['3068']).next[0].id, '6664')
  assert.deepEqual(ids(forecast(99, ['1156']).next).sort(), ['3089', '3157'])
  for (const id of ['2141', '1361', '1156']) {
    for (const name of ['next', 'alternatives']) {
      const done = forecast(54, [id], [], [], [id])[name]
      assert.ok(!ids(done).some((item) => E.requirements[id].includes(item)))
    }
  }
  const hydra = forecast(86, ['2141'], ['3074'])
  assert.deepEqual(ids(hydra.next).sort(), ['3748', '6698'])
  assert.ok(E.conflicts('6631', ['3074'], ['2141']))
  assert.ok(E.conflicts('3748', ['6631'], ['2141']))
  assert.ok(!E.conflicts('3748', ['3074'], ['2141']))
  for (const owned of E.requirements['1996']) {
    assert.ok(!ids(forecast(81, ['1996'], [owned]).alternatives)
      .some((i) => E.requirements['1996'].includes(i)))
  }
  assert.equal(forecast(222, ['3081']).next[0].id, H[222].fate[0].item)
  assert.ok(!forecast(222, ['3081'], ['3031']).next.some((r) => r.reason === '命运首件'))
})

test('role-aware links, transformed stats, and full inventory', () => {
  assert.equal(forecast(63, ['1092']).next[0].id, '6653')
  assert.equal(forecast(99, ['1029']).next[0].id, '3115')
  assert.notEqual(forecast(99, ['1048']).next[0].id, '3031')
  assert.ok(forecast(117, ['1037']).next[0].reason.includes('急救用具'))
  assert.equal(forecast(111, ['1152']).next[0].id, '3084')
  assert.ok(!ids(forecast(99, ['1004']).alternatives).includes('3118'))
  assert.ok(!ids(forecast(222, ['1134']).alternatives).includes('3085'))
  const bag = ['3031', '3085', '6676', '3036', '3153']
  assert.equal(forecast(222, ['1022'], bag).next.length, 1)
  assert.equal(forecast(222, ['1022'], [...bag, '6672']).next.length, 0)
  assert.equal(forecast(222, ['1022'], bag, [], ['2141']).next.length, 0)
  assert.ok(!forecast(222, ['2018', '1022']).next.some((i) => i.reason.includes('灵巧')))
})

test('all heroes and all single picks produce bounded, compatible equipment suggestions', () => {
  const bag = ['3036', '3137']
  for (const hero of Object.values(H)) {
    for (const id in A) {
      const { next, alternatives } = forecast(hero.id, [id], bag, ['heal', 'dive', 'resist'])
      assert.ok(next.length <= 2)
      assert.ok(alternatives.length <= 8)
      assert.equal(new Set(ids(next)).size, next.length)
      for (const item of alternatives) {
        assert.ok(I[item.id] && item.reason && Number.isFinite(item.score))
        assert.ok(!bag.includes(item.id) && !E.conflicts(item.id, bag, [id]))
      }
      if (next.length === 2) assert.ok(!E.conflicts(next[1].id, [...bag, next[0].id], [id]))
    }
  }
})
