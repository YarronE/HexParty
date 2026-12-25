'use strict'
function remove(xs, id) {
  const i = xs.indexOf(id)
  if (i >= 0) xs.splice(i, 1)
}
function toggle(xs, id) {
  if (xs.includes(id)) remove(xs, id)
  else xs.push(id)
}
function addOwned(id) {
  if (!s.own.includes(id) && Engine.occupied(s.own, s.completed, s.boots) >= 6) return tell('已记录六件装备，先移除一件。')
  toggle(s.own, id)
}
function addPicked(id) {
  if (s.picks.includes(id)) return
  if (id === '12317') s.picks = []
  if (s.picks.length >= 6) return tell('已记满六项，点图标可移除旧记录。')
  s.picks.push(id)
  s.offer = []
  s.filter = ''
  s.page = 0
}
function loadPlayers(rows, demo = false) {
  s.players = Array.from({ length: 5 }, (_, i) => (rows[i] ? { ...rows[i] } : Report.empty()))
  s.demo = demo
  s.report = null
  s.total = ''
  s.anon = true
  s.seed = 0
}
async function act(action) {
  const [go, v] = action.split(':')
  if (go.startsWith('bp')) return RankPage.action(go, v)
  let top = false
  switch (go) {
    case 'nextBuy':
    case 'tab':
      s.view = go === 'nextBuy' ? 'items' : v
      top = true
      break
    case 'sources':
      return sources()
    case 'close':
      return pop.close()
    case 'pip':
      return smallWindow()
    case 'heroPick':
      return picker('hero')
    case 'use':
      return switchHero(v)
    case 'owned':
      return picker('owned')
    case 'addPick':
      return picker('pick')
    case 'offer':
      return picker('offer', Number(v))
    case 'player':
      return picker('player', Number(v))
    case 'batch': {
      const ids = resolveCards($('picker').value)
      if (!ids) return
      s.offer = ids
      pop.close()
      top = true
      break
    }
    case 'choose':
      if (target === 'hero') return switchHero(v, s.view)
      if (target === 'player') {
        s.demo = false
        Object.assign(s.players[targetIndex], { hero: v, role: Report.roleFor(H[v]) })
      } else if (target === 'owned') addOwned(v)
      else if (target === 'pick') addPicked(v)
      else if (target === 'offer' && !s.offer.includes(v)) {
        const append = targetIndex >= s.offer.length
        s.offer[Math.min(s.offer.length, targetIndex)] = v
        if (append && s.offer.length < 3) {
          targetIndex = s.offer.length
          $('picker').value = ''
          $('fast').innerHTML =
            s.offer.map((id) => A[id].name).join(' / ') + '　' + btn('compareNow', '查看比较', 'soft')
          pickerRows('')
          $('choices').scrollTop = 0
          $('picker').focus()
          render()
          return
        }
        top = true
      }
      pop.close()
      break
    case 'compareNow':
      pop.close()
      top = true
      break
    case 'clearOffer':
      s.offer = []
      break
    case 'removeOffer':
      remove(s.offer, v)
      break
    case 'compare':
      if (!s.offer.includes(v) && s.offer.length < 4) s.offer.push(v)
      if (s.offer.length >= 3) top = true
      else tell('已加入 ' + A[v].name + ' · ' + s.offer.length + '/4')
      break
    case 'unpick':
      remove(s.picks, v)
      break
    case 'pick':
      addPicked(v)
      top = true
      break
    case 'style':
      s.style = v
      s.page = 0
      break
    case 'sort':
      s.sort = v
      s.page = 0
      break
    case 'page':
      s.page += Number(v)
      render()
      $('augRows').previousElementSibling.scrollIntoView({ block: 'start' })
      return
    case 'tier':
      s.rarity = v
      s.page = 0
      top = true
      break
    case 'resetFilter':
      s.filter = ''
      s.rarity = ''
      s.page = 0
      break
    case 'resetHeroes':
      s.teamFilter = ''
      s.role = ''
      break
    case 'mode':
      s.mode = v
      break
    case 'role':
      s.role = v
      break
    case 'include':
      if (s.locked.includes(v) || s.pool.includes(v)) return
      if (s.mode === 'lock' && s.locked.length < 5) s.locked.push(v)
      if (s.mode === 'pool' && s.pool.length < 15) s.pool.push(v)
      s.teamFilter = ''
      s.role = ''
      render(true)
      $('heroes').focus({ preventScroll: true })
      return
    case 'drop':
      remove(s.locked, v)
      remove(s.pool, v)
      break
    case 'sampleTeam':
      Object.assign(s, { draftCurrent: '', draftOffers: [], locked: ['222', '99'], pool: ['54', '111', '117', '45', '67', '62'], mode: 'pool' })
      break
    case 'emptyTeam':
      Object.assign(s, { draftCurrent: '', draftOffers: [], locked: [], pool: [], mode: 'lock', teamFilter: '', role: '' })
      break
    case 'plan': {
      const plan = Engine.plans(s.locked, s.pool)[+v]
      s.locked = [...plan.ids]
      s.pool = s.pool.filter((id) => !s.locked.includes(id))
      top = true
      break
    }
    case 'inspect':
      return scoutDialog(v || '')
    case 'observe':
    case 'forgetFact': {
      const [, hero, kind, id] = action.split(':')
      const table = kind === 'items' ? I : kind === 'augments' ? A : null
      if (!table || !Object.hasOwn(table, id) || !opponents().some((r) => r.hero === hero)) return
      let note = s.observations.find((r) => r.hero === hero)
      if (!note) {
        note = { hero, items: [], augments: [] }
        s.observations.push(note)
      }
      if (go === 'forgetFact') remove(note[kind], id)
      else if (!note[kind].includes(id)) {
        if (note[kind].length >= 6) return tell('这项已记满六条，先移除一条。')
        note[kind].push(id)
      }
      if (pop.open) pop.close()
      break
    }
    case 'dismissMark':
      if (shownMarks().some((m) => m.key === v)) s.dismissed.push(v)
      break
    case 'restoreMarks':
      s.dismissed = []
      break
    case 'muteThreat':
      if (Object.hasOwn(Engine.issues, v)) toggle(s.muted, v)
      break
    case 'issue':
      toggle(s.flags, v)
      if (s.flags.includes(v)) {
        remove(s.muted, v)
        if (!s.explicit.includes(v)) s.explicit.push(v)
      } else {
        remove(s.explicit, v)
        if (!s.muted.includes(v)) s.muted.push(v)
      }
      break
    case 'gear':
      addOwned(v)
      break
    case 'lineupReport':
      if (
        s.players.some((x) => Object.values(x).filter(Boolean).length > 1) &&
        !rootNode.ownerDocument.defaultView.confirm('用已锁定的英雄替换战绩表？')
      )
        return
      loadPlayers(s.locked.map((id) => ({ ...Report.empty(), hero: id, role: Report.roleFor(H[id]) })))
      s.view = 'recap'
      top = true
      break
    case 'demo':
      if (
        !s.demo &&
        s.players.some((x) => Object.values(x).filter(Boolean).length > 1) &&
        !rootNode.ownerDocument.defaultView.confirm('示例会替换当前战绩，继续吗？')
      )
        return
      loadPlayers(Report.sample, true)
      s.win = '胜利'
      break
    case 'clearForm':
      if (!rootNode.ownerDocument.defaultView.confirm('清空战绩表？')) return
      loadPlayers([])
      break
    case 'clearPlayer':
      s.demo = false
      s.players[+v] = Report.empty()
      break
    case 'win':
      s.win = v
      break
    case 'edit':
      s.report = null
      top = true
      break
    case 'method':
      return scoringMethod()
    case 'score':
      try {
        s.report = Report.score(s.players, s.total)
        top = true
      } catch (e) {
        $('formError').textContent = e.message
        return
      }
      break
    case 'tone':
      s.fun = v === 'fun'
      break
    case 'shuffle':
      s.seed++
      break
    case 'copy':
      try {
        await rootNode.ownerDocument.defaultView.navigator.clipboard.writeText(recapText())
        tell('战报已复制')
      } catch {
        modal('手动复制', `<textarea rows="12" readonly id="copyArea">${esc(recapText())}</textarea>`)
        $('copyArea').select()
      }
      return
    case 'png':
      return poster()
    case 'paste':
      return pasteDialog()
    case 'import':
      try {
        const rows = Report.parse($('raw').value)
        Report.validate(rows, '')
        loadPlayers(rows)
        pop.close()
      } catch (e) {
        $('pasteError').textContent = e.message
        return
      }
      break
    case 'reset':
      if (!rootNode.ownerDocument.defaultView.confirm('清空这局的候选、阵容、装备和战报？')) return
      loadPlayers([])
      Object.assign(s, {
        ...emptyScouting(),
        view: 'aug',
        style: 'auto',
        offer: [],
        picks: [],
        boots: '',
        completed: [],
        own: [],
        flags: [],
        locked: [],
        pool: [],
        mode: 'lock',
        teamFilter: '',
        role: '',
        rarity: '',
        sort: 'fit',
        filter: '',
        page: 0,
        win: '胜利',
      })
      top = true
      break
    default:
      return
  }
  render(top)
  if (!top && !pop.open) {
    const same = rootNode.querySelector('[data-go="' + CSS.escape(action) + '"]')
    same?.focus({ preventScroll: true })
  }
}
for (const node of [rootNode, pop]) {
  node.addEventListener('click', (e) => {
    const b = e.target.closest('[data-go]')
    if (b && !b.disabled)
      act(b.dataset.go).catch((err) => {
        console.error(err)
        tell('操作未完成，请重试。')
      })
  })
  node.addEventListener('input', (e) => {
    const el = e.target
    if (el.id === 'bpQuery') RankPage.search(el.value)
    if (el.id === 'filter') {
      s.filter = el.value
      s.page = 0
      $('augRows').innerHTML = augRows()
    }
    if (el.id === 'heroes') {
      s.teamFilter = el.value
      $('heroesList').innerHTML = heroRows()
    }
    if (el.id === 'scoutQuery') scoutRows(el.value)
    if (el.id === 'picker') pickerRows(el.value)
    if (el.dataset.field) {
      s.demo = false
      $('demoLabel')?.remove()
      s.players[el.dataset.player][el.dataset.field] = el.value
      $('formError').textContent = ''
    }
    if (el.id === 'total') {
      s.total = el.value
      $('formError').textContent = ''
    }
    if (el.id === 'anon') {
      s.anon = el.checked
      render()
    }
  })
  node.addEventListener('keydown', (e) => {
    if (e.isComposing || e.key !== 'Enter') return
    if (e.target.id === 'bpQuery') return RankPage.submit()
    if (e.target.id === 'scoutQuery') $('scoutChoices').querySelector('button:enabled')?.click()
    if (e.target.id === 'picker') $('choices').querySelector('button:enabled')?.click()
    if (e.target.id === 'heroes') {
      const parts = splitInput(e.target.value)
      if (parts.length > 1) {
        const ids = parts.map((x) => Engine.findHero(x)?.id)
        if (ids.some((i) => !i)) return tell('部分名称有歧义或不存在，请用完整名称。')
        if (new Set([...s.locked, ...s.pool, ...ids]).size < s.locked.length + s.pool.length + ids.length)
          return tell('有重复英雄，请检查。')
        const group = s.mode === 'lock' ? s.locked : s.pool
        if (group.length + ids.length > (s.mode === 'lock' ? 5 : 15)) return tell('超过人数上限，请检查。')
        group.push(...ids)
        s.teamFilter = ''
        s.role = ''
        render(true)
        return
      }
      $('heroesList').querySelector('button[data-go^="include:"]:enabled')?.click()
    }
    if (e.target.id === 'filter') $('augRows').querySelector('button[data-go^="compare:"]:enabled')?.click()
  })
}
pop.addEventListener('click', (e) => {
  if (e.target === pop && e.clientX !== 0) {
    const r = pop.getBoundingClientRect()
    if (e.clientX < r.left || e.clientX > r.right || e.clientY < r.top || e.clientY > r.bottom) pop.close()
  }
})
render()
