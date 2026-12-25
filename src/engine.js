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
    103: '狐狸',
    61: '发条',
    516: '羊,山羊',
    33: '龙龟',
    24: '武器,武器大师',
    59: '皇子',
    113: '猪妹',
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
    [x.name, x.title || '', x.id, ...(x.keys || '').split(','), ...(isHero ? aliases[x.id] || '' : '').split(',')]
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
    ['1336', '2010', '暴击时可追加伤害，还能再触发一次攻击特效。'],
    ['1336', '1048 3123', '技能可以暴击，做出无尽后也能利用暴击收益。'],
    ['1336', '1047 1077 1092 1328 3018', '无尽成装后，暴击还能触发追加伤害。'],
    ['1022 1081 1079 1328 1134 1322 2096 3085 3131', '1225 1074 1087 2009 2010 2016 3016 3058', '连续普攻能多次触发攻击特效。'],
    ['1029 1087 1225 2009 2010', '1036 1058 1181 2016', '能多次触发攻击特效，留意同一目标的冷却。'],
    ['1115 1071 1170', '3052', '射程提高后，在射程末端打出增伤。'],
    ['1026', '1081 1098 1322 1373 3078', '移速差能带来额外伤害，边打边拉开。'],
    ['1311', '3051', '消耗更多法力时护盾更厚，留意蓝量。'],
    ['1311 3051', '1056', '堆法力也能增加最大生命值。'],
    ['3036', '1311 1056', '两种技能轮流命中，叠起最大法力。'],
    ['1311 3051 1067', '1068 1388 2100 1058', '频繁施法可多次触发效果，注意剩余法力。'],
    ['1181', '1013', '生命值能转成普攻伤害，但星界躯体会降低输出。'],
    ['1181', '1401', '更高的最大生命值能提供额外普攻伤害。'],
    ['1007', '2157', '额外攻击力能提高死亡之舞的击杀回复。'],
    ['1007', '3058', '新增攻击力会转为攻速，适合持续普攻。'],
    ['1007', '1205', '额外攻击力会转成法强，留意技能加成。'],
    ['1206', '1097 3094 1390', '法强可以转成攻击力，先看现有装备。'],
    ['1205 3059', '1030', '转出的法强也能进一步提高技能急速。'],
    ['1205 3059', '1129', '转出的法强也能增加普攻伤害。'],
    ['1001 1063 2076 2138 3134 3263', '1324', '叠起额外双抗，治疗和护盾也会变强。'],
    ['1001 1063 2076 2138 3134 3263', '3264 3265', '额外抗性可继续放大，先看对面伤害类型。'],
    ['3264 3265', '1324', '补抗性还能提升治疗和护盾。'],
    ['1020 3131 3263', '1020 3131 3263', '低血量时多项强化生效，小心对面斩杀。'],
    ['1015', '1020 1077 2043 2073 2077 2091 2098 2132 3121 3131', '回复生命时，也能伤到附近敌人。'],
    ['1314', '1057 1180 1315 2131', '护盾触发时可短暂提高适应之力。'],
    ['1037 1076 1095 1141 1324 2004 2104 3163', '1331 1379 1420 3039', '给队友的治疗或护盾能兼顾两项效果。'],
    ['1379', '1022 1079 1081 3085', '攻速越高，用普攻治疗队友的机会越多。'],
    ['1152 1353 1375', '1013', '可以继续堆生命值，但星界躯体会降低输出。'],
    ['1152 1353 1375', '1401', '生命值加成适合需要扛伤的前排。'],
    ['1152 1353 1375 1401', '3063', '额外生命值可以提供穿甲，先确认物理输出占比。'],
    ['1002', '1318 1996', '留意装备生效的间隔，下一轮可以更快用到。'],
    ['1092 2127', '1319 1361 1320 1336 3150', '可以加强装备触发的伤害。'],
    ['1004', '1067 1133 1045 1103 1150 1151 1388', '强化基础技能，靠频繁施法持续输出。'],
    ['1018 1314 1333 1344 2144 3025 3051', '1314 1037', '护盾能带来额外收益，留好触发时机。'],
    ['1015', '1067 1060 1138 3129', '自身回复也能转化成额外伤害。'],
    ['1005 1037 1076 1095 1118 1141 2004', '1076 1095 1118 1141 2004 2104 2144 3025 3149 3163', '治疗或护盾能同时触发多项效果。'],
    ['1156', '1097 1030 3094 1390', '法强路线一致，注意任务成装时间。'],
    ['1204', '1063 1388 3016 3132', '都需要多次叠层，越早拿到收益越高。'],
    ['1048 1092 1118 3123', '1047 1077 1080 1328 1336 2010', '暴击几率能兼顾更多触发效果。'],
    ['1029', '1058 2010 2016 2127', '技能能触发攻击特效，留意同目标冷却。'],
    ['1092', '1036 1045 2102', '持续灼烧也有机会暴击。'],
    ['1041 1056 1152 1353 1375', '1181', '最大生命值也能转成普攻伤害。'],
    ['1041 1056 1353 1375', '1152', '都适合叠生命，先看心之钢还能叠多久。'],
    ['1019 1027 1063 1073 1315', '1019 1027 1063 1073 1315', '位移能同时触发两个效果，留一次撤退。'],
    ['1048 1058 1133 1045 1415', '1068 1388 1103 1150 1151', '多放几次技能，就多几次触发机会。'],
    ['1071 1115 1170', '1081 1022 3052 1079', '在射程边缘走砍，别为追人丢掉距离。'],
    ['1097 1390 3094', '1030 1129', '叠法强还能加强另一项效果。'],
    ['1116 1187 1348', '1116 1187 1348', '闪现次数或充能增加，留一次脱身。'],
    ['1329 1358 1392 2088', '1329 1358 1392 2088', '围绕雪球打消耗，确认召唤师技能栏。'],
    ['1026', '1105 1195 1305 1308 2026 2098 2125', '提高移速后，更容易拉开移速差。'],
    ['1195', '1373', '体型越小，能吃到增伤的目标越多。'],
    ['1044', '1076 1187 1416 3053 3086', '强化已有减速，方便接后续控制。'],
    ['1028', '1036 1045 2102', '持续伤害能帮助叠起减抗，尽量不断伤害。'],
    ['1113 1133 2103', '1113 1133 2103', '用远距离技能命中，兼顾两项效果。'],
    ['1018 1136 1149 1323 1375', '2077', '留好指定技能，用定身触发更多收益。'],
    ['1027 1063 1073 1315', '2064', '追击时多一段位移，留意生效条件。'],
    ['1038 1320 1326 2026 3159', '1320 1326 2026 3116 3159', '适合收尾，等目标血线下降再追击。'],
    ['1054 1996 2005 2133 2135 3048 3049 3078 3088', '1054 1996 2005 2133 2135 3048 3049 3078 3088',
      '技能之间穿插普攻，别一口气丢完技能。'],
    ['1067 1133 1390 1415 2073 2100', '1068 1388 2062 2123', '提升施法频率，多次命中才能发挥收益。'],
    ['1045 1067 1390 1415 2073 2100', '2054 2072', '尽量用指定技能覆盖多个目标。'],
    ['1020 1067 1138 2073 2132', '1332', '施法会花生命，留意回复和当前血量。'],
    ['1098', '1068 1388 2100 3060', '技能急速还能提供移速。'],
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
    ['3018', '1051 3016 1081 1328', '攻速改为暴击伤害，不能靠堆攻速加快触发。'],
    ['2018', '3018 1051 3016 3058', '攻速转换会影响依赖普攻频率的效果。'],
    ['1195', '1041 1353 1401', '体型变大后，巨人杀手的适用目标会变少。'],
    ['1332', '3051', '施法改为消耗生命，可能很难再靠耗蓝获得护盾。'],
    ['1325', '1041 1181 1353 1375', '牺牲最大生命值会抵消部分叠血收益。'],
    ['2018', '1022 1081 1328 1079', '攻速会转成技能急速，无法按平常方式提升普攻频率。'],
  ]
  // One relation per pair. A conflict overrides a positive interaction in either order.
  const synergy = new Map()
  for (const [rows, sign] of [[pairs, 1], [clashes, -1]]) {
    for (const [a, b, text] of rows)
      for (const x of a.split(' '))
        for (const y of b.split(' ')) {
          if (x === y) continue
          if (!A[x] || !A[y]) throw Error('强化联动引用未知项目 ' + x + ' / ' + y)
          for (const key of [x + '/' + y, y + '/' + x])
            if (!synergy.has(key) || sign < 0) synergy.set(key, { text, sign })
        }
  }
  const requirements = {
    1152: ['3084'],
    1156: ['3089', '3157'],
    1318: ['3157'],
    1319: ['3068', '6664'],
    1320: ['6676'],
    1336: ['3031'],
    1361: ['3068', '6664'],
    1379: ['124011'],
    1996: ['3078', '3100', '6662', '2510', '3508'],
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
  // A build needs two distinct observations, at least one of them a card.
  // A setup augment or a held item can enable the payoff.
  const schools = [
    {
      key: 'crit', title: '暴击普攻', style: 'attack',
      setup: '1047 1077 1080', payoff: '1328 1336 2010 3018', stop: '3058',
      gear: '3031 3032 3085 3094 6676 6673', stat: '暴击几率',
      add: '普攻暴击时再触发额外效果', play: '暴击后继续普攻，利用额外效果',
    },
    {
      key: 'hits', title: '持续普攻', style: 'attack',
      setup: '1022 1079 1081 1087 1225 1322 1328 2009 2096 3058 3085 3131',
      payoff: '1036 1051 1058 1074 1129 1181 2010 2016 3016', stop: '2018 3018',
      gear: '3115 3124 3153 3302 3091 6672', stat: '攻速',
      add: '已有攻速或额外攻击机会，可补攻击特效', play: '找机会连续普攻，反复触发特效',
    },
    {
      key: 'burn', title: '持续灼烧', style: 'spell',
      setup: '1045 2102', payoff: '1028 1092 2127', needsSetup: true,
      gear: '6653 2503', stat: '持续伤害',
      add: '让灼烧也能暴击或削减双抗', play: '持续命中，保持灼烧覆盖',
    },
    {
      key: 'casts', title: '连续施法', style: 'spell',
      setup: '1004 1068 1103 1150 1151 1388 2018 2100 2123',
      payoff: '1045 1067 1133 1415 2073 3086', stop: '3060',
      gear: '4628 4629 3161 6655 2503 3003', stat: '技能急速',
      add: '补技能命中时的额外效果', play: '留住目标，争取打出第二轮技能',
    },
    {
      key: 'ap', title: '法强成长', style: 'spell',
      setup: '1097 1156 1205 1390 3059 3094', payoff: '1030 1129', stop: '1206',
      gear: '3089 4645 3157 3115', stat: '法强',
      add: '用法强换急速或普攻伤害', play: '继续叠法强，同时提高额外收益',
    },
    {
      key: 'mana', title: '法力转化', style: 'spell',
      setup: '3036', payoff: '1056 1311 3051', stop: '1332 3059',
      gear: '3003 3004 3119 6655 2503 3110 6657 2522', stat: '最大法力',
      add: '利用法力提高生存或技能收益', play: '多次施法前，先看剩余法力是否够用',
    },
    {
      key: 'hp', title: '生命成长', style: 'guard',
      setup: '1013 1041 1056 1152 1353 1375 1401', payoff: '1181 3063', stop: '1325',
      gear: '3084 3083 2501 2502 3748 3068 6664', stat: '生命值',
      add: '能近身普攻时，再考虑按生命值增伤', play: '叠生命值，兼顾承伤与输出',
    },
    {
      key: 'resist', title: '双抗前排', style: 'guard',
      setup: '1001 1063 2076 2138 3134 3263', payoff: '1324 3264 3265',
      gear: '6665 3143 3110 2504 4401 3065 3075', stat: '护甲或魔抗',
      add: '看对面主要伤害，选择要放大的抗性', play: '先补对面主要伤害对应的抗性',
    },
    {
      key: 'help', title: '治疗护盾', style: 'help',
      setup: '1005 1037 1095 1118 1141 1324 1331 1379 1420 2144 3025 3149',
      payoff: '1076 2004 2104 3163',
      gear: '3107 3222 3504 6616 6617 6620 6621', stat: '治疗和护盾强度',
      add: '让治疗或护盾也能打出伤害', play: '反复给队友治疗或加盾，触发额外伤害',
    },
    {
      key: 'ult', title: '大招联动', style: '',
      setup: '1088 3055 3118', payoff: '1011 1112 1194 1211 1344 1349 1413 2134', stop: '1004',
      gear: '3118 6696', stat: '大招急速',
      add: '补开大时的额外效果', play: '配合大招冷却安排进场时机',
    },
  ]
  for (const row of schools) {
    for (const key of ['setup', 'payoff', 'gear', 'stop']) {
      const ids = row[key] ? row[key].split(' ') : []
      const catalog = key === 'gear' ? I : A
      if (ids.some((id) => !Object.hasOwn(catalog, id))) throw Error('未知流派条目 ' + row.key)
      row[key] = new Set(ids)
    }
  }
  function buildPath(h, picked, owned, style = 'auto') {
    if (!picked.length || picked.length < 2 && !owned.length) return null
    const choices = [...new Set(picked)].filter((id) => Object.hasOwn(A, id)).sort()
    const bag = [...new Set(owned)].filter((id) => Object.hasOwn(I, id)).sort()
    for (const [i, a] of choices.entries()) {
      for (const b of choices.slice(i + 1)) {
        const pair = synergy.get(a + '/' + b)
        if (pair?.sign < 0) return { conflict: pair.text, cards: [a, b], items: [] }
      }
    }
    const role = natural(h)
    const route = style === 'auto' ? role : style
    const paths = []
    for (const row of schools) {
      const cards = choices.filter((id) => row.setup.has(id) || row.payoff.has(id))
      if (!cards.length || choices.some((id) => row.stop.has(id))) continue
      const items = bag.filter((id) => row.gear.has(id) ||
        row.key === 'crit' && I[id].tags.includes('CriticalStrike'))
      if (cards.length + items.length < 2) continue
      const setup = Boolean(items.length) || cards.some((id) => row.setup.has(id))
      const payoff = cards.some((id) => row.payoff.has(id))
      if (row.needsSetup && !setup) continue
      const pivot = Boolean(row.style && row.style !== route)
      // Pick preferences cannot change already held equipment.
      const score = 4 * cards.length + 2 * Math.min(2, items.length) + Number(setup && payoff) + Number(row.style === role)
      paths.push({ row, cards, items, setup, payoff, pivot, score })
    }
    paths.sort((a, b) => b.score - a.score)
    if (paths.length > 1 && paths[0].score === paths[1].score) {
      return { split: paths.slice(0, 2).map((p) => p.row), cards: choices, items: bag }
    }
    return paths[0] || null
  }

  // Only describe explicit public evidence. Uncertain glyphs, already handled
  // threats and opponent identities never become build inputs here.
  function branch(h, picked, owned = [], style = 'auto', threats = []) {
    const path = buildPath(h, picked, owned, style)
    if (!path) return null
    const { row, conflict, split, cards, items, setup, payoff, pivot } = path
    if (conflict) return { key: 'conflict', title: cards.map((id) => A[id].name).join(' / '),
      hint: conflict, cards, items, conflict: true }
    if (split) return { key: 'split', title: '可选路线',
      hint: split.map((x) => x.title + '看' + x.stat).join('，') + '。', cards, items, conflict: false }
    const exposed = (key) => threats.some((x) => x.key === key && x.examples?.some((e) => !e.ambiguous)) &&
      !issues[key][2].some((id) => owned.includes(id))
    let hint = !payoff ? row.add : !setup ? '补' + row.stat + '，发挥已有强化' : row.play
    if (row.key === 'hp' && cards.includes('1013')) hint = '星界躯体会降低输出，优先保证能扛住第一轮'
    else if (row.style === 'attack' && profile[h.id].ad && exposed('armor')) hint = '对面堆护甲，留意穿透强化'
    else if (row.style === 'spell' && profile[h.id].ap && exposed('resist')) hint = '对面堆魔抗，留意法术穿透'
    else if (row.style === 'guard' && exposed('crit')) hint = '对面有暴击，优先考虑护甲和减暴击伤害'
    else if (row.style === 'guard' && exposed('magic')) hint = '对面有魔法输出，优先考虑魔抗'
    else if (row.key === 'crit') hint = '先看面板暴击率，已满就留位置给穿透或保命'
    return { key: row.key, title: (pivot ? '可转' : '') + row.title, hint: hint + '。', cards, items, conflict: false }
  }

  // Replacing a missing part is worth more than another similar effect.
  // A competing route never overrides the player's explicit style.
  function cardFit(h, id, picked, owned, style) {
    const path = buildPath(h, picked, owned, style)
    if (!path?.row || path.pivot && (style !== 'auto' || !path.items.length) || picked.includes(id)) return null
    const { row, setup, payoff } = path
    const driver = row.setup.has(id)
    if (!driver && !row.payoff.has(id)) return null
    if (driver && row.key === 'crit' && path.items.length >= 2) return null
    if (id === '3063' && !profile[h.id].ad && !owned.some((i) => I[i]?.tags?.includes('Damage'))) return null
    if (id === '1324' && row.key === 'help' && !owned.some((i) => I[i]?.tags?.some((t) =>
      t === 'Armor' || t === 'SpellBlock'))) return null
    const fillsGap = driver ? !setup : !payoff
    const example = path.cards.find((x) => (driver ? row.payoff : row.setup).has(x)) || path.cards[0]
    const tip = !setup && !driver ? '继续补' + row.stat
      : !payoff && driver ? '下一轮留意能利用' + row.stat + '的强化' : row.play
    return { title: row.title, weight: fillsGap ? 34 : 18, note: '配合「' + A[example].name + '」，' + tip + '。' }
  }

  function advice(h, id, picked, owned = [], style = 'auto') {
    const n = h.aug[id] || 0,
      low = n < 3000
    const route = style === 'auto' ? natural(h) : style
    const fits = has(interests[route], id)
    const ready = requirements[id]?.some((i) => owned.includes(i))
    const support =
      owned.some((i) => I[i]?.tags?.includes('CriticalStrike')) && has('1048 1092 1077 1328 2010 3123', id)
    let note = ''
    const links = [...new Set(picked)]
      .map((other) => ({ id: other, ...synergy.get(id + '/' + other) }))
      .filter((x) => x.sign)
      .sort((a, b) => a.sign - b.sign)
    const link = links[0]?.sign ?? 0
    if (link) {
      const first = links[0]
      const more = links.filter((x) => x.sign === link).length - 1
      note = (link > 0 ? '搭配' : '注意') + '「' + A[first.id].name + '」' + (more ? '等 ' + (more + 1) + ' 项' : '') + '，' + first.text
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
    const specific = Boolean(note)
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
    const gear = ready ? 30 : support ? 12 : 0
    const pair = link > 0 ? 28 + Math.min(2, links.length - 1) * 8 : link < 0 ? -120 : 0
    // Keep only the strongest explanation to avoid double-counting an effect.
    const fit = !low && link >= 0 && !ready ? cardFit(h, id, picked, owned, style) : null
    const use = fit && fit.weight > gear + pair
    const rank = n ? frequency * 50 + (fits ? 20 : 0) + (use ? fit.weight : gear + pair) - (low ? 65 : 0) : -200
    return { id, n, low, link, links, rank, specific: specific || Boolean(use),
      branch: use ? fit.title : '', label: use ? fit.title : label, note: use && !link ? fit.note : note }
  }
  const exclusive = [
    ['3033', '3036', '6694', '3071', '3302'],
    ['3135', '3137'],
    ['3074', '3748', '6698', '6631'],
    ['3156', '3053', '6673'],
    ['3003', '3004', '3119'],
    requirements['1996'],
  ]
  function conflicts(id, owned, picked = []) {
    return exclusive.some(
      (set) =>
        set.includes(id) &&
        owned.some((k) => k !== id && set.includes(k)) &&
        !(picked.includes('2141') && requirements['2141'].includes(id) &&
          !owned.includes('6631') && set.includes('3074')),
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
    crit: ['暴击多', '兰顿之兆适合需要承受暴击的前排。', ['3143']],
    rapid: ['普攻密集', '冰霜之心适合能靠近敌人的前排，护甲可以减轻物理伤害。', ['3110', '3143']],
    shield: ['护盾多', '物理输出可考虑巨蛇之牙，注意与现有装备的取舍。', ['6695']],
    hp: ['前排血厚', '持续作战时考虑按生命值造成伤害的装备。', ['3153', '6653']],
  }
  // Direct upgrades have priority over soft stat matches. Only use supported hero samples
  // for soft matches; empty sample entries are allowed for explicit item requirements.
  const patterns = [
    ['1007 2157 3058', 'Damage', '攻击力'],
    ['1022 1058 1079 1081 1087 1225 1322 1328 2009 2010 2096 3058 3085 3131', 'OnHit', '攻击特效'],
    ['1036 1051 1074 1181 2016 3016 3129', 'AttackSpeed', '提高普攻频率'],
    ['1047 1077 1080 1328 2010 3018', 'CriticalStrike', '暴击'],
    ['1004 1067 1098 1113 1373 2073 2100 3060', 'AbilityHaste', '技能急速'],
    ['1030 1097 1129 1390 3059 3094', 'SpellDamage', '法强'],
    ['1001 1013 1041 1181 1353 1375 2102 2139 3063 3134', 'Health', '叠生命'],
    ['1056 1311 3051 3059', 'Mana', '叠法力'],
    ['1026 1081 1098 1195 1305 1373 2026', 'NonbootsMovement', '移速'],
    ['1005 1037 1076 1095 1118 1141 2004 2104 2144 3025 3149 3163', 'HealAndShieldPower', '治疗和护盾'],
    ['1324 2138 3264', 'SpellBlock', '魔抗'],
    ['1324 2138 3265', 'Armor', '护甲'],
    ['1044', 'Slow', '减速'],
    ['1015', 'LifeSteal', '生命偷取'],
    ['1002', 'Active', '装备急速'],
  ]
  const anyOf = new Set(['1319', '1996'])
  const heals = ['3107', '3222', '3504', '6616', '6617', '6620', '6621']
  const objectives = {
    1152: '尽早叠满心之钢任务',
    1156: '补齐帽子和沙漏，合成巫师帽',
    1318: '更频繁地使用凝滞',
    1319: '用献祭命中敌人赚金币',
    1320: '提高处决门槛，处决赚金币',
    1336: '无尽成装后，暴击可追加伤害',
    1361: '集齐两件，合成虚空献祭',
    1379: '强化普攻治疗效果',
    1996: '咒刃附带额外伤害与回复',
    2141: '集齐三件，合成终极九头蛇',
    2157: '延后结算伤害，击杀可回血',
    3150: '引爆时可波及附近敌人',
  }
  // Boots use a slot but never enter the core-build sample or on-hit/AP weights.
  const boots = Object.freeze({
    1001: '鞋子', 3006: '狂战士胫甲', 3008: '暴食胫甲', 3009: '轻灵之靴',
    3020: '法师之靴', 3047: '铁板靴', 3111: '水银之靴', 3158: '明朗之靴',
  })
  const occupied = (owned, completed, shoes) =>
    owned.length + completed.length + Number(Object.hasOwn(boots, shoes))
  const questItems = { 1156: '沃格勒特的巫师帽', 1361: '虚空献祭', 2141: '终极九头蛇' }
  function buildGear(path, have, core, evidence) {
    const offense = (id) => I[id].tags.filter((tag) => tag === 'Damage' || tag === 'SpellDamage')
    const types = have.flatMap(offense)
    const route = types.length ? types : core.flatMap(offense)
    const confirmed = (k) => evidence[k]?.examples?.some((e) => !e.ambiguous)
    const magic = confirmed('magic')
    const physical = confirmed('rapid') || confirmed('crit')
    const mr = path.cards.includes('3264')
    const armor = path.cards.includes('3265')
    const resist = magic !== physical ? (magic ? 'SpellBlock' : 'Armor')
      : mr !== armor ? (mr ? 'SpellBlock' : 'Armor') : ''
    return (id) => {
      if (!path.row.gear.has(id)) return false
      if (path.row.key === 'resist' && resist && !I[id].tags.includes(resist)) return false
      if (path.row.key === 'crit' && path.items.length >= 2) return false
      // Never promote a purely offensive item of the wrong damage type, e.g.
      // an AD ultimate reset for a tank just because it has two R augments.
      const tags = offense(id)
      return !tags.length || tags.some((tag) => route.includes(tag))
    }
  }
  function nextItems(h, picked, owned, flags, completed = [], shoes = '', evidence = {}, adjust = null) {
    const choices = [...new Set(picked)].filter((id) => Object.hasOwn(A, id))
    const have = [...new Set(owned)].filter((id) => Object.hasOwn(I, id))
    const rewards = [...new Set(completed)].filter((id) => Object.hasOwn(questItems, id))
    const merged = rewards.flatMap((id) => requirements[id])
    const pool = new Map()
    const routes = h.builds
      .map((row) => ({ ...row, match: row.items.filter((i) => have.includes(i)).length }))
      .sort((a, b) => b.match - a.match)
    const core = routes[0]?.items || []
    const use = (id) => h.gear[id] || 0
    const common = (ids) => [...new Set(ids)].filter((i) => I[i]).sort((a, b) => use(b) - use(a))
    const allowed = (i, bag) =>
      I[i] && !bag.includes(i) && !merged.includes(i) && !conflicts(i, bag, choices) &&
      !(choices.includes('1004') && ['3118', '6696'].includes(i)) &&
      !(choices.includes('1134') && i === '3085') &&
      !(rewards.includes('2141') && i === '6631')
    function offer(i, source, weight, reason, pick = '') {
      if (!allowed(i, have)) return
      if (!pool.has(i)) pool.set(i, { id: i, n: use(i), factors: new Map() })
      const row = pool.get(i)
      if ((row.factors.get(source)?.weight ?? -1) < weight)
        row.factors.set(source, { source, weight, reason, pick })
    }
    // Common builds are only a starting point. Once one item matches a route,
    // prefer finishing that sequence over starting an unrelated one.
    core.forEach((i, pos) => offer(i, 'base', 49 - pos * 8, '常用路线'))
    const usual = common(Object.keys(h.gear)).filter((i) => use(i) >= 3000)
    usual.slice(0, 18).forEach((i, pos) => offer(i, 'base', 20 - pos, '常见成装'))
    const forHero = common([...usual.filter((i) => use(i) >= h.equipped * .01), ...core])
    const convertible = choices.includes('2018') || choices.includes('3018')
    for (const id of choices) {
      const title = A[id].name
      const key = 'pick/' + id
      const required = requirements[id] || []
      if (!(anyOf.has(id) && required.some((i) => have.includes(i)))) {
        const order = common(required)
        for (const i of order) offer(i, key, 220, title, id)
      }
      if (id === '3081' && !have.length && !rewards.length)
        h.fate.forEach(({ item }, pos) => offer(item, key, 160 - pos * 18, '命运首件', id))
      if (id === '1029')
        offer(profile[h.id].ap ? '3115' : '3153', key, 106, title + ' · 攻击特效', id)
      if (id === '1092' && profile[h.id].ap)
        for (const i of ['6653', '2503']) offer(i, key, i === '6653' ? 100 : 66, title + ' · 灼烧', id)
      if (has('1048 3123', id) && (profile[h.id].ad || core.includes('3031')))
        offer('3031', key, 84, title + ' · 暴击伤害', id)
      if (id === '1056' || id === '1311')
        for (const i of common(['3003', '3004', '3119']).filter((i) => forHero.includes(i)).slice(0, 1))
          offer(i, key, 75, title + ' · 法力', id)
      if (has('1015 1020 1067 1138 1332 2043 2073 2077 2132 3131', id) && forHero.includes('3065'))
        offer('3065', key, 64, title + ' · 自身回复', id)
      if (has('1071 1115 1170 3052', id) && !choices.includes('1134') && forHero.includes('3094'))
        offer('3094', key, 58, title + ' · 射程', id)
      for (const [ids, tag, hint] of patterns) {
        if (!has(ids, id) || (convertible && ['OnHit', 'AttackSpeed'].includes(tag))) continue
        const matching = forHero.filter((i) =>
          (tag === 'HealAndShieldPower' ? heals.includes(i) : I[i].tags.includes(tag)) && allowed(i, have))
        matching.slice(0, 3).forEach((i, pos) => offer(i, key, 48 - pos * 9, title + ' · ' + hint, id))
      }
    }
    // A build can lift a matching item already supported by the hero's sample.
    // Keep a single floor per item, regardless of how many routes it serves.
    const path = buildPath(h, choices, have)
    if (path?.row && (!path.pivot || path.items.length)) {
      const weight = path.setup && path.payoff ? 64 : 50
      const fits = buildGear(path, have, core, evidence)
      const matching = forHero.filter((i) => fits(i) && allowed(i, have))
      matching.slice(0, 3).forEach((i, pos) =>
        offer(i, 'branch', weight - pos * 8, path.row.title + ' · ' + path.row.stat))
    }
    for (const f of new Set(flags)) {
      if (!Object.hasOwn(issues, f)) continue
      const [name, , ids] = issues[f]
      // Several items solve the same problem. Never spend a second slot
      // on a duplicate counter merely because several enemies have it.
      if (ids.some((i) => have.includes(i))) continue
      const info = evidence[f]
      const plausible = common(ids).filter((i) => allowed(i, have) && use(i) > 0 &&
        (!info || info.items.includes(i)))
      plausible.slice(0, 2).forEach((i, pos) => {
        const weight = info ? info.weight - 10 * pos : forHero.includes(i) ? 30 - 7 * pos : 5
        offer(i, 'issue/' + f, weight, info?.hint || name)
      })
    }
    const ranked = [...pool.values()].map(({ id, n, factors }) => {
      const factorsByWeight = [...factors.values()].sort((a, b) => b.weight - a.weight)
      const required = factorsByWeight[0].weight >= 220
      const effects = factorsByWeight.filter((x) => x.pick)
      const counters = factorsByWeight.filter((x) => x.source.startsWith('issue/'))
      const related = [...effects, ...counters]
      const synergyWeight = effects.reduce((n, x) => n + x.weight, 0)
      const boost = factors.get('branch')
      if (boost && !related.length) related.push(boost)
      const reasons = (related.length ? related : factorsByWeight).map((x) => x.reason)
      const bonus = Math.max(synergyWeight, boost?.weight || 0)
      const score = (required ? 300 : Math.min(175, bonus)) +
        Math.min(counters.some((x) => evidence[x.source.slice(6)]) ? 95 : 60, counters.reduce((n, x) => n + x.weight, 0)) + (factors.get('base')?.weight ?? 0)
      const why = objectives[effects[0]?.pick] || reasons[0]
      const covers = counters.map((x) => x.source.slice(6))
      return { id, n, score, reasons, covers, picks: effects.map((x) => x.pick), required, reason: reasons[0], why }
    }).map((row) => {
      const delta = adjust?.(row.id)
      return Number.isFinite(delta) ? { ...row, score: row.score + delta } : row
    })
      .sort((a, b) => Number(b.required) - Number(a.required) || b.score - a.score || b.n - a.n)
    const next = []
    const bag = [...have]
    for (const row of ranked) {
      if (occupied(bag, rewards, shoes) >= 6 || next.length >= 2) break
      if (!allowed(row.id, bag)) continue
      if (!row.picks.length && row.covers.length && row.covers.every((f) =>
        issues[f][2].some((id) => bag.includes(id)))) continue
      if (row.picks.length && row.picks.every((id) =>
        anyOf.has(id) && requirements[id].some((i) => bag.includes(i)))) continue
      if (row.picks.includes('3081') && bag.length && row.picks.length === 1) continue
      next.push(row)
      bag.push(row.id)
    }
    return { next, ranked, alternatives: ranked.slice(0, Math.max(8, ranked.filter((r) => r.required).length)) }
  }
  const alternatives = (h, picked, owned, flags) => nextItems(h, picked, owned, flags).alternatives
  return {
    refreshData() {
      for (const h of Object.values(H)) {
        peak[h.id] = Math.max(1, ...Object.values(h.aug))
        profile[h.id] = traits(h)
      }
    },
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
    branch,
    requirements,
    issues,
    nextItems,
    questItems,
    boots,
    occupied,
    alternatives,
  }
})()
