import crypto from 'node:crypto'
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const input = process.argv[2]
if (!input) throw new Error('Usage: node reduce-capture.mjs <capture-directory>')
const here = path.dirname(fileURLToPath(import.meta.url))
const read = (name) => JSON.parse(fs.readFileSync(path.join(input, name), 'utf8'))
const write = (name, value) => fs.writeFileSync(path.join(here, name), `${JSON.stringify(value, null, 2)}\n`)
const hash = (name) => crypto.createHash('sha256').update(fs.readFileSync(path.join(input, name))).digest('hex').toUpperCase()
const outputHash = (name) => crypto.createHash('sha256').update(fs.readFileSync(path.join(here, name))).digest('hex').toUpperCase()

const items = read('eft-preset-items.json')
const english = read('eft-preset-items-en.json')
const barters = read('eft-preset-barters.json')
const retainedIds = new Set([
  '68c16b9ab6b75a8a480520a6', '68d66850cc802b243f0627a9', '707265736574000000000012',
  '6410733d5dd49d77bd07847e', '64c1525e3319a1cf380c4e09', '590de71386f774347051a052',
  '587e02ff24597743df3deaeb', '70726573657400000000006c', '5d235b4d86f7742e017bc88a',
  '5449016a4bdc2d6f028b456f'
])
const selectedBarters = barters.data.filter((barter) =>
  ['6aacf10a321213603308024d1', '6aacf0b4321213603307d6c11'].includes(barter.id))
for (const barter of selectedBarters) {
  retainedIds.add(barter.offeredItem.item)
  for (const required of barter.requiredItems) retainedIds.add(required.item)
}
const projectItem = (item) => ({
  id: item.id,
  name: item.name,
  shortName: item.shortName,
  iconLink: item.iconLink,
  types: item.types,
  containsItems: item.containsItems,
  properties: item.properties,
  buyFromTrader: item.buyFromTrader
})
const reducedItems = Object.fromEntries([...retainedIds].sort().map((id) => [id, projectItem(items.data.items[id])]))
const localeKeys = new Set(Object.values(reducedItems).flatMap((item) => [item.name, item.shortName]).filter(Boolean))
const reducedEnglish = Object.fromEntries([...localeKeys].sort().map((key) => [key, english.data[key]]))

write('items.json', { data: { items: reducedItems }, translations: [
  '$.data.items.*.name', '$.data.items.*.shortName'
] })
write('items-en.json', { data: reducedEnglish })
write('barters.json', { data: selectedBarters, translations: [] })
write('capture-manifest.json', {
  capturedAtUtc: '2026-09-23T17:26:48.3962592Z',
  gameMode: 'regular',
  sources: [
    { endpoint: 'https://json.tarkov.dev/regular/items', sourceSha256: hash('eft-preset-items.json'), fixture: 'items.json', fixtureSha256: outputHash('items.json') },
    { endpoint: 'https://json.tarkov.dev/regular/items_en', sourceSha256: hash('eft-preset-items-en.json'), fixture: 'items-en.json', fixtureSha256: outputHash('items-en.json') },
    { endpoint: 'https://json.tarkov.dev/regular/barters', sourceSha256: hash('eft-preset-barters.json'), fixture: 'barters.json', fixtureSha256: outputHash('barters.json') }
  ],
  auditCases: {
    nl545BaseItem: '68c16b9ab6b75a8a480520a6',
    nl545Presets: ['68d66850cc802b243f0627a9', '707265736574000000000012'],
    questGatedPresetBarter: '6aacf10a321213603308024d1',
    normalPresetBarter: '6aacf0b4321213603307d6c11'
  }
})
