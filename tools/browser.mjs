import { chromium } from 'playwright-core'
import { pathToFileURL } from 'node:url'
import path from 'node:path'
import { mkdir, copyFile, stat } from 'node:fs/promises'
import assert from 'node:assert/strict'
const dest = 'dist/离线 测试'
await mkdir(dest, { recursive: true })
await copyFile('dist/HexParty.html', dest + '/海克斯开黑局.html')
const browser = await chromium.launch({ channel: process.env.CHANNEL || 'chrome', headless: true })
const errors = []
try {
  const context = await browser.newContext({
    offline: true,
    reducedMotion: 'reduce',
    viewport: { width: 1366, height: 768 },
    deviceScaleFactor: 1.25,
  })
  context.on('request', (r) => {
    if (/^https?:/.test(r.url())) errors.push(r.url())
  })
  context.on('page', (p) => {
    p.on('pageerror', (e) => errors.push(e.message))
    p.on('console', (m) => {
      if (m.type() === 'error') errors.push(m.text().slice(0, 200))
    })
  })
  const p = await context.newPage()
  p.setDefaultTimeout(4500)
  const go = async (k) =>
    p
      .locator('[data-go="' + k + '"]')
      .first()
      .click()
  const enter = async (sel, v) => {
    await p.fill(sel, v)
    await p.press(sel, 'Enter')
  }
  const check = async (page = p) => {
    const r = await page.evaluate(() => ({
      width: innerWidth,
      actual: document.documentElement.scrollWidth,
      broken: [...document.images].filter((i) => i.complete && !i.naturalWidth).length,
    }))
    assert.equal(r.width, r.actual)
    assert.equal(r.broken, 0)
  }
  for (const file of ['index.html', dest + '/海克斯开黑局.html']) {
    await p.goto(pathToFileURL(path.resolve(file)).href)
    await p.waitForSelector('.cards')
    assert.equal(await p.locator('.card').count(), 3)
    await check()
  }
  await go('heroPick')
  await enter('#picker', '火男')
  assert.equal(await p.locator('h1').innerText(), '布兰德')
  await go('offer:0')
  await enter('#picker', '炼狱导管')
  await enter('#picker', '魔法飞弹')
  await enter('#picker', '珠光护手')
  assert.deepEqual(await p.locator('.cards h3').allTextContents(), ['炼狱导管', '魔法飞弹', '珠光护手'])
  await go('pick:1045')
  await go('offer:0')
  await enter('#picker', '易损 灵巧 双刀流')
  assert.ok((await p.locator('.cards').innerText()).includes('持续灼烧'))
  await go('offer:2')
  await enter('#picker', 'zghs')
  assert.equal(await p.locator('.cards h3').last().innerText(), '珠光护手')
  await go('clearOffer')
  await p.fill('#filter', '找不到的虚构牌')
  assert.equal(await p.locator('.nothing').count(), 1)
  await go('resetFilter')
  await go('tier:gold')
  await go('sort:count')
  await go('page:1')
  await go('page:-1')
  await go('style:guard')
  await go('sources')
  await p.keyboard.press('Escape')
  await go('heroPick')
  p.once('dialog', (d) => d.accept())
  await enter('#picker', '金克丝')
  assert.equal(await p.locator('.slot').count(), 1)
  await go('addPick')
  await enter('#picker', '命运之武器')
  await go('tab:items')
  assert.equal(await p.locator('details[open]').count(), 1)
  await go('gear:3036')
  await go('issue:heal')
  await go('issue:armor')
  assert.equal(await p.locator('.gearGrid [data-go="gear:3033"]').count(), 0)
  await go('owned')
  await enter('#picker', '无尽之刃')
  assert.equal(await p.locator('.bag .chip').count(), 2)
  await go('tab:team')
  await enter('#heroes', '金克丝 拉克丝')
  await go('mode:pool')
  await enter('#heroes', '石头人 泰坦 璐璐 小法 薇恩 猴子')
  assert.equal(await p.locator('.squad').count(), 3)
  await go('plan:0')
  assert.equal(await p.locator('.lineup .group').first().locator('.chip').count(), 5)
  await go('lineupReport')
  assert.equal(await p.locator('.pickHero img').count(), 5)
  await go('score')
  assert.ok(await p.locator('#formError').innerText())
  p.once('dialog', (d) => d.accept())
  await go('demo')
  await go('score')
  assert.equal(await p.locator('.report').count(), 5)
  assert.ok((await p.locator('.notice').innerText()).includes('至少一起参与了 36 次击杀'))
  const scores = await p.locator('.score').allTextContents()
  await go('tone:plain')
  assert.deepEqual(scores, await p.locator('.score').allTextContents())
  await go('tone:fun')
  await go('shuffle')
  assert.ok(!(await p.locator('main').innerText()).includes('小鱼干'))
  assert.ok(!(await p.evaluate(() => recapText())).includes('血条售后'))
  const dl = p.waitForEvent('download')
  await go('png')
  const download = await dl
  await download.saveAs('dist/recap.png')
  assert.ok((await stat('dist/recap.png')).size > 10000)
  await p.locator('#anon').uncheck()
  assert.ok((await p.locator('main').innerText()).includes('小鱼干'))
  await p.locator('.report summary').first().click()
  await go('method')
  await go('close')
  await go('edit')
  await go('paste')
  await p.fill('#raw', 'bad')
  await go('import')
  assert.ok(await p.locator('#pasteError').innerText())
  await p.fill('#raw', '<img/src=x>,女枪,12,3,1\n队友,泰坦,1,2,8')
  await go('import')
  await go('score')
  assert.equal(await p.locator('.report').count(), 2)
  assert.ok((await p.evaluate(() => recapText())).includes('队友 1'))
  await p.locator('#anon').uncheck()
  assert.equal(await p.locator('img[src=x]').count(), 0)
  p.once('dialog', (d) => d.accept())
  await go('reset')
  for (const width of [1440, 1024, 768, 390, 360]) {
    await p.setViewportSize({ width, height: 900 })
    for (const tab of ['aug', 'items', 'team', 'recap']) {
      await go('tab:' + tab)
      await check()
    }
  }
  await go('tab:aug')
  if (await p.locator('[data-go="pip"]').count()) {
    const opened = context.waitForEvent('page', { timeout: 5000 })
    await go('pip')
    const pip = await opened
    await pip.setViewportSize({ width: 478, height: 720 })
    await pip.waitForSelector('.pip .cards', { timeout: 4500 })
    await check(pip)
    await pip.screenshot({ path: 'dist/compact.png' })
    await pip.locator('[data-go="tab:items"]').click()
    await pip.locator('[data-go="pip"]').click()
    await p.waitForSelector('.gearGrid')
    console.log('Picture-in-picture returned to the same session.')
  }
  assert.deepEqual(errors, [])
  console.log('Offline source and standalone workflows passed. No HTTP requests or page errors.')
} finally {
  await browser.close()
}
