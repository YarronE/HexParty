'use strict'
const Engine = (() => {
  const { heroes: H, augments: A, items: I } = DB
  const has = (list, id) => list.split(' ').includes(String(id))
  const labels = {
    marksman: '射手',
    mage: '法师',
    assassin: '刺客',
    tank: '坦克',
    fighter: '战士',
    support: '辅助',
  }
  const functions = {
    front: '前排',
    start: '开团',
    peel: '保护',
    ad: '物理输出',
    ap: '魔法输出',
    carry: '持续输出',
  }
  const weights = { front: 22, start: 16, peel: 12, ad: 13, ap: 13, carry: 14 }
  const norm = (s) =>
    String(s ?? '')
      .toLowerCase()
      .replace(/[\s·，。！!：:\-]/g, '')
  const aliases = {
    222: '金克斯,爆爆',
    54: '石头,石头人',
    53: '机器人',
    111: '泰坦',
    21: '女枪,好运姐',
    202: '戏命师,瘸子',
    40: '风女',
    51: '女警',
    67: 'vn',
    81: 'ez',
    98: '腰子',
    238: '儿童劫',
    99: '光辉,拉克斯',
    157: '亚索,快乐风男',
    36: '蒙多',
    63: '火男',
    16: '奶妈',
    37: '琴女',
    45: '小法',
    32: '木木',
    14: '塞恩',
    117: '露露',
    64: '瞎子',
    136: '龙王',
    164: '青钢影',
    86: '德玛',
    104: '男枪',
    11: '剑圣',
    268: '沙皇',
    30: '死歌',
    12: '牛头',
    897: '奎桑提,ksante',
    17: '提莫队长',
  }
  const keys = (x, isHero) =>
    [x.name, x.title || '', x.id, ...x.keys.split(','), ...(isHero ? aliases[x.id] || '' : '').split(',')]
      .map(norm)
      .filter(Boolean)
  const matches = (x, q, hero = false) =>
    !q || keys(x, hero).some((s) => s.includes(norm(q))) || (!hero && norm(x.text).includes(norm(q)))
  function findHero(q) {
    if (!norm(q)) return
    const exact = Object.values(H).find((h) => norm(h.name) === norm(q))
    if (exact) return exact
    const found = Object.values(H).filter((h) => keys(h, true).includes(norm(q)))
    if (found.length === 1) return found[0]
  }
  function traits(h) {
    const i = h.id,
      role = h.roles[0],
      tank = role === 'tank',
      adc = role === 'marksman',
      mage = role === 'mage'
    const utility = has('16 26 37 40 44 117 267 350 412 427 432 497 888 902', i)
    const physical =
      has('14 72 78 897 235 555 805', i) ||
      ((adc || role === 'fighter' || role === 'assassin') &&
        !has('7 10 17 28 38 55 60 68 76 79 82 84 105 131 245 876 887', i))
    const magic =
      (mage || !physical || has('10 17 42 55 68 76 77 79 82 96 102 110 131 145 245 876 887', i)) &&
      !utility &&
      (!tank || has('3 20 27 31 32 54 154', i))
    return {
      front: tank || has('6 19 44 48 50 58 59 75 77 79 82 86 106 120 122 150 240 266 420 875', i),
      start: has(
        '1 3 9 12 14 20 22 32 33 53 54 56 57 59 62 72 79 85 89 106 111 113 120 127 131 147 150 154 254 412 497 516 518 526 777 875',
        i,
      ),
      peel: utility || has('3 10 12 25 34 43 53 57 61 78 89 98 99 111 147 201 223 235 526', i),
      ad: physical,
      ap: magic,
      carry: adc || has('2 11 13 23 24 30 48 50 63 69 74 75 82 122 136 157 200 235 268 777 887', i),
    }
  }
  const peak = Object.fromEntries(Object.values(H).map((h) => [h.id, Math.max(...Object.values(h.aug))]))
  const profile = Object.fromEntries(Object.values(H).map((h) => [h.id, traits(h)]))
  function team(ids) {
    const count = {},
      missing = []
    let score = 0
    for (const k in functions) {
      count[k] = ids.filter((i) => profile[i][k]).length
      if (count[k]) score += weights[k]
      else missing.push(k)
    }
    if (count.front > 1) score += 5
    if (count.carry > 1) score += 5
    const avg = ids.reduce((sum, i) => sum + H[i].wins / H[i].games, 0) / (ids.length || 1)
    return { ids, count, score, missing, rank: score + Math.min(8, Math.max(-8, (avg - 0.5) * 160)) }
  }
  function plans(locked, pool) {
    if (
      locked.length > 5 ||
      pool.length > 15 ||
      new Set([...locked, ...pool]).size !== locked.length + pool.length
    )
      throw Error('检查英雄池是否重复或超出人数')
    const n = Math.min(5, pool.length + locked.length)
    const options = []
    function choose(ids, start) {
      if (ids.length === n) {
        options.push(team(ids))
        return
      }
      for (let i = start; i <= pool.length - (n - ids.length); i++) choose([...ids, pool[i]], i + 1)
    }
    choose(locked, 0)
    return options.sort((a, b) => b.rank - a.rank).slice(0, 3)
  }
  function gain(locked, id) {
    const before = team(locked)
    const after = team([...locked, id])
    return {
      gain: after.score - before.score,
      adds: before.missing.filter((k) => profile[id][k]).map((k) => functions[k]),
    }
  }
  const pairs = [
    ['1048 1092 1118 3123', '1047 1077 1080 1328 1336 2010', '暴击几率能兼顾更多触发效果。'],
    ['1029', '1058 2010 2016 2127', '技能能触发攻击特效，留意同目标冷却。'],
    ['1092', '1036 1045 2102', '持续灼烧也有机会暴击。'],
    ['1041 1056 1152 1353 1375', '1181', '最大生命值也能转成普攻伤害。'],
    ['1041 1056 1353 1375', '1152', '都适合叠生命，先看心之钢还能叠多久。'],
    ['1019 1027 1063 1073 1315', '1019 1027 1063 1073 1315', '位移能同时触发两个效果，留一次撤退。'],
    ['1048 1058 1133 1045 1415', '1068 1388 1103 1150 1151', '多放几次技能，就多几次触发机会。'],
    ['1071 1115 1170', '1081 1022 3052 1079', '在射程边缘走砍，别为追人丢掉距离。'],
    ['1097 1390 3094', '1030 1129', '叠法强还能加强另一项效果。'],
    ['1098', '1068 1388 2100', '技能急速还能提供移速。'],
    ['1037 1118 1141 1324', '1076 1095 2104 3025 3149 3163', '一轮治疗或护盾可以兼顾多种收益。'],
    ['1088 3055 3118', '1011 1112 1194 1211 1344 1349 1413 2134', '围绕开大打团，注意强化本身也可能有冷却。'],
    ['1018 1136 1149 1323 1375', '1018 1136 1149 1323 1375', '一次定身可以触发多项效果。'],
    ['1204', '1353 1390 1375 1152', '都看重长期叠层，后期再拿剩余时间短。'],
    ['1022 1081 1079 1328', '1036 1051 1058 1181 3016', '攻速提高后能更频繁触发普攻效果。'],
  ]
  const clashes = [
    [
      '1004',
      '1011 1088 1112 1194 1211 1344 1349 1413 2134 3055 3118',
      '大招被封印，依赖大招的效果可能失效。',
    ],
    ['1134', '1115 1170 1071 3052', '转近战后不能照搬远程走砍思路。'],
    ['1205', '1206', '两项属性转换方向相反，先确认游戏内效果。'],
    ['2018', '1022 1081 1328 1079', '攻速会转成技能急速，无法按平常方式提升普攻频率。'],
  ]
  const requirements = {
    1152: ['3084'],
    1318: ['3157'],
    1319: ['3068', '6664'],
    1320: ['6676'],
    1336: ['3031'],
    1361: ['3068', '6664'],
    1379: ['124011'],
    1996: ['3078', '3100', '6662'],
    2140: ['3074'],
    2141: ['3074', '3748', '6698'],
    2143: ['6610'],
    2157: ['6333'],
    3150: ['4646'],
  }
  const paths = { auto: '常规', attack: '普攻', spell: '技能', guard: '前排', help: '保护' }
  const interests = {
    attack:
      '1007 1022 1036 1047 1051 1058 1071 1074 1077 1079 1081 1087 1115 1129 1170 1181 1225 1320 1322 1328 1336 2009 2010 2016 2096 3016 3018 3048 3052 3058 3078 3085 3129 3131',
    spell:
      '1004 1029 1030 1045 1048 1067 1068 1088 1092 1097 1103 1113 1133 1150 1151 1156 1311 1349 1373 1388 1390 1415 2018 2054 2062 2072 2073 2087 2100 2103 2123 3036 3055 3086 3094 3118 3123 3150 3159',
    guard:
      '1001 1013 1018 1020 1041 1056 1057 1063 1136 1149 1152 1181 1319 1323 1344 1353 1361 1375 1401 1413 2076 2077 2102 2138 2139 3049 3053 3134 3262 3263 3264 3265',
    help: '1005 1015 1037 1072 1076 1095 1118 1141 1301 1324 1331 1379 1420 2004 2104 2144 3025 3039 3149 3163',
  }
  const natural = (h) =>
    has('17 81 42 110 901 235 555 25 26 147 50 68 79 131 876 887', h.id)
      ? 'spell'
      : has('11 23 24 39 48 75 157 200 233 234 777 895', h.id)
        ? 'attack'
        : {
            marksman: 'attack',
            mage: 'spell',
            assassin: 'spell',
            tank: 'guard',
            support: 'help',
            fighter: 'guard',
          }[h.roles[0]]
  const tips = {
    222: {
      1336: '火箭的范围普攻也走暴击路线，先确认能做无尽。',
      1071: '用火箭射程拉开距离，敌人贴脸再留夹子。',
      1225: '机枪叠攻速后持续普攻，更容易打出额外弩箭。',
      1328: '机枪叠攻速，切火箭打密集站位。',
    },
    54: {
      1088: '第一段先手，留第二段追后排或回头保人。',
      3055: '需要你开团时，让队友等大招转好再接团。',
      1353: '走肉装时更合适。打爆发则留意大招相关强化。',
    },
    111: { 1018: '普攻定身或钩中后获得护盾，进场时先找能控住的目标。' },
    86: { 1214: '直接强化 E 的旋转输出，留 Q 接近目标。', 1092: 'E 连续造成伤害，适合往暴击路线走。' },
    45: { 1204: '尽早拿，给被动叠法强留出时间。' },
    11: { 1058: '普攻缩短 Q 的冷却，下一轮 Q 留来躲关键技能。' },
    17: { 1092: '蘑菇和毒伤都适合围绕持续伤害构筑。' },
    63: { 1045: '用技能覆盖多名敌人，叠加灼烧来压低血线。' },
    117: { 1037: 'E 给正在被集火的队友，护盾吃到强度加成。' },
  }
  function advice(h, id, picked, owned = [], style = 'auto') {
    const n = h.aug[id] || 0,
      low = n < 3000
    const route = style === 'auto' ? natural(h) : style
    const fits = has(interests[route], id)
    const ready = requirements[id]?.some((i) => owned.includes(i))
    const support =
      owned.some((i) => I[i].tags.includes('CriticalStrike')) && has('1048 1092 1077 1328 2010 3123', id)
    let note = '',
      link = 0
    for (const [group, sign] of [
      [pairs, 1],
      [clashes, -1],
    ]) {
      for (const [a, b, message] of group) {
        const found = picked.find((k) => k !== id && ((has(a, id) && has(b, k)) || (has(b, id) && has(a, k))))
        if (found) {
          link = sign
          note = '搭配「' + A[found].name + '」' + message
          break
        }
      }
    }
    if (!note && ready)
      note =
        '已购' +
        requirements[id]
          .filter((i) => owned.includes(i))
          .map((i) => I[i].name)
          .join('、') +
        '，路线匹配。'
    if (!note && support) note = '已买暴击装备，可以利用现有暴击几率。'
    if (!note) note = tips[h.id]?.[id] || ''
    if (!note && requirements[id]) note = '关联装备 · ' + requirements[id].map((i) => I[i].name).join(' / ')
    if (!note && id === '3081') note = '出装页可查该英雄的命运首件。'
    if (!note && id === '12317') note = '转换后请按实际结果重新记录已选。'
    if (!note && has('1071 1115 1170', id) && profile[h.id].carry)
      note = '对面突进多时，留在己方前排身后输出。'
    if (!note && has('1018 1136 1323 1375', id)) note = '先确认能稳定定身或缚地，只有减速不够。'
    if (!note && has('1154 1353 1390 1204', id)) note = '越晚拿，留给你叠层的时间越少。'
    if (!note && id === '1004') note = '如果队友靠你的大招先手，先看其他牌。'
    if (!note && id === '1325') note = '缺少保护时，先考虑能否活到第二轮输出。'
    if (!note && fits)
      note = {
        attack: '需要能持续普攻的输出空间。',
        spell: '适合围绕技能打伤害或反复消耗。',
        guard: '适合贴近敌人、替队友争取输出时间。',
        help: '优先看能否稳定给队友提供增益。',
      }[route]
    if (!note) note = n ? '按触发条件选择，留意本局打法。' : '暂无该英雄的持有样本。'
    const label =
      link < 0
        ? '留意冲突'
        : ready
          ? '已有装备'
          : link > 0
            ? '强化联动'
            : support
              ? '暴击搭配'
              : fits
                ? paths[route] + '路线'
                : '通用参考'
    const frequency = Math.sqrt(n / peak[h.id])
    const rank = n
      ? frequency * 50 +
        (fits ? 20 : 0) +
        (ready ? 30 : support ? 12 : 0) +
        (link > 0 ? 28 : link < 0 ? -120 : 0) -
        (low ? 65 : 0)
      : -200
    return { id, n, low, note, link, label, rank }
  }
  const exclusive = [
    ['3033', '3036', '6694', '3071', '3302'],
    ['3135', '3137'],
    ['3074', '3748', '6698', '6631'],
    ['3156', '3053', '6673'],
    ['3003', '3004', '3119'],
  ]
  function conflicts(id, owned, picked = []) {
    return exclusive.some(
      (set) =>
        set.includes(id) &&
        owned.some((k) => k !== id && set.includes(k)) &&
        !(picked.includes('2141') && set.includes('3074')),
    )
  }
  const issues = {
    heal: ['对面回血多', '重伤能压低回复。反甲需要对方普攻你。', ['3033', '3165', '6609', '3075']],
    armor: ['护甲高', '物理伤害优先看穿甲，别重复购买轻语系装备。', ['3036', '3033', '6694', '3071']],
    resist: ['魔抗高', '用百分比法穿应对高魔抗。', ['3135', '3137']],
    magic: ['魔法爆发', '魔抗或法术护盾能提高容错。', ['3102', '3156', '2504', '3065', '4401', '3091']],
    dive: [
      '怕被突进',
      '看你需要凝滞、护盾还是护甲。',
      ['3157', '6673', '3053', '6333', '3143', '3109', '3190', '3814'],
    ],
    hp: ['前排血厚', '持续作战时考虑按生命值造成伤害的装备。', ['3153', '6653']],
  }
  function alternatives(h, picked, owned, flags) {
    const out = new Map()
    function add(id, reason) {
      if (owned.includes(id) || !I[id] || conflicts(id, owned, picked)) return
      const n = h.gear[id] || 0
      if (!out.has(id)) out.set(id, { id, n, reasons: [] })
      out.get(id).reasons.push(reason)
    }
    for (const id of picked) for (const i of requirements[id] || []) add(i, A[id].name)
    if (picked.includes('3081') && !owned.length) for (const x of h.fate) add(x.item, '命运首件')
    const common = (ids) =>
      [...ids]
        .filter((id) => !owned.includes(id) && !conflicts(id, owned, picked))
        .sort((a, b) => (h.gear[b] || 0) - (h.gear[a] || 0))
    for (const f of flags) {
      for (const i of common(issues[f][2]).slice(0, 2)) add(i, issues[f][0])
    }
    if (picked.includes('1092') && profile[h.id].ap) add('6653', '易损 · 灼烧')
    if (picked.includes('1029')) add(profile[h.id].ap ? '3115' : '3153', '虚幻武器 · 攻击特效')
    for (const i of common(Object.keys(h.gear))
      .filter((i) => h.gear[i] >= 3000)
      .slice(0, 14))
      add(i, '常见成装')
    return [...out.values()].slice(
      0,
      Math.max(8, [...out.values()].filter((x) => x.reasons.some((r) => r !== '常见成装')).length),
    )
  }
  return {
    paths,
    natural,
    conflicts,
    labels,
    functions,
    profile,
    norm,
    keys,
    matches,
    findHero,
    team,
    plans,
    gain,
    advice,
    requirements,
    issues,
    alternatives,
  }
})()
