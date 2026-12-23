import './build.mjs'
import { readFile, writeFile, mkdir } from 'node:fs/promises'
import assert from 'node:assert/strict'
import { runInNewContext } from 'node:vm'

// Only the generated page can access the native bridge. Keep the portable HTML independent.
const read = (name) => readFile(name, 'utf8')
const home = await read('dist/HexParty.html')
const database = runInNewContext((await read('data/DB.js')) + '\nDB')
const heroes = Object.values(database.heroes).map(({ id, name, title, keys }) => ({
  id,
  names: [name, title, keys.split(',').at(-1)],
}))
assert.ok(heroes.every((h) => /^[A-Za-z0-9]+$/.test(h.names[2])))
const cards = Object.fromEntries(Object.values(database.augments).map((a) => [a.id, a.name]))
await mkdir('desktop/obj', { recursive: true })
await writeFile(
  'desktop/obj/catalog.json',
  JSON.stringify({ heroes, cards, items: Object.keys(database.items) }),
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
