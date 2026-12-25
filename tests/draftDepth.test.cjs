const test = require('node:test')
const assert = require('node:assert/strict')
const fs = require('node:fs')
const vm = require('node:vm')

// This engine must work without the Mayhem snapshot or any client session.
const { heroes } = vm.runInNewContext(fs.readFileSync('data/DB.js', 'utf8') + '\nDB')
const names = Object.fromEntries(Object.entries(heroes).map(([id, h]) => [id, { name: h.name }]))
const { plan, roleNames } = vm.runInNewContext(fs.readFileSync('src/ranked.js', 'utf8') + '\nRanked',
  { DB: { heroes: names } })
const first = draft => plan(draft).picks[0]
const read = draft => plan(draft).read.join(' · ')

test('a tentative opponent needs agreement across every feasible lane assignment', () => {
  const full = ['75', '11', '38', '222', '53']
  for (const [index, role] of Object.keys(roleNames).entries()) {
    for (const enemies of [full, [...full].reverse(), [...full.slice(index), ...full.slice(0, index)]]) {
      const result = plan({ role, enemies, phase: 'pick' })
      assert.equal(result.opponent, full[index])
      const name = names[full[index]].name
      assert.ok(result.read.includes('对方' + roleNames[role] + '可能是' + name))
      assert.ok(result.picks.some(row => row.reason.includes('若') && row.reason.includes(name)))
      assert.doesNotMatch(result.read.join(' '), /胜率|%|必胜|必选/)
    }
  }
  const top = { role:'top', enemies:['75','11'], pickable:['58','516'] }
  assert.equal(plan(top).opponent, '75')
  assert.equal(first(top).id, '58')
  // The second candidate becomes preferable as soon as the lane becomes ambiguous.
  assert.equal(first({ ...top, enemies:['75'] }).id, '516')
  for (const enemies of [['75'], ['157'], ['24','107'], ['75','11','122'], ['75','11','38','222','53','14']]) {
    const result = plan({ ...top, enemies })
    assert.equal(result.opponent, '')
    assert.equal(result.picks.some(x => x.reason.includes('若对线')), false)
  }
})

test('unverified or inactive drafts never claim lanes or reuse previous opponent evidence', () => {
  const draft = { role:'utility', enemies:['53'] }
  assert.equal(first(draft).id, '25')
  assert.match(first(draft).short, /若对线布里茨.*黑盾/)
  for (const extra of [{visual:true}, {verifying:true}, {phase:'ban'}, {phase:'locked'}, {mine:'25'}, {pickable:[]}]) {
    const result = plan({ ...draft, ...extra })
    assert.equal(result.opponent, '')
    assert.equal(result.read.length, 0)
    assert.ok(result.picks.every(p => !p.reason.includes('若对线')))
  }
  for (const contradictory of [{allies:['53']}, {bans:['53']}]) {
    const result = plan({ ...draft, ...contradictory })
    assert.equal(result.opponent, '')
    assert.equal(result.read.length, 0)
    assert.ok(result.picks.every(p => p.id !== '53' && !p.reason.includes('布里茨')))
  }
  const visual = { role:'top', visual:true, enemies:['75','11','222'] }
  assert.equal(plan(visual).opponent, '')
  assert.match(read(visual), /依赖普攻/)
  assert.equal(plan({role:'top'}).read.length, 0)
  assert.equal(plan({role:'top',intents:['222','119'],bans:['75','11']}).read.length, 0)
})

test('power windows complement the team while leaving the selected style and familiar slot intact', () => {
  const mid = { role:'middle', style:'damage', pickable:['7','112'] }
  const slow = { ...mid, allies:['10','222'] }
  const quick = { ...mid, allies:['58','64'] }
  assert.match(read(slow), /需要发育/)
  assert.equal(first(slow).id, '7')
  assert.match(first(slow).reason, /前期.*发育/)
  assert.equal(first(quick).id, '112')
  assert.match(first(quick).reason, /补后期输出/)
  assert.equal(first({ ...slow, stars:['112'] }).id, '112')
  assert.doesNotMatch(read({ ...slow, allies:['10','222','64'] }), /需要发育/)
  const compressed = { ...slow, bans:['7'], stars:['7'] }
  assert.equal(first(compressed).id, '112')
  assert.equal(plan(compressed).picks.length, 1)
})

test('control chains link both directions and protect against two simultaneous initiators', () => {
  const chain = { role:'middle', allies:['54'], pickable:['103','112'] }
  assert.match(first(chain).short, /墨菲特.*魅惑/)
  assert.doesNotMatch(first({ ...chain, allies:[] }).short, /墨菲特/)
  assert.match(first({ role:'utility', allies:['222'], pickable:['111','40'] }).short, /金克丝.*夹子/)
  const support = { role:'utility', pickable:['99','201'] }
  const initiators = { ...support, enemies:['54','111'] }
  const peel = { ...support, enemies:['25','40'] }
  assert.equal(first(initiators).id, '201')
  assert.match(read(initiators), /强开/)
  assert.match(first(initiators).reason, /反打/)
  assert.equal(first(peel).id, '99')
  assert.match(first(peel).reason, /消耗/)
})

test('damage advice uses confirmed carries and does not treat a mixed champion as fixed damage', () => {
  const draft = { role:'top', style:'damage', pickable:['85','58'] }
  const physical = { ...draft, allies:['222','64'] }
  const magic = { ...draft, allies:['7','45'] }
  assert.match(read(physical), /我方偏物理/)
  assert.equal(first(physical).id, '85')
  assert.match(first(physical).reason, /补魔法输出/)
  assert.match(read(magic), /我方偏魔法/)
  assert.equal(first(magic).id, '58')
  assert.match(first(magic).reason, /补物理输出/)
  for (const allies of [['222','24'], ['222','110'], ['222','117'], ['61','54'], ['222','64','61']]) {
    const state = { ...draft, allies }
    assert.doesNotMatch(read(state), /偏物理|偏魔法/)
    assert.ok(plan(state).picks.every(row => !/补(魔法|物理)输出/.test(row.reason)))
  }
})
