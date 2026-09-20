import { afterEach, describe, expect, it, vi } from 'vitest'
import { getUnlockOptions, getUnlockPath, searchItems } from './client'

afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })

const item = { id: '12', tarkovId: 'upstream-12', name: 'Example', shortName: null, iconUrl: null, questGatedUnlockCount: 1 }
const option = {
  offerId: '987', sourceType: 'MoneySale' as const, externalOfferId: null,
  trader: { id: '2', tarkovId: 'trader-2', name: 'Mechanic' }, loyaltyLevel: 2, buyLimit: null, currencyItem: null,
  unlockTask: { id: '4', tarkovId: 'task-4', name: 'Quest', minPlayerLevel: null, wikiUrl: null,
    additionalRequirements: { hasAdditionalGates: false, globalVariableRequirements: [], dialogueRequirements: [] } },
}
const ok = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } })


describe('typed API client', () => {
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



