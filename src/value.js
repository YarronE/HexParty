'use strict'
// The offline compiler and live updater share this allowlist. Only the
// numerical fields survive. The item description never reaches the DOM.
const GearValue = (() => {
  const primary = {
    '攻击力': 'FlatPhysicalDamageMod', '法术强度': 'FlatMagicDamageMod',
    '生命值': 'FlatHPPoolMod', '护甲': 'FlatArmorMod', '魔法抗性': 'FlatSpellBlockMod',
    '%攻击速度': 'PercentAttackSpeedMod', '%暴击几率': 'FlatCritChanceMod', '%生命偷取': 'PercentLifeStealMod',
  }
  const extra = {
    '技能急速': 'haste', '%治疗和护盾强度': 'healShield', '%暴击伤害': 'critDamage',
    '%护甲穿透': 'armorPen', '%法术穿透': 'magicPen', '穿甲': 'lethality', '法术穿透': 'flatMagicPen',
  }
  const ignored = new Set(['移动速度','%移动速度','%基础法力回复','%基础生命回复','法力','%全能吸血','%韧性'])
  function parseItem(row) {
    const sell = row?.gold?.sell
    const stats = row?.stats
    if (!Number.isInteger(sell) || sell < 0 || sell > 12000 || !stats || typeof stats !== 'object' ||
        Array.isArray(stats) || typeof row.description !== 'string' || row.description.length > 16384) return null
    const block = /<stats>([^]*?)<\/stats>/.exec(row.description)?.[1]
    if (!block || block.length > 2048) return null
    const record = {sell}
    const seen = new Set()
    for (const line of block.split(/<br\s*\/?>/)) {
      const m = /^<attention>(\d{1,5}(?:\.\d{1,6})?)(%?)<\/attention>([^<>]{1,30})$/.exec(line.trim())
      if (!m) return null
      const label = m[2] + m[3]
      const key = Object.hasOwn(primary, label) ? primary[label] : Object.hasOwn(extra, label) ? extra[label] : ''
      if (ignored.has(label)) continue
      if (!key) return null
      const value = Number(m[1]) / (m[2] ? 100 : 1)
      if (seen.has(key) || value > (m[2] ? 1 : key === 'FlatHPPoolMod' ? 5000 : 500)) return null
      seen.add(key)
      if (Object.hasOwn(primary, label) && (stats[key] ?? 0) !== value) return null
      if (value > 0) record[key] = value
    }
    for (const key of Object.values(primary)) if ((record[key] ?? 0) !== (stats[key] ?? 0)) return null
    return record
  }

  // Only levels, catalogue IDs and numeric gear participate in the simulation.
  // At level 18 the normal growth curve contributes 17 growth increments.
  const validLevel = n => Number.isInteger(n) && n >= 1 && n <= 30
  function growth(level) {
    const x = level - 1
    return x * (.7025 + .0175 * x)
  }

  function champion(id, level) {
    const hero = Combat.heroes[id]
    if (!hero) return null
    const supplement = /^16\.24(?:\.|$)/.test(Combat.version) ? Combat.growth?.[id] : null
    const adGrowth = hero.attackdamageperlevel || supplement?.[0] || 0
    const speedRatio = supplement?.[1] ?? hero.attackspeed
    const scale = growth(level)
    const stats = {
      hp: hero.hp + scale * hero.hpperlevel,
      armor: hero.armor + scale * hero.armorperlevel,
      mr: hero.spellblock + scale * hero.spellblockperlevel,
      ad: hero.attackdamage + scale * adGrowth,
      speed: hero.attackspeed + scale * speedRatio * hero.attackspeedperlevel / 100,
      ratio: speedRatio, crit: supplement?.[2] ?? 2,
    }
    if (Object.values(stats).some(x => !Number.isFinite(x) || x < 0) || !stats.hp || !stats.ad || !stats.speed) return null
    return {...stats, partial: !supplement}
  }

  // Penetration is applied after any percentage adjustment, and can never
  // turn a positive resistance into a damage amplifier.
  const penetrated = (resist, pen, flat) => Math.max(0, resist * (1 - pen) - flat)
  const multiplier = (resist, pen, flat) => 100 / (100 + penetrated(resist, pen, flat))

  function equip(hero, ids) {
    const stats = { ...hero, ap: 0, chance: 0, haste: 0, heal: 0,
      armorPen: 0, magicPen: 0, lethality: 0, flatMagicPen: 0 }
    for (const id of ids) {
      const raw = Combat.items[id]
      if (!raw) return null
      stats.hp += raw.FlatHPPoolMod ?? 0
      stats.ad += raw.FlatPhysicalDamageMod ?? 0
      stats.ap += raw.FlatMagicDamageMod ?? 0
      stats.armor += raw.FlatArmorMod ?? 0
      stats.mr += raw.FlatSpellBlockMod ?? 0
      stats.speed += (raw.PercentAttackSpeedMod ?? 0) * hero.ratio
      stats.chance += raw.FlatCritChanceMod ?? 0
      stats.crit += raw.critDamage ?? 0
      stats.haste += raw.haste ?? 0
      stats.heal += raw.healShield ?? 0
      stats.lethality += raw.lethality ?? 0
      stats.flatMagicPen += raw.flatMagicPen ?? 0
      stats.armorPen += (1 - stats.armorPen) * (raw.armorPen ?? 0)
      stats.magicPen += (1 - stats.magicPen) * (raw.magicPen ?? 0)
    }
    stats.speed = Math.min(3.003, stats.speed)
    stats.chance = Math.min(1, stats.chance)
    return stats
  }

  // Compare the same reference attacks before and after the purchase. Never
  // claim to reproduce a champion's actual spell ratios, procs or rotation.
  function project(actor, targets) {
    if (!actor) return null
    const {hp, armor, mr, ad, ap, speed, haste, crit, chance, heal, armorPen, magicPen, lethality, flatMagicPen} = actor
    let physicalTaken = 0, magicTaken = 0, hit = 0, spell = 0, targetArmor = 0, targetMr = 0
    for (const target of targets) {
      const effectiveArmor = penetrated(target.armor, armorPen, lethality)
      const effectiveMr = penetrated(target.mr, magicPen, flatMagicPen)
      targetArmor += effectiveArmor
      targetMr += effectiveMr
      hit += ad * (1 + chance * (crit - 1)) * 100 / (100 + effectiveArmor)
      spell += (200 + .7 * ap) * 100 / (100 + effectiveMr)
      physicalTaken += multiplier(armor, target.armorPen, target.lethality)
      magicTaken += multiplier(mr, target.magicPen, target.flatMagicPen)
    }
    const n = targets.length
    const metrics = {
      hit: hit / n, dps: hit / n * speed, spell: spell / n,
      shield: (100 + .4 * ap) * (1 + heal), haste,
      targetArmor: targetArmor / n, targetMr: targetMr / n,
      physicalHp: hp * n / physicalTaken, magicHp: hp * n / magicTaken,
      mixedHp: 2 * hp * n / (physicalTaken + magicTaken),
    }
    return Object.values(metrics).every(x => Number.isFinite(x) && x >= 0) ? metrics : null
  }

  const fallback = {armor:100, mr:60, hp:2000, ad:100, speed:1, ratio:0, crit:2}
  function opposition(rows, level, muted) {
    const targets = []
    for (const row of rows.slice(0, 5)) {
      const named = row.hero && Object.hasOwn(DB.heroes, row.hero)
      const knownLevel = validLevel(row.level)
      const enemyLevel = knownLevel ? Math.min(row.level, 18) : level
      const base = named && champion(row.hero, enemyLevel)
      const boots = Object.hasOwn(Engine.boots, row.boots) ? row.boots : ''
      if (!base && !row.items.length && !boots) continue
      const defense = base || fallback
      const ids = row.items.slice(0, boots ? 5 : 6)
      if (boots) ids.push(boots)
      const body = equip(defense, ids)
      if (!body) continue
      if (muted.includes('armor')) body.armor = defense.armor
      if (muted.includes('resist')) body.mr = defense.mr
      targets.push({ ...body, hero: base ? row.hero : '', level: enemyLevel, assumed: !knownLevel || row.level > 18 })
    }
    return targets.length ? targets : [{...equip(fallback, []), hero:'', assumed:true}]
  }

  function prepare(h, own, boots, rows, type, picked, muted, live = {}) {
    if (typeof Combat === 'undefined' || !Combat?.items || !Combat?.heroes) return null
    const level = validLevel(live?.level) ? Math.min(live.level, 18) : 11
    const gold = Number.isFinite(live?.gold) && live.gold >= 0 && live.gold <= 1000000 ? Math.floor(live.gold) : null
    const hero = champion(h.id, level)
    if (!hero) return null
    const bag = boots ? [...own, boots] : own
    if (bag.length > 6 || new Set(bag).size !== bag.length || own.some(id => !Object.hasOwn(DB.items, id)) ||
        (boots && !Object.hasOwn(Engine.boots, boots))) return null
    const targets = opposition(rows, level, muted)
    const before = project(equip(hero, bag), targets)
    if (!before) return null
    const focus = type.tank ? 'mixedHp' : type.support ? 'shield' : type.isMagic ? 'spell' : 'dps'
    const conversion = picked.some(id => ['1205','1206','2018','3018','3058','3059'].includes(id))
    const special = ['22','104','157','200','202','221','240','429','555','777'].includes(h.id)
    const limited = hero.partial || conversion || special
    // Never expose guessed attack growth, crit multipliers or speed ratios
    // after a patch without matching supplemental data.
    const publish = metrics => {
      if (!hero.partial) return metrics
      const {hit, dps, ...safe} = metrics
      return safe
    }
    const compare = (key, next) => next[key] / before[key] - 1
    const cache = new Map()
    function measure(id, out = '') {
      if (!Object.hasOwn(DB.items, id) || !Combat.items[id] || bag.includes(id) || (out && !own.includes(out))) return null
      const key = out + '/' + id
      if (cache.has(key)) return cache.get(key)
      const sale = out ? Combat.items[out]?.sell : 0
      const total = DB.items[id].price
      if (!Number.isInteger(sale) || sale < 0 || out && sale > DB.items[out]?.price || !Number.isInteger(total) || total <= 0) return null
      const next = project(equip(hero, [...bag.filter(x => x !== out), id]), targets)
      if (!next) return null
      const net = total - sale
      const short = gold === null ? null : Math.max(0, net - gold)
      const change = k => compare(k, next)
      const cycle = (100 + next.haste) / (100 + before.haste)
      const sustain = change('mixedHp')
      const damage = type.isPhysical && type.isMagic ? (change('dps') + change('spell')) / 2 :
        type.isMagic ? change('spell') : change('dps')
      // An incremental estimate can separate comparable legal alternatives,
      // but cannot manufacture a new candidate or outrank a mandatory item.
      const benefit = type.tank ? sustain * .9 + (cycle - 1) * .1 :
        type.support ? (change('shield') * .6 + (cycle - 1) * .15 + sustain * .25) :
          damage * .75 + sustain * .2 + (cycle - 1) * .05
      const efficiency = out ? benefit * 35 - Math.max(0, net) / 750 : 10 * Math.tanh(benefit * 1.8 * 2800 / total)
      const adjustment = limited ? 0 : Math.max(-10, Math.min(10, efficiency))
      const info = {id, out, total, sale, net, short, next:publish(next), benefit:limited ? 0 : benefit, adjustment}
      cache.set(key, info)
      return info
    }
    const adjust = id => measure(id)?.adjustment ?? 0
    // The cache is scoped to one immutable plan. A data refresh or any roster,
    // inventory, level or champion change always gets a fresh evaluation.
    return { before:publish(before), targets, level, gold, focus, limited, partial: hero.partial, assumed: live?.level !== level, measure, adjust }
  }

  return {parseItem, prepare}
})()
