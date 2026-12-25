const test = require('node:test')
const assert = require('node:assert/strict')
const fs = require('node:fs')
const vm = require('node:vm')
const ctx = vm.createContext({})
for (const file of ['data/DB.js','src/engine.js','src/ranked.js'])
  vm.runInContext(fs.readFileSync(file,'utf8'),ctx)
const { Ranked: R, Engine, DB: {heroes} } = vm.runInContext('({Ranked,Engine,DB})',ctx)
const ids = Object.keys(heroes)
const picks = input => Array.from(R.plan(input).picks, r => r.id)
const banIds = input => Array.from(R.plan(input).banTips, r => r.id)
const plain = value => JSON.parse(JSON.stringify(value))

test('ranked opens without personal defaults, validates preferences and understands lane aliases', () => {
  assert.deepEqual(plain(R.preferences()), {role:'',style:'auto',stars:[]})
  assert.deepEqual(plain(R.preferences({role:'toString',style:'__proto__',stars:['61','61','-1',1,'__proto__'],private:'x'})),
    {role:'',style:'auto',stars:['61']})
  for (const role of [null, 'unknown', '__proto__', ['top']]) {
    assert.deepEqual(picks({role}), [])
    assert.deepEqual(banIds({role}), [])
  }
  assert.equal(Engine.findHero('狐狸').id,'103')
  assert.equal(Engine.findHero('发条').id,'61')
  assert.equal(Engine.findHero('泰坦').id,'111')
})

test('all champions have eligible lanes, styles respect lane and never use Mayhem results', () => {
  const original = fs.readFileSync('src/ranked.js','utf8')
  const stripped = Object.fromEntries(ids.map(id => [id,{name:heroes[id].name}]))
  const offline = vm.runInNewContext(original + '\nRanked',{DB:{heroes:stripped}})
  assert.equal(ids.length,173)
  for (const id of ids) {
    assert.ok(R.roles(id).length,heroes[id].name)
    assert.ok(Object.keys(R.styleNames).some(style => style !== 'auto' && R.is(id,style)),id)
    for (const role of R.roles(id)) {
      assert.deepEqual(picks({role,pickable:[id]}),[id])
      assert.deepEqual(picks({role,stars:[id],bans:[id],pickable:[id]}),[])
    }
  }
  for (const role of Object.keys(R.roleNames)) for (const style of Object.keys(R.styleNames)) {
    const input = {role,style}
    const result = R.plan(input), rows = result.picks
    assert.deepEqual(plain(result),plain(offline.plan(input)))
    assert.ok(rows.length && rows.length <= 3)
    assert.equal(new Set(picks(input)).size, rows.length)
    for (const row of rows) {
      assert.ok(R.roles(row.id).includes(role))
      assert.ok(result.fallback || style === 'auto' || R.is(row.id,style))
      assert.ok(row.short.length < 48 && row.short.length > 1)
      assert.doesNotMatch(row.reason,/undefined|NaN|胜率|评分/)
    }
  }
})

test('a tank request and a damage request use the same draft but different pools and reasons', () => {
  const input = {role:'top',allies:['222','61','117','64'],enemies:['157','24','51','107'],bans:['89','238','111','67','126']}
  const a = R.plan({...input,style:'tank'})
  const b = R.plan({...input,style:'damage'})
  assert.equal(a.picks[0].id,'54')
  assert.match(a.picks[0].reason,/贾克斯/)
  assert.ok(b.picks.every(x => R.is(x.id,'damage') && !R.is(x.id,'tank')))
  assert.ok(!b.picks.some(x => x.reason.includes('我方物理伤害多')), 'Orianna contributes magic damage')
  const fallback = R.plan({role:'bottom',style:'tank',stars:['54']})
  assert.equal(fallback.fallback,true)
  const forced = {role:'bottom',pickable:['523']}
  assert.deepEqual(plain(R.plan({...forced,style:'protect'}).picks),plain(R.plan(forced).picks))
  assert.ok(picks({...input,style:'tank',stars:['36']}).includes('36'))
  assert.match(fallback.message,/下路.*扛伤/)
  assert.ok(fallback.picks.every(x=> R.roles(x.id).includes('bottom')))
  assert.deepEqual(picks({role:'top',style:'tank',pickable:['54','266']}), ['54'])
  assert.deepEqual(picks({role:'top',style:'tank',pickable:['266','111']}), ['266'])
})

test('synergies, target selection and familiar champions only respond to visible signals', () => {
  assert.equal(picks({role:'utility',allies:['236']})[0],'267')
  assert.match(R.plan({role:'utility',allies:['236']}).picks[0].reason, /卢锡安/)
  assert.equal(picks({role:'top',style:'engage',allies:['157']})[0],'54')
  assert.equal(picks({role:'middle',style:'damage',stars:['61']})[0], '61')
  assert.equal(picks({role:'middle',style:'tank',enemies:['99','112']})[0], '3')
  assert.equal(picks({role:'jungle',style:'tank',enemies:['24','157','51']})[0],'33')
  assert.ok(picks({role:'bottom',style:'damage',enemies:['14','516']}).every(id => R.is(id,'melt')))
  const ally = R.plan({role:'utility',style:'protect',allies:['222'],enemies:['238','7']})
  assert.ok(ally.picks.some(x=>x.reason.includes('金克丝') && x.reason.includes('劫')))
  assert.notDeepEqual(picks({role:'top',style:'damage',allies:['119','157']}),picks({role:'top',style:'damage',allies:['45','103']}))
  assert.ok(picks({role:'top',style:'damage',allies:['119','157']}).every(id=>R.is(id,'magic')))
  assert.deepEqual(picks({role:'middle',stars:['117']}),picks({role:'middle'}))
})

test('locked, unowned, banned, ally-intended and duplicate champions are removed first', () => {
  const state = {role:'top',style:'tank',stars:['54','516'],allies:['516'],enemies:['897'],bans:['54','54'],
    intents:['14'],pickable:['54','516','897','14','98','98','bad','222']}
  assert.deepEqual(picks(state),['98'])
  assert.deepEqual(picks({...state, mine:'98'}),[])
  assert.deepEqual(picks({...state, phase:'locked'}),[])
  assert.deepEqual(banIds({...state, mine:'98'}),[])
  assert.deepEqual(picks({...state, pickable:[]}),[])
  assert.ok(picks({...state,pickable:null}).length >= 1)
  assert.deepEqual(picks({...state, intent:'98'}),['98'])
  assert.ok(!picks({...state, intents:['98','14']}).length)
  const candidates = {role:'top',style:'tank',phase:'ban',intent:'114',intents:['67'],stars:['48'],
    bans:['122'],allies:['24'],bannable:['114','67','48','122','24','126']}
  assert.deepEqual(banIds(candidates),['126'])
  assert.deepEqual(banIds({...candidates,phase:'pick'}),[])
  assert.deepEqual(banIds({role:'top',bans:ids.slice(0,10)}),[])
  assert.deepEqual(banIds({...candidates, bannable:[]}),[])
  assert.notDeepEqual(banIds({role:'middle',style:'poke'}),banIds({role:'middle',style:'tank'}))
  assert.deepEqual(plain(R.plan({role:'utility',intents:['236']})),plain(R.plan({role:'utility'})))
})

test('adversarial drafts remain deterministic across roles, bans, styles and pool limits', () => {
  for (let i = 0; i < ids.length; i++) {
    const order = ids.slice(i).concat(ids.slice(0,i))
    const input = {role:Object.keys(R.roleNames)[i%5], style:Object.keys(R.styleNames)[i%6],
      enemies:order.slice(0,5), allies:order.slice(5,8), bans:order.slice(8,9+i%10), intents:order.slice(18,19),
      stars:order.slice(9,24),intent:order[21],pickable:order.slice(0,100),bannable:order.slice(0,130)}
    const before = JSON.stringify(input)
    const result = R.plan(input)
    assert.deepEqual(plain(R.plan(input)),plain(result))
    assert.equal(JSON.stringify(input), before)
    const used = [...input.enemies, ...input.allies, ...input.bans, ...input.intents]
    for (const row of result.picks) {
      assert.ok(!used.includes(row.id) && input.pickable.includes(row.id))
      assert.ok(R.roles(row.id).includes(input.role) && Number.isFinite(row.score))
      assert.ok(row.short.length < 48 && row.short.length > 0)
      assert.doesNotMatch(row.reason,/undefined|NaN/)
    }
    for (const row of result.banTips)
      assert.ok(!used.includes(row.id) && !input.stars.includes(row.id) && input.bannable.includes(row.id) && row.id !== input.intent)
  }
})
