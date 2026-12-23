import { readFile, writeFile, mkdir } from 'node:fs/promises'
import assert from 'node:assert/strict'
let html = await readFile('index.html', 'utf8')
const artwork = (await readFile('assets/bridge.webp')).toString('base64')
const css = (await readFile('src/style.css', 'utf8')).replaceAll(
  '../assets/bridge.webp',
  'data:image/webp;base64,' + artwork,
)
html = html.replace('<link rel="stylesheet" href="src/style.css">', () => '<style>' + css + '</style>')
for (const [tag, file] of html.matchAll(/<script src="([^"]+)"><\/script>/g)) {
  const js = await readFile(file, 'utf8')
  assert.ok(!/<\/script/i.test(js))
  html = html.replace(tag, () => '<script>\n' + js + '\n</script>')
}
assert.ok(!/<script src|<link rel="stylesheet"|url\(['"]?\.\./.test(html))
await mkdir('dist', { recursive: true })
const license = await readFile('LICENSE', 'utf8')
html = html.replace('<!doctype html>', '<!doctype html>\n<!--\n' + license + '\n-->')
await writeFile('dist/HexParty.html', html)
console.log('dist/HexParty.html', Buffer.byteLength(html), 'bytes')
