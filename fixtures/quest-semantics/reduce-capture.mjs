// Offline reduction of exact downloaded regular envelopes; never fetches data.
import fs from 'node:fs'
import path from 'node:path'
import crypto from 'node:crypto'
import { fileURLToPath } from 'node:url'
const input = process.argv[2]
const output = path.dirname(fileURLToPath(import.meta.url))
const read = name => JSON.parse(fs.readFileSync(path.join(input, name), 'utf8').replace(/^\uFEFF/, ''))
const tasks = read('regular-tasks.json')
const ids = ['5ac345dc86f774288030817f', '5d25e4ca86f77409dd5cdf2c']
const selected = Object.fromEntries(ids.map(id => [id, tasks.data.tasks[id]]))
const maps = read('regular-maps.json')
const mapNames = Object.fromEntries(Object.entries(maps.data.maps).map(([id, x]) => [id, { id: x.id, name: x.name }]))
const mobs = Object.fromEntries(Object.entries(maps.data.mobs).map(([id, x]) => [id, { id: x.id, name: x.name }]))
const itemData = read('regular-items.json')
const itemLocale = read('regular-items_en.json')
const refs = new Set()
function strings(x) { if (typeof x === 'string') { if (itemData.data.items[x]) refs.add(x) } else if (x && typeof x === 'object') Object.values(x).forEach(strings) }
strings(selected)
const items = Object.fromEntries([...refs].sort().map(id => [id, itemData.data.items[id]]))
const entries = [
  ['objective-variants.json', 'regular-tasks.json', { data: [...new Map(Object.values(tasks.data.tasks).flatMap(x => x.objectives).map(x => [x.type, x])).values()] }],
  ['tasks.json', 'regular-tasks.json', { ...tasks, data: { tasks: selected } }],
  ['tasks-en.json', 'regular-tasks_en.json', read('regular-tasks_en.json')],
  ['maps.json', 'regular-maps.json', { translations: maps.translations, data: { maps: mapNames, mobs } }],
  ['maps-en.json', 'regular-maps_en.json', read('regular-maps_en.json')],
  ['items.json', 'regular-items.json', { translations: itemData.translations, data: { items } }],
  ['items-en.json', 'regular-items_en.json', { data: Object.fromEntries(Object.values(items).flatMap(x => [x.name, x.shortName].filter(Boolean).map(key => [key, itemLocale.data[key]]))) }],
  ['endpoints.json', 'endpoints.json', read('endpoints.json')],
]
const hash = bytes => crypto.createHash('sha256').update(bytes).digest('hex')
const manifest = entries.map(([file, source, data]) => {
  const bytes = JSON.stringify(data, null, 2) + '\n'
  fs.writeFileSync(path.join(output, file), bytes)
  return { file, sourceUrl: 'https://json.tarkov.dev/' + source.replace(/^regular-/, 'regular/').replace(/\.json$/, ''), capturedAt: fs.statSync(path.join(input, source)).mtime.toISOString(), sourceSha256: hash(fs.readFileSync(path.join(input, source))), fixtureSha256: hash(bytes), taskIds: ids }
})
const all = Object.values(tasks.data.tasks)
const counts = values => values.reduce((a, key) => ({ ...a, [key]: (a[key] ?? 0) + 1 }), {})
const objectives = all.flatMap(x => x.objectives)
const inventory = { taskCount: all.length,
  taskFields: [...new Set(all.flatMap(Object.keys))].sort(),
  objectives: counts(objectives.map(x => x.type)),
  objectiveFields: Object.fromEntries([...new Set(objectives.map(x => x.type))].sort().map(type => [type, [...new Set(objectives.filter(x => x.type === type).flatMap(Object.keys))].sort()])),
  additionalGates: counts(all.flatMap(x => x.otherRequirements ?? []).map(x => x.type)),
  traderRequirements: counts(all.flatMap(x => x.traderRequirements).map(x => x.requirementType)),
  prerequisiteStatuses: counts(all.flatMap(x => x.taskRequirements).flatMap(x => x.status)),
  prerequisiteShapes: counts(all.flatMap(x => x.taskRequirements).map(x => Object.keys(x).sort().join(','))),
  maximumPrerequisites: Math.max(...all.map(x => x.taskRequirements.length)),
  maximumTraderRequirements: Math.max(...all.map(x => x.traderRequirements.length)),
  rewardFields: counts(all.flatMap(x => [x.startRewards, x.finishRewards, x.failureOutcome]).flatMap(x => Object.keys(x).filter(key => Array.isArray(x[key]) && x[key].length))),
  modeFlags: all.filter(x => x.gameMode || x.requiredPrestige).map(x => ({ id:x.id, gameMode:x.gameMode, requiredPrestige:x.requiredPrestige })) }
const barters = read('regular-barters.json').data
const crafts = read('regular-crafts.json').data
const sales = Object.values(itemData.data.items).flatMap(x => x.buyFromTrader ?? [])
const shapes = rows => counts(rows.map(x => Object.keys(x).sort().join(',')))
inventory.acquisitions = { sales: sales.length, barters: barters.length, crafts: crafts.length,
  saleShapes: shapes(sales), barterShapes: shapes(barters), craftShapes: shapes(crafts),
  costAttributes: shapes(barters.flatMap(x => x.requiredItems).map(x => x.attributes ?? {})),
  craftInputAttributes: shapes(crafts.flatMap(x => x.requiredItems).map(x => x.attributes ?? {})),
  gatedSales: sales.filter(x => x.taskUnlock != null).length,
  gatedBarters: barters.filter(x => x.taskUnlock != null).length, gatedCrafts: crafts.filter(x => x.taskUnlock != null).length }
inventory.globalVariableDictionaryEntries = ['6a3c0fefbea2d2ad581c090b', '6a43a16dde81644a7951f31b'].map(id => ({ id,
  taskLocale: read('regular-tasks_en.json').data[id] ?? null, mapLocale: read('regular-maps_en.json').data[id] ?? null,
  itemLocale: itemLocale.data[id] ?? null }))
const sourceFiles = ['regular-tasks.json', 'regular-tasks_en.json', 'regular-items.json', 'regular-items_en.json', 'regular-maps.json', 'regular-maps_en.json', 'regular-barters.json', 'regular-crafts.json', 'endpoints.json']
fs.writeFileSync(path.join(output, 'inventory-provenance.json'), JSON.stringify(sourceFiles.map(file => ({
  sourceUrl: 'https://json.tarkov.dev/' + file.replace(/^regular-/, 'regular/').replace(/\.json$/, ''),
  capturedAt: fs.statSync(path.join(input, file)).mtime.toISOString(), sourceSha256: hash(fs.readFileSync(path.join(input, file)))
})), null, 2) + '\n')
fs.writeFileSync(path.join(output, 'inventory.json'), JSON.stringify(inventory, null, 2) + '\n')
fs.writeFileSync(path.join(output, 'capture-manifest.json'), JSON.stringify(manifest, null, 2) + '\n')
console.log(JSON.stringify({ tasks: ids, items: refs.size, maps: Object.keys(mapNames).length, targets: Object.keys(mobs).length, inventory }))
