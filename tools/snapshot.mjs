// Make an offline, noncommercial snapshot. See NOTICE.md for provenance.
import { readFile, writeFile, mkdir } from 'node:fs/promises'
import { join } from 'node:path'
import { createHash } from 'node:crypto'
import assert from 'node:assert/strict'
import { pinyin } from 'pinyin-pro'
import sharp from 'sharp'

const dir = process.argv[2] || '.cache'
const ref = process.argv[3] || 'data-v29'
assert.match(ref, /^data-v\d+$/)
const base = 'https://raw.githubusercontent.com/czgreat/aramhex-data/' + ref + '/'
const cn = 'https://game.gtimg.cn/images/lol/act/img/'
const cdn = 'https://ddragon.leagueoflegends.com/cdn/16.24.1/'
const sha = (b) => createHash('sha256').update(b).digest('hex')
await mkdir(join(dir, 'icons'), { recursive: true })
async function read(name, url) {
  const path = join(dir, name)
  try {
    return await readFile(path)
  } catch (e) {
    if (e.code !== 'ENOENT') throw e
  }
  for (let i = 0; i < 3; i++) {
    try {
      const r = await fetch(url, { signal: AbortSignal.timeout(25000) })
      if (!r.ok) throw Error(url + ' ' + r.status)
      const b = Buffer.from(await r.arrayBuffer())
      await writeFile(path, b)
      return b
    } catch (e) {
      if (i === 2) throw e
    }
  }
}
const latest = JSON.parse(await read('latest.json', base + 'latest.json'))
assert.equal('data-v' + latest.seq, ref)
assert.equal(
  latest.path,
  'patches/16.24/normal',
  'Review the patch, CDN version and manual rules before upgrading.',
)
const source = {}
const checks = {}
for (const key of 'meta heroes augments hero_augments core_builds hero_items equipment_recommendation_heroes hero_augment_items item_metadata hero_spells'.split(
  ' ',
)) {
  const name = key + '.json'
  const raw = await read(name, base + latest.path + '/' + name)
  assert.equal(sha(raw), latest.files[name].sha256, 'Snapshot mismatch: ' + name)
  checks[name] = sha(raw)
  source[key] = JSON.parse(raw)
}
const catalog = await read('hero', cn + 'js/heroList/hero_list.js')
const kiwi = await read('kiwi', cn + 'js/kiwi/kiwi_augments.json')
const champ = await read('stats', cdn + 'data/zh_CN/champion.json')
const champs = JSON.parse(catalog).hero
const aug = JSON.parse(kiwi)
const dd = Object.values(JSON.parse(champ).data)
const effects = Object.fromEntries(
  (await readFile('tools/effects.txt', 'utf8'))
    .trim()
    .split(/\r?\n/)
    .map((line) => {
      const entry = /^(\d+)\s+(.+)$/.exec(line)
      assert.ok(entry, 'Invalid augment description')
      return [entry[1], entry[2]]
    }),
)
const urls = {}
function samples(map) {
  return Object.fromEntries(
    Object.entries(map).map(([id, { games, wins, low_sample }]) => {
      assert.ok(Number.isInteger(games) && games > 0 && Number.isInteger(wins) && wins >= 0 && wins <= games)
      return [id, [games, wins, Number(low_sample || games < 3000)]]
    }),
  )
}
const heroes = {},
  augments = {},
  items = {}
for (const [id, x] of Object.entries(source.heroes)) {
  const c = champs.find((h) => h.heroId === id)
  const d = dd.find((h) => h.key === id)
  urls['h' + id] = cdn + 'img/champion/' + d.image.full
  const builds = source.core_builds[id].map(({ games, items, ordered }) => ({ games, items, ordered }))
  const fate = (source.hero_augment_items[id]?.['3081']?.items || []).map(({ games, item, style }) => ({
    games,
    item,
    style,
  }))
  heroes[id] = {
    id,
    name: x.name,
    title: x.title,
    keys: c.keywords + ',' + c.alias,
    roles: c.roles,
    range: d.stats.attackrange,
    rank: x.rank,
    games: x.games,
    wins: x.wins,
    aug: Object.fromEntries(Object.entries(source.hero_augments[id]).map(([k, x]) => [k, x.games])),
    builds,
    fate,
    gear: Object.fromEntries(Object.entries(source.hero_items[id]).map(([k, x]) => [k, x.games])),
    equipped: source.equipment_recommendation_heroes[id].games,
    spells: samples(source.hero_spells[id]),
  }
}
for (const [id, x] of Object.entries(source.augments)) {
  const k = aug.find((a) => String(a.augmentID) === id)
  assert.equal(k.name_cn, x.name)
  assert.ok(effects[id], id)
  assert.ok(k.large_Icon.startsWith(cn + 'rune/'))
  urls['a' + id] = k.large_Icon
  const keys = ['normal', 'first']
    .map((pattern) => pinyin(x.name, { toneType: 'none', pattern }).replace(/\s/g, ''))
    .join(',')
  augments[id] = { id, ...x, keys, text: effects[id] }
}
for (const [id, x] of Object.entries(source.item_metadata)) {
  if (x.category !== 'complete_equipment') continue
  urls['i' + id] = cdn + 'img/item/' + id + '.png'
  items[id] = { id, name: x.name, tags: x.types, price: x.total }
}
const meta = {
  ref,
  patch: latest.patch,
  valid: latest.matches,
  at: latest.snapshot_at,
  window: latest.window.start,
  checks,
  static: { heroes: sha(catalog), augments: sha(kiwi), champions: sha(champ) },
}
const names = Object.keys(urls).sort()
const queue = names.slice()
const encoded = {}
await Promise.all(
  Array.from({ length: 6 }, async () => {
    while (queue.length) {
      const key = queue.shift()
      const buf = await read('icons/' + key + '.png', urls[key])
      const size = key[0] === 'i' ? 64 : 100
      encoded[key] = (
        await sharp(buf)
          .resize(size, size, { fit: 'contain', background: '#00000000' })
          .webp({ quality: 86 })
          .toBuffer()
      ).toString('base64')
    }
  }),
)
const icons = Object.fromEntries(names.map((k) => [k, encoded[k]]))
for (const h of Object.values(heroes)) {
  assert.ok(h.builds.every((b) => b.items.every((i) => items[i])))
  assert.ok(h.fate.every((b) => items[b.item]))
}
const write = (name, obj) =>
  writeFile(
    'data/' + name + '.js',
    'const ' + name + ' = ' + JSON.stringify(obj).replaceAll('<', '\\u003c') + ';\n',
  )
await write('DB', { meta, heroes, augments, items })
await write('ICONS', icons)
console.log(
  ref,
  meta.at,
  Object.keys(heroes).length,
  Object.keys(augments).length,
  Object.keys(items).length,
  names.length,
)
