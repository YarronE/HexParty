// Rebuild starting in the repository root with node tools/combat.mjs.
// No credentials, account data, cached files, scripts, or image assets are read.
// See NOTICE.md for the upstream versions and the use of per-level supplements.
import { readFile, writeFile } from 'node:fs/promises'
import { runInNewContext } from 'node:vm'
import assert from 'node:assert/strict'
import { setTimeout as pause } from 'node:timers/promises'
import { createHash } from 'node:crypto'

const version = '16.24.1', patch = '16.24'
const keys = ['hp','hpperlevel','armor','armorperlevel','spellblock','spellblockperlevel',
  'attackdamage','attackdamageperlevel','attackspeed','attackspeedperlevel']
const domain = 'https://ddragon.leagueoflegends.com/cdn/' + version + '/data/zh_CN/'
const model = 'https://raw.communitydragon.org/' + patch + '/game/data/characters/'
const context = {}
for (const name of ['data/DB', 'src/engine', 'src/value'])
  runInNewContext(await readFile(name + '.js','utf8'), context)
const {DB, Engine, GearValue} = runInNewContext('({DB,Engine,GearValue})', context)
assert.equal(DB.meta.patch, patch)

async function json(url) {
  for (let i = 0; i < 4; i++) {
    try {
      const r = await fetch(url, {signal:AbortSignal.timeout(18000), redirect:'error'})
      if (!r.ok) throw Error('HTTP ' + r.status + ' for ' + url)
      return await r.json()
    } catch (error) {
      if (i === 3) throw error
      await pause(750 * (i + 1))
    }
  }
}
const [champions, catalog] = await Promise.all(['champion', 'item'].map(name => json(domain + name + '.json')))
assert.equal(champions.version,version)
assert.equal(catalog.version,version)
const heroes = {}, items = {}, growth = {}
const source = Object.values(champions.data)
for (const id of Object.keys(DB.heroes)) {
  const row = source.find(x => x.key === id)
  assert.ok(row, 'Missing champion ' + id)
  heroes[id] = Object.fromEntries(keys.map(k => [k, row.stats[k]]))
  assert.ok(keys.every(k => Number.isFinite(row.stats[k]) && row.stats[k] >= 0))
}
for (const id of [...Object.keys(DB.items), ...Object.keys(Engine.boots)]) {
  const row = catalog.data[id]
  assert.equal(row.name, DB.items[id]?.name || Engine.boots[id], 'Name mismatch ' + id)
  if (DB.items[id]) assert.equal(row.gold.total, DB.items[id].price, 'Price mismatch ' + id)
  items[id] = GearValue.parseItem(row)
  assert.ok(items[id] && items[id].sell <= row.gold.total, 'Item mismatch ' + id)
}

// The 16.24.1 champion dump emits attackdamageperlevel=0 for all 173 champions.
// Extract only the missing numeric data from the versioned static records.
const queue = Object.keys(heroes)
const round = x => Number(x.toFixed(5))
await Promise.all(Array.from({length:3}, async () => {
  while (queue.length) {
    const id = queue.shift()
    const alias = source.find(h => h.key === id).id.toLowerCase()
    assert.match(alias,/^[a-z0-9]+$/)
    const table = await json(model + alias + '/' + alias + '.bin.json')
    const root = Object.keys(table).find(k => k.toLowerCase() === 'characters/' + alias + '/characterrecords/root')
    const hero = table[root]
    assert.ok(hero && hero.mCharacterName?.toLowerCase() === alias, 'Invalid champion ' + alias)
    const adGrowth = hero.damagePerLevelModifiable?.baseValue ?? (id === '235' ? 0 : undefined)
    const speedRatio = hero.attackSpeedRatioModifiable?.baseValue
    const critical = hero.critDamageMultiplier
    assert.ok(adGrowth >= 0 && adGrowth <= 10, 'Missing AD growth ' + alias)
    assert.ok((speedRatio > 0 || (id === '202' && speedRatio === 0)) && speedRatio <= 3, 'Missing AS ratio ' + alias)
    assert.ok(critical >= 1 && critical <= 4, 'Missing critical multiplier ' + alias)
    growth[id] = [round(adGrowth),round(speedRatio),round(critical)]
  }
}))
const result = JSON.stringify({version, heroes, items, growth})
const hash = createHash('sha256').update(result).digest('hex')
assert.equal(hash, 'ccca7bee6e69418b9408823d037ec3c14d2c3861274aba0de78067870b15411f',
  'Review the normalized data, aliases and item fields before releasing a new combat snapshot.')
console.log(version, Object.keys(heroes).length, 'heroes,', Object.keys(items).length, 'items,', hash)
await writeFile('data/Combat.js', 'const Combat = ' + result + ';\n')
