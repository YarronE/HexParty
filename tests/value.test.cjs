const test = require('node:test')
const assert = require('node:assert/strict')
const fs = require('node:fs')
const vm = require('node:vm')
const ctx = vm.createContext({})
for (const file of ['data/DB','data/Combat','src/engine','src/value','src/coach'])
  vm.runInContext(fs.readFileSync(file + '.js','utf8'), ctx)
const { DB, Combat, GearValue, Engine, Coach } = vm.runInContext('({ DB, Combat, GearValue, Engine, Coach })', ctx)
const { heroes: H, items: I } = DB
const enemy = (items = [], augments = [], level = 11, hero = '54') =>
  Coach.opponents([hero], [{hero, level, items, augments}])
const plan = (id, own = [], rows = [], options = {}) =>
  Coach.plan(H[id], options.picks || [], own, [], options.completed || [], options.boots || '',
    rows, options.muted || [], [], [], options.first, options.live)
const nearly = (value, wanted) => assert.ok(Math.abs(value - wanted) < 1e-7, value + ' vs ' + wanted)
const bag = ['6676','3085','3031','3094','3072']

test('embedded growth, gear, and boots cover every catalog ID with numerical fields only', () => {
  assert.equal(Combat.version,'16.24.1')
  assert.deepEqual(Object.keys(Combat.heroes), Object.keys(H))
  assert.deepEqual(Object.keys(Combat.growth), Object.keys(H))
  assert.deepEqual(Object.keys(Combat.items).sort(), [...Object.keys(I), ...Object.keys(Engine.boots)].sort())
  for (const table of [Combat.heroes, Combat.items, Combat.growth])
    for (const row of Object.values(table))
      assert.ok(Object.values(row).every(x => Number.isFinite(x) && x >= 0))
  for (const [id, item] of Object.entries(I)) {
    assert.ok(Combat.items[id].sell <= item.price)
    assert.ok(Combat.items[id].sell > 0)
  }
  assert.equal(Combat.growth['222'][0], 3)
  assert.equal(Combat.growth['235'][0], 0)
  assert.equal(Combat.growth['202'][1], 0)
})

test('updater accepts only typed numbers and the recognized static stat block, with percentages normalized once', () => {
  const row = {
    gold: {sell:2310},
    stats: {FlatPhysicalDamageMod:35, FlatCritChanceMod:.25},
    description: '<mainText><stats><attention>35</attention>攻击力<br><attention>35%</attention>护甲穿透<br><attention>25%</attention>暴击几率</stats><passive>88% unverified</passive></mainText>',
  }
  const normalized = GearValue.parseItem(row)
  assert.deepEqual(normalized, Combat.items['3036'])
  assert.equal(normalized.armorPen,.35)
  for (const changes of [{gold:{sell:-5}}, {gold:{sell:'2000'}}, {stats:{}}, {stats:null}, {stats:[]},
    {description:row.description.repeat(500)}, {description:row.description.replace('35%','105%')},
    {description:row.description.replace('护甲穿透','<img>')}, {description:row.description.replace('35%','27%').replace('护甲穿透','暴击几率')},
    {description:row.description.replace('<stats>','')}, {description:row.description.replace('攻击力','__proto__')}])
    assert.equal(GearValue.parseItem({...row,...changes}), null)
})

test('enemy shoes affect resistance and penetration and still occupy one of six slots', () => {
  const target = (boots, items = []) => Coach.opponents(['54'], [{hero:'54', level:1, items, boots}])
  const before = boots => plan('99',[],target(boots),{live:{level:1}}).estimate.before
  nearly(before('3111').spell,200 * 100 / 148)
  nearly(before('invalid').spell,200 * 100 / 128)
  assert.ok(before('3047').hit < before('').hit)
  assert.ok(before('3020').magicHp < before('').magicHp)
  const filled = target('3111',[...bag,'3153'])
  assert.equal(filled[0].liveItems.length,5)
  assert.equal(filled[0].boots,'3111')
  assert.equal(target('3075')[0].boots,'')
})

test('growth curve, physical critical expectation, percent before flat penetration and armor floor', () => {
  const one = {live:{level:1}}
  const plain = plan('222',[],[],one).estimate
  assert.equal(plain.assumed,false)
  nearly(plain.before.hit,59 / 2)
  nearly(plain.before.dps,59 * .625 / 2)
  nearly(plain.before.physicalHp,610 * 1.26)
  nearly(plain.before.magicHp,610 * 1.33)
  const high = plan('222',[],[],{live:{level:18}}).estimate
  nearly(high.before.hit,(59 + 17 * 3) / 2)
  nearly(high.before.physicalHp,(610 + 17 * 105) * (1 + (26 + 17 * 4.2)/100))
  const actual = plan('222',['6676'],enemy(['3075'],[],1),one).estimate
  assert.equal(actual.targets[0].armor,40 + 75)
  nearly(actual.measure('3036').next.targetArmor,115 * .65 - 10)
  nearly(actual.measure('3036').next.hit,(59 + 50 + 35) * 1.5 * 100 / (100 + 115 * .65 - 10))
  nearly(actual.measure('3031').next.hit,(59 + 50 + 75) * (1 + .5 * 1.3) * 100 / (100 + 115 - 10))
  const capped = plan('222',['6676','6698','3142'],enemy([],[],1),one).estimate
  nearly(capped.before.hit, (59 + I_AD('6676') + I_AD('6698') + I_AD('3142')) * 1.25)
  function I_AD(id) { return Combat.items[id].FlatPhysicalDamageMod }
})

test('magic penetration includes boots and observed defenses, healing and mixed durability use separate reference values', () => {
  const mage = plan('99',['6655'],enemy(['2504'],[],1),{boots:'3020',live:{level:1}}).estimate
  assert.equal(mage.focus,'spell')
  nearly(mage.measure('3135').next.targetMr,(28 + 80) * .6 - 12)
  nearly(mage.before.spell,270 * 100 / (100 + 28 + 80 - 12))
  nearly(mage.measure('3135').next.spell,(200 + .7 * 195) * 100 / (100 + (28 + 80) * .6 - 12))
  const tank = plan('54',[],enemy(['3036','6676','3135','4645'],[],1),{live:{level:1}}).estimate
  assert.equal(tank.focus,'mixedHp')
  const physical = 1 + (40 * .65 - 10) / 100, magic = 1 + (28 * .6 - 15) / 100
  nearly(tank.before.physicalHp,665 * physical)
  nearly(tank.before.magicHp,665 * magic)
  nearly(tank.before.mixedHp,665 * 2 / (1/physical + 1/magic))
  nearly(tank.measure('3143').next.physicalHp,(665 + 350) * (1 + ((40 + 75) * .65 - 10) / 100))
  const support = plan('117').estimate
  assert.equal(support.focus,'shield')
  nearly(support.measure('3107').next.shield,(100 + .4 * 30) * 1.1)
  assert.equal(support.measure('3107').next.haste,15)
})

test('team estimates average attacks over known targets, ignore duplicate snapshots and refresh all mutable stats', () => {
  const own = ['6676']
  const a = plan('222',own,enemy(['3075'],[],10)).estimate
  const b = plan('222',own,enemy(['3084'],[],12,'111')).estimate
  const mid = plan('222',own,Coach.opponents(['54','111'],[
    {hero:'54',level:10,items:['3075']},{hero:'111',level:12,items:['3084']},
  ])).estimate
  nearly(mid.before.hit,(a.before.hit + b.before.hit) / 2)
  assert.equal(mid.targets[1].level,12)
  const duplicate = Coach.opponents(['54'],[{hero:'54',items:['3075'],level:7},{hero:'54',items:['3075'],level:10}])
  const ambiguous = plan('222',own,duplicate).estimate
  assert.equal(ambiguous.targets[0].assumed,true)
  nearly(ambiguous.before.hit, plan('222',own,enemy()).estimate.before.hit)
  const muted = plan('222',own,enemy(['3075'],[],10),{muted:['armor']}).estimate
  nearly(muted.before.hit,plan('222',own,enemy([],[],10)).estimate.before.hit)
  const saved = Combat.items['3075'].FlatArmorMod
  const version = Combat.version
  try {
    Combat.items['3075'].FlatArmorMod += 20
    const update = plan('222',own,enemy(['3075'],[],10)).estimate
    assert.ok(update.before.hit < a.before.hit)
    Combat.version = '17.1.1'
    const next = plan('222',own,enemy(['3075'],[],10)).estimate
    assert.equal(next.partial,true)
    assert.equal(next.before.dps,undefined)
    assert.equal(next.before.hit,undefined)
    assert.equal(next.measure('3036').next.dps,undefined)
    assert.ok(next.before.magicHp > 0 && next.before.spell > 0)
    assert.equal(next.adjust('3036'),0)
  } finally {
    Combat.items['3075'].FlatArmorMod = saved
    Combat.version = version
  }
})

test('local estimates break a close tie, keep hard requirements first and suppress uncertain stat conversions', () => {
  const gear = ['6655','3089','4645']
  const route = Engine.nextItems(H['45'],[],gear,[])
  const modeled = plan('45',gear)
  assert.equal(route.next[0].id,'6657')
  assert.equal(modeled.next[0].id,'3135')
  assert.ok(modeled.estimate.adjust('3135') > modeled.estimate.adjust('6657'))
  const focus = plan('222',[],enemy(['3075'],['1060']),{picks:['1336']})
  assert.equal(focus.next[0].id,'3031')
  const conversion = plan('222',[],[],{picks:['3018']}).estimate
  assert.equal(conversion.limited,true)
  assert.equal(conversion.adjust('3085'),0)
  assert.equal(plan('222',['3031','3031']).estimate,null)
  assert.equal(plan('222').estimate.measure('invalid'),null)
  assert.equal(plan('222',gear).estimate.measure('6655'),null)
  assert.equal(plan('222',[],[],{live:{level:'18',gold:NaN}}).estimate.gold,null)
})

test('full builds compare the actual sale, keep a required first item, and wait for the net cost before selling', () => {
  const scout = enemy(['3075'],['1060'])
  const options = {boots:'3006',live:{level:18,gold:1144}}
  const waiting = plan('222',bag,scout,options)
  assert.equal(waiting.next.length,0)
  assert.equal(waiting.swap,null)
  assert.equal(waiting.waiting.out,'3094')
  assert.equal(waiting.waiting.id,'3033')
  assert.equal(waiting.waiting.value.net,3000 - 1855)
  assert.equal(waiting.waiting.value.short,1)
  assert.match(waiting.hold,/还差 1 金币/)
  options.live.gold++
  const ready = plan('222',bag,scout,options)
  assert.equal(ready.waiting,null)
  assert.equal(ready.swap.id,'3033')
  assert.equal(ready.swap.value.short,0)
  const switched = bag.map(i => i === ready.swap.out ? ready.swap.id : i)
  const after = plan('222',switched,scout,options)
  nearly(ready.swap.value.next.dps,after.estimate.before.dps)
  assert.equal(after.swap,null)
  const protectedPlan = plan('222',bag,scout,{boots:'3006',picks:['3081'],first:'3094'})
  assert.notEqual(protectedPlan.swap?.out,'3094')
  assert.equal(plan('222',bag,[],{boots:'3006'}).swap,null)
})

test('all champion plans and swaps use finite values and stay legal after recomputing the build', () => {
  const scout = [...enemy(['3075','2504'],['1060']),...enemy(['3031','3124'],['1328'],13,'67')]
  let swaps = 0
  for (const hero of Object.values(H)) {
    const normal = plan(hero.id,[],scout)
    assert.ok(normal.estimate && !normal.estimate.partial)
    for (const row of normal.next) {
      const item = normal.estimate.measure(row.id)
      assert.ok(item && Object.values(item.next).every(Number.isFinite))
      assert.ok(Math.abs(item.adjustment) <= 10)
    }
    const own = []
    const picks = ['1336']
    const options = {boots:'3047',picks}
    const ordered = Object.keys(hero.gear).filter(id => I[id]).sort((x,y) => hero.gear[y] - hero.gear[x])
    for (const id of [...(hero.builds[0]?.items || []), ...ordered]) {
      if (own.length < 5 && !own.includes(id) && !Engine.conflicts(id,own,picks)) own.push(id)
    }
    const states = new Set()
    while (true) {
      const key = [...own].sort().join('/')
      assert.ok(!states.has(key),hero.name + ' repeated full inventory')
      states.add(key)
      assert.ok(states.size <= 8)
      const move = plan(hero.id,own,scout,options).swap
      if (!move) break
      assert.notEqual(move.out,'3031')
      assert.ok(!own.includes(move.id) && own.includes(move.out))
      assert.ok(!Engine.conflicts(move.id,own.filter(x => x !== move.out),picks))
      assert.ok(Number.isInteger(move.value.net))
      own[own.indexOf(move.out)] = move.id
      swaps++
    }
  }
  assert.ok(swaps > 20)
})
