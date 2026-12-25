'use strict'
// Ranked draft only. No ARAM performance, player profiles, matchup percentages or hidden positions.
const Ranked = (() => {
  const heroes = DB.heroes
  const hasHero = (id) => typeof id === 'string' && Object.hasOwn(heroes, id)
  const distinct = (ids) => [...new Set(Array.isArray(ids) ? ids.filter(hasHero) : [])]
  const names = (id) => heroes[id].name
  const roleNames = { top: '上路', jungle: '打野', middle: '中路', bottom: '下路', utility: '辅助' }
  const styleNames = { auto: '看阵容', tank: '扛伤', damage: '输出', engage: '开团', protect: '保护', poke: '消耗' }
  const ids = (s) => s.split(' ')
  // Position membership checked against the 16.24 client snapshot. Numbers are champion IDs.
  const lanes = {
    top: ids('2 6 10 14 17 23 24 27 31 36 39 41 48 54 58 68 74 75 79 80 82 83 84 85 86 92 98 106 114 122 126 133 150 157 164 223 240 266 420 516 777 799 875 887 897 904'),
    jungle: ids('5 9 11 19 20 28 30 31 32 33 35 56 59 60 62 64 72 76 77 91 102 104 107 113 120 121 126 131 133 141 154 163 200 203 233 234 238 245 246 254 421 427 517 876 950'),
    middle: ids('1 3 4 7 8 13 34 38 39 45 55 61 69 81 84 90 99 101 103 105 112 127 131 134 136 142 157 163 166 238 245 246 268 517 711 777 800 805 893 910'),
    bottom: ids('15 18 21 22 29 42 51 67 81 96 110 115 119 145 157 202 221 222 236 360 429 498 523 804 895 901'),
    utility: ids('12 16 25 26 37 40 43 44 50 53 57 63 78 80 89 99 101 111 117 143 147 161 201 223 235 267 350 412 432 497 518 526 555 888 902'),
  }
  // Secondary lanes are conservative editorial choices. They still need to meet the role filter.
  const flex = {
    top: ids('8 19 50 69 77 78 113 154 517 893'),
    jungle: ids('48 57 78 79 80 106 904'),
    middle: ids('18 42 50 68 74 79 80 91 110 115 126 147 161 236 518 901'),
    bottom: ids('30 45 50 147 235'),
    utility: ids('1 3 22 32 34 45 54 79 910'),
  }
  const traits = {
    tank: ids('3 12 14 20 31 32 33 36 44 54 57 72 77 78 79 89 98 106 111 113 154 201 223 516 526 897'),
    fighter: ids('2 5 6 19 24 27 39 48 50 58 59 62 68 75 77 80 82 83 86 92 106 120 122 131 141 150 164 233 234 240 254 266 420 421 799 875 904'),
    engage: ids('1 3 5 9 12 14 20 22 32 33 53 54 56 57 59 62 72 78 79 80 85 89 106 111 113 120 127 131 147 150 154 254 412 497 516 518 526 777 875'),
    protect: ids('3 10 12 16 20 25 26 34 37 40 43 44 57 61 78 79 89 98 99 111 117 127 147 163 201 223 235 267 350 412 427 432 497 516 526 888 902'),
    poke: ids('17 21 22 25 30 34 41 42 43 45 51 61 63 68 74 76 81 85 99 101 103 110 112 115 126 134 136 142 143 147 161 163 202 235 800 901 910'),
    burst: ids('1 4 7 9 28 35 38 45 55 56 60 61 62 63 64 76 80 84 85 90 91 99 101 102 103 105 107 120 121 127 131 134 142 161 238 245 246 421 517 518 555 711 800 805 950'),
    sustained: ids('2 6 8 10 11 13 15 17 18 19 21 22 23 24 27 29 30 38 39 41 42 48 50 51 58 67 68 69 74 75 77 81 82 83 86 92 96 104 110 112 114 115 119 122 126 133 136 141 143 145 150 157 163 164 166 200 202 203 221 222 233 234 235 236 240 254 266 268 360 420 429 498 523 777 799 804 875 876 887 893 895 901 904 910'),
    magic: ids('1 3 4 7 8 9 10 13 17 20 25 26 27 28 30 31 32 34 37 38 43 45 50 54 55 57 60 61 63 68 69 74 76 77 79 82 84 85 90 96 99 101 102 103 105 112 115 127 131 134 136 142 143 147 154 161 163 245 268 517 518 711 800 805 876 887 893 910'),
    enchanter: ids('12 16 25 26 37 40 43 44 53 57 78 89 98 111 117 147 201 223 235 267 350 412 427 432 497 526 888 902'),
    dive: ids('2 5 7 11 19 23 24 28 35 38 39 55 56 58 59 62 64 80 84 91 92 105 106 107 120 121 131 141 157 164 200 233 234 238 245 246 254 360 421 517 555 777 799 805 895 904 950'),
    dash: ids('5 7 18 23 24 39 42 55 58 59 60 62 64 67 76 78 79 84 89 92 103 104 105 107 113 114 120 121 126 131 141 145 150 154 157 164 166 200 203 221 233 234 236 245 246 254 266 268 360 412 421 429 497 517 526 555 777 799 805 893 895 897 904 950'),
    autos: ids('10 11 15 18 19 22 23 24 29 48 51 67 96 104 110 119 133 145 157 166 200 203 221 222 234 235 236 429 498 523 777 804 895'),
    melt: ids('10 11 23 24 48 63 67 69 82 96 110 114 122 136 145 161 200 203 268 876 887 901'),
    catch: ids('1 3 22 25 32 53 57 60 80 89 90 99 103 111 113 127 142 202 254 412 518 555'),
    immobile: ids('1 9 13 21 22 30 34 37 45 50 61 63 69 74 90 96 99 101 110 112 115 134 136 143 147 161 202 222 235 523 800 901 910'),
    disengage: ids('12 25 34 40 44 45 78 79 117 127 163 201 223 267 412 888 902'),
    // Broad power windows signal team needs, not individual champion strength.
    early: ids('2 5 7 19 20 21 22 43 51 53 58 59 60 64 76 80 89 111 119 122 126 133 166 236 240 421 429 555 875'),
    scaling: ids('8 10 11 13 14 15 18 23 24 29 30 31 34 36 37 38 41 45 67 69 75 96 112 114 136 145 200 203 221 222 235 268 523 887 895 901'),
    mixed: ids('10 19 24 35 77 96 102 110 145'),
    control: ids('5 6 9 13 18 19 24 26 27 33 35 37 39 43 44 50 56 58 64 67 69 72 74 77 78 82 85 92 98 101 106 112 114 117 120 122 126 133 136 157 164 201 223 233 234 235 240 245 246 266 268 421 427 429 432 517 711 777 799 800 805 876 888 897 902 904 910 950'),
    setup: ids('1 4 12 22 32 53 54 57 59 62 80 89 90 111 113 127 131 150 154 254 412 497 516 526'),
    knockup: ids('3 12 14 20 31 40 53 54 59 62 79 113 131 154 267 412 497 516 526 875'),
  }
  const groups = Object.fromEntries(Object.entries(traits).map(([k, v]) => [k, new Set(v)]))
  const is = (id, key) => key === 'damage' ? groups.sustained.has(id) || groups.burst.has(id) : groups[key].has(id)
  const roles = (id) => Object.keys(lanes).filter((k) => lanes[k].includes(id) || flex[k].includes(id))
  const partners = [
    ['222', '117', '璐璐护住金克丝，等击杀刷新被动'],
    ['96', '117', '璐璐加攻速，克格莫持续打前排'],
    ['236', '267', '娜美强化卢锡安的短换血'],
    ['498', '497', '霞和洛可以配合进场再拉回'],
    ['51', '99', '拉克丝定身后，凯特琳接夹子'],
    ['21', '89', '蕾欧娜先控住，厄运小姐接大招'],
    ['145', '111', '诺提勒斯的定身帮卡莎叠电浆'],
    ['360', '526', '芮尔聚人后，莎弥拉跟进收割'],
    ['157', '54', '墨菲特击飞后，亚索接大招'],
    ['61', '59', '嘉文四世进场，带球接冲击波'],
    ['61', '131', '黛安娜进场聚人，奥莉安娜接大招'],
    ['22', '202', '艾希先手后，烬远程接控'],
    ['222', '412', '锤石留灯笼给金克丝撤退'],
    ['429', '526', '卡莉丝塔可以把芮尔送进人群'],
  ]
  const laneLead = {
    top: '516 897 266 58 54 86 24 164 114 98 14 126 85 79 31',
    jungle: '59 254 64 113 32 154 5 234 131 9 104 121 76',
    middle: '103 61 134 127 112 157 238 3 910 163 7 4',
    bottom: '51 81 222 145 22 202 498 110 236 21 67 96',
    utility: '111 412 117 89 40 201 267 497 99 25 53 12 101',
  }
  function preferences(input) {
    return {
      role: typeof input?.role === 'string' && Object.hasOwn(roleNames, input.role) ? input.role : '',
      style: typeof input?.style === 'string' && Object.hasOwn(styleNames, input.style) ? input.style : 'auto',
      stars: distinct(input?.stars),
    }
  }

  // A fallback provides a specific first-pick plan when neither team has locked anything.
  const play = {
    3: '队友进场后接大招，落地嘲讽', 12: '二连留人，大招解控扛伤',
    14: '先叠生命值，团战用大招封路', 18: '留火箭跳跃拉开距离',
    22: '用大招远程留人，普攻减速追击', 24: '反击风暴留给对方普攻爆发',
    25: '留黑盾挡关键控制', 32: '绷带进场后用大招控住多人',
    33: '嘲讽普攻核心，开防御姿态承伤', 40: '留旋风和大招打断近身',
    45: '用扭曲空间封路，留大招收尾', 48: '偷取对方双抗，冰柱封走位',
    50: '开启大招贴近多人，靠吸血打持久战',
    51: '靠射程压线，夹子封住走位', 54: '用大招先手击飞后排',
    59: '挑飞后用大招限制走位', 61: '给前排套盾，等进场再拉大',
    58: '攒怒气，用红怒眩晕打一套再撤',
    63: '引爆三层被动，对密集前排打范围伤害',
    64: '前期带节奏，后期回旋踢留人', 67: '保持距离，连续三次命中同一目标',
    76: '先用标枪压低血量，再切换形态追击', 78: '留坚定风采拦突进，靠墙接晕',
    80: '强化盾击起手，留护盾抵挡反打',
    86: '先沉默再转近身，等低血量斩杀',
    96: '开启生化弹幕，连续普攻击穿前排',
    81: '远距离用秘术射击消耗，留位移自保', 85: '从侧翼开大，进场打群控',
    89: '先用大招减速，再接近身控制', 98: '抗压带线，留大招支援后排',
    99: '远程消耗，等定身命中再接爆发', 101: '远距离压血线，大招补伤害',
    103: '靠大招调角度，用魅惑抓单', 110: '用穿刺之箭消耗，留大招反打',
    111: '用大招点名关键目标，跟钩续控', 113: '远距离先手，接近后叠被动控制',
    117: '护盾保血量，变羊留给切入者', 126: '团前用加强炮压低后排血量',
    127: '用冰爪进场，留大招控住核心', 134: '靠推球远程眩晕，接大招打爆发',
    145: '队友先打出控制，再飞入战场收割', 154: '从视野外蓄力进场，打乱后排站位',
    157: '攒好旋风再进场，风墙留给关键弹道', 201: '留盾挡弹道，贴身叠晕反打',
    202: '跟队友的伤害接禁锢，第四枪收尾', 222: '火箭形态保持距离，等击杀参与加速',
    254: '锁住对方核心，给队友集火机会', 266: '用剑锋换血，团战开大持续作战',
    412: '钩中后看队友位置，灯笼留作退路', 498: '先铺羽毛，留大招躲突进再倒钩',
    516: '大招远距离开团，前排打易碎', 897: '在前排吸收技能，找角度把人带离队伍',
  }
  function gamePlan(id, style) {
    if (play[id]) return play[id]
    if (style === 'protect' || is(id, 'protect') && is(id, 'enchanter')) return '跟住后排，留技能反打切入者'
    if (style === 'poke' || is(id, 'poke')) return '拉开距离消耗，压低血线再接团'
    if (style === 'engage' || is(id, 'engage')) return '等队友能跟上，再找角度先手'
    if (is(id, 'tank')) return '顶在前排，给后排留输出空间'
    if (is(id, 'melt')) return '集火最近的前排，打持续伤害'
    if (is(id, 'dive')) return '等对方交掉控制，从侧翼切入'
    if (is(id, 'burst')) return '等关键技能命中，集中爆发秒人'
    if (is(id, 'fighter')) return '从侧翼逼近，拉长换血时间'
    if (is(id, 'catch')) return '先控住落单目标，配合队友集火'
    return '保持安全距离，优先打能碰到的目标'
  }

  const count = (team, key) => team.filter((id) => is(id, key)).length
  const find = (team, key) => team.find((id) => is(id, key))
  const tuple = (team, key) => team.filter((id) => is(id, key)).slice(0, 2).map(names).join('、')
  // A flex pick can occupy a lane even when we would not suggest it for that lane.
  // Never assume the client's portrait order is positional. All legal assignments
  // must have the same answer, including assignments where the lane is still empty.
  const possible = {
    top: ids('4 43 67 104 107 110 166 203 950'),
    jungle: ids('2 14 17 24 27 36 54 75 82 143 164 266 875 887'),
    middle: ids('10 14 17 23 29 30 31 41 54 58 85 86 92 96 104 133 266 555 875 950'),
    bottom: ids('13 34 63 69 74 99 101 112 134 136 161 166 203 800 910'),
    utility: ids('9 14 17 20 21 31 35 60 69 74 76 90 98 110 115 127 142 154 163 517 711 800'),
  }
  function laneOpponent(role, enemies) {
    if (!enemies.length || enemies.length > 5) return ''
    const seats = enemies.map(id => ({ id, lanes: Object.keys(lanes).filter(k =>
      lanes[k].includes(id) || flex[k].includes(id) || possible[k].includes(id)) }))
      .sort((a,b) => a.lanes.length - b.lanes.length)
    const outcomes = new Set()
    const used = new Set()
    function visit(i, occupant) {
      if (outcomes.size > 1 || outcomes.has('')) return
      if (i === seats.length) return outcomes.add(occupant)
      const seat = seats[i]
      for (const lane of seat.lanes) {
        if (used.has(lane)) continue
        used.add(lane)
        visit(i + 1, lane === role ? seat.id : occupant)
        used.delete(lane)
      }
    }
    visit(0, '')
    return outcomes.size === 1 ? [...outcomes][0] : ''
  }

  // These are matchup mechanics, not performance data. At most one lane
  // interaction contributes per candidate, in addition to whole-team fit.
  const matchups = {
    top: [
      ['10 36 75', '2 17 58 80 122 126 133 240 875', '前期控线，压缩对方补刀空间'],
      ['2 19 23 24 48 82 114 122 420 875', '6 17 54 69 78 79 85 126 133 150', '打完就拉开，避免长时间对拼'],
      ['17 67 85 126 133 150', '39 54 58 106 164 240 266', '等对方交掉自保技能再近身'],
    ],
    jungle: [
      ['9 11 28 30 102 141 200', '5 19 59 60 64 76 104 203 421', '前期配合有线权的队友争河道'],
      ['5 19 60 64 76 104 203 421', '5 19 59 64 77 104 421', '前期能接小团，留意野区入侵'],
    ],
    middle: [
      ['8 13 38 45 112 136 268 901', '3 4 7 91 103 127 166 238', '先推线，和打野一起争资源'],
      ['7 38 55 84 91 105 157 238 246 777', '1 3 69 90 127 163 711', '等对方进场，留控制反打'],
      ['61 99 101 112 134 161 910', '7 55 84 103 105 238', '等控制交掉，再用位移贴身'],
    ],
    bottom: [
      ['29 67 96 145 221 222 523 901', '21 22 51 110 119 236 429', '前期换血压补刀，延后对方成装'],
      ['21 51 110 119 236 429', '15 22 51 81 110 202', '用远程技能补刀，避开强势期'],
    ],
    utility: [
      ['53 111 412 555', '25', '留黑盾挡钩，给队友撤退空间', 15],
      ['53 89 111 412 526', '12 40 44 117 201 267', '留控制反打，替队友拉开距离'],
      ['16 37 117 267 350 902', '53 89 111 412 497 526 555', '找机会先手，别反复消耗'],
    ],
  }
  function laneTactic(role, rival, id) {
    const match = matchups[role].find(([enemies, answers]) =>
      ids(enemies).includes(rival) && ids(answers).includes(id))
    if (!match) return
    const [, , idea, weight = 10] = match
    const encounter = role === 'jungle' ? '若野区遇到' : '若对线'
    return { weight, text: `${encounter}${names(rival)}，${idea}` }
  }

  // Pair an initiator with an ability that is much easier to land on a
  // controlled target. Named champion pairs take precedence over this rule.
  const follow = {
    1:'接眩晕', 3:'接大招击飞', 14:'蓄力接击飞', 22:'接大招续控',
    25:'接禁锢', 31:'接破裂击飞', 32:'接大招续控', 34:'接冰球眩晕', 45:'用扭曲空间封退路',
    51:'接夹子', 61:'接冲击波', 63:'先挂灼烧再接眩晕', 79:'接肉弹冲击',
    89:'接日炎耀斑', 99:'接光之束缚', 103:'接魅惑', 110:'接大招禁锢',
    113:'接大招续控', 127:'接冰冻', 134:'推球接晕', 143:'接藤蔓禁锢', 147:'接大招魅惑',
    161:'接击飞', 163:'接岩突抬回', 202:'接致命华彩', 222:'铺夹子封退路',
    267:'接水泡', 412:'接钩续控', 498:'铺羽毛接倒钩', 516:'接大招击飞', 518:'接大招续控',
  }
  const damageType = id => !is(id,'damage') || is(id,'enchanter') || is(id,'mixed')
    ? '' : is(id,'magic') ? 'magic' : 'physical'
  function skew(team) {
    // Do not infer a damage imbalance from a support, a tank or a single carry.
    const types = team.map(damageType).filter(Boolean)
    return types.length >= 2 && new Set(types).size === 1 ? types[0] : ''
  }
  function composition(allies, enemies, role, skipLane) {
    const opponent = skipLane ? '' : laneOpponent(role, enemies)
    const damage = skew(allies)
    const enemyDamage = skew(enemies)
    const early = count(allies,'early'), late = count(allies,'scaling')
    const tempo = late >= 2 && !early ? 'early' : early >= 2 && !late ? 'scaling' : ''
    const opener = find(allies,'setup')
    const responder = allies.find(x => follow[x])
    const noControl = allies.length >= 2 && !opener &&
      !allies.some(x => is(x, 'catch') || is(x,'knockup') || is(x,'control') || follow[x])
    const attacks = count(enemies,'engage')
    const counters = count(enemies,'disengage')
    const ourNeed = damage ? (damage === 'physical' ? '我方偏物理' : '我方偏魔法')
      : tempo === 'early' ? '我方需要发育' : tempo === 'scaling' ? '我方前期强'
      : noControl ? '我方缺硬控' : allies.length >= 3 && !count(allies,'tank') && !count(allies,'fighter')
        ? '我方缺前排' : allies.length >= 3 && !count(allies,'engage') ? '我方缺先手' : ''
    const theirPlan = attacks >= 2 ? '对方强开多' : counters >= 2 ? '对方擅长反打'
      : count(enemies,'autos') >= 2 ? '对方依赖普攻' : count(enemies,'dive') >= 2 ? '对方突进多'
      : count(enemies,'tank') >= 2 ? '对方前排多' : count(enemies,'poke') >= 2 ? '对方消耗强'
      : enemyDamage ? (enemyDamage === 'physical' ? '对方偏物理' : '对方偏魔法')
      : count(enemies,'early') >= 2 ? '对方前期强' : count(enemies,'scaling') >= 2 ? '对方需要发育' : ''
    const lane = opponent ? `对方${roleNames[role]}可能是${names(opponent)}` : ''
    return {
      damage, enemyDamage, tempo, opener, responder, noControl, attacks, counters, opponent,
      read: [ourNeed, theirPlan, lane].filter(Boolean),
    }
  }

  function evaluate(id, state) {
    const { allies, enemies, stars, role, style, lead, comp } = state
    const favorite = stars.includes(id)
    const order = lead.indexOf(id)
    let score = (favorite ? 13 : 0) + (order === -1 ? 0 : (lead.length - order) * 0.48)
    if (lanes[role].includes(id)) score += 4
    const reasons = []
    function reward(value, side, why) {
      reasons.push({ value, side, why })
      score += value
    }
    const a = (n, reason) => reward(n, 'ally', reason)
    const e = (n, reason) => reward(n, 'enemy', reason)
    const has = (k) => is(id, k)
    const damageFirst = style === 'damage'
    if (damageFirst && (has('tank') || has('enchanter'))) score -= 9
    if (style === 'tank' && has('fighter')) score -= 4
    if (style === 'protect' && has('disengage')) score += 4
    if (style === 'engage' && has('knockup')) score += 4
    const pair = partners.find(([x, y]) => x === id && allies.includes(y) || y === id && allies.includes(x))
    const ballCarrier = has('dive') && allies.includes('61')
    if (pair) a(23, pair[2])
    else if (id === '157' && find(allies, 'knockup')) a(13, `接${names(find(allies, 'knockup'))}的击飞进场`)
    else if (has('knockup') && allies.includes('157')) a(13, '击飞给亚索接大招')
    else if (ballCarrier) a(8, '带着奥莉安娜的球进场')
    const focus = allies.find(x => is(x, 'immobile') && is(x, 'damage'))
    const frontline = { 54:'护甲撑起前排，大招找后排', 98:'大招支援后排，落地嘲讽', 516:'顶住第一波，大招打第二段控制',
      33:'绕到侧面逼走位，再嘲讽', 14:'用护盾吸收第一轮伤害', 111:'站在前面逼走位，找机会出钩',
      89:'开日蚀扛第一波伤害', 113:'先手吃控制，给队友留跟进时间', 12:'进场后开大招减伤' }
    if (allies.length) {
      const front = count(allies, 'tank')
      if (!damageFirst && !front && has('tank')) a(count(allies, 'fighter') >= 2 ? 4 : allies.length === 1 ? 6 : 11, frontline[id] || '补前排，替队友先接技能')
      if (!front && !count(allies, 'fighter') && has('fighter') && !has('tank')) a(5, '队友偏脆，近身牵制对方前排')
      // Only one reward for a control chain. Hand-authored pairs above
      // already describe their setup and should not earn it a second time.
      if (!pair && comp.opener && follow[id]) {
        a(comp.responder && comp.responder !== comp.opener ? 4 : 9, `${names(comp.opener)}先控住人，再${follow[id]}`)
      } else if (!pair && !comp.opener && comp.responder && !(comp.responder === '61' && ballCarrier) && has('setup')) {
        a(10, `先控住人，让${names(comp.responder)}${follow[comp.responder]}`)
      } else if (comp.noControl && (has('catch') || has('setup') || has('knockup'))) {
        a(10, '补硬控，方便队友集火')
      } else if (!damageFirst && !count(allies, 'engage') && has('engage')) a(8, '我方缺先手，主动找开团机会')
      if (!damageFirst && focus && has('protect') && !count(allies, 'protect')) a(8, `守住${names(focus)}的输出位置`)
      if (comp.damage && damageType(id) && damageType(id) !== comp.damage)
        a(14, has('magic') ? '我方物理伤害多，补魔法输出' : '我方魔法伤害多，补物理输出')
      if (comp.tempo === 'early' && has('early'))
        a(9, `前期争主动，给${names(find(allies,'scaling'))}留发育时间`)
      if (comp.tempo === 'scaling' && has('scaling') && has('damage'))
        a(9, '队友前期强，补后期输出')
      if (allies.length >= 2 && has('damage') && count(allies, 'sustained') === 0 && has('sustained')) a(8, '我方缺持续输出，接团多打一轮')
      if (front >= 2 && has('tank')) score -= 6
      if (front >= 2 && has('damage')) a(7, '我方已有前排，可以放手打输出')
      if (has('poke') && count(allies, 'poke') >= 1) a(5, `跟${names(find(allies, 'poke'))}一起远程压血线`)
    }
    const lane = comp.opponent && laneTactic(role, comp.opponent, id)
    if (lane) e(lane.weight, lane.text)
    if (has('early') && comp.tempo !== 'early' && !count(allies,'early')) {
      if (count(enemies,'scaling') >= 2) e(7, '前期争资源，别让对方安稳发育')
      else if (count(enemies,'early') >= 2) e(7, '补前期战力，应对对方抢节奏')
    }
    const autos = count(enemies, 'autos')
    if (autos && ['54','33','24','98','17'].includes(id)) {
      const tactic = { 54: '降攻速', 33: '嘲讽反伤', 24: '闪避普攻', 98: '剑阵挡普攻', 17: '致盲' }[id]
      e((autos >= 2 ? 18 : 9) + (['33','54'].includes(id) ? 3 : 0), `${tactic}，限制${tuple(enemies,'autos')}`)
    }
    const dash = count(enemies, 'dash')
    const dashCounter = dash && ['78','163','69','711','127','90','45'].includes(id)
    if (dashCounter) {
      const tactic = { 78: '挡突进',163:'铺石阵防位移',69:'铺毒限制位移',711:'用恐惧反打',127:'留大招反打',90:'用压制留人',45:'围住落点'}[id]
      e((dash >= 2 ? 15 : 8) + (id === '78' ? 3 : 0), `${tuple(enemies,'dash')}靠近时${tactic}`)
    }
    const dive = count(enemies, 'dive')
    if (comp.attacks >= 2 && has('disengage') && !dashCounter) {
      // A support's lane answer to a hook is also part of their anti-engage value.
      e(lane && role === 'utility' ? 4 : 14, `留控制反打${tuple(enemies,'engage')}的强开`)
    } else if (dive && has('disengage') && !dashCounter) e(dive >= 2 ? 13 : 8, `拦住${tuple(enemies,'dive')}切后排`)
    else if (dive && has('protect') && !dashCounter) e(7, `防${names(find(enemies,'dive'))}切入，给队友留退路`)
    if (dive && role === 'bottom' && ['81','498','18','15','145','67','221'].includes(id)) e(dive >= 2 ? 16 : 8, `留自保技能应付${tuple(enemies,'dive')}`)
    if (dive >= 2 && has('immobile') && !has('disengage')) score -= 7
    const walls = count(enemies, 'tank')
    if (walls && has('melt')) {
      const antiTank = { 48:'窃取双抗', 67:'打三环真伤', 96:'开生化弹幕', 110:'引爆枯萎', 145:'连续叠电浆', 114:'击破弱点', 887:'用剪刀中心命中' }
      const needPeel = role === 'utility' && !damageFirst && comp.attacks >= 2
      e(needPeel ? 8 : walls >= 2 ? 21 : 10, `${antiTank[id] || '持续输出'}，处理${tuple(enemies, 'tank')}`)
    }
    if (walls >= 2 && has('burst') && !has('melt')) score -= 5
    const mages = enemies.filter(x => damageType(x) === 'magic')
    if (!autos && comp.enemyDamage === 'physical' && ['54','33'].includes(id))
      e(10, '对方物理伤害多，堆护甲承伤')
    if (mages.length && ['3','38'].includes(id)) e(mages.length >= 2 ? 21 : 9, `用魔法护盾挡${mages.slice(0,2).map(names).join('、')}的伤害`)
    if (!damageFirst && has('engage') && count(enemies,'poke') >= 2) e(11, `抢先开团，少吃${tuple(enemies,'poke')}的消耗`)
    if ((has('dive') || has('catch')) && find(enemies, 'immobile')) e(7, `盯住缺少位移的${names(find(enemies, 'immobile'))}`)
    if (has('poke') && comp.counters >= 2 && !dive) e(9, '对方擅长反打，远程消耗逼出技能')
    else if (has('poke') && enemies.length >= 2 && !dive && !comp.attacks) e(6, '对方难近身，先消耗再接团')
    if (has('dive') && comp.counters >= 2) score -= 8
    reasons.sort((x,y) => y.value - x.value)
    const best = reasons[0]
    const other = best && reasons.find(r => r.side !== best.side)
    const first = best?.why || gamePlan(id, style)
    const detail = other?.why || (!pair && best?.side === 'ally' && reasons[1]?.value >= 8 ? reasons[1].why : '')
    const brief = first.replace('我方物理伤害多，补魔法输出', '补魔法输出')
      .replace('我方魔法伤害多，补物理输出', '补物理输出')
    return { id, score, favorite, short: brief, reason: detail ? `${first}。${detail}` : first }
  }

  const bansByLane = {
    top: [['114','真伤和格挡难处理'],['122','避免被拉回打长换血'],['24','避免反击风暴限制普攻'],['126','减少远程压制']],
    jungle: [['11','减少后期收割威胁'],['121','降低野区落单风险'],['56','减少关灯抓边的压力'],['64','防早期入侵和抓线']],
    middle: [['238','减少刺客单杀压力'],['157','避免风墙封锁弹道'],['103','减少魅惑抓单和游走'],['55','防团战连续收割']],
    bottom: [['119','减少前期对拼压力'],['51','避免射程压制'],['53','减少对线被钩风险'],['111','防锁头接控制']],
    utility: [['53','防止队友被钩走'],['25','避免黑盾挡控制'],['111','减少强开威胁'],['555','防游走和斩杀收割']],
  }
  function bansFor(state, avoid, pool) {
    const {allies, style, role, intent} = state
    const targets = [...allies, ...(intent ? [intent] : [])]
    const list = []
    if (style === 'tank' || count(targets, 'tank') >= 2) {
      if (role === 'top') list.push(['114','避免被百分比真伤单带牵制'])
      list.push(['67','避免百分比真伤威胁前排'],['48','防止大招偷走前排双抗'])
    }
    if (style === 'engage' || count(targets, 'dash') >= 2) list.push(['78','避免关键突进被拦'],['25','防黑盾化解先手'])
    if (style === 'poke' || count(targets, 'poke') >= 2) list.push(['54','防对方远距离强开'],['56','避免消耗时被绕后'])
    if (style === 'protect' || count(targets,'immobile') >= 2) list.push(['254','减少锁定后排的威胁'], ['53','防后排被钩走'])
    if (style === 'damage' && intent && is(intent, 'autos')) list.push(['33','防嘲讽和反伤限制普攻'])
    const result = []
    for (const [id, reason] of [...list, ...bansByLane[role]]) {
      if (!avoid.has(id) && (!pool || pool.has(id)) && !result.some(x => x.id === id)) result.push({id, reason})
    }
    return result.slice(0, 3)
  }

  function plan(input = {}) {
    const { role, style, stars } = preferences(input)
    const mine = hasHero(input.mine) ? input.mine : ''
    const intent = hasHero(input.intent) ? input.intent : ''
    const bans = distinct(input.bans)
    const seenAllies = distinct(input.allies), seenEnemies = distinct(input.enemies)
    const intents = distinct(input.intents)
    const blocked = new Set([...bans, ...seenAllies, ...seenEnemies, ...intents, mine])
    // A contradictory observation can rule out a pick, but cannot justify a counter.
    const allies = seenAllies.filter(id => id !== mine && !bans.includes(id) && !seenEnemies.includes(id))
    const enemies = seenEnemies.filter(id => !bans.includes(id) && !seenAllies.includes(id))
    const pool = (values) => Array.isArray(values) ? new Set(distinct(values)) : null
    const pickable = pool(input.pickable)
    const bannable = pool(input.bannable)
    const result = { role, style, picks: [], banTips: [], fallback: false, message: '', read: [], opponent: '' }
    if (mine || input.phase === 'locked') return { ...result, message: mine ? `已锁定${names(mine)}` : '已锁定' }
    if (!role) return { ...result, message: '先选分路' }
    const state = { role, style, allies, enemies, intent, stars, lead: ids(laneLead[role]) }
    if (bans.length < 10 && (input.phase !== 'pick' || input.visual))
      result.banTips = bansFor(state, new Set([...blocked, intent, ...stars]), bannable)
    const candidates = [...lanes[role], ...flex[role]].filter(id =>
      hasHero(id) && !blocked.has(id) && (!pickable || pickable.has(id)))
    if (!candidates.length) return { ...result, message: `${roleNames[role]}暂无可选英雄` }
    let choices = style === 'auto' ? candidates : candidates.filter(id => is(id, style))
    if (!choices.length) {
      choices = candidates
      state.style = 'auto'
      result.fallback = true
      result.message = `${roleNames[role]}暂无「${styleNames[style]}」人选，已按阵容推荐同分路英雄`
    }
    const ready = input.phase !== 'ban' && !input.verifying
    state.comp = composition(allies, enemies, role, !ready || input.visual || enemies.length !== seenEnemies.length)
    if (ready) {
      result.opponent = state.comp.opponent
      result.read = state.comp.read
    }
    const ordered = choices.map(id => evaluate(id, state))
      .sort((x, y) => y.score - x.score || Number(y.favorite) - Number(x.favorite) || Number(x.id) - Number(y.id))
    result.picks = ordered.slice(0, 3)
    // Keep one familiar option when it passes every eligibility and style filter.
    const familiar = ordered.find(row => row.favorite)
    if (familiar && !result.picks.includes(familiar)) result.picks[2] = familiar
    return result
  }
  return { plan, preferences, roles, is, roleNames, styleNames }
})()
