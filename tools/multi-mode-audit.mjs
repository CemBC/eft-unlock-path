import crypto from 'node:crypto'
import fs from 'node:fs'
import path from 'node:path'

const BASE_URL = 'https://json.tarkov.dev'
const MODES = ['regular', 'pvp-season', 'pve']
const DATASETS = [
  { name: 'items', localized: true },
  { name: 'tasks', localized: true },
  { name: 'traders', localized: true },
  { name: 'barters', localized: false },
  { name: 'crafts', localized: false },
  { name: 'hideout', localized: true },
  { name: 'maps', localized: true },
]

const outputRoot = path.resolve(process.argv[2] ?? '.migration.tmp/multi-mode-audit')
fs.mkdirSync(outputRoot, { recursive: true })

const documents = new Map()
const endpointManifest = []

const kind = value => value === null ? 'null' : Array.isArray(value) ? 'array' : typeof value
const sha256 = bytes => crypto.createHash('sha256').update(bytes).digest('hex')
const stable = value => {
  if (Array.isArray(value)) return value.map(stable)
  if (value && typeof value === 'object') {
    return Object.fromEntries(Object.keys(value).sort().map(key => [key, stable(value[key])]))
  }
  return value
}
const stableHash = value => sha256(JSON.stringify(stable(value)))

function topLevelShape(value) {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return kind(value)
  const shape = {}
  for (const key of Object.keys(value).sort()) {
    const child = value[key]
    if (child && typeof child === 'object' && !Array.isArray(child)) {
      const keys = Object.keys(child).sort()
      shape[key] = keys.length <= 50
        ? { type: 'object', keys }
        : { type: 'object', keyCount: keys.length, sampleKeys: keys.slice(0, 10) }
    } else if (Array.isArray(child)) {
      shape[key] = { type: 'array', count: child.length }
    } else shape[key] = { type: kind(child) }
  }
  return shape
}

function contentCount(dataset, document, localized) {
  const data = document?.data
  if (localized) return data && typeof data === 'object' && !Array.isArray(data) ? Object.keys(data).length : null
  if (dataset === 'items') return Object.keys(data?.items ?? {}).length
  if (dataset === 'tasks') return Object.keys(data?.tasks ?? {}).length
  if (dataset === 'maps') return {
    maps: Object.keys(data?.maps ?? {}).length,
    mobs: Object.keys(data?.mobs ?? {}).length,
  }
  if (Array.isArray(data)) return data.length
  if (data && typeof data === 'object') return Object.keys(data).length
  return null
}

async function fetchJson({ mode = null, dataset, relativePath, localized = false, retain = true, allowFailure = false }) {
  const url = `${BASE_URL}${relativePath}`
  const startedAt = new Date().toISOString()
  const response = await fetch(url, { headers: { accept: 'application/json', 'user-agent': 'eft-unlock-path-multi-mode-audit/1' } })
  const bytes = Buffer.from(await response.arrayBuffer())
  const capturedAt = new Date().toISOString()
  let document = null
  let parseError = null
  try { document = JSON.parse(bytes.toString('utf8').replace(/^\uFEFF/, '')) } catch (error) { parseError = error.message }
  endpointManifest.push({
    mode,
    dataset,
    exactUrl: url,
    path: relativePath,
    httpStatus: response.status,
    topLevelSchemaShape: document === null ? null : topLevelShape(document),
    contentCount: document === null ? null : contentCount(dataset, document, localized),
    sha256: sha256(bytes),
    captureStartedAt: startedAt,
    capturedAt,
    byteLength: bytes.length,
    parseError,
  })
  process.stdout.write(`${response.status} ${relativePath} ${bytes.length} bytes\n`)
  if ((!response.ok || document === null) && !allowFailure) throw new Error(`Audit fetch failed for ${url}: HTTP ${response.status}; ${parseError ?? 'no parse error'}`)
  if (!response.ok || document === null) return document
  if (retain) documents.set(`${mode ?? 'global'}:${dataset}${localized ? '_en' : ''}`, document)
  return document
}

function valuesFor(dataset, document) {
  const data = document.data
  if (dataset === 'items') return Object.values(data.items ?? {}).filter(Boolean)
  if (dataset === 'tasks') return Object.values(data.tasks ?? {}).filter(Boolean)
  if (dataset === 'maps') return [
    ...Object.values(data.maps ?? {}).filter(Boolean).map(value => ({ ...value, __collection: 'maps' })),
    ...Object.values(data.mobs ?? {}).filter(Boolean).map(value => ({ ...value, __collection: 'mobs' })),
  ]
  if (Array.isArray(data)) return data.filter(Boolean)
  return Object.values(data ?? {}).filter(Boolean)
}

function fieldInventory(rows) {
  const fields = new Map()
  for (const row of rows) {
    for (const [name, value] of Object.entries(row)) {
      if (name === '__collection') continue
      if (!fields.has(name)) fields.set(name, { present: 0, types: new Set() })
      const field = fields.get(name)
      field.present += 1
      field.types.add(kind(value))
    }
  }
  return Object.fromEntries([...fields.entries()].sort(([a], [b]) => a.localeCompare(b)).map(([name, value]) => [name, {
    present: value.present,
    missing: rows.length - value.present,
    types: [...value.types].sort(),
  }]))
}

function shapeInventory(rows) {
  const shapes = new Map()
  for (const row of rows) {
    const signature = Object.keys(row).filter(key => key !== '__collection').sort().join(',')
    shapes.set(signature, (shapes.get(signature) ?? 0) + 1)
  }
  return Object.fromEntries([...shapes.entries()].sort(([a], [b]) => a.localeCompare(b)))
}

function idMap(dataset, document) {
  const rows = valuesFor(dataset, document)
  return new Map(rows.filter(row => typeof row.id === 'string').map(row => [row.id, row]))
}

function localizedName(mode, dataset, row) {
  if (!row) return null
  const locale = documents.get(`${mode}:${dataset}_en`)?.data ?? {}
  return typeof row.name === 'string' ? (locale[row.name] ?? row.name) : null
}

function nestedInventory(dataset, rows) {
  const collect = selector => fieldInventory(rows.flatMap(selector).filter(value => value && typeof value === 'object'))
  if (dataset === 'items') return {
    properties: collect(row => row.properties ? [row.properties] : []),
    buyFromTrader: collect(row => row.buyFromTrader ?? []),
    containsItems: collect(row => row.containsItems ?? []),
  }
  if (dataset === 'tasks') return {
    taskRequirements: collect(row => row.taskRequirements ?? []),
    traderRequirements: collect(row => row.traderRequirements ?? []),
    otherRequirements: collect(row => row.otherRequirements ?? []),
    objectives: collect(row => row.objectives ?? []),
    startRewardItems: collect(row => row.startRewards?.items ?? []),
    finishRewardItems: collect(row => row.finishRewards?.items ?? []),
    failConditions: collect(row => row.failConditions ?? []),
  }
  if (dataset === 'barters') return {
    offeredItem: collect(row => row.offeredItem ? [row.offeredItem] : []),
    requiredItems: collect(row => row.requiredItems ?? []),
  }
  if (dataset === 'crafts') return {
    productItem: collect(row => row.productItem ? [row.productItem] : []),
    requiredItems: collect(row => row.requiredItems ?? []),
    requiredQuestItems: collect(row => row.requiredQuestItems ?? []),
  }
  return {}
}

function taskRewardItems(task, state) {
  return (task?.[state]?.items ?? []).filter(Boolean)
}

function domainCounts(mode) {
  const items = valuesFor('items', documents.get(`${mode}:items`))
  const tasks = valuesFor('tasks', documents.get(`${mode}:tasks`))
  const traders = valuesFor('traders', documents.get(`${mode}:traders`))
  const barters = valuesFor('barters', documents.get(`${mode}:barters`))
  const crafts = valuesFor('crafts', documents.get(`${mode}:crafts`))
  const presets = items.filter(item => item.properties?.propertiesType === 'ItemPropertiesPreset')
  const presetIds = new Set(presets.map(item => item.id))
  const sales = items.flatMap(item => (item.buyFromTrader ?? []).filter(Boolean).map(offer => ({ itemId: item.id, ...offer })))
  const presetSales = sales.filter(offer => presetIds.has(offer.itemId))
  const presetBarters = barters.filter(offer => presetIds.has(offer.offeredItem?.item))
  return {
    items: items.length,
    tasks: tasks.length,
    traders: traders.length,
    barterOffers: barters.length,
    moneySales: sales.length,
    crafts: crafts.length,
    questCompletionRewardItems: tasks.reduce((count, task) => count + taskRewardItems(task, 'finishRewards').length, 0),
    questStartItems: tasks.reduce((count, task) => count + taskRewardItems(task, 'startRewards').length, 0),
    explicitPrerequisiteEdges: tasks.reduce((count, task) => count + (task.taskRequirements ?? []).filter(Boolean).length, 0),
    weaponPresets: presets.length,
    assembledPresetOffers: presetSales.length + presetBarters.length,
    assembledPresetMoneySales: presetSales.length,
    assembledPresetBarters: presetBarters.length,
  }
}

const signatures = {
  items: row => ({ types: row.types, properties: row.properties, buyFromTrader: row.buyFromTrader, containsItems: row.containsItems, categories: row.categories }),
  tasks: row => ({ trader: row.trader, minPlayerLevel: row.minPlayerLevel, taskRequirements: row.taskRequirements, traderRequirements: row.traderRequirements, otherRequirements: row.otherRequirements, objectives: row.objectives, startRewards: row.startRewards, finishRewards: row.finishRewards, failureOutcome: row.failureOutcome, factionName: row.factionName, gameMode: row.gameMode, wikiLink: row.wikiLink }),
  traders: row => row,
  barters: row => ({ offeredItem: row.offeredItem, trader: row.trader, minTraderLevel: row.minTraderLevel, taskUnlock: row.taskUnlock, requiredItems: row.requiredItems, buyLimit: row.buyLimit, restockAmount: row.restockAmount }),
  crafts: row => ({ productItem: row.productItem, station: row.station, level: row.level, taskUnlock: row.taskUnlock, requiredItems: row.requiredItems, duration: row.duration, gameEditions: row.gameEditions }),
  hideout: row => row,
  maps: row => row,
}

function compareIdentity(dataset) {
  const maps = Object.fromEntries(MODES.map(mode => [mode, idMap(dataset, documents.get(`${mode}:${dataset}`))]))
  const allIds = new Set(MODES.flatMap(mode => [...maps[mode].keys()]))
  const presence = {}
  for (const mode of MODES) presence[mode] = [...allIds].filter(id => maps[mode].has(id)).length
  const onlyIn = {}
  for (const mode of MODES) {
    onlyIn[mode] = [...maps[mode].keys()].filter(id => MODES.filter(other => other !== mode).every(other => !maps[other].has(id))).sort()
  }
  const commonAll = [...allIds].filter(id => MODES.every(mode => maps[mode].has(id))).sort()
  const differingCommon = commonAll.filter(id => new Set(MODES.map(mode => stableHash(signatures[dataset](maps[mode].get(id))))).size > 1)
  return {
    distinctIds: allIds.size,
    idsPerMode: presence,
    commonToAllModes: commonAll.length,
    commonWithModeRelevantDifferences: differingCommon.length,
    differingCommonSamples: differingCommon.slice(0, 50).map(id => ({
      id,
      names: Object.fromEntries(MODES.map(mode => [mode, localizedName(mode, dataset, maps[mode].get(id))])),
      hashes: Object.fromEntries(MODES.map(mode => [mode, stableHash(signatures[dataset](maps[mode].get(id)))])),
    })),
    onlyInCounts: Object.fromEntries(MODES.map(mode => [mode, onlyIn[mode].length])),
    onlyInSamples: Object.fromEntries(MODES.map(mode => [mode, onlyIn[mode].slice(0, 50).map(id => ({ id, name: localizedName(mode, dataset, maps[mode].get(id)) }))])),
  }
}

function keyedDiff(dataset, projection, limit = 100) {
  const maps = Object.fromEntries(MODES.map(mode => [mode, idMap(dataset, documents.get(`${mode}:${dataset}`))]))
  const ids = [...new Set(MODES.flatMap(mode => [...maps[mode].keys()]))].sort()
  const changed = []
  for (const id of ids) {
    if (!MODES.every(mode => maps[mode].has(id))) continue
    const values = Object.fromEntries(MODES.map(mode => [mode, projection(maps[mode].get(id))]))
    if (new Set(Object.values(values).map(stableHash)).size > 1) changed.push({ id, name: localizedName('regular', dataset, maps.regular.get(id)), values })
    if (changed.length >= limit) break
  }
  return changed
}

function multiset(rows, projection) {
  const result = new Map()
  for (const row of rows) {
    const key = stableHash(projection(row))
    if (!result.has(key)) result.set(key, { value: projection(row), rows: [] })
    result.get(key).rows.push(row)
  }
  return result
}

function describeOffer(mode, itemId, offer) {
  const item = idMap('items', documents.get(`${mode}:items`)).get(itemId)
  const trader = idMap('traders', documents.get(`${mode}:traders`)).get(offer.trader)
  const task = idMap('tasks', documents.get(`${mode}:tasks`)).get(offer.taskUnlock)
  return {
    offeredItemId: itemId,
    offeredItemName: localizedName(mode, 'items', item),
    traderId: offer.trader,
    traderName: localizedName(mode, 'traders', trader),
    minTraderLevel: offer.minTraderLevel,
    taskUnlockId: offer.taskUnlock ?? null,
    taskUnlockName: localizedName(mode, 'tasks', task),
    currencyItemId: offer.currencyItem,
    price: offer.price,
    buyLimit: offer.buyLimit ?? null,
    restockAmount: offer.restockAmount,
  }
}

function moneySaleDelta() {
  const sales = Object.fromEntries(MODES.map(mode => [mode,
    valuesFor('items', documents.get(`${mode}:items`)).flatMap(item => (item.buyFromTrader ?? []).filter(Boolean).map(offer => ({ itemId: item.id, offer })))
  ]))
  const logicalKey = row => ({ itemId: row.itemId, trader: row.offer.trader, minTraderLevel: row.offer.minTraderLevel,
    taskUnlock: row.offer.taskUnlock ?? null, currencyItem: row.offer.currencyItem })
  const byMode = Object.fromEntries(MODES.map(mode => [mode, multiset(sales[mode], logicalKey)]))
  const keys = [...new Set(MODES.flatMap(mode => [...byMode[mode].keys()]))]
  const commercialChanges = []
  const restockChanges = []
  const presencePatterns = {}
  const presenceSamples = {}
  for (const key of keys) {
    const present = MODES.filter(mode => byMode[mode].has(key))
    const pattern = present.join('+')
    presencePatterns[pattern] = (presencePatterns[pattern] ?? 0) + 1
    if (present.length !== MODES.length) {
      presenceSamples[pattern] ??= []
      const mode = present[0]
      const row = byMode[mode].get(key).rows[0]
      if (presenceSamples[pattern].length < 100) presenceSamples[pattern].push(describeOffer(mode, row.itemId, row.offer))
      continue
    }
    const details = Object.fromEntries(MODES.map(mode => [mode, byMode[mode].get(key).rows.map(row => describeOffer(mode, row.itemId, row.offer))]))
    const commerce = mode => details[mode].map(row => ({ price: row.price, buyLimit: row.buyLimit })).sort((a, b) => stableHash(a).localeCompare(stableHash(b)))
    const restocks = mode => details[mode].map(row => row.restockAmount).sort((a, b) => a - b)
    if (new Set(MODES.map(mode => stableHash(commerce(mode)))).size > 1) commercialChanges.push(details)
    if (new Set(MODES.map(mode => stableHash(restocks(mode)))).size > 1) restockChanges.push(details)
  }
  return {
    logicalOfferCounts: Object.fromEntries(MODES.map(mode => [mode, byMode[mode].size])),
    presencePatternCounts: presencePatterns,
    presencePatternSamples: presenceSamples,
    changedPriceOrBuyLimitCount: commercialChanges.length,
    changedPriceOrBuyLimitSamples: commercialChanges.slice(0, 100),
    changedRestockCount: restockChanges.length,
    changedRestockSamples: restockChanges.slice(0, 20),
  }
}

function barterLogicalDelta() {
  const semantic = row => ({ offeredItem: row.offeredItem, trader: row.trader, minTraderLevel: row.minTraderLevel,
    taskUnlock: row.taskUnlock ?? null, requiredItems: row.requiredItems, buyLimit: row.buyLimit ?? null })
  const sets = Object.fromEntries(MODES.map(mode => [mode, multiset(valuesFor('barters', documents.get(`${mode}:barters`)), semantic)]))
  const hashes = [...new Set(MODES.flatMap(mode => [...sets[mode].keys()]))]
  const presencePatterns = {}
  const presenceSamples = {}
  let restockDifferenceCount = 0
  for (const hash of hashes) {
    const present = MODES.filter(mode => sets[mode].has(hash))
    const pattern = present.join('+')
    presencePatterns[pattern] = (presencePatterns[pattern] ?? 0) + 1
    if (present.length === MODES.length) {
      const restocks = Object.fromEntries(MODES.map(mode => [mode, sets[mode].get(hash).rows.map(row => row.restockAmount).sort((a, b) => a - b)]))
      if (new Set(MODES.map(mode => stableHash(restocks[mode]))).size > 1) restockDifferenceCount += 1
    } else {
      presenceSamples[pattern] ??= []
      const mode = present[0]
      const row = sets[mode].get(hash).rows[0]
      const item = idMap('items', documents.get(`${mode}:items`)).get(row.offeredItem?.item)
      const trader = idMap('traders', documents.get(`${mode}:traders`)).get(row.trader)
      const task = idMap('tasks', documents.get(`${mode}:tasks`)).get(row.taskUnlock)
      if (presenceSamples[pattern].length < 100) presenceSamples[pattern].push({ id: row.id, offeredItemId: row.offeredItem?.item, offeredItemName: localizedName(mode, 'items', item),
        traderId: row.trader, traderName: localizedName(mode, 'traders', trader), minTraderLevel: row.minTraderLevel,
        taskUnlockId: row.taskUnlock ?? null, taskUnlockName: localizedName(mode, 'tasks', task), requiredItems: row.requiredItems })
    }
  }
  return {
    logicalSignatureCounts: Object.fromEntries(MODES.map(mode => [mode, sets[mode].size])),
    presencePatternCounts: presencePatterns,
    presencePatternSamples: presenceSamples,
    changedRestockCount: restockDifferenceCount,
  }
}

async function main() {
  const catalog = await fetchJson({ dataset: 'endpoint-catalog', relativePath: '/endpoints' })
  const catalogModes = catalog?.data?.gameModes ?? []
  for (const mode of MODES) {
    if (!catalogModes.includes(mode)) throw new Error(`Expected mode ${mode} is absent from the endpoint catalog.`)
    for (const dataset of DATASETS) {
      await fetchJson({ mode, dataset: dataset.name, relativePath: `/${mode}/${dataset.name}` })
      if (dataset.localized) await fetchJson({ mode, dataset: dataset.name, relativePath: `/${mode}/${dataset.name}_en`, localized: true })
    }
  }
  await fetchJson({ dataset: 'status', relativePath: '/status', retain: false })
  await fetchJson({ mode: 'pvp-season', dataset: 'season-info', relativePath: '/pvp-season/info', retain: false, allowFailure: true })
  await fetchJson({ mode: 'pvp-season', dataset: 'season-info', relativePath: '/pvp-season/info_en', localized: true, retain: false, allowFailure: true })

  for (const mode of MODES) {
    const firstItem = valuesFor('items', documents.get(`${mode}:items`)).find(item => typeof item.id === 'string')
    if (firstItem) await fetchJson({ mode, dataset: 'price-history-sample', relativePath: `/${mode}/prices/${firstItem.id}`, retain: false, allowFailure: true })
  }

  const schema = {}
  for (const dataset of DATASETS.map(value => value.name)) {
    schema[dataset] = {}
    for (const mode of MODES) {
      const document = documents.get(`${mode}:${dataset}`)
      const rows = valuesFor(dataset, document)
      schema[dataset][mode] = {
        topLevel: topLevelShape(document),
        contentCount: contentCount(dataset, document, false),
        entityCount: rows.length,
        entityFields: fieldInventory(rows),
        nestedFields: nestedInventory(dataset, rows),
        entityShapes: shapeInventory(rows),
        localizationKeyCount: documents.get(`${mode}:${dataset}_en`) ? Object.keys(documents.get(`${mode}:${dataset}_en`).data ?? {}).length : null,
      }
    }
  }

  const identity = Object.fromEntries(DATASETS.map(({ name }) => [name, compareIdentity(name)]))
  const deltas = {
    counts: Object.fromEntries(MODES.map(mode => [mode, domainCounts(mode)])),
    tasksWithDifferentRequirements: keyedDiff('tasks', task => ({
      minPlayerLevel: task.minPlayerLevel,
      taskRequirements: task.taskRequirements,
      traderRequirements: task.traderRequirements,
      otherRequirements: task.otherRequirements,
    })),
    tasksWithDifferentRewards: keyedDiff('tasks', task => ({ startRewards: task.startRewards, finishRewards: task.finishRewards })),
    bartersWithDifferentCommerce: keyedDiff('barters', offer => signatures.barters(offer)),
    craftsWithDifferentRecipe: keyedDiff('crafts', craft => signatures.crafts(craft)),
    moneySales: moneySaleDelta(),
    logicalBarters: barterLogicalDelta(),
  }

  const report = {
    generatedAt: new Date().toISOString(),
    source: BASE_URL,
    exactCatalogGameModes: catalogModes,
    auditedModes: MODES,
    catalogEndpoints: catalog?.data?.endpoints ?? [],
    endpointManifest,
    schema,
    identity,
    deltas,
  }
  fs.writeFileSync(path.join(outputRoot, 'endpoint-manifest.json'), `${JSON.stringify(endpointManifest, null, 2)}\n`)
  fs.writeFileSync(path.join(outputRoot, 'schema-compatibility.json'), `${JSON.stringify(schema, null, 2)}\n`)
  fs.writeFileSync(path.join(outputRoot, 'identity-audit.json'), `${JSON.stringify(identity, null, 2)}\n`)
  fs.writeFileSync(path.join(outputRoot, 'delta-audit.json'), `${JSON.stringify(deltas, null, 2)}\n`)
  fs.writeFileSync(path.join(outputRoot, 'audit-report.json'), `${JSON.stringify(report, null, 2)}\n`)
  process.stdout.write(`Wrote audit artifacts to ${outputRoot}\n`)
}

main().catch(error => {
  process.stderr.write(`${error.stack ?? error}\n`)
  process.exitCode = 1
})
