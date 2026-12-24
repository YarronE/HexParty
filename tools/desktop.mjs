import './build.mjs'
import { readFile, writeFile, mkdir } from 'node:fs/promises'
import assert from 'node:assert/strict'
import sharp from 'sharp'
import { runInNewContext } from 'node:vm'

// Only the generated page can access the native bridge. Keep the portable HTML independent.
const read = (name) => readFile(name, 'utf8')
const home = await read('dist/HexParty.html')
const database = runInNewContext((await read('data/DB.js')) + '\nDB')
const boots = Object.keys(runInNewContext((await read('src/engine.js')) + '\nEngine.boots', { DB: database }))
assert.ok(boots.length && boots.every((id) => /^\d+$/.test(id) && !database.items[id]))
const heroes = Object.values(database.heroes).map(({ id, name, title, keys }) => ({
  id,
  names: [name, title, keys.split(',').at(-1)],
}))
assert.ok(heroes.every((h) => /^[A-Za-z0-9]+$/.test(h.names[2])))
const cards = Object.fromEntries(Object.values(database.augments).map((a) => [a.id, a.name]))
await mkdir('desktop/obj', { recursive: true })
// The native overlay only sees item IDs. Its icons and labels come from the
// same offline catalog as the web app, in a single PNG indexed in row order.
const icons = runInNewContext((await read('data/ICONS.js')) + '\nICONS')
const gear = Object.values(database.items).map(({ id, name, price }) => ({ id, name, price }))
const tile = 64, columns = 12
const cells = []
for (const [i, item] of gear.entries()) {
  const icon = icons['i' + item.id]
  assert.ok(icon && item.name && Number.isInteger(item.price) && item.price > 0)
  const input = await sharp(Buffer.from(icon, 'base64')).resize(tile, tile).png().toBuffer()
  cells.push({ input, left: (i % columns) * tile, top: Math.floor(i / columns) * tile })
}
await sharp({
  create: { width: tile * columns, height: tile * Math.ceil(gear.length / columns), channels: 4, background: '#00000000' },
}).composite(cells).png().toFile('desktop/obj/gear.png')
// Generate a native-only atlas from the same bundled artwork. Several
// augments share artwork. Keep every ID, so the matcher can reject ties.
const portraits = heroes.map((h) => 'h' + h.id)
const marks = Object.keys(cards).map((id) => 'a' + id)
const tiles = []
for (const [i, key] of [...portraits, ...marks].entries()) {
  assert.ok(icons[key])
  const input = await sharp(Buffer.from(icons[key], 'base64')).resize(tile, tile).png().toBuffer()
  tiles.push({ input, left: (i % columns) * tile, top: Math.floor(i / columns) * tile })
}
await sharp({
  create: { width: tile * columns, height: tile * Math.ceil(tiles.length / columns), channels: 3, background: '#030c13' },
}).composite(tiles).png().toFile('desktop/obj/symbols.png')
const symbols = Object.values(database.augments).map(({ id, rarity }) => ({ id, rarity }))
await writeFile(
  'desktop/obj/catalog.json',
  JSON.stringify({ heroes, cards, boots, gear, symbols, items: Object.keys(database.items) }),
)
const extra = await read('desktop/bridge.js')
const style = await read('desktop/bridge.css')
assert.ok(!/<\/script/i.test(extra))
const desktop = home
  .replace('</head>', () => '<style>\n' + style + '</style></head>')
  .replace('<div id="root">', '<div id="desktop"></div><div id="root">')
  .replace('window.documentPictureInPicture ?', 'false ?')
  .replace('a.click()', "window.chrome.webview.postMessage({type:'save',payload:a.href})")
  .replace('点击外部资料才会联网。', '桌面版关闭了外部跳转。')
  .replace('</body>', () => '<script>\n' + extra + '\n</script></body>')
await writeFile('desktop/obj/home.html', desktop)
console.log('Desktop UI', heroes.length, 'heroes,', Object.keys(cards).length, 'augments')
