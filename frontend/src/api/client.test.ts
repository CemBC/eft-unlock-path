import { afterEach, describe, expect, it, vi } from 'vitest'
import { getAcquisitionMethods, getAcquisitionPath, getAdminCsrf, getAdminSession, getAdminStatus, getItemBrowser, getPublicFeatures, getSeasonalQuestline, getSeasonalQuestlineEditor, getSeasonalQuestlineSetting, getUnlockOptions, getUnlockPath, importSeasonalWiki, loginAdmin, logoutAdmin, previewSeasonalWiki, resetSeasonalQuestlineEdges, resetSeasonalQuestlineLayout, resetSeasonalQuestlineTrader, saveSeasonalQuestlineEdges, saveSeasonalQuestlineLayout, saveSeasonalQuestlineTrader, searchItems, setSeasonalQuestlineSetting, triggerAdminSync } from './client'
import { errorMessage } from './errorMessage'
import { ApiClientError } from './client'
import type { SeasonalQuestlineEdge } from './types'
import ammunitionCasePath from './fixtures/ammunition-case-acquisition-path.json'

afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })

const item = { id: '12', tarkovId: 'upstream-12', name: 'Example', shortName: null, iconUrl: null, acquisitionMethodCount: 1, questPathCount: 1, questGatedUnlockCount: 1 }
const option = {
  offerId: '987', sourceType: 'MoneySale' as const, externalOfferId: null,
  trader: { id: '2', tarkovId: 'trader-2', name: 'Mechanic' }, loyaltyLevel: 2, buyLimit: null, currencyItem: null,
  unlockTask: { id: '4', tarkovId: 'task-4', name: 'Quest', minPlayerLevel: null, wikiUrl: null,
    additionalRequirements: { hasAdditionalGates: false, globalVariableRequirements: [], dialogueRequirements: [] } },
}
const ok = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } })
const asRecord = (value: unknown): Record<string, unknown> => {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) throw new Error('Expected test object')
  return value as Record<string, unknown>
}

describe('public seasonal questline API', () => {
  it('loads the safe feature state and DB-backed questline with choice semantics', async () => {
    const questline = {
      questlineId: 'wiki-manual:fandom-page:45602', name: 'Kord Breach', source: 'WikiManual',
      quests: [
        { id: 'final', name: 'Final Stretch', trader: { id: 'fence', name: 'Fence', imageUrl: 'fence.webp' }, objectives: ['Objective'], requirements: [], rewards: [{ text: 'Reward', item: null }], sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Final_Stretch', position: { x: 1, y: 2 } },
        { id: 'consequences', name: 'Consequences of Our Decisions', trader: { id: 'mechanic', name: 'Mechanic', imageUrl: null }, objectives: [], requirements: [], rewards: [], sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Consequences_of_Our_Decisions', position: null },
      ],
      edges: [
        { fromQuestId: 'final', toQuestId: 'consequences', type: 'choice' },
        { fromQuestId: 'consequences', toQuestId: 'final', type: 'success' },
      ],
    }
    const fetchMock = vi.fn().mockResolvedValueOnce(ok({ seasonalQuestline: true })).mockResolvedValueOnce(ok(questline))
    vi.stubGlobal('fetch', fetchMock)
    await expect(getPublicFeatures()).resolves.toEqual({ seasonalQuestline: true })
    await expect(getSeasonalQuestline()).resolves.toEqual(questline)
    expect(fetchMock.mock.calls.map((call) => call[0].toString().replace(/^https?:\/\/[^/]+/, ''))).toEqual(['/api/features', '/api/seasonal-questline'])
  })

  it('rejects malformed feature and unsupported seasonal edge responses', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok({ seasonalQuestline: 'yes' })))
    await expect(getPublicFeatures()).rejects.toMatchObject({ code: 'invalid_response' })
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok({ questlineId: 'key', name: 'Seasonal Questline', source: 'WikiManual', quests: [], edges: [{ fromQuestId: 'a', toQuestId: 'b', type: 'alternate' }] })))
    await expect(getSeasonalQuestline()).rejects.toMatchObject({ code: 'invalid_response' })
  })
})

const questBarterPath = () => {
  const path = structuredClone(ammunitionCasePath)
  const response = asRecord(path)
  const sale = asRecord(response.acquisitionMethod)
  const barter = {
    type: 'TraderBarter', id: 'barter:ammo-case-quest', itemId: sale.itemId, itemName: sale.itemName,
    hasQuestPath: true, taskUnlock: sale.taskUnlock, externalBarterId: 'ammo-case-quest', trader: sale.trader,
    minTraderLevel: 2, outputQuantity: 1, buyLimit: null, restockAmount: null,
    costs: [{ item: sale.currencyItem, quantity: 2 }],
  }
  response.acquisitionMethod = barter
  const nodes = response.nodes as unknown[]
  const questNode = asRecord(nodes[0])
  const quest = asRecord(questNode.quest)
  const trader = asRecord(quest.trader)
  trader.imageUrl = 'https://assets.tarkov.dev/mechanic.webp'
  questNode.objectives = [{ objectiveId: 'plant-ammo-case', type: 'plantItem', rawPayload: { count: 1, items: ['5449016a4bdc2d6f028b456f'] }, referencedItems: [sale.currencyItem] }]
  questNode.completionRewards = [{ item: sale.currencyItem, quantity: 165000 }]
  questNode.startItems = [{ item: response.item, quantity: 1 }]
  nodes[1] = { nodeType: 'TraderBarter', id: 'acquisition:barter:ammo-case-quest', dependencyDepth: 1, acquisition: { ...barter, type: undefined } }
  response.edges = [
    { id: 'quest-unlocks-barter', fromNodeId: 'quest:79', toNodeId: 'acquisition:barter:ammo-case-quest', type: 'QuestUnlocksAcquisition', requiredStatuses: [] },
    { id: 'barter-produces-item', fromNodeId: 'acquisition:barter:ammo-case-quest', toNodeId: 'item:983', type: 'AcquisitionProducesItem', requiredStatuses: [] },
  ]
  return path
}


describe('typed API client', () => {
  it('shows a concise retry message for HTTP 429', () => {
    expect(errorMessage(new ApiClientError({ type: 'about:blank', title: 'Too many requests', status: 429, code: 'rate_limit_exceeded' })))
      .toBe('Too many requests. Wait briefly and try again.')
    expect(errorMessage(new ApiClientError({ type: 'about:blank', title: 'Seasonal admin request rate limit reached', status: 429, code: 'seasonal_admin_rate_limit_exceeded' })))
      .toBe('Seasonal preview/import rate limit reached. Wait a few seconds and try again.')
  })
  it('uses credentialed cookie requests and CSRF headers for the admin flow', async () => {
    const status = { generatedAt: '2026-10-01T12:00:00Z', modes: [
      { gameMode: 'regular', latestSuccessfulSyncAt: null, latestStatus: null, latestRun: null },
      { gameMode: 'pvp-season', latestSuccessfulSyncAt: null, latestStatus: null, latestRun: null },
      { gameMode: 'pve', latestSuccessfulSyncAt: null, latestStatus: null, latestRun: null },
    ], recentRuns: [] }
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(ok({ csrfToken: 'anonymous-csrf' }))
      .mockResolvedValueOnce(ok({ username: 'test-owner', expiresAt: '2026-10-01T20:00:00Z' }))
      .mockResolvedValueOnce(ok({ username: 'test-owner', expiresAt: '2026-10-01T20:00:00Z', csrfToken: 'session-csrf' }))
      .mockResolvedValueOnce(ok(status))
      .mockResolvedValueOnce(ok({ syncRunId: '42', status: 'Succeeded', gameMode: 'regular' }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
    vi.stubGlobal('fetch', fetchMock)

    const csrf = await getAdminCsrf()
    await loginAdmin('test-owner', 'test-password', csrf)
    const session = await getAdminSession()
    await getAdminStatus()
    await triggerAdminSync('regular', session.csrfToken)
    await logoutAdmin(session.csrfToken)

    expect(fetchMock.mock.calls.every((call) => call[1].credentials === 'include')).toBe(true)
    expect(fetchMock.mock.calls[1][1].headers['X-CSRF-TOKEN']).toBe('anonymous-csrf')
    expect(fetchMock.mock.calls[4][1].headers['X-CSRF-TOKEN']).toBe('session-csrf')
    expect(fetchMock.mock.calls[4][0].toString()).toContain('gameMode=regular')
    expect(fetchMock.mock.calls[5][1].headers['X-CSRF-TOKEN']).toBe('session-csrf')
  })
  it('validates and protects seasonal preview, import, and feature-setting requests', async () => {
    const preview = {
      previewId: '4aa17103-d86d-4212-85cf-90857a96fbf4', expiresAt: '2026-10-02T12:45:00Z', existingImportedQuestline: false,
      startUrl: 'https://escapefromtarkov.fandom.com/wiki/Quest_A', questlineKey: 'wiki-manual:fandom-page:1',
      quests: [{ canonicalKey: 'fandom-page:1', name: 'Quest A', trader: 'Prapor', objectives: ['Do A'], requirements: [], rewards: ['Reward A'], sourceType: 'WikiManual', sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Quest_A', pageId: 1 }],
      edges: [{ fromCanonicalKey: 'fandom-page:1', fromName: 'Quest A', outcome: 'Choice', toCanonicalKey: 'fandom-page:2', toName: 'Quest B' }],
      warnings: [], unresolvedLinks: [], crawlStats: { pagesFetched: 1, duplicatePagesSkipped: 0, durationMilliseconds: 250 }, contentHash: 'abc',
    }
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(ok(preview))
      .mockResolvedValueOnce(ok({ importRunId: '7', status: 'Succeeded', questCount: 1, edgeCount: 0, completedAt: '2026-10-02T12:01:00Z' }))
      .mockResolvedValueOnce(ok({ enabled: false, hasImportedData: true, updatedAt: null }))
      .mockResolvedValueOnce(ok({ enabled: true, hasImportedData: true, updatedAt: '2026-10-02T12:02:00Z' }))
    vi.stubGlobal('fetch', fetchMock)

    await expect(previewSeasonalWiki(preview.startUrl, 'csrf')).resolves.toEqual(preview)
    await expect(importSeasonalWiki(preview.previewId, 'csrf')).resolves.toMatchObject({ status: 'Succeeded' })
    await expect(getSeasonalQuestlineSetting()).resolves.toMatchObject({ enabled: false })
    await expect(setSeasonalQuestlineSetting(true, 'csrf')).resolves.toMatchObject({ enabled: true })

    expect(fetchMock.mock.calls.map((call) => [call[0].toString().replace(/^https?:\/\/[^/]+/, ''), call[1].method])).toEqual([
      ['/api/admin/seasonal-wiki/preview', 'POST'],
      ['/api/admin/seasonal-wiki/import', 'POST'],
      ['/api/admin/settings/seasonal-questline', 'GET'],
      ['/api/admin/settings/seasonal-questline', 'PUT'],
    ])
    expect(fetchMock.mock.calls[0][1].headers['X-CSRF-TOKEN']).toBe('csrf')
    expect(fetchMock.mock.calls[1][1].headers['X-CSRF-TOKEN']).toBe('csrf')
    expect(fetchMock.mock.calls[3][1].headers['X-CSRF-TOKEN']).toBe('csrf')
  })
  it('validates and CSRF-protects seasonal graph editor operations', async () => {
    const editor = {
      questlineId: 'wiki-manual:test', source: 'WikiManual',
      quests: [{ id: 'a', name: 'Quest A', importedTrader: null, trader: null, traderOverrideId: null, objectives: [], requirements: [], rewards: [], sourceUrl: 'https://example.com/a', position: null }],
      sourceEdges: [{ fromQuestId: 'a', toQuestId: 'a', type: 'normal', origin: 'source' }],
      effectiveEdges: [{ fromQuestId: 'a', toQuestId: 'a', type: 'failure', origin: 'manual' }],
      traders: [{ id: 'fence', name: 'Fence', imageUrl: 'fence.webp' }],
    }
    const fetchMock = vi.fn().mockImplementation(async () => ok(editor))
    vi.stubGlobal('fetch', fetchMock)
    await getSeasonalQuestlineEditor()
    await saveSeasonalQuestlineEdges(editor.effectiveEdges as unknown as SeasonalQuestlineEdge[], 'csrf')
    await resetSeasonalQuestlineEdges('csrf')
    await saveSeasonalQuestlineLayout([{ questId: 'a', x: 1, y: 2 }], 'csrf')
    await resetSeasonalQuestlineLayout('csrf')
    await saveSeasonalQuestlineTrader('a', 'fence', 'csrf')
    await resetSeasonalQuestlineTrader('a', 'csrf')
    expect(fetchMock.mock.calls.map((call) => [call[0].toString().replace(/^https?:\/\/[^/]+/, ''), call[1].method])).toEqual([
      ['/api/admin/seasonal-questline/editor', 'GET'],
      ['/api/admin/seasonal-questline/editor/edges', 'PUT'],
      ['/api/admin/seasonal-questline/editor/edges/reset', 'POST'],
      ['/api/admin/seasonal-questline/editor/layout', 'PUT'],
      ['/api/admin/seasonal-questline/editor/layout/reset', 'POST'],
      ['/api/admin/seasonal-questline/editor/trader', 'PUT'],
      ['/api/admin/seasonal-questline/editor/trader/reset', 'POST'],
    ])
    expect(fetchMock.mock.calls.slice(1).every((call) => call[1].headers['X-CSRF-TOKEN'] === 'csrf')).toBe(true)
  })
  it('retains normalized objective fields and unresolved gate metadata', async () => {
    const response = questBarterPath()
    const quest = asRecord((asRecord(response).nodes as unknown[])[0])
    const objective = asRecord((quest.objectives as unknown[])[0])
    objective.presentation = {
      label: 'Plant items', instruction: 'Plant 1 × Toolset', isPartial: true, count: 1, optional: false, foundInRaid: false,
      shotType: null, distance: null, bodyParts: null, items: [{ sourceId: 'item', name: 'Toolset', resolved: true, item: ammunitionCasePath.item }],
      maps: [{ sourceId: 'unknown-map', name: null, resolved: false, item: null }], targets: null, weapons: null,
      weaponModGroups: null, wearingGroups: null, notWearing: null, zoneIds: [], constraints: [], sourceFields: ['count'], unhandledFields: [],
    }
    quest.requirements = { minimumPlayerLevel: null, traderRequirements: [], prerequisiteQuests: [],
      additionalGates: [{ kind: 'GlobalVariable', resolved: false, label: null, sourceConditionId: 'gate', variableId: 'opaque', compareMethod: '>=', value: 5, traders: [] }] }
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(response)))
    const result = await getAcquisitionPath('983', 'barter:ammo-case-quest')
    const parsed = result.nodes.find((node) => node.nodeType === 'Quest')!
    expect(parsed.objectives[0]?.presentation?.maps?.[0]).toMatchObject({ resolved: false, name: null })
    expect(parsed.requirements?.additionalGates[0]?.label).toBeNull()
  })

  it.each(['presentation', 'requirements'])('rejects malformed additive %s instead of ignoring it', async (field) => {
    const response = questBarterPath()
    const quest = asRecord((asRecord(response).nodes as unknown[])[0])
    if (field === 'presentation') asRecord((quest.objectives as unknown[])[0]).presentation = { count: '20' }
    else quest.requirements = { minimumPlayerLevel: '33' }
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(response)))
    await expect(getAcquisitionPath('983', 'barter:ammo-case-quest')).rejects.toMatchObject({ code: 'invalid_response' })
  })

  it('parses the exact live Ammunition case quest-gated TraderSale path', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(ammunitionCasePath)))
    const path = await getAcquisitionPath('983', 'sale:91')
    expect(path).toEqual(ammunitionCasePath)
    expect(path.nodes.find((node) => node.nodeType === 'Quest')?.quest.additionalRequirements.globalVariableRequirements[0]?.value).toBe(5)
    expect(path.edges.filter((edge) => edge.type !== 'QuestPrerequisite').every((edge) => edge.requiredStatuses.length === 0)).toBe(true)
    expect(path.acquisitionMethod).toMatchObject({ type: 'TraderSale', price: null, restockAmount: null })
  })

  it('normalizes only absent richer quest-detail collections from the failing Ammunition case response', async () => {
    const legacyResponse = structuredClone(ammunitionCasePath)
    const nodes = asRecord(legacyResponse).nodes as unknown[]
    const questRecord = asRecord(nodes[0])
    questRecord.objectives = [{ objectiveId: 'plant-ammo-case', type: 'plantItem', rawPayload: { count: 1, items: ['590c2e1186f77425357b6124'] } }]
    delete questRecord.completionRewards
    delete questRecord.startItems

    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(legacyResponse)))
    const path = await getAcquisitionPath('983', 'sale:91')
    const parsedQuest = path.nodes.find((node) => node.nodeType === 'Quest')
    expect(parsedQuest).toMatchObject({ completionRewards: [], startItems: [], objectives: [{ referencedItems: [] }] })
  })

  it('parses a quest-gated Ammunition case barter with all richer quest-detail fields', async () => {
    const response = questBarterPath()
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(response)))
    const path = await getAcquisitionPath('983', 'barter:ammo-case-quest')
    const quest = path.nodes.find((node) => node.nodeType === 'Quest')
    expect(path.acquisitionMethod.type).toBe('TraderBarter')
    expect(quest?.objectives[0]?.referencedItems).toHaveLength(1)
    expect(quest?.completionRewards).toHaveLength(1)
    expect(quest?.startItems).toHaveLength(1)
    expect(quest?.quest.trader?.imageUrl).toContain('mechanic.webp')
  })

  it('keeps a direct non-quest TraderBarter valid without entering quest-node validation', async () => {
    const response = questBarterPath()
    const body = asRecord(response)
    const method = asRecord(body.acquisitionMethod)
    method.taskUnlock = null
    method.hasQuestPath = false
    const nodes = body.nodes as unknown[]
    nodes.splice(0, 1)
    asRecord(nodes[0]).dependencyDepth = 0
    asRecord(nodes[1]).dependencyDepth = 1
    body.edges = [{ id: 'barter-produces-item', fromNodeId: 'acquisition:barter:ammo-case-quest', toNodeId: 'item:983', type: 'AcquisitionProducesItem', requiredStatuses: [] }]
    body.metadata = { hasQuestPath: false, hasAdditionalGates: false, isPartial: false, skippedCycleEdgeCount: 0 }

    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(response)))
    await expect(getAcquisitionPath('983', 'barter:ammo-case-quest')).resolves.toMatchObject({ nodes: [{ nodeType: 'TraderBarter' }, { nodeType: 'Item' }] })
  })

  it('still rejects present-but-invalid richer quest-detail fields', async () => {
    const response = questBarterPath()
    const questNode = asRecord((asRecord(response).nodes as unknown[])[0])
    questNode.completionRewards = null
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(response)))
    await expect(getAcquisitionPath('983', 'barter:ammo-case-quest')).rejects.toMatchObject({ code: 'invalid_response' })
  })

  it('keeps the working .338 Lapua Magnum FMJ QuestStartItem path valid', async () => {
    const sourceTask = { id: '358', tarkovId: '5c0bd94186f7747a727f09b2', name: 'Hunting Trip', trader: { id: '5', tarkovId: '5c0647fdd443bc2504c2d371', name: 'Jaeger' }, minPlayerLevel: 33, wikiUrl: 'https://escapefromtarkov.fandom.com/wiki/Hunting_Trip' }
    const startMethod = { type: 'QuestStartItem', id: 'start:358', itemId: '2269', itemName: '.338 Lapua Magnum FMJ', hasQuestPath: true, sourceTask, rewardState: 'Start', quantity: 5 }
    const quest = { ...sourceTask, dependencyDepth: 0, traderRequirements: [], isUnlockTask: true,
      additionalRequirements: { hasAdditionalGates: false, globalVariableRequirements: [], dialogueRequirements: [] }, hasTraderRequirements: false }
    const path = {
      item: { id: '2269', tarkovId: '5fc382a9d724d907e2077dab', name: '.338 Lapua Magnum FMJ', shortName: 'FMJ', iconUrl: null },
      acquisitionMethod: startMethod,
      nodes: [
        { nodeType: 'Quest', id: 'quest:358', dependencyDepth: 0, quest, objectives: [], completionRewards: [], startItems: [{ item: { id: '2269', tarkovId: '5fc382a9d724d907e2077dab', name: '.338 Lapua Magnum FMJ', shortName: 'FMJ', iconUrl: null }, quantity: 5 }] },
        { nodeType: 'Item', id: 'item:2269', dependencyDepth: 1, item: { id: '2269', tarkovId: '5fc382a9d724d907e2077dab', name: '.338 Lapua Magnum FMJ', shortName: 'FMJ', iconUrl: null } },
      ],
      edges: [{ id: 'quest-provides-start-item:358:2269', fromNodeId: 'quest:358', toNodeId: 'item:2269', type: 'QuestProvidesStartItem', requiredStatuses: [] }],
      metadata: { hasQuestPath: true, hasAdditionalGates: false, isPartial: false, skippedCycleEdgeCount: 0 },
    }
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(path)))
    await expect(getAcquisitionPath('2269', 'start:358')).resolves.toEqual(path)
  })

  it('searches with a bounded categorized request and supports abort signals', async () => {
    const categorized = { ...item, category: 'ammo' }
    const fetchMock = vi.fn().mockResolvedValue(ok({ items: [categorized], categories: ['ammo', 'barter'] }))
    vi.stubGlobal('fetch', fetchMock)
    const controller = new AbortController()
    await expect(searchItems('M80 & case', controller.signal, 'ammo')).resolves.toEqual({ items: [categorized], categories: ['ammo', 'barter'] })
    expect(fetchMock.mock.calls[0]![0].toString()).toMatch(/\/api\/items\?search=M80\+%26\+case&limit=20&category=ammo$/)
    expect(fetchMock.mock.calls[0]![1]).toEqual(expect.objectContaining({ method: 'GET', signal: controller.signal }))
    expect(fetchMock.mock.calls[0]![1].headers.Accept).toContain('application/problem+json')
  })

  it('loads options and requests a graph using the exact selected offer ID', async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce(ok({ item, unlockOptions: [option] })).mockResolvedValueOnce(ok({
      item, offer: { id: option.offerId, sourceType: option.sourceType, externalOfferId: null, trader: option.trader, loyaltyLevel: 2, buyLimit: null, currencyItem: null },
      unlockTask: option.unlockTask, graph: { nodes: [], edges: [], metadata: { hasAdditionalGates: false, isPartial: false, skippedCycleEdgeCount: 0 } },
    }))
    vi.stubGlobal('fetch', fetchMock)
    await getUnlockOptions(item.id)
    const graph = await getUnlockPath(item.id, option.offerId)
    expect(graph.offer.id).toBe('987')
    expect(fetchMock.mock.calls.map((call) => call[0].toString().replace(/^https?:\/\/[^/]+/, ''))).toEqual([
      '/api/items/12/unlock-options',
      '/api/items/12/unlock-path?offerId=987',
    ])
  })

  it('parses the backend Problem Details code and title without exposing extra fields', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify({ type: 'about:blank', title: 'Item not found', status: 404, code: 'item_not_found', detail: 'private SQL' }), { status: 404 })))
    await expect(getUnlockOptions('missing')).rejects.toMatchObject({ status: 404, code: 'item_not_found', title: 'Item not found' })
  })

  it('converts backend outages into a useful typed error and lets cancellation pass through', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('network internals')))
    await expect(searchItems('case')).rejects.toMatchObject({ status: 0, code: 'backend_unavailable', message: 'The backend is unavailable' })
    const abort = new DOMException('aborted', 'AbortError')
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(abort))
    await expect(searchItems('case')).rejects.toBe(abort)
  })

  it('reports malformed success JSON as a typed response error', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('not json', { status: 200 })))
    await expect(searchItems('case')).rejects.toMatchObject({ code: 'invalid_response', status: 200 })
  })

  it('validates Item Browser responses and sends explicit server pagination and filters', async () => {
    const body = {
      category: 'ammo', presentation: 'comparison', page: 1, pageSize: 1, totalItems: 1, totalPages: 1,
      filters: { calibers: ['CaliberA'], materials: [], armorClasses: [], itemTypes: [] },
      items: [{ id: '90', tarkovId: 'ammo-90', name: 'Ammo', shortName: 'A', iconUrl: null, category: 'ammo',
        description: null, hasAcquisitionData: true, acquisitionMethodCount: 1, questPathCount: 0,
        stats: { caliber: 'CaliberA', damage: 50, coverage: [], cures: [], stimEffects: [], effects: [] } }],
    }
    const fetchMock = vi.fn().mockResolvedValue(ok(body))
    vi.stubGlobal('fetch', fetchMock)
    await expect(getItemBrowser({ gameMode: 'pve', category: 'ammo', sort: 'damage', direction: 'desc', page: 2,
      pageSize: 20, minDamage: 10, itemType: 'Stim', blocksHeadset: false, minCapacity: 12, maxCapacity: 40 })).resolves.toEqual(body)
    const url = fetchMock.mock.calls[0]![0].toString()
    expect(url).toContain('/api/items/browser?')
    expect(url).toContain('gameMode=pve')
    expect(url).toContain('category=ammo')
    expect(url).toContain('sort=damage')
    expect(url).toContain('direction=desc')
    expect(url).toContain('page=2')
    expect(url).toContain('pageSize=20')
    expect(url).toContain('minDamage=10')
    expect(url).toContain('itemType=Stim')
    expect(url).toContain('blocksHeadset=false')
    expect(url).toContain('minCapacity=12')
    expect(url).toContain('maxCapacity=40')
  })

  it('loads typed acquisition methods and round-trips the exact opaque method ID', async () => {
    const method = { id: 'sale:v1:opaque', type: 'TraderSale' as const, itemId: item.id, itemName: item.name, hasQuestPath: false, taskUnlock: null,
      trader: option.trader, minTraderLevel: 2, currencyItem: item, price: 1200, outputQuantity: 1, buyLimit: null, restockAmount: null }
    const graphSale = { id: method.id, itemId: method.itemId, itemName: method.itemName, hasQuestPath: method.hasQuestPath,
      taskUnlock: method.taskUnlock, trader: method.trader, minTraderLevel: method.minTraderLevel, currencyItem: method.currencyItem,
      price: method.price, outputQuantity: method.outputQuantity, buyLimit: method.buyLimit, restockAmount: method.restockAmount }
    const path = { item, acquisitionMethod: method,
      nodes: [
        { nodeType: 'TraderSale', id: `acquisition:${method.id}`, dependencyDepth: 0, acquisition: graphSale },
        { nodeType: 'Item', id: `item:${item.id}`, dependencyDepth: 1, item },
      ],
      edges: [{ id: 'produces', fromNodeId: `acquisition:${method.id}`, toNodeId: `item:${item.id}`, type: 'AcquisitionProducesItem', requiredStatuses: [] }],
      metadata: { hasQuestPath: false, hasAdditionalGates: false, isPartial: false, skippedCycleEdgeCount: 0 },
    }
    const fetchMock = vi.fn().mockResolvedValueOnce(ok({ item, summary: { acquisitionMethodCount: 1, questPathCount: 0 }, acquisitionMethods: [method] })).mockResolvedValueOnce(ok(path))
    vi.stubGlobal('fetch', fetchMock)
    await expect(getAcquisitionMethods(item.id)).resolves.toMatchObject({ acquisitionMethods: [{ type: 'TraderSale' }] })
    await expect(getAcquisitionPath(item.id, method.id)).resolves.toMatchObject({ acquisitionMethod: { id: method.id } })
    expect(fetchMock.mock.calls.map((call) => call[0].toString().replace(/^https?:\/\/[^/]+/, ''))).toEqual(['/api/items/12/acquisition-methods', '/api/items/12/acquisition-path?methodId=sale%3Av1%3Aopaque'])
  })

  it('rejects malformed polymorphic acquisition payloads', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok({ item, summary: { acquisitionMethodCount: 1, questPathCount: 0 }, acquisitionMethods: [{ type: 'Craft', id: 'bad' }] })))
    await expect(getAcquisitionMethods(item.id)).rejects.toMatchObject({ code: 'invalid_response' })
  })

  it('rejects valid JSON whose shape does not match the endpoint contract', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok({ items: [{ id: 'missing-fields' }] })))
    await expect(searchItems('case')).rejects.toMatchObject({ code: 'invalid_response', status: 200 })
  })

  it('uses a safe fallback for malformed and non-JSON Problem Details', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify({ title: { private: 'detail' }, code: 42 }), { status: 500 })))
    await expect(searchItems('case')).rejects.toMatchObject({ code: 'request_failed', status: 500, title: 'Request failed (500)' })
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('<html>proxy failure</html>', { status: 502 })))
    await expect(searchItems('case')).rejects.toMatchObject({ code: 'request_failed', status: 502, title: 'Request failed (502)' })
  })
})



