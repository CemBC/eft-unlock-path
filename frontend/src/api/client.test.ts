import { afterEach, describe, expect, it, vi } from 'vitest'
import { getAcquisitionMethods, getAcquisitionPath, getUnlockOptions, getUnlockPath, searchItems } from './client'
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


describe('typed API client', () => {
  it('parses the exact live Ammunition case quest-gated TraderSale path', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(ammunitionCasePath)))
    const path = await getAcquisitionPath('983', 'sale:91')
    expect(path).toEqual(ammunitionCasePath)
    expect(path.nodes.find((node) => node.nodeType === 'Quest')?.quest.additionalRequirements.globalVariableRequirements[0]?.value).toBe(5)
    expect(path.edges.filter((edge) => edge.type !== 'QuestPrerequisite').every((edge) => edge.requiredStatuses.length === 0)).toBe(true)
    expect(path.acquisitionMethod).toMatchObject({ type: 'TraderSale', price: null, restockAmount: null })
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
        { nodeType: 'Quest', id: 'quest:358', dependencyDepth: 0, quest, objectives: [] },
        { nodeType: 'Item', id: 'item:2269', dependencyDepth: 1, item: { id: '2269', tarkovId: '5fc382a9d724d907e2077dab', name: '.338 Lapua Magnum FMJ', shortName: 'FMJ', iconUrl: null } },
      ],
      edges: [{ id: 'quest-provides-start-item:358:2269', fromNodeId: 'quest:358', toNodeId: 'item:2269', type: 'QuestProvidesStartItem', requiredStatuses: [] }],
      metadata: { hasQuestPath: true, hasAdditionalGates: false, isPartial: false, skippedCycleEdgeCount: 0 },
    }
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(ok(path)))
    await expect(getAcquisitionPath('2269', 'start:358')).resolves.toEqual(path)
  })

  it('searches with a bounded request and supports abort signals', async () => {
    const fetchMock = vi.fn().mockResolvedValue(ok({ items: [item] }))
    vi.stubGlobal('fetch', fetchMock)
    const controller = new AbortController()
    await expect(searchItems('M80 & case', controller.signal)).resolves.toEqual({ items: [item] })
    expect(fetchMock).toHaveBeenCalledWith('/api/items?search=M80+%26+case&limit=20', expect.objectContaining({ method: 'GET', signal: controller.signal }))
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
    expect(fetchMock.mock.calls.map((call) => call[0])).toEqual([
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
    expect(fetchMock.mock.calls.map((call) => call[0])).toEqual(['/api/items/12/acquisition-methods', '/api/items/12/acquisition-path?methodId=sale%3Av1%3Aopaque'])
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



