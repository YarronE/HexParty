const test = require('node:test')
const assert = require('node:assert/strict')
const fs = require('node:fs')
const vm = require('node:vm')
const clone = x => JSON.parse(JSON.stringify(x))

function runtime() {
  const env = vm.createContext({})
  for (const f of ['data/DB','data/Combat','src/engine','src/value','src/coach','src/ranked']) {
    vm.runInContext(fs.readFileSync(f + '.js','utf8'),env)
  }
  vm.runInContext('const {heroes:H,items:I,augments:A,meta}=DB, esc=x=>String(x)',env)
  vm.runInContext(fs.readFileSync('desktop/dataView.js','utf8'),env)
  return vm.runInContext('({H,I,A,meta,Engine,Ranked,Combat,HotData,Coach})',env)
}

// Recreate the typed desktop message entirely from public offline data. No
// fixture downloads, private cache or real client needed by the test runner.
function pack({H,I,A,Combat,meta}) {
  const heroes = {}
  for (const [id,h] of Object.entries(H)) heroes[id] = {...h,stats:Combat.heroes[id]}
  const attr = {
    FlatPhysicalDamageMod:'攻击力', FlatMagicDamageMod:'法术强度', FlatHPPoolMod:'生命值',
    FlatArmorMod:'护甲', FlatSpellBlockMod:'魔法抗性', PercentAttackSpeedMod:'%攻击速度',
    FlatCritChanceMod:'%暴击几率', PercentLifeStealMod:'%生命偷取', haste:'技能急速',
    critDamage:'%暴击伤害', healShield:'%治疗和护盾强度', armorPen:'%护甲穿透',
    magicPen:'%法术穿透', flatMagicPen:'法术穿透', lethality:'穿甲',
  }
  const items = {}
  for (const [id,vals] of Object.entries(Combat.items)) {
    const {sell,...stats} = vals
    const parts = Object.entries(stats).map(([key,value]) => {
      const label = attr[key]
      const n = label.startsWith('%') ? Number((value*100).toFixed(6)) + '%' : value
      return '<attention>' + n + '</attention>' + label.replace('%','')
    })
    items[id] = { stats, sell, price:I[id]?.price ?? 1200,
      description:'<stats>' + (parts.join('<br>') || '<attention>25</attention>移动速度') + '</stats>' }
  }
  return clone({ heroes,items,tips:Object.fromEntries(Object.keys(A).map(k=>[k,''])),
    patch:meta.patch,at:meta.at,window:meta.window,valid:meta.valid,checks:meta.checks,
    version:Combat.version,seq:Number(meta.ref.slice(6)) })
}

test('a complete pack updates hero counts, value estimates, recommendation caches and labels together', () => {
  const r = runtime(), next = pack(r)
  const first = r.Engine.advice(r.H[222],'1022',[]).rank
  const estimate = () => r.Coach.plan(r.H[222],[],[],[]).estimate.measure('3036')
  const baseline = estimate()
  next.seq++
  next.heroes['222'].aug['1022'] = next.heroes['222'].games
  next.heroes['222'].stats.hp += 50
  next.items['3036'].price += 100
  next.items['3036'].description = next.items['3036'].description.replace('35%','40%')
  const hp = next.heroes['222'].stats.hp
  assert.equal(r.HotData.apply(next,[
    {kind:'hero',id:'222',stat:'生命值',from:hp-50,to:hp},
    {kind:'item',id:'3036',stat:'售价',from:baseline.total,to:baseline.total+100},
    {kind:'item',id:'3036',stat:'护甲穿透%',from:35,to:40},
  ]),true)
  assert.equal(r.meta.ref,'data-v'+next.seq)
  assert.ok(r.Engine.advice(r.H[222],'1022',[]).rank > first)
  assert.equal(r.Combat.items['3036'].armorPen,.4)
  assert.equal(estimate().total,baseline.total+100)
  assert.ok(estimate().next.physicalHp > baseline.next.physicalHp)
  assert.ok(estimate().next.hit > baseline.next.hit)
  assert.deepEqual(clone(r.HotData.changed()),{heroes:['222'],items:['3036']})
  assert.match(r.HotData.view(),/35% → <b>40%/)
  assert.match(r.HotData.view(),/Codex 解读变化/)
  const bad = pack(r)
  assert.equal(r.HotData.apply(bad,[{kind:'item',id:'3036',stat:'<img>',from:10,to:20}]),false)
  bad.seq--
  assert.equal(r.HotData.apply(bad),false)
  assert.equal(estimate().total, baseline.total+100)
})

test('invalid or incomplete data never overwrites even the first row', () => {
  const r = runtime(), sample = pack(r)
  const previous = JSON.stringify([r.meta,r.I,r.H,r.A,r.Combat])
  for (const invalidate of [
    x=>delete x.items['3031'], x=>x.items['3036'].description='<script>alert(1)</script>',
    x=>x.heroes['222'].spells.unknown=[1,1,0], x=>x.heroes['222'].stats.armor=Infinity,
    x=>x.heroes[222].gear['bad']=1, x=>x.heroes['1'].wins++, x=>x.heroes['99'].builds[0].items[0]='-1',
    x=>x.heroes[222].aug[1022]=-1, x=>x.patch='other', x=>x.tips['1022']='<img>',
    x=>x.version='16.23.1', x=>x.at='1970-01-01T00:00:00Z',x=>x.items['3031'].sell=99999
  ]) {
    const bad = clone(sample)
    bad.items['3031'].price++
    invalidate(bad)
    assert.equal(r.HotData.apply(bad),false,String(invalidate))
    assert.equal(JSON.stringify([r.meta,r.I,r.H,r.A,r.Combat]),previous)
  }
})

test('all recommendation modules work in a no-network sandbox with or without refreshed data', () => {
  const r = runtime()
  for (const refresh of [false, true]) {
    if (refresh) assert.equal(r.HotData.apply(pack(r)),true)
    for (const h of Object.values(r.H)) {
      const choice = r.Coach.plan(h,['1022','1322'],[],[]).next[0]
      assert.ok(choice && r.I[choice.id],h.name)
      assert.ok(r.Engine.branch(h,['1022','1322']))
      assert.ok(r.Ranked.plan({role:r.Ranked.roles(h.id)[0],pickable:[h.id]}).picks.length)
    }
  }
})
