import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App'
import type { ItemSearchEntry, UnlockOption, UnlockPathResponse } from './api/types'
import { getUnlockOptions, getUnlockPath, searchItems } from './api/client'

vi.mock('./api/client', async (loadOriginal) => {
  const actual = await loadOriginal<typeof import('./api/client')>()
  return { ...actual, searchItems: vi.fn(), getUnlockOptions: vi.fn(), getUnlockPath: vi.fn() }
})
vi.mock('./components/QuestGraph', () => ({ QuestGraph: ({ result }: { result: UnlockPathResponse }) => <div data-testid="quest-graph" data-offer-id={result.offer.id}>Graph rendered</div> }))

afterEach(() => { cleanup(); vi.useRealTimers(); vi.clearAllMocks() })
beforeEach(() => vi.useFakeTimers())

const itemA: ItemSearchEntry = { id: '101', tarkovId: 'item-a', name: 'Ammunition case', shortName: 'Case', iconUrl: null, questGatedUnlockCount: 1 }
const itemB: ItemSearchEntry = { id: '202', tarkovId: 'item-b', name: 'MOE buttpad', shortName: null, iconUrl: null, questGatedUnlockCount: 2 }
const task = { id: '301', tarkovId: 'task-301', name: 'Playing the Market', minPlayerLevel: 15, wikiUrl: null,
  additionalRequirements: { hasAdditionalGates: true, globalVariableRequirements: [], dialogueRequirements: [] } }
const makeOption = (offerId: string, sourceType: 'MoneySale' | 'Barter' = 'MoneySale'): UnlockOption => ({
  offerId, sourceType, externalOfferId: sourceType === 'Barter' ? `external-${offerId}` : null,
  trader: { id: '4', tarkovId: 'trader-4', name: 'Mechanic' }, loyaltyLevel: 2, buyLimit: null, currencyItem: null, unlockTask: task,
})
const path = (offer: UnlockOption): UnlockPathResponse => ({
  item: { id: itemA.id, tarkovId: itemA.tarkovId, name: itemA.name, shortName: itemA.shortName, iconUrl: itemA.iconUrl },
  offer: { id: offer.offerId, sourceType: offer.sourceType, externalOfferId: offer.externalOfferId, trader: offer.trader, loyaltyLevel: offer.loyaltyLevel, buyLimit: offer.buyLimit, currencyItem: offer.currencyItem },
  unlockTask: task, graph: { nodes: [{ id: task.id, tarkovId: task.tarkovId, name: task.name, dependencyDepth: 0, minPlayerLevel: 15, trader: null, traderRequirements: [], wikiUrl: null, isUnlockTask: true, additionalRequirements: task.additionalRequirements, hasTraderRequirements: false }], edges: [], metadata: { hasAdditionalGates: true, isPartial: true, skippedCycleEdgeCount: 0 } },
})
const flushSearch = async () => { await act(async () => { await vi.advanceTimersByTimeAsync(251) }) }
const enterSearch = async (term: string) => { fireEvent.change(screen.getByRole('searchbox', { name: 'Item name' }), { target: { value: term } }); await flushSearch() }
const settleClick = async (element: HTMLElement) => { await act(async () => { fireEvent.click(element); for (let i = 0; i < 8; i++) await Promise.resolve() }) }

describe('search and unlock selection flow', () => {
  it('debounces item search and renders the item unlock count', async () => {
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    vi.mocked(getUnlockOptions).mockResolvedValue({ item: itemA, unlockOptions: [] })
    render(<App />)
    fireEvent.change(screen.getByRole('searchbox', { name: 'Item name' }), { target: { value: 'Ammo' } })
    await act(async () => { await vi.advanceTimersByTimeAsync(100) })
    expect(searchItems).not.toHaveBeenCalled()
    await act(async () => { await vi.advanceTimersByTimeAsync(151) })
    expect(searchItems).toHaveBeenCalledWith('Ammo', expect.any(AbortSignal))
    expect(screen.getByRole('button', { name: /Ammunition case.*1 unlock/ })).toBeDefined()
  })

  it('shows empty search results', async () => {
    vi.mocked(searchItems).mockResolvedValue({ items: [] })
    render(<App />)
    await enterSearch('nothing matches')
    expect(screen.getByText('No matching items found.')).toBeDefined()
  })

  it('supports Arrow keys, Enter selection, and Escape from search results', async () => {
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA, itemB] })
    vi.mocked(getUnlockOptions).mockResolvedValue({ item: itemA, unlockOptions: [] })
    render(<App />)
    await enterSearch('item')
    const input = screen.getByRole('searchbox', { name: 'Item name' })
    fireEvent.keyDown(input, { key: 'ArrowDown' })
    expect(document.activeElement).toBe(screen.getByRole('button', { name: /Ammunition case/ }))
    fireEvent.keyDown(document.activeElement!, { key: 'ArrowDown' })
    expect(document.activeElement).toBe(screen.getByRole('button', { name: /MOE buttpad/ }))
    fireEvent.keyDown(document.activeElement!, { key: 'ArrowUp' })
    fireEvent.keyDown(document.activeElement!, { key: 'Escape' })
    expect(document.activeElement).toBe(input)
    fireEvent.keyDown(input, { key: 'ArrowDown' })
    await act(async () => { fireEvent.keyDown(document.activeElement!, { key: 'Enter' }); await Promise.resolve() })
    expect(screen.getByRole('heading', { name: itemA.name })).toBeDefined()
  })

  it('shows a safe search error with retry and recovers', async () => {
    const { ApiClientError } = await import('./api/client')
    vi.mocked(searchItems).mockRejectedValueOnce(new ApiClientError({ type: 'about:blank', title: 'private backend detail', status: 500, code: 'internal_error' })).mockResolvedValueOnce({ items: [itemA] })
    render(<App />)
    await enterSearch('case')
    expect(screen.getByRole('alert').textContent).toContain('The backend could not complete the request')
    expect(screen.getByRole('alert').textContent).not.toContain('private backend detail')
    fireEvent.click(screen.getByRole('button', { name: 'Retry search' }))
    await flushSearch()
    expect(screen.getByRole('button', { name: /Ammunition case/ })).toBeDefined()
  })

  it('selecting an item loads one option, selects it, and loads graph data with its backend offerId', async () => {
    const option = makeOption('offer-77')
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    vi.mocked(getUnlockOptions).mockResolvedValue({ item: itemA, unlockOptions: [option] })
    vi.mocked(getUnlockPath).mockResolvedValue(path(option))
    render(<App />)
    await enterSearch('case')
    await settleClick(screen.getByRole('button', { name: /Ammunition case/ }))
    expect(screen.getByText(/Trader sale · unlocked by Playing the Market/)).toBeDefined()
    expect(getUnlockOptions).toHaveBeenCalledWith(itemA.id, expect.any(AbortSignal))
    expect(screen.getByTestId('quest-graph').textContent).toBe('Graph rendered')
    expect(getUnlockPath).toHaveBeenCalledWith(itemA.id, 'offer-77', expect.any(AbortSignal))
    fireEvent.click(screen.getByRole('button', { name: /Ammunition case/ }))
    expect(screen.getByTestId('quest-graph')).toBeDefined()
    expect(getUnlockOptions).toHaveBeenCalledTimes(1)
  })

  it('requires a choice when multiple offers exist and loads only the chosen offerId', async () => {
    const first = makeOption('persisted-money-id')
    const second = makeOption('persisted-barter-id', 'Barter')
    vi.mocked(searchItems).mockResolvedValue({ items: [itemB] })
    vi.mocked(getUnlockOptions).mockResolvedValue({ item: itemB, unlockOptions: [first, second] })
    vi.mocked(getUnlockPath).mockResolvedValue(path(second))
    render(<App />)
    await enterSearch('MOE')
    await settleClick(screen.getByRole('button', { name: /MOE buttpad/ }))
    expect(screen.getByRole('radio', { name: /Barter · unlocked by Playing the Market/ })).toBeDefined()
    expect(getUnlockPath).not.toHaveBeenCalled()
    await settleClick(screen.getByRole('radio', { name: /Barter/ }))
    expect(screen.getByTestId('quest-graph').textContent).toBe('Graph rendered')
    expect(getUnlockPath).toHaveBeenCalledWith(itemB.id, 'persisted-barter-id', expect.any(AbortSignal))
  })

  it('shows a selected item with zero unlocks', async () => {
    const emptyItem = { ...itemA, questGatedUnlockCount: 0 }
    vi.mocked(searchItems).mockResolvedValue({ items: [emptyItem] })
    vi.mocked(getUnlockOptions).mockResolvedValue({ item: emptyItem, unlockOptions: [] })
    render(<App />)
    await enterSearch('case')
    await settleClick(screen.getByRole('button', { name: /Ammunition case/ }))
    expect((screen.getByText('This item has no quest-gated trader unlocks.')).textContent).toContain('This item has no quest-gated trader unlocks.')
    expect(getUnlockPath).not.toHaveBeenCalled()
  })

  it('shows Problem Details from the backend', async () => {
    const { ApiClientError } = await import('./api/client')
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    vi.mocked(getUnlockOptions).mockRejectedValue(new ApiClientError({ type: 'about:blank', title: 'Item not found', status: 404, code: 'item_not_found' }))
    render(<App />)
    await enterSearch('case')
    await settleClick(screen.getByRole('button', { name: /Ammunition case/ }))
    expect((screen.getByRole('alert')).textContent).toContain('This item is no longer available in the local data. (item_not_found)')
  })

  it('distinguishes backend unavailability and retries trader options', async () => {
    const { ApiClientError } = await import('./api/client')
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    vi.mocked(getUnlockOptions).mockRejectedValueOnce(new ApiClientError({ type: 'about:blank', title: 'network internals', status: 0, code: 'backend_unavailable' })).mockResolvedValueOnce({ item: itemA, unlockOptions: [] })
    render(<App />)
    await enterSearch('case')
    await settleClick(screen.getByRole('button', { name: /Ammunition case/ }))
    expect(screen.getByRole('alert').textContent).toContain('The backend is unavailable')
    expect(screen.getByRole('alert').textContent).not.toContain('network internals')
    await settleClick(screen.getByRole('button', { name: 'Retry trader options' }))
    expect(screen.getByText('This item has no quest-gated trader unlocks.')).toBeDefined()
  })

  it('clears the previous graph immediately when switching items', async () => {
    const option = makeOption('offer-a')
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA, itemB] })
    vi.mocked(getUnlockOptions).mockResolvedValueOnce({ item: itemA, unlockOptions: [option] }).mockResolvedValueOnce({ item: itemB, unlockOptions: [] })
    vi.mocked(getUnlockPath).mockResolvedValue(path(option))
    render(<App />)
    await enterSearch('item')
    await settleClick(screen.getByRole('button', { name: /Ammunition case/ }))
    expect(screen.getByTestId('quest-graph')).toBeDefined()
    fireEvent.click(screen.getByRole('button', { name: /MOE buttpad/ }))
    expect(screen.queryByTestId('quest-graph')).toBeNull()
    await act(async () => { for (let i = 0; i < 4; i++) await Promise.resolve() })
    expect(screen.getByText('This item has no quest-gated trader unlocks.')).toBeDefined()
  })

  it('clears the previous graph while a different unlock option loads', async () => {
    const first = makeOption('offer-first')
    const second = makeOption('offer-second', 'Barter')
    let finishSecond: ((value: UnlockPathResponse) => void) | undefined
    vi.mocked(searchItems).mockResolvedValue({ items: [itemB] })
    vi.mocked(getUnlockOptions).mockResolvedValue({ item: itemB, unlockOptions: [first, second] })
    vi.mocked(getUnlockPath).mockResolvedValueOnce(path(first)).mockReturnValueOnce(new Promise((resolve) => { finishSecond = resolve }))
    render(<App />)
    await enterSearch('MOE')
    await settleClick(screen.getByRole('button', { name: /MOE buttpad/ }))
    await settleClick(screen.getByRole('radio', { name: /Trader sale/ }))
    expect(screen.getByTestId('quest-graph').getAttribute('data-offer-id')).toBe('offer-first')
    fireEvent.click(screen.getByRole('radio', { name: /Barter/ }))
    expect(screen.queryByTestId('quest-graph')).toBeNull()
    expect(screen.getByText('Loading the selected quest path…')).toBeDefined()
    await act(async () => { finishSecond?.(path(second)) })
    expect(screen.getByTestId('quest-graph').getAttribute('data-offer-id')).toBe('offer-second')
  })

  it('explains an expired offer and reloads trader options', async () => {
    const { ApiClientError } = await import('./api/client')
    const option = makeOption('expired-offer')
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    vi.mocked(getUnlockOptions).mockResolvedValue({ item: itemA, unlockOptions: [option] })
    vi.mocked(getUnlockPath).mockRejectedValue(new ApiClientError({ type: 'about:blank', title: 'raw lookup detail', status: 404, code: 'unlock_option_not_found' }))
    render(<App />)
    await enterSearch('case')
    await settleClick(screen.getByRole('button', { name: /Ammunition case/ }))
    expect(screen.getByRole('alert').textContent).toContain('This unlock option is no longer available')
    expect(screen.getByRole('alert').textContent).not.toContain('raw lookup detail')
    await settleClick(screen.getByRole('button', { name: 'Reload trader options' }))
    expect(getUnlockOptions).toHaveBeenCalledTimes(2)
  })

  it('aborts an old graph request and ignores its late response after switching options', async () => {
    const first = makeOption('old-offer')
    const second = makeOption('new-offer', 'Barter')
    let finishOld: ((value: UnlockPathResponse) => void) | undefined
    vi.mocked(searchItems).mockResolvedValue({ items: [itemB] })
    vi.mocked(getUnlockOptions).mockResolvedValue({ item: itemB, unlockOptions: [first, second] })
    vi.mocked(getUnlockPath).mockReturnValueOnce(new Promise((resolve) => { finishOld = resolve })).mockResolvedValueOnce(path(second))
    render(<App />)
    await enterSearch('MOE')
    await settleClick(screen.getByRole('button', { name: /MOE buttpad/ }))
    fireEvent.click(screen.getByRole('radio', { name: /Trader sale/ }))
    await act(async () => { await Promise.resolve() })
    const oldSignal = vi.mocked(getUnlockPath).mock.calls[0]![2]!
    await settleClick(screen.getByRole('radio', { name: /Barter/ }))
    expect(oldSignal.aborted).toBe(true)
    expect(screen.getByTestId('quest-graph').getAttribute('data-offer-id')).toBe('new-offer')
    await act(async () => { finishOld?.(path(first)) })
    expect(screen.getByTestId('quest-graph').getAttribute('data-offer-id')).toBe('new-offer')
  })

  it('aborts the previous options request and ignores its late stale response after switching items', async () => {
    let finishOld: ((value: { item: ItemSearchEntry; unlockOptions: UnlockOption[] }) => void) | undefined
    const oldRequest = new Promise<{ item: ItemSearchEntry; unlockOptions: UnlockOption[] }>((resolve) => { finishOld = resolve })
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA, itemB] })
    vi.mocked(getUnlockOptions).mockReturnValueOnce(oldRequest).mockResolvedValueOnce({ item: itemB, unlockOptions: [] })
    render(<App />)
    await enterSearch('item')
    await settleClick(screen.getByRole('button', { name: /Ammunition case/ }))
    const oldSignal = vi.mocked(getUnlockOptions).mock.calls[0]![1]!
    await settleClick(screen.getByRole('button', { name: /MOE buttpad/ }))
    expect(getUnlockOptions).toHaveBeenCalledTimes(2)
    expect(oldSignal.aborted).toBe(true)
    await act(async () => { finishOld?.({ item: itemA, unlockOptions: [makeOption('stale')] }) })
    expect(screen.getByRole('heading', { name: itemB.name })).toBeDefined()
    expect(screen.queryByText('Trader sale · unlocked by Playing the Market')).toBeNull()
    expect(getUnlockPath).not.toHaveBeenCalled()
  })

  it('cancels a pending debounced search when the query changes', async () => {
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    render(<App />)
    fireEvent.change(screen.getByRole('searchbox', { name: 'Item name' }), { target: { value: 'old' } })
    await flushSearch()
    const oldSignal = vi.mocked(searchItems).mock.calls[0]![1]!
    fireEvent.change(screen.getByRole('searchbox', { name: 'Item name' }), { target: { value: 'new' } })
    expect(oldSignal.aborted).toBe(true)
  })
})
