'use strict'
// This module handles only public, catalogued facts. No account identifiers,
// timers, off-screen predictions or automatic purchases are needed.
const Coach = (() => {
  const { heroes: H, items: I, augments: A } = DB
  const known = (items, catalog, max) =>
    [...new Set((Array.isArray(items) ? items : []).filter((id) => typeof id === 'string' && Object.hasOwn(catalog, id)))].slice(0, max)
  const has = (ids, id) => ids.split(' ').includes(id)
  const unique = (xs) => [...new Set(xs)]
  function draft(allies, pool, current = '') {
    const fixed = known(allies, H, 4)
    const options = known([current, ...pool], H, 16).filter((id) => !fixed.includes(id))
    const before = Engine.team(fixed)
    const original = options.includes(current) ? Engine.team([...fixed, current]) : null
    const rows = options.map((id) => {
      const h = H[id], team = Engine.team([...fixed, id])
      const adds = before.missing.filter((k) => !team.missing.includes(k)).map((k) => Engine.functions[k])
      const loses = original ? team.missing.filter((k) => !original.missing.includes(k)).map((k) => Engine.functions[k]) : []
      const pct = h.games ? h.wins / h.games : .5
      // With no locked team there is no coverage deficit to infer. As the team
      // fills, relative coverage matters more than the overall sample.
      const fit = (team.score - before.score) * Math.min(1, fixed.length / 3)
      const strength = Math.max(-10, Math.min(10, (pct - .5) * 165))
      const reason = fixed.length === 0 ? Engine.labels[h.roles[0]] + ' · 暂按英雄样本比较'
        : adds.length ? '补' + adds.slice(0, 2).join('、')
          : team.count.front === 2 && Engine.profile[id].front ? '分担前排压力'
            : team.count.carry === 2 && Engine.profile[id].carry ? '增加持续输出'
              : '同类职责已有队友'
      const trade = loses.length ? '会少' + loses.slice(0, 2).join('、')
        : fixed.length === 4 && team.missing.length ? '仍缺' + Engine.functions[team.missing[0]] : ''
      return { id, current: id === current, adds, loses, reason, trade, pct, score: team.score,
        rank: fit + strength + Number(id === current) * 1.5 }
    })
    return rows.sort((a, b) => b.rank - a.rank || Number(b.current) - Number(a.current) || b.pct - a.pct)
  }

  function shortlist(allies, pool, current) {
    const rows = draft(allies, pool, current)
    const shown = rows.slice(0, 3)
    const me = rows.find((row) => row.current)
    if (me && !shown.includes(me)) shown[shown.length - 1] = me
    return shown
  }

  const signals = {
    heal: { label: '回复', tip: '重伤', items: '3072 3074 6617 6620 124011 3107 6610 2502',
      augments: '1020 1060 1067 1077 1138 1344 1379 1996 2043 2073 2077 2098 2132 3121 3131' },
    armor: { label: '护甲', tip: '物理穿透', items: '3075 3110 3143 6665 3068 3742 6662 2525',
      augments: '1001 1063 2138 3265' },
    resist: { label: '魔抗', tip: '法术穿透', items: '2504 3065 4401 6665 3156 3091 3102 8020 6664',
      augments: '1001 1063 2138 3264' },
    hp: { label: '堆血', tip: '按生命打伤害', items: '3084 3083 2501',
      augments: '1013 1041 1056 1152 1353 1375 1401' },
    shield: { label: '护盾', tip: '削盾', items: '3053 6673 3190 3119 3156 6692',
      augments: '1018 1057 1180 1315 1331 1333 1344 2131 2144 3025 3051' },
    crit: { label: '暴击', tip: '减暴击伤害', items: '3031 3032',
      augments: '1047 1048 1077 1080 1092 1328 1336 2010 3018 3123' },
    rapid: { label: '普攻', tip: '减攻速或补护甲', items: '3124 3085 6672 3115',
      augments: '1022 1081 1225 1322 1328 2009 2010 3058' },
    magic: { label: '魔法伤害', tip: '魔抗或法术盾', items: '3089 4645 4646 3135 3137 6655',
      augments: '1030 1097 1156 3150' },
  }

  // Manual observations are separate from the live snapshot and disappear on
  // a new game. A fresh inventory always replaces, never appends to, the old one.
  function opponents(roster, snapshots = [], notes = []) {
    const ids = known(roster, H, 5)
    const live = Array.isArray(snapshots) ? snapshots : []
    const manual = Array.isArray(notes) ? notes : []
    if (!ids.length && !live.length) ids.push('')
    return ids.map((hero) => {
      const rows = live.filter((x) => hero && x?.hero === hero)
      const row = rows.length === 1 ? rows[0] : null
      const note = manual.find((x) => x?.hero === hero)
      const boots = typeof row?.boots === 'string' && Object.hasOwn(Engine.boots, row.boots) ? row.boots : ''
      const liveItems = known(row?.items, I, boots ? 5 : 6)
      const knownCards = known(row?.augments, A, 6)
      const addedItems = known(note?.items, I, 6).filter((x) => !liveItems.includes(x))
      const addedCards = known(note?.augments, A, 6).filter((x) => !knownCards.includes(x))
      return { hero, liveItems, knownCards, addedItems, addedCards, boots,
        level: Number.isInteger(row?.level) && row.level > 0 && row.level <= 30 ? row.level : null,
        items: unique([...liveItems, ...addedItems]), augments: unique([...knownCards, ...addedCards]) }
    })
  }

  // A row may be moved on the Tab scoreboard. Never attach a glyph to
  // a particular champion by the order returned by the public API.
  function visibleMarks(marks, dismissed = []) {
    if (!Array.isArray(marks)) return []
    const used = new Set()
    const result = []
    for (const mark of marks.slice(0, 30)) {
      if (!mark || !Number.isInteger(mark.row) || mark.row < 0 || mark.row > 4 ||
        !Number.isInteger(mark.slot) || mark.slot < 0 || mark.slot > 5) continue
      const ids = known(mark.candidates, A, 32)
      if (!ids.length || ids.length !== mark.candidates.length || new Set(ids.map((id) => A[id].rarity)).size > 1) continue
      const at = mark.row + '-' + mark.slot
      const key = at + '-' + ids.join('-')
      if (used.has(at) || dismissed.includes(key)) continue
      used.add(at)
      result.push({ row: mark.row, slot: mark.slot, ids, key })
    }
    return result
  }

  function facts(rows, marks = []) {
    const result = []
    for (const [key, spec] of Object.entries(signals)) {
      const examples = []
      for (const row of rows) {
        const hero = row.hero
        for (const id of row.augments.filter((x) => has(spec.augments, x)))
          examples.push({ hero, id, name: A[id].name, type: 'augment', manual: row.addedCards.includes(id) })
        for (const id of row.items.filter((x) => has(spec.items, x)))
          examples.push({ hero, id, name: I[id].name, type: 'item', manual: row.addedItems.includes(id) })
      }
      // Use only the intersection of the possible effects. A manually
      // identified augment takes precedence over an anonymous visual match.
      for (const { row, ids } of marks) {
        if (!ids.every((id) => has(spec.augments, id)) ||
            rows.some((x) => x.augments.some((id) => ids.includes(id)))) continue
        examples.push({ row, id: ids.length === 1 ? ids[0] : '',
          name: ids.length === 1 ? A[ids[0]].name : '同图强化（' + spec.label + '）',
          type: 'augment', visual: true, ambiguous: ids.length > 1 })
      }
      if (!examples.length) continue
      const heroes = unique(examples.filter((e) => !e.visual).map((e) => e.hero))
      const slots = unique(examples.filter((e) => e.visual).map((e) => e.row))
      // A visually observed player may already be counted by an item.
      const count = Math.max(slots.length, heroes.length)
      const first = examples[0]
      const hint = (first.visual ? '图标推断 · ' : first.manual ? '补录 · ' : '') +
        (count > 1 ? count + '人' + spec.label : first.name) + ' · ' + spec.tip
      result.push({ key, count, examples, hint, label: spec.label, tip: spec.tip,
        strength: Math.min(4, Math.min(count, 3) + (examples.length > count ? 1 : 0)) })
    }
    return result.sort((a, b) => b.strength - a.strength)
  }

  function buildType(h, own) {
    const profile = Engine.profile[h.id]
    const base = h.builds[0]?.items || []
    const tagged = (group, tag) => group.filter((id) => I[id]?.tags.includes(tag)).length
    const aid = (id) => has('3107 3222 3504 6616 6617 6620 6621 124011', id)
    const offensive = (id) => !aid(id) && (I[id]?.tags.includes('SpellDamage') || I[id]?.tags.includes('Damage'))
    const path = own.length >= 2 || own.some(offensive) ? own : base
    const support = path.some(aid) && path.filter(offensive).length <= 1
    const tank = profile.front && !support && !path.some(offensive)
    const spell = tagged(own.filter((i) => !aid(i)), 'SpellDamage')
    const physical = tagged(own, 'Damage')
    const isMagic = !tank && !support && (spell >= 2 || physical < 2 &&
      (spell > physical || tagged(base, 'SpellDamage') >= 2 || profile.ap && !profile.ad))
    const isPhysical = !tank && !support && (physical >= 2 || spell < 2 &&
      (physical > spell || profile.ad || tagged(base, 'Damage') >= 2))
    return { profile, isMagic, isPhysical, tank, support }
  }

  function optionsFor(h, key, own) {
    const { profile, isMagic, isPhysical, tank, support } = buildType(h, own)
    return Engine.issues[key][2].filter((id) => {
      if (!h.gear[id] || h.gear[id] < Math.max(1, h.equipped * .0005)) return false
      if (key === 'armor' || key === 'shield') return isPhysical
      if (key === 'resist') return isMagic
      if (key === 'rapid') return profile.front
      if (id === '3075') return profile.front
      if (id === '3143' || id === '3110') return profile.front || h.gear[id] >= h.equipped * .05
      if (id === '3153') return isPhysical || Engine.natural(h) === 'attack' || h.gear[id] >= h.equipped * .04
      if (has('3156 3091 3033 6609', id)) return isPhysical
      if (id === '3165') return isMagic || support
      if (id === '3102') return isMagic || support
      if (id === '6653') return isMagic || tank && h.gear[id] >= h.equipped * .05
      if (has('2504 3065 4401', id)) return profile.front || h.gear[id] >= h.equipped * .04
      return true
    })
  }

  // Public evidence can break a close call. Never override a known conflict,
  // low sample, or missing hero sample with a convenient matchup.
  function augment(h, id, picked, own, style, observations) {
    const base = Engine.advice(h, id, picked, own, style)
    if (!observations.length || base.link < 0 || base.low || !base.n ||
        !has('1028 1084 3264 3265 2138', id)) return base
    const type = buildType(h, own)
    let counter = observations.find(({ key }) => {
      if (has('1028 1084', id))
        return key === 'armor' && type.isPhysical || key === 'resist' && type.isMagic
      if (id === '3264') return key === 'magic'
      if (id === '3265') return key === 'crit' || key === 'rapid'
      return type.profile.front && (key === 'crit' || key === 'rapid' || key === 'magic')
    })
    if (!counter) return base
    const first = counter.examples[0]
    const source = first.visual ? '对方图标推断' : (H[first.hero]?.name || '对方') + (first.manual ? '补录' : '')
    const effect = id === '1028' ? '持续输出削双抗' : id === '1084' ? '双穿应对抗性' :
      id === '3265' ? '提高护甲' : id === '3264' ? '提高魔抗' : '命中后叠双抗'
    const note = source + '有' + first.name + '，' + effect + '。'
    const bonus = (first.ambiguous ? 7 : 13) + Math.min(6, (counter.strength - 1) * 3)
    return { ...base, counter: counter.key, rank: base.rank + bonus,
      label: base.link ? base.label : '应对' + counter.label, note: base.link ? base.note + note : note }
  }

  function counterContext(h, own, observations, muted) {
    const map = Object.create(null)
    for (const row of observations) {
      if (muted.includes(row.key)) continue
      const items = optionsFor(h, row.key, own)
      const base = { heal: 51, armor: 45, resist: 45, hp: 47, shield: 35, crit: 38, rapid: 34, magic: 33 }[row.key]
      const uncertain = row.examples.every((e) => e.ambiguous)
      map[row.key] = { ...row, items, weight: base + 13 * (row.strength - 1) - (uncertain ? 16 : 0) }
    }
    return map
  }

  // Bag position does not record purchase order. Only an observed transition
  // from an empty legendary inventory to one item identifies the first purchase.
  function firstPurchase(previous, items, completed = []) {
    if (previous === '?') return '?'
    if (previous) return items.includes(previous) ? previous : '?'
    if (completed.length || items.length > 1) return '?'
    if (!items.length) return ''
    return previous === '' ? items[0] : '?'
  }

  function replacement(h, picked, own, flags, completed, boots, context, explicit, first, estimate) {
    // Rank every six-slot comparison against the same underlying hero route.
    // Recomputing the route separately after each hypothetical sale can create
    // A -> B -> A recommendations on an otherwise unchanged board.
    const protectedIds = new Set(picked.flatMap((id) => Engine.requirements[id] || []))
    const locked = new Set([...protectedIds, '3003', '3004', '3119'])
    if (picked.includes('3081')) {
      if (!first || !own.includes(first)) return null
      locked.add(first)
    }
    const chosen = picked.filter((id) => id !== '3081')
    const weights = Engine.nextItems(h, chosen, [], flags, completed, boots, context).ranked
    const worth = new Map(weights.map((row) => [row.id, row]))
    const firstRoute = h.builds[0]?.items || []
    const importance = (id) => {
      const row = worth.get(id)
      const position = firstRoute.indexOf(id)
      const keep = position < 0 ? 0 : [42, 31, 18][position] || 0
      return (row?.score || 0) + keep
    }
    const choices = []
    for (const out of own) {
      if (locked.has(out)) continue
      const remaining = own.filter((id) => id !== out)
      const after = Engine.nextItems(h, chosen, remaining, flags, completed, boots, context).ranked
      for (const afterRow of after) {
        const row = worth.get(afterRow.id)
        if (!row || own.includes(row.id) || Engine.conflicts(row.id, remaining, picked)) continue
        // Never sell a current counter for another item that no longer covers it
        // unless a new named augment explicitly requires that trade.
        const responses = row.covers.filter((key) =>
          (context[key] || explicit.includes(key)) && !Engine.issues[key][2].some((id) => own.includes(id)))
        const required = afterRow.required && row.required
        const linked = row.picks.some((x) => afterRow.picks.includes(x))
        if (!required && !linked && !responses.length) continue
        const lostEffects = flags.filter((key) => {
          if (!context[key] && !explicit.includes(key)) return false
          const ids = Engine.issues[key]?.[2] || []
          return ids.includes(out) && !ids.some((id) => remaining.includes(id) || id === row.id)
        })
        if (!required && lostEffects.length) continue
        if (!required && firstRoute.slice(0, 2).includes(out)) continue
        // High confidence in a named upgrade, otherwise require a meaningful
        // improvement over the piece being replaced. Keep the current build on ties.
        const gain = importance(row.id) - importance(out)
        if (!required && gain < 30) continue
        const key = responses[0]
        const why = required || linked ? afterRow.why : context[key]?.hint || Engine.issues[key][0]
        const lost = lostEffects.length ? '会失去' + lostEffects.map((key) => signals[key]?.tip || '防突进').join('、') + '效果'
          : worth.get(out)?.picks?.length ? '会失去一项强化搭配' : firstRoute.includes(out) ? '会拆开常用组合' : ''
        const value = estimate?.measure(row.id, out)
        // A severe modeled loss can veto a speculative sale. A named quest or
        // upgrade remains under the existing objective and inventory checks.
        if (!required && value && !estimate.limited && value.benefit < -.18) continue
        choices.push({ id: row.id, out, why, lost, required, gain, linked, key, value })
      }
    }
    const rank = move => move.gain + (move.value?.adjustment || 0)
    return choices.sort((a, b) => Number(b.required) - Number(a.required) || rank(b) - rank(a) ||
      (h.gear[a.out] || 0) - (h.gear[b.out] || 0) || a.out.localeCompare(b.out))[0] || null
  }

  function plan(h, picked, own, flags, completed = [], boots = '', rows = [], muted = [], explicit = [], marks = [], first = null, live = {}) {
    const observations = facts(rows, marks)
    const context = counterContext(h, own, observations, muted)
    const problems = unique([...flags, ...Object.keys(context)]).filter((k) => !muted.includes(k))
    const estimate = typeof GearValue === 'undefined' ? null :
      GearValue.prepare(h, own, boots, rows, buildType(h, own), picked, muted, live)
    const full = Engine.occupied(own, completed, boots) >= 6
    const base = Engine.nextItems(h, picked, own, problems, completed, boots, context, full ? null : estimate?.adjust)
    let hold = full && picked.includes('3081') && !own.includes(first) ? '命运首件未确认，先保留现装' : ''
    const trade = full && !hold ? replacement(h, picked, own, problems, completed, boots, context, explicit, first, estimate) : null
    const waiting = trade?.value?.short > 0 ? trade : null
    if (waiting) hold = '先保留现装，换' + I[waiting.id].name + '还差 ' + waiting.value.short + ' 金币'
    const swap = waiting ? null : trade
    const responses = observations.map((row) => ({
      ...row,
      muted: muted.includes(row.key),
      owned: Engine.issues[row.key][2].find((id) => own.includes(id)),
      answer: swap?.key === row.key ? swap.id : base.ranked.find((item) => item.covers.includes(row.key))?.id,
      suitable: !!context[row.key]?.items.length,
    }))
    return { ...base, full, swap, responses, hold, waiting, estimate }
  }

  return { draft, shortlist, opponents, visibleMarks, facts, augment, firstPurchase, plan }
})()
