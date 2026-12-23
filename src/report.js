'use strict'
const Report = (() => {
  const roles = { damage: '输出', front: '前排', help: '辅助', mix: '战士' }
  const fields = {
    k: '击杀',
    d: '死亡',
    a: '助攻',
    hit: '对英雄伤害',
    tank: '承伤',
    save: '友方治疗和护盾',
    cc: '控制秒数',
  }
  const metrics = { fight: '参战', hit: '输出', tank: '承伤', save: '保护', cc: '控制', life: '存活效率' }
  const weight = {
    damage: [26, 41, 6, 4, 8, 15],
    front: [25, 12, 32, 6, 18, 7],
    help: [27, 6, 8, 34, 17, 8],
    mix: [27, 26, 21, 5, 10, 11],
  }
  const optional = ['hit', 'tank', 'save', 'cc']
  const roleFor = (h) => ({ tank: 'front', support: 'help', fighter: 'mix' })[h?.roles[0]] || 'damage'
  const plain = {
    fight: '团战参与',
    hit: '火力输出',
    tank: '前线承伤',
    save: '队友保护',
    cc: '控制贡献',
    life: '生存表现',
    k: '击杀贡献',
    a: '助攻贡献',
    zero: '等待数据',
  }
  const awards = {
    fight: [
      ['全勤打卡王', '参与了 # 次击杀。团战可以迟到，但名单上得有我。'],
      ['团战钉子户', '参与击杀 # 次。桥上但凡有点动静，就有你的名字。'],
    ],
    hit: [
      ['峡谷拆迁办', '打出 # 点英雄伤害。对面血条按平方米结算。'],
      ['血条橡皮擦', '# 点英雄伤害。对面刚画好的血条又得重画。'],
    ],
    tank: [
      ['桥头收费站', '扛下 # 点伤害。想从桥上过，先把技能交了。'],
      ['技能回收站', '收下 # 点伤害。对面的技能几乎都寄到你家。'],
    ],
    save: [
      ['全桥临时医保', '给队友补了 # 点治疗和护盾。这局先看病，后结账。'],
      ['血条缝纫机', '治疗和护盾合计 # 点。队友的血条开线了，你又给缝上。'],
    ],
    cc: [
      ['峡谷红绿灯', '控制 # 秒。对面排了半天队，终于能按键了。'],
      ['暂停键管理员', '累计控制 # 秒。对面以为键盘掉线了。'],
    ],
    life: [
      ['泉水低频用户', 'KDA 达到 #，回一趟家能报销好几个人头。'],
      ['生存节目嘉宾', '这局 KDA 达到 #，下期节目还请你来。'],
    ],
    k: [
      ['尾款结算员', '拿到 # 次击杀。残血的事，财务已经处理了。'],
      ['收工铃', '击杀 # 次。铃一响，对面准时回家。'],
    ],
    a: [
      ['群聊气氛组', '助攻 # 次。每张合照你都站在旁边比耶。'],
      ['人头合伙人', '拿了 # 个助攻。你负责铺路，朋友负责领奖。'],
    ],
    zero: [['开局留影', '暂时没有可计分的贡献，看看是不是少填了数字。']],
  }
  const sample = [
    ['小鱼干', '222', 'damage', 18, 7, 21, 53180, 20140, 0, 5],
    ['不许过桥', '111', 'front', 4, 11, 35, 16460, 64900, 0, 43],
    ['血条售后', '117', 'help', 2, 5, 41, 11260, 16500, 26840, 23],
    ['一颗雪球', '54', 'front', 8, 10, 26, 28100, 47280, 0, 32],
    ['今晚不睡', '99', 'damage', 14, 6, 24, 44320, 21500, 5340, 24],
  ].map(([name, hero, role, k, d, a, hit, tank, save, cc]) => ({
    name,
    hero,
    role,
    k,
    d,
    a,
    hit,
    tank,
    save,
    cc,
  }))
  const empty = () => ({
    name: '',
    hero: '',
    role: 'damage',
    k: '',
    d: '',
    a: '',
    hit: '',
    tank: '',
    save: '',
    cc: '',
  })
  const missing = (v) => v == null || String(v).trim() === ''
  function validate(rows, total) {
    const rs = rows.filter(
      (r) => !missing(r.name) || r.hero || Object.keys(fields).some((f) => !missing(r[f])),
    )
    if (!rs.length || rs.length > 5) throw Error('请填写同队 1 至 5 人的战绩，或载入示例。')
    const ready = rs.map((r, i) => {
      const name =
        String(r.name || '')
          .trim()
          .slice(0, 16) || '队友 ' + (i + 1)
      const x = { name, hero: r.hero, role: r.role }
      if (!Object.hasOwn(roles, x.role)) throw Error('请为每位玩家选择职责。')
      for (const f in fields) {
        if (missing(r[f]) && optional.includes(f)) {
          x[f] = null
          continue
        }
        const s = String(r[f] ?? '').trim()
        if (!/^\d{1,8}$/.test(s) || Number(s) > (['k', 'd', 'a'].includes(f) ? 999 : 9999999))
          throw Error(name + '的' + fields[f] + '请填非负整数。')
        x[f] = Number(s)
      }
      return x
    })
    const kills = ready.reduce((s, r) => s + r.k, 0)
    if (!missing(total) && (!/^\d{1,4}$/.test(String(total)) || +total < kills))
      throw Error('全队击杀数不能小于已填击杀之和。')
    const teamKills = missing(total) ? (ready.length === 5 ? kills : null) : +total
    if (ready.length === 5 && teamKills !== kills) throw Error('五人击杀之和与全队击杀数不一致。')
    if (teamKills !== null && ready.some((r) => r.k + r.a > teamKills))
      throw Error('个人击杀加助攻超过全队击杀，请检查战绩。')
    return { ready, teamKills }
  }
  function score(rows, total) {
    const { ready, teamKills } = validate(rows, total)
    const n = ready.length
    const comparison = ['fight', ...optional]
    const full = Object.fromEntries(optional.map((f) => [f, ready.every((r) => r[f] !== null)]))
    const sum = (f) => ready.reduce((s, r) => s + (r[f] || 0), 0)
    const totals = { fight: sum('k') + sum('a'), ...Object.fromEntries(optional.map((f) => [f, sum(f)])) }
    const available = { fight: !!(teamKills || (n > 1 && totals.fight)), life: !!(teamKills || totals.fight) }
    for (const f of optional) available[f] = n > 1 && full[f] && totals[f] > 0
    const used = new Set()
    const result = ready.map((r, index) => {
      const fight = r.a + r.k,
        life = fight / Math.max(r.d, 1)
      const raw = { ...r, fight, life }
      const percent = {},
        part = {},
        labels = Object.keys(metrics)
      const weights = weight[r.role]
      const denom = labels.reduce((s, f, i) => s + (available[f] ? weights[i] : 0), 0)
      for (const f of comparison) {
        if (!available[f]) continue
        const value = raw[f]
        percent[f] =
          f === 'fight' && teamKills
            ? Math.min(100, (100 * fight) / teamKills)
            : Math.min(100, (70 * n * value) / totals[f])
      }
      if (available.life) percent.life = (100 * life) / (life + 2)
      let total = 0
      labels.forEach((f, i) => {
        if (!available[f]) return
        const points = (percent[f] * weights[i]) / denom
        total += points
        part[f] = { value: percent[f], weight: (100 * weights[i]) / denom, points }
      })
      const choices = [...comparison, 'life', 'k', 'a'].filter(
        (f) => raw[f] > 0 && (available[f] || f === 'a' || f === 'k'),
      )
      const merit = (f) => {
        const base =
          f === 'life' ? life / 5 : f === 'k' || f === 'a' ? (n * raw[f]) / sum(f) : (n * raw[f]) / totals[f]
        return base * (1 + (weights[labels.indexOf(f)] || 0) / 65) * (used.has(f) ? 0.48 : 1)
      }
      const prize = choices.sort((a, b) => merit(b) - merit(a))[0] || 'zero'
      used.add(prize)
      return {
        ...r,
        index,
        part,
        score: denom ? +total.toFixed(1) : null,
        prize,
        life,
        fight,
        kp: teamKills ? fight / teamKills : null,
        shares: Object.fromEntries(optional.filter((f) => available[f]).map((f) => [f, r[f] / totals[f]])),
      }
    })
    // Inclusion-exclusion gives a guaranteed lower bound without an event timeline.
    let pair = null
    if (teamKills > 0) {
      const byParticipation = [...result].sort((x, y) => y.fight - x.fight)
      if (byParticipation.length >= 2) {
        const [a, b] = byParticipation
        const minimum = a.fight + b.fight - teamKills
        if (minimum > 0) pair = { a: a.index, b: b.index, minimum }
      }
    }
    return { result, teamKills, available, pair }
  }
  function quote(r, fun, seed) {
    const key = r.prize
    const value = key === 'life' ? r.life.toFixed(2) : r[key]?.toLocaleString('zh-CN')
    if (!fun)
      return [
        plain[key],
        key === 'zero'
          ? '暂无可比较的贡献。'
          : { k: '击杀', a: '助攻', life: 'KDA', fight: '参与击杀', ...fields }[key] + ' ' + value + '。',
      ]
    const pair = awards[key][(seed + (key === 'life' && !r.d ? 1 : 0)) % awards[key].length]
    if (key === 'life' && !r.d)
      return ['泉水低频用户', '参与击杀 ' + r.fight + ' 次，阵亡 0 次。泉水老板今天没等到你。']
    return [pair[0], pair[1].replace('#', value)]
  }
  function parse(text) {
    const lines = text
      .trim()
      .split(/\r?\n/)
      .filter((x) => x.trim())
    if (!lines.length || lines.length > 5) throw Error('请粘贴 1 至 5 行同队战绩。')
    return lines.map((l, i) => {
      const a = (/[,，\t]/.test(l) ? l.split(/[,，\t]/) : l.trim().split(/\s+/)).map((x) => x.trim())
      if (a.length < 5 || a.length > 9)
        throw Error('第 ' + (i + 1) + ' 行应为昵称、英雄、击杀、死亡、助攻及可选数据。')
      const h = Engine.findHero(a[1])
      if (!h) throw Error('第 ' + (i + 1) + ' 行没有匹配到英雄，请用完整中文名。')
      const r = { ...empty(), name: a[0], hero: h.id, role: roleFor(h) }
      Object.keys(fields).forEach((f, j) => (r[f] = a[j + 2] ?? ''))
      return r
    })
  }
  return { roles, fields, metrics, weight, roleFor, sample, empty, validate, score, quote, parse }
})()
