const test = require('node:test')
const assert = require('node:assert/strict')
const fs = require('node:fs')
const vm = require('node:vm')
const ctx = vm.createContext({})
for (const f of ['data/DB', 'src/engine', 'src/coach'])
  vm.runInContext(fs.readFileSync(f + '.js', 'utf8'), ctx)
const { DB, Engine: E, Coach: C } = vm.runInContext('({DB,Engine,Coach})', ctx)
const { heroes: H, items: I, augments: A } = DB
const bag = ['6676', '3085', '3031', '3094', '3072']
const enemy = (items = [], augments = []) => C.opponents(['54'], [{ hero: '54', items, augments }])
const state = (id, picks = [], own = [], rows = [], flags = [], shoes = '', done = [], muted = [], marks = []) =>
  C.plan(H[id], picks, own, flags, done, shoes, rows, muted, [], marks)
const full = (picks, own, rows, muted) => state('222', picks, own, rows, [], '3006', [], muted)

test('compare personal choices with the locked roles, separating current and unavailable champions', () => {
  const locked = ['222', '99', '117', '45']
  const rows = C.draft(locked, ['111', '54', '67', '999', '222', '54'], '67')
  assert.equal(rows.length, 3)
  assert.equal(rows[0].id, '111')
  assert.match(rows[0].reason, /前排/)
  assert.equal(rows.filter((row) => row.current).length, 1)
  assert.ok(C.shortlist(locked, ['111', '54', '86', '32', '89'], '67').some((r) => r.current))
  assert.match(C.draft([], ['67', '54'])[0].reason, /样本/)
  assert.equal(C.draft([], []).length, 0)
  assert.equal(C.draft(locked, ['111'], '111')[0].current, true)
  assert.equal(C.draft(locked, ['111'], '111')[0].trade.includes('会少'), false)
})
test('only accept known roster facts, separate manual evidence and discard old inventories', () => {
  const manual = [{ hero: '54', items: ['3075', '3143'], augments: ['1060'] }]
  const live = [{ hero: '54', items: ['3075', '3075', 'bad'], augments: ['1048', 'bad'] },
    { hero: '111', items: ['3084'] }]
  const rows = C.opponents(['54', '54', 'no'], live, manual)
  assert.equal(rows.length, 1)
  assert.equal(rows[0].liveItems.join(), '3075')
  assert.equal(rows[0].addedItems.join(), '3143')
  assert.equal(rows[0].knownCards.join(), '1048')
  assert.equal(rows[0].addedCards.join(), '1060')
  assert.equal(C.facts(rows).find((x) => x.key === 'heal').examples[0].manual, true)
  assert.equal(C.facts(C.opponents(['54'], [{ hero: '54', items: [] }])).length, 0)
  assert.equal(C.facts(C.opponents(['54'], [...live, live[0]])).length, 0)
  assert.ok(E.matches(I[3143], '兰顿'))
  assert.ok(!E.matches(I[3143], '海洋龙魂'))
})
test('visual evidence requires consensus, rejects malformed groups and respects correction', () => {
  const raw = [
    { row: 1, slot: 3, candidates: ['1322', '1328'] },
    { row: 2, slot: 1, candidates: ['1048'] },
    { row: 3, slot: 2, candidates: ['1060', 'unknown'] },
    { row: 4, slot: 1, candidates: ['1060', '1048'] },
    { row: 5, slot: 0, candidates: ['1048'] },
    { row: 2, slot: 1, candidates: ['1060'] },
  ]
  const marks = C.visibleMarks(raw)
  assert.equal(marks.length, 2)
  const shared = C.facts([], marks.slice(0, 1))
  assert.equal(shared.map((x) => x.key).join(), 'rapid')
  assert.equal(shared[0].examples[0].ambiguous, true)
  assert.ok(!shared[0].examples[0].name.includes('罪恶快感'))
  const ignored = C.visibleMarks(raw, [marks[0].key])
  assert.equal(C.facts([], ignored)[0].key, 'crit')
  assert.equal(C.facts(enemy([], ['1048']), ignored)[0].examples.length, 1)
  assert.equal(state('111', [], [], [], [], '', [], [], ignored).responses[0].answer, '3143')
  assert.equal(C.facts([], C.visibleMarks([{ row: 1, slot: 2, candidates: ['1047', '1152'] }])).length, 0)
})
test('offense follows actual build and avoids unrelated counters or duplicated effects', () => {
  const combined = enemy(['3075', '3143', '2504'], ['1060'])
  let plan = state('222', [], [], combined)
  assert.equal(plan.next[0].id, '3033')
  assert.equal(plan.responses.find((r) => r.key === 'resist').answer, undefined)
  plan = state('99', [], [], combined)
  assert.equal(plan.responses.find((r) => r.key === 'resist').answer, '3135')
  assert.equal(plan.responses.find((r) => r.key === 'armor').answer, undefined)
  assert.equal(plan.responses.find((r) => r.key === 'heal').answer, '3165')
  assert.equal(state('117', [], [], combined).responses.find((r) => r.key === 'resist').answer, undefined)
  assert.equal(state('54', [], ['3084', '2502'], combined).responses.find((r) => r.key === 'resist').answer, undefined)
  assert.equal(state('54', [], ['6655', '3089'], combined).responses.find((r) => r.key === 'resist').answer, '3135')
  const covered = state('222', [], ['3033'], combined)
  assert.equal(covered.responses.filter((r) => r.owned === '3033').length, 2)
  assert.ok(!covered.next.some((x) => x.covers.includes('armor') || x.covers.includes('heal')))
  assert.equal(state('222', ['1336'], [], combined).next[0].id, '3031')
  const muted = state('222', [], [], enemy(['3075']), [], '', [], ['armor'])
  assert.equal(muted.responses[0].muted, true)
  assert.equal(muted.next[0].id, state('222').next[0].id)
})
test('the same evidence affects later cards without overruling weak samples or conflicts', () => {
  const observations = C.facts(enemy(['3075']))
  const before = E.advice(H[222], '1084', [], [])
  const after = C.augment(H[222], '1084', [], [], 'auto', observations)
  assert.ok(after.rank > before.rank)
  assert.match(after.note, /荆棘之甲/)
  assert.equal(C.augment(H[99], '1084', [], [], 'auto', observations).counter, undefined)
  assert.equal(C.augment(H[222], '3265', [], [], 'auto', C.facts(enemy(['3031']))).counter, undefined)
  assert.equal(C.augment(H[222], '1084', [], [], 'auto', []).rank, before.rank)
})
test('no seventh item, protect required gear and boots, re-evaluate on a late upgrade or purchase', () => {
  assert.equal(full([], bag, []).swap, null)
  const stock = ['6676', '3085', '3094', '3153', '3072']
  const offer = full(['1336'], stock, enemy(['3075']))
  assert.equal(offer.next.length, 0)
  assert.equal(offer.swap.id, '3031')
  assert.equal(offer.swap.out, '3094')
  assert.equal(offer.swap.required, true)
  const growth = full(['1336', '2010'], bag, [])
  assert.equal(growth.swap.id, '3153')
  assert.match(growth.swap.why, /双发快射/)
  const improved = bag.map((i) => i === growth.swap.out ? growth.swap.id : i)
  assert.equal(full(['1336', '2010'], improved, []).swap, null)
  const scout = enemy(['3075'], ['1060'])
  const move = full(['1336'], bag, scout).swap
  assert.equal(move.id, '3033')
  assert.ok(!['3006', '3031'].includes(move.out))
  assert.equal(full(['1336'], bag, scout, ['armor', 'heal']).swap, null)
  const exchange = full([], bag.map((x) => x === '3094' ? '3036' : x), scout)
  assert.equal(exchange.swap.out, '3036')
  assert.equal(exchange.swap.id, '3033')
  const rewards = state('99', ['1156'], ['3003', '6655', '4645', '3116'], enemy(['2504']), [], '3020', ['1156'])
  assert.ok(rewards.full)
  assert.ok(!['3089', '3157'].includes(rewards.swap?.id))
  assert.notEqual(rewards.swap?.out, '3003')
})
test('protect Fate first items and report losing an off-route counter on an explicit upgrade', () => {
  const stock = ['6676', '3085', '3094', '3153', '3072']
  const first = C.firstPurchase(C.firstPurchase(null, []), ['3094'])
  assert.equal(first, '3094')
  assert.equal(C.firstPurchase(first, stock), '3094')
  assert.equal(C.firstPurchase(null, stock), '?')
  assert.equal(C.firstPurchase(null, ['3094']), '?')
  const unknown = full(['3081', '1336'], stock, [])
  assert.equal(unknown.swap, null)
  assert.match(unknown.hold, /命运首件/)
  const safe = C.plan(H[222], ['3081', '1336'], stock, [], [], '3006', [], [], [], [], first)
  assert.ok(safe.swap && safe.swap.out !== '3094')
  const gear = ['3031', '6676', '6333', '3004', '3075']
  const trade = full(['1336', '1320', '2157', '1318'], gear, enemy([], ['1060']))
  assert.equal(trade.swap.out, '3075')
  assert.equal(trade.swap.id, '3157')
  assert.match(trade.swap.lost, /重伤/)
})
test('full bags on all 173 champions remain legal, preserve named upgrades and never cycle', () => {
  const scout = C.opponents(['54', '67'], [
    { hero: '54', items: ['3075', '3084', '2504'], augments: ['1060', '1018'] },
    { hero: '67', items: ['3031', '3124'], augments: ['1328'] },
  ])
  let checked = 0
  for (const h of Object.values(H)) {
    for (const choices of [[], ['1336'], ['1156'], ['2010', '1322'], ['1996'], ['2141']]) {
      const stock = []
      const usage = Object.keys(h.gear).filter((id) => I[id]).sort((a, b) => h.gear[b] - h.gear[a])
      for (const item of [...(h.builds[0]?.items || []), ...usage]) {
        if (stock.length < 5 && !stock.includes(item) && !E.conflicts(item, stock, choices)) stock.push(item)
      }
      assert.equal(stock.length, 5)
      const previous = new Set()
      for (let n = 0; n < 9; n++) {
        const sig = stock.slice().sort().join()
        assert.ok(!previous.has(sig), h.name + ' cycle ' + choices + ': ' + sig)
        previous.add(sig)
        const p = state(h.id, choices, stock, scout, [], '3047')
        assert.equal(p.next.length, 0)
        if (!p.swap) break
        const { id, out } = p.swap
        assert.ok(I[id] && I[out] && !stock.includes(id) && stock.includes(out))
        assert.ok(!choices.some((a) => E.requirements[a]?.includes(out)))
        assert.ok(!E.conflicts(id, stock.filter((i) => i !== out), choices))
        stock[stock.indexOf(out)] = id
        checked++
        assert.ok(n < 8, h.name + ' excessive churn')
      }
    }
  }
  assert.ok(checked > 200)
})
