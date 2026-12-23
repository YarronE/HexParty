'use strict'
function playerForm() {
  return `<div class="sectionTitle"><h1>赛后战报</h1><div class="line">${btn('demo', '载入示例', 'ghost')}${btn('paste', '粘贴战绩', 'soft')}</div></div>
  <div class="line">${nav({ 胜利: '胜利', 失败: '失败' }, s.win, 'win')}<label class="line">全队击杀 <input id="total" inputmode="numeric" maxlength="4" placeholder="五人填齐可留空" value="${esc(s.total)}"></label>${s.demo ? '<strong id="demoLabel" class="warn">示例数据</strong>' : ''}</div>
  <p class="hint">填写同队 1 至 5 人的击杀、死亡和助攻，没记录的项目留空。友方治疗和护盾只填给队友的总量。</p>
  <section class="form">${list(
    s.players,
    (r, i) => `<div class="player">
  <div class="who"><input maxlength="16" placeholder="队友 ${i + 1}" data-player="${i}" data-field="name" aria-label="队友 ${i + 1} 昵称" value="${esc(r.name)}">
  ${btn('player:' + i, r.hero ? img('h', r.hero) + H[r.hero].name : '＋ 选英雄', 'pickHero')}
  <select data-player="${i}" data-field="role" aria-label="队友 ${i + 1} 职责">${list(Object.entries(Report.roles), ([k, v]) => `<option value="${k}" ${k === r.role ? 'selected' : ''}>${v}</option>`)}</select></div>
  <div class="values">${list(Object.entries(Report.fields), ([k, v]) => `<label>${v}<input data-player="${i}" data-field="${k}" inputmode="numeric" aria-label="队友 ${i + 1} ${v}" maxlength="7" placeholder="${['k', 'd', 'a'].includes(k) ? '必填' : '选填'}" value="${esc(r[k])}"></label>`)}</div>
  ${btn('clearPlayer:' + i, '×', 'close', `aria-label="清除队友 ${i + 1}"`)}</div>`,
  )}</section>
  <p id="formError" class="warn" role="alert"></p>
  <div class="spread"><div class="line">${btn('clearForm', '清空', 'ghost')}${btn('method', '评分规则', 'quiet')}</div>${btn('score', '生成战报 →', 'primary big')}</div>`
}
function scoringMethod() {
  modal(
    '这局怎么算分',
    `<article><h3>单局娱乐分 · 满分 100</h3><p>下表按参战、输出、承伤、保护、控制、存活效率的顺序列出各项权重。</p>
  ${list(Object.entries(Report.weight), ([role, arr]) => `<p><b>${Report.roles[role]}</b>　${arr.join('　/　')}</p>`)}
  <p>参战分 =（击杀 + 助攻）÷ 全队击杀 × 100。少于五人又没填全队击杀时，按录入玩家的平均参与击杀数比较。KDA =（击杀 + 助攻）÷ 死亡，零死亡按 1 计算。存活效率分 = 100 × KDA ÷（KDA + 2）。</p>
  <p>其余分项用本人数据除以已填玩家平均值，再乘 70，封顶 100。单人不计算相对表现。选填项有一人缺失或合计为零，全组跳过这项，剩下的权重按比例放大。没有可计分项时显示横线。</p>
  <p>双人奖取参与击杀最多的两人。两人参与击杀之和减去全队击杀，就是共同参与次数的下限。仅在下限大于零时展示，同次数时按录入顺序展示一组。</p><p>称号选择相对突出的表现，优先避免重复。称号和语气不影响分数。承伤无法区分有效挡伤和无效挨打，数据无法还原每一次团战。仅供开黑复盘。</p></article>`,
  )
}
function pasteDialog() {
  modal(
    '粘贴同队战绩',
    `<p>每人一行，用空格、逗号或制表符分隔。前五列必填。</p><p class="gold">昵称　英雄　击杀　死亡　助攻　伤害　承伤　保护　控制秒数</p>
  <textarea id="raw" rows="7" placeholder="小鱼干 金克丝 18 7 21 53180 20140 0 5&#10;不许过桥 泰坦 4 11 35 16460 64900 0 43"></textarea>
  <p id="pasteError" class="warn" role="alert"></p>${btn('import', '替换表格内容', 'primary')}`,
    'raw',
  )
}
const displayName = (r) =>
  r.byChampion ? H[r.hero].name + (r.index === 0 ? '（我）' : '') : s.anon ? '队友 ' + (r.index + 1) : r.name
const heroName = (r) => (r.byChampion ? Report.roles[r.role] : H[r.hero]?.name || Report.roles[r.role])
function duoText() {
  const { pair, result, teamKills } = s.report
  if (!pair) return ''
  const a = result[pair.a],
    b = result[pair.b]
  const award = s.fun ? ['峡谷连体婴', '买一送一', '团战固定搭子'][s.seed % 3] : '共同参战'
  return `${award}　${displayName(a)} 和 ${displayName(b)} 至少一起参与了 ${pair.minimum} 次击杀（全队 ${teamKills} 次）。`
}
function recapBuild() {
  const augments = s.report?.augments
  if (!augments) return null
  const { hero, source, ids } = augments
  const label = H[hero].name + ' · ' + source
  const names = ids.map((id) => A[id].name)
  const lines = []
  for (let i = 0; i < names.length; i += 3) lines.push(names.slice(i, i + 3).join('  /  '))
  return { label, ids, lines, text: label + '　' + names.join('、') }
}
function recapView() {
  if (!s.report) return playerForm()
  const build = recapBuild()
  const { result, available, teamKills } = s.report
  const skipped = Object.keys(available)
    .filter((k) => !available[k])
    .map((k) => Report.metrics[k])
  const ranked = [...result].sort((a, b) => b.score - a.score)
  return `<div class="sectionTitle"><div class="line"><h1>${s.fun ? '今晚谁在 C' : '单局表现'} · ${s.win}</h1>${s.demo ? '<strong id="demoLabel" class="warn">示例数据</strong>' : ''}</div>
  <div class="line">${btn('edit', '改战绩', 'ghost')}${nav({ fun: '整点活', plain: '正经版' }, s.fun ? 'fun' : 'plain', 'tone')}</div></div>
  <div class="spread options"><span>${result.length} 人 · ${teamKills == null ? '未填全队击杀' : '全队 ' + teamKills + ' 杀'} · 单局娱乐分</span><div class="line">
  ${result[0]?.byChampion ? '<small>按英雄显示 · 已匿名</small>' : `<label><input type="checkbox" id="anon" ${s.anon ? 'checked' : ''}> 隐藏昵称</label>`}${s.fun ? btn('shuffle', '换一批梗', 'ghost') : ''}${btn('copy', '复制战报', 'ghost')}${btn('png', '保存图片', 'primary')}</div></div>
  ${skipped.length ? `<p class="hint">未计入${skipped.join('、')}。单人、数据不全或合计为零时跳过对应项。</p>` : ''}
  ${build ? `<div class="recap-build"><b>${esc(build.label)}</b>${list(build.ids, (id) =>
    `<span>${img('a', id)}${esc(A[id].name)}</span>`)}</div>` : ''}
  ${s.report.pair ? `<p class="notice">${esc(duoText())}</p>` : ''}
  <div class="reports">${list(ranked, (r) => {
    const [award, desc] = Report.quote(r, s.fun, s.seed)
    return `<article class="panel report"><div class="reportMain">
    <div class="line">${r.hero ? img('h', r.hero, 'avatar') : mark}<div><b>${esc(displayName(r))}</b><small>${r.hero && !r.byChampion ? heroName(r) + ' · ' : ''}${Report.roles[r.role]}</small></div></div>
    <strong class="score">${r.score?.toFixed(1) ?? '—'}</strong>
    <div><b>${r.k} / ${r.d} / ${r.a}</b><small>${r.kp == null ? '参与击杀 ' + r.fight : '参团 ' + pct(r.kp)} · KDA ${r.life.toFixed(2)}</small></div>
    <div class="verdict"><h3>${award}</h3><div>${desc}</div></div></div>
    <details><summary>查看分项</summary><div class="parts">${list(
      Object.entries(r.part),
      ([
        k,
        x,
      ]) => `<div><div class="spread"><b>${Report.metrics[k]}</b><strong>${x.points.toFixed(1)} 分</strong></div><meter min="0" max="100" value="${x.value}"></meter>
      <small>${k === 'fight' ? r.fight + ' 次' : k === 'life' ? 'KDA ' + r.life.toFixed(2) : fmt(r[k]) + (k === 'cc' ? ' 秒' : '') + ' · 占比 ' + pct(r.shares[k])}</small>
      <small>得分率 ${x.value.toFixed(1)}% · 权重 ${x.weight.toFixed(1)}%</small></div>`,
    )}</div></details></article>`
  })}</div><div class="line">${btn('method', '评分规则', 'ghost')}${btn('edit', '返回录入', 'quiet')}</div>`
}
function recapText() {
  return [
    `海克斯开黑局 · ${s.win}${s.demo ? '（示例）' : ''} · 单局娱乐分`,
    recapBuild()?.text,
    duoText(),
    ...s.report.result.map((r) => {
      const [title, desc] = Report.quote(r, s.fun, s.seed)
      return `${displayName(r)}（${heroName(r)}） ${r.k}/${r.d}/${r.a} · ${r.score ?? '—'} 分\n「${title}」${desc}`
    }),
  ]
    .filter(Boolean)
    .join('\n\n')
}
async function poster() {
  const demo = s.demo,
    duo = duoText(),
    build = recapBuild(),
    duoHeight = duo ? 76 : 0,
    offset = duoHeight + (build ? 26 + build.lines.length * 38 : 0)
  const rows = s.report.result.map((r) => ({
    ...r,
    caption: displayName(r),
    words: Report.quote(r, s.fun, s.seed),
  }))
  const canvas = document.createElement('canvas')
  canvas.width = 1080
  canvas.height = 274 + offset + rows.length * 205
  const g = canvas.getContext('2d')
  const gold = '#f4d69a',
    white = '#f3f6fc',
    teal = '#6af5e2',
    grey = '#aec3d5'
  function line(x, y, v, size, color = white, max = 950) {
    g.fillStyle = color
    g.font = `600 ${size}px "Microsoft YaHei",sans-serif`
    g.fillText(v, x, y, max)
  }
  g.fillStyle = '#06111d'
  g.fillRect(0, 0, 1080, canvas.height)
  const grad = g.createLinearGradient(0, 0, 1080, 150)
  grad.addColorStop(0, '#123d51')
  grad.addColorStop(1, '#091621')
  g.fillStyle = grad
  g.fillRect(0, 0, 1080, 170)
  line(58, 83, '海克斯开黑局　/　' + s.win, 50, gold)
  line(
    60,
    136,
    (s.demo ? '示例数据　' : '') +
      rows.length +
      ' 人战报　·　单局娱乐分　·　' +
      (s.fun ? '整点活' : '正经版'),
    26,
    grey,
  )
  if (duo) line(60, 222, duo, 28, teal, 960)
  if (build) {
    line(60, 217 + duoHeight, build.label, 23, gold, 235)
    build.lines.forEach((names, i) => line(313, 217 + duoHeight + 38 * i, names, 24, white, 710))
  }
  for (const r of rows) {
    const y = 190 + offset + r.index * 205
    g.fillStyle = '#0f2333'
    g.fillRect(38, y, 1004, 191)
    let x = 66
    if (r.hero) {
      const avatar = new Image()
      avatar.src = 'data:image/webp;base64,' + ICONS['h' + r.hero]
      try {
        await avatar.decode()
        g.drawImage(avatar, x, y + 25, 82, 82)
        x += 104
      } catch {}
    }
    line(x, y + 55, r.caption, 34, white, 290)
    line(x, y + 99, heroName(r) + '　' + r.k + ' / ' + r.d + ' / ' + r.a, 24, grey, 365)
    const [title, desc] = r.words
    line(562, y + 69, title, 34, gold, 300)
    line(887, y + 69, r.score?.toFixed(1) ?? '—', 43, teal, 125)
    line(66, y + 158, desc, 26, white, 944)
  }
  line(55, canvas.height - 38, 'HexParty   /   国服海克斯大乱斗　·　好友复盘', 23, grey)
  const a = document.createElement('a')
  a.download = '海克斯开黑局-' + (demo ? '示例' : '战报') + '.png'
  a.href = canvas.toDataURL('image/png')
  a.click()
}
