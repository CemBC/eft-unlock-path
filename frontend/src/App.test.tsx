import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App'
import type { AcquisitionMethod, AcquisitionPathResponse, ItemBrowserResponse, ItemSearchEntry, SeasonalQuestlineResponse } from './api/types'
import { getAcquisitionMethods, getAcquisitionPath, getItemBrowser, getModeAvailability, getPublicFeatures, getSeasonalQuestline, resolveItem, searchItems } from './api/client'

vi.mock('./api/client', async (loadOriginal) => {
  const actual = await loadOriginal<typeof import('./api/client')>()
  return { ...actual, searchItems: vi.fn(), getItemBrowser: vi.fn(), getAcquisitionMethods: vi.fn(), getAcquisitionPath: vi.fn(), getModeAvailability: vi.fn(), getPublicFeatures: vi.fn(), getSeasonalQuestline: vi.fn(), resolveItem: vi.fn() }
})
vi.mock('./components/AcquisitionGraph', () => ({ AcquisitionGraph: ({ result }: { result: AcquisitionPathResponse }) => <div data-testid="acquisition-graph" data-method-id={result.acquisitionMethod.id}>Graph rendered</div> }))
vi.mock('./components/SeasonalQuestlineGraph', () => ({ SeasonalQuestlineGraph: ({ result }: { result: SeasonalQuestlineResponse }) => <div data-testid="seasonal-graph">{result.quests.length} seasonal quests</div> }))

afterEach(() => { cleanup(); vi.useRealTimers(); vi.restoreAllMocks(); vi.clearAllMocks() })
beforeEach(() => { window.history.replaceState(null, '', '/'); vi.useFakeTimers(); vi.mocked(getModeAvailability).mockResolvedValue(true); vi.mocked(getPublicFeatures).mockResolvedValue({ seasonalQuestline: false }) })

const itemA: ItemSearchEntry = { id: '101', tarkovId: 'item-a', name: '.300 Blackout AP', shortName: 'AP', iconUrl: null, acquisitionMethodCount: 2, questPathCount: 1, questGatedUnlockCount: 0 }
const itemB: ItemSearchEntry = { id: '202', tarkovId: 'item-b', name: 'Trader-only item', shortName: null, iconUrl: null, acquisitionMethodCount: 1, questPathCount: 0, questGatedUnlockCount: 0 }
const trader = { id: '4', tarkovId: 'trader-4', name: 'Mechanic' }
const currency = { id: '8', tarkovId: 'roubles', name: 'Roubles', shortName: '₽', iconUrl: null }
const selectedItem = { id: itemA.id, tarkovId: itemA.tarkovId, name: itemA.name, shortName: itemA.shortName, iconUrl: itemA.iconUrl }
const task = { id: '301', tarkovId: 'task-301', name: 'The Worst Job in the World', trader, minPlayerLevel: 15, wikiUrl: null }
const sale: AcquisitionMethod = { id: 'sale:1', type: 'TraderSale', itemId: itemA.id, itemName: itemA.name, producedItem: selectedItem, selectedItemRelation: 'Direct', hasQuestPath: false, taskUnlock: null, trader, minTraderLevel: 2, currencyItem: currency, price: 1000, outputQuantity: 1, buyLimit: 5, restockAmount: 12 }
const craft: AcquisitionMethod = { id: 'craft:1', type: 'Craft', itemId: itemA.id, itemName: itemA.name, producedItem: selectedItem, selectedItemRelation: 'Direct', hasQuestPath: true, taskUnlock: task, externalCraftId: 'craft-live', outputQuantity: 120, station: { id: '7', tarkovId: 'workbench', name: 'Workbench' }, stationLevel: 3, durationSeconds: 7200, inputs: [{ item: currency, quantity: 2 }] }
const graph = (method: AcquisitionMethod): AcquisitionPathResponse => ({
  item: { id: itemA.id, tarkovId: itemA.tarkovId, name: itemA.name, shortName: itemA.shortName, iconUrl: itemA.iconUrl }, acquisitionMethod: method,
  nodes: [{ nodeType: 'Item', id: `item:${itemA.id}`, dependencyDepth: method.hasQuestPath ? 2 : 1, item: { id: itemA.id, tarkovId: itemA.tarkovId, name: itemA.name, shortName: itemA.shortName, iconUrl: null } }], edges: [],
  metadata: { hasQuestPath: method.hasQuestPath, hasAdditionalGates: false, isPartial: false, skippedCycleEdgeCount: 0 },
})
const browserResponse: ItemBrowserResponse = {
  category: 'all', presentation: 'cards', page: 1, pageSize: 20, totalItems: 1, totalPages: 1,
  filters: { calibers: [], materials: [], armorClasses: [], itemTypes: [] },
  items: [{ ...itemA, category: 'ammo', description: 'Browser item', hasAcquisitionData: true, stats: { coverage: [], cures: [], stimEffects: [], effects: [] } }],
}
const seasonal: SeasonalQuestlineResponse = {
  questlineId: 'wiki-manual:fandom-page:45602', name: 'Kord Breach', source: 'WikiManual',
  quests: [{ id: 'tour', name: 'Tour', trader: null, objectives: ['Complete Tour'], requirements: [], rewards: [], sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Tour', position: null }],
  edges: [],
}
const flushSearch = async () => { await act(async () => { await vi.advanceTimersByTimeAsync(251) }) }
const search = async (term: string) => { fireEvent.change(screen.getByRole('searchbox', { name: 'Item name' }), { target: { value: term } }); await flushSearch() }
const settle = async (element: HTMLElement) => { await act(async () => { fireEvent.click(element); for (let i = 0; i < 16; i++) await Promise.resolve() }) }

describe('generalized acquisition flow', () => {
  it('renders unknown client routes as a noindex not-found page with a home link', async () => {
    window.history.replaceState(null, '', '/not-a-real-route')
    render(<App />)
    await act(async () => { await Promise.resolve() })

    expect(screen.getByRole('heading', { name: 'Page not found' })).toBeDefined()
    expect(screen.getByRole('link', { name: 'Return home' }).getAttribute('href')).toBe('/')
    expect(document.title).toBe('Page not found — EFT Unlock Path')
    expect(document.querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('noindex, nofollow')
    expect(getModeAvailability).not.toHaveBeenCalled()
  })

  it('opens the Item Browser and returns to the existing acquisition flow with the chosen item', async () => {
    vi.mocked(getItemBrowser).mockResolvedValue(browserResponse)
    vi.mocked(getAcquisitionMethods).mockResolvedValue({ item: selectedItem, summary: { acquisitionMethodCount: 0, questPathCount: 0 }, acquisitionMethods: [] })
    render(<App />)
    await settle(screen.getByRole('button', { name: 'Browse all items' }))
    expect(screen.getByRole('heading', { name: 'Items' })).toBeDefined()
    await settle(screen.getByRole('button', { name: 'Open node graph' }))
    expect(getAcquisitionMethods).toHaveBeenCalledWith(itemA.id, expect.any(AbortSignal), 'regular')
    expect(screen.queryByRole('heading', { name: 'Items' })).toBeNull()
    expect(screen.getByText('No supported acquisition path was found for this item.')).toBeDefined()
    fireEvent.click(screen.getByRole('link', { name: 'EFT Unlock Path' }))
    expect(screen.getByText('Select an item above to map its acquisition paths.')).toBeDefined()
    expect((screen.getByRole('searchbox', { name: 'Item name' }) as HTMLInputElement).value).toBe('')
  })

  it('uses native SPA history for Item Browser, card details, and the clickable brand', async () => {
    vi.mocked(getItemBrowser).mockResolvedValue(browserResponse)
    const pushState = vi.spyOn(window.history, 'pushState')
    render(<App />)

    await settle(screen.getByRole('button', { name: 'Browse all items' }))
    expect(window.location.pathname).toBe('/items')
    expect(pushState).toHaveBeenCalledWith(expect.objectContaining({ eftUnlockPath: { view: 'browser' } }), '', '/items')

    await settle(screen.getByRole('button', { name: /\.300 Blackout AP/ }))
    expect(screen.getByRole('region', { name: '.300 Blackout AP details' })).toBeDefined()
    expect(window.history.state).toEqual(expect.objectContaining({ eftUnlockPath: { view: 'browser', detailItemId: itemA.id } }))

    window.history.replaceState({ eftUnlockPath: { view: 'browser' } }, '', '/items')
    fireEvent(window, new PopStateEvent('popstate', { state: window.history.state }))
    expect(screen.queryByRole('region', { name: '.300 Blackout AP details' })).toBeNull()
    expect(screen.getByRole('heading', { name: 'Items' })).toBeDefined()

    window.history.replaceState(null, '', '/')
    fireEvent(window, new PopStateEvent('popstate', { state: null }))
    expect(screen.queryByRole('heading', { name: 'Items' })).toBeNull()

    await settle(screen.getByRole('button', { name: 'Browse all items' }))
    fireEvent.click(screen.getByRole('link', { name: 'EFT Unlock Path' }))
    expect(window.location.pathname).toBe('/')
    expect(screen.queryByRole('heading', { name: 'Items' })).toBeNull()
  })

  it('renders a direct /items entry without manufacturing a history entry', async () => {
    window.history.replaceState(null, '', '/items')
    vi.mocked(getItemBrowser).mockResolvedValue(browserResponse)
    const pushState = vi.spyOn(window.history, 'pushState')
    render(<App />)
    await act(async () => { for (let index = 0; index < 8; index++) await Promise.resolve() })
    expect(screen.getByRole('heading', { name: 'Items' })).toBeDefined()
    expect(pushState).not.toHaveBeenCalled()
  })

  it('hides the Seasonal Questline entry when the persisted public feature state is false', async () => {
    render(<App />)
    await act(async () => { await Promise.resolve() })
    expect(screen.queryByRole('button', { name: 'Open Kord Breach seasonal questline' })).toBeNull()
    expect(getSeasonalQuestline).not.toHaveBeenCalled()
  })

  it.each([['regular', 'PvP'], ['pvp-season', 'Seasonal PvP'], ['pve', 'PvE']] as const)(
    'shows and loads Seasonal Questline independently while %s is selected', async (_, modeLabel) => {
      vi.mocked(getPublicFeatures).mockResolvedValue({ seasonalQuestline: true })
      vi.mocked(getSeasonalQuestline).mockResolvedValue(seasonal)
      render(<App />)
      await act(async () => { for (let index = 0; index < 8; index++) await Promise.resolve() })
      const mode = screen.getByRole('button', { name: modeLabel })
      if (mode.getAttribute('aria-pressed') !== 'true') await settle(mode)
      expect(mode.getAttribute('aria-pressed')).toBe('true')
      const seasonalButton = screen.getByRole('button', { name: 'Open Kord Breach seasonal questline' })
      await settle(seasonalButton)
      expect(screen.getByTestId('seasonal-graph').textContent).toBe('1 seasonal quests')
      expect(screen.getByRole('button', { name: 'Open Kord Breach seasonal questline' })).toBeDefined()
      expect(seasonalButton.classList.contains('kord-breach-button')).toBe(true)
      expect(seasonalButton.getAttribute('style')).toContain('seasonal-questline.svg')
      expect(screen.queryByRole('button', { name: 'Item acquisition' })).toBeNull()
      expect(getSeasonalQuestline).toHaveBeenCalledTimes(1)
    })

  it('shows a safe DB-backed seasonal error without referring to Wiki availability', async () => {
    vi.mocked(getPublicFeatures).mockResolvedValue({ seasonalQuestline: true })
    vi.mocked(getSeasonalQuestline).mockRejectedValue(new Error('private transport detail'))
    render(<App />)
    await act(async () => { for (let index = 0; index < 8; index++) await Promise.resolve() })
    await settle(screen.getByRole('button', { name: 'Open Kord Breach seasonal questline' }))
    expect(screen.getByRole('alert').textContent).toContain('Seasonal questline is temporarily unavailable.')
    expect(screen.getByRole('alert').textContent).not.toContain('Wiki')
  })

  it('returns from Kord Breach to acquisition when an item is selected and preserves search access', async () => {
    vi.mocked(getPublicFeatures).mockResolvedValue({ seasonalQuestline: true })
    vi.mocked(getSeasonalQuestline).mockResolvedValue(seasonal)
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    vi.mocked(getAcquisitionMethods).mockResolvedValue({ item: itemA, summary: { acquisitionMethodCount: 0, questPathCount: 0 }, acquisitionMethods: [] })
    render(<App />)
    await act(async () => { for (let index = 0; index < 8; index++) await Promise.resolve() })
    await settle(screen.getByRole('button', { name: 'Open Kord Breach seasonal questline' }))
    expect(screen.getByTestId('seasonal-graph')).toBeDefined()
    await search('blackout')
    await settle(screen.getByRole('button', { name: /\.300 Blackout AP/ }))
    expect(screen.queryByTestId('seasonal-graph')).toBeNull()
    expect(screen.getByText('No supported acquisition path was found for this item.')).toBeDefined()
  })

  it('opens an accessible data-source popup and closes it with its button or Escape', () => {
    render(<App />)
    const helpButton = screen.getByRole('button', { name: 'About the data' })
    helpButton.focus()
    fireEvent.click(helpButton)
    const dialog = screen.getByRole('dialog', { name: 'About EFT Unlock Path data' })
    expect(dialog.textContent).toContain('structured game data provided through tarkov.dev')
    expect(dialog.textContent).toContain('does not invent missing values')
    const closeButton = screen.getByRole('button', { name: 'Close data information' })
    expect(document.activeElement).toBe(closeButton)
    fireEvent.click(closeButton)
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(document.activeElement).toBe(helpButton)

    fireEvent.click(helpButton)
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('opens a distinct context-sensitive values dialog and dismisses it accessibly', () => {
    render(<App />)
    const contextButton = screen.getByRole('button', { name: 'About context-sensitive values' })
    expect(contextButton.querySelector('svg')).not.toBeNull()
    contextButton.focus()
    fireEvent.click(contextButton)

    const dialog = screen.getByRole('dialog', { name: 'Context-sensitive values' })
    expect(dialog.textContent).toContain('Item purchase prices and craft durations')
    expect(dialog.textContent).toContain('seasonal modifiers')
    expect(dialog.textContent).toContain('trader loyalty level')
    expect(dialog.textContent).toContain('Hideout Management skill')
    expect(dialog.textContent).toContain('Crafting skill')
    const closeButton = screen.getByRole('button', { name: 'Close context-sensitive values' })
    expect(document.activeElement).toBe(closeButton)
    fireEvent.keyDown(document, { key: 'Tab' })
    expect(document.activeElement).toBe(closeButton)

    fireEvent.mouseDown(dialog.parentElement!)
    expect(screen.queryByRole('dialog', { name: 'Context-sensitive values' })).toBeNull()
    expect(document.activeElement).toBe(contextButton)

    fireEvent.click(contextButton)
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('dialog', { name: 'Context-sensitive values' })).toBeNull()
    expect(screen.getByRole('button', { name: 'About the data' })).toBeDefined()
  })

  it('opens the report issue dialog with a safe GitHub link and restores focus after closing', () => {
    render(<App />)
    const trigger = screen.getByRole('button', { name: 'Report an issue' })
    expect(trigger.querySelector('svg')).not.toBeNull()
    trigger.focus()
    fireEvent.click(trigger)

    const dialog = screen.getByRole('dialog', { name: 'Found a bug or issue?' })
    expect(dialog.textContent).toContain('If you encounter incorrect data, a broken acquisition path, a UI problem, or any other issue, please open a GitHub issue so it can be tracked and fixed.')
    const link = screen.getByRole('link', { name: 'Open GitHub Issue' })
    expect(link.getAttribute('href')).toBe('https://github.com/CemBC/eft-unlock-path/issues/new')
    expect(link.getAttribute('target')).toBe('_blank')
    expect(link.getAttribute('rel')?.split(' ')).toEqual(['noopener', 'noreferrer'])

    const iconClose = screen.getByRole('button', { name: 'Close report issue dialog' })
    const close = screen.getByRole('button', { name: 'Close' })
    expect(document.activeElement).toBe(iconClose)
    fireEvent.keyDown(document, { key: 'Tab', shiftKey: true })
    expect(document.activeElement).toBe(close)
    fireEvent.keyDown(document, { key: 'Tab' })
    expect(document.activeElement).toBe(iconClose)
    fireEvent.click(close)
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(document.activeElement).toBe(trigger)

    fireEvent.click(trigger)
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(document.activeElement).toBe(trigger)

    fireEvent.click(trigger)
    fireEvent.mouseDown(screen.getByRole('dialog').parentElement!)
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(document.activeElement).toBe(trigger)
  })

  it('renders all supported modes and defaults to regular PvP', async () => {
    render(<App />)
    await act(async () => { await Promise.resolve() })
    expect(screen.getByRole('button', { name: 'PvP' }).getAttribute('aria-pressed')).toBe('true')
    expect(screen.getByRole('button', { name: 'Seasonal PvP' }).getAttribute('aria-pressed')).toBe('false')
    expect((screen.getByRole('button', { name: 'PvE' }) as HTMLButtonElement).disabled).toBe(false)
  })

  it('disables a mode whose persisted dataset is not ready', async () => {
    vi.mocked(getModeAvailability).mockImplementation(async (mode) => mode !== 'pve')
    render(<App />)
    await act(async () => { await Promise.resolve() })
    const unavailable = screen.getByRole('button', { name: 'PvE unavailable' }) as HTMLButtonElement
    expect(unavailable.disabled).toBe(true)
    expect(unavailable.title).toBe('PvE data is unavailable')
  })

  it('resolves the selected Tarkov item in the new mode and clears stale acquisition data', async () => {
    const pveItem = { ...itemA, id: '909', acquisitionMethodCount: 1, questPathCount: 0 }
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    vi.mocked(getAcquisitionMethods).mockResolvedValue({ item: itemA, summary: { acquisitionMethodCount: 0, questPathCount: 0 }, acquisitionMethods: [] })
    vi.mocked(resolveItem).mockResolvedValue(pveItem)
    render(<App />)
    await search('blackout'); await settle(screen.getByRole('button', { name: /\.300 Blackout AP/ }))
    await settle(screen.getByRole('button', { name: 'PvE' }))
    expect(resolveItem).toHaveBeenCalledWith(itemA.tarkovId, 'pve', expect.any(AbortSignal))
    expect(screen.getByRole('button', { name: 'PvE' }).getAttribute('aria-pressed')).toBe('true')
    expect(getAcquisitionMethods).toHaveBeenLastCalledWith(pveItem.id, expect.any(AbortSignal), 'pve')
  })

  it('shows generalized search counts and supports keyboard selection', async () => {
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA, itemB] })
    vi.mocked(getAcquisitionMethods).mockResolvedValue({ item: itemA, summary: { acquisitionMethodCount: 0, questPathCount: 0 }, acquisitionMethods: [] })
    render(<App />)
    await search('item')
    const first = screen.getByRole('button', { name: /\.300 Blackout AP.*2 methods.*1 quest path/ })
    expect(first.textContent).not.toContain('unlock')
    fireEvent.keyDown(screen.getByRole('searchbox', { name: 'Item name' }), { key: 'ArrowDown' })
    expect(document.activeElement).toBe(first)
    await act(async () => { fireEvent.keyDown(first, { key: 'Enter' }); await Promise.resolve() })
    expect(getAcquisitionMethods).toHaveBeenCalledWith(itemA.id, expect.any(AbortSignal), 'regular')
    await flushSearch()
    expect(searchItems).toHaveBeenCalledTimes(1)
  })

  it('selects the first backend method and loads its exact method ID', async () => {
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    vi.mocked(getAcquisitionMethods).mockResolvedValue({ item: itemA, summary: { acquisitionMethodCount: 2, questPathCount: 1 }, acquisitionMethods: [sale, craft] })
    vi.mocked(getAcquisitionPath).mockResolvedValue(graph(sale))
    render(<App />)
    await search('blackout'); await settle(screen.getByRole('button', { name: /\.300 Blackout AP/ }))
    expect(getAcquisitionPath).toHaveBeenCalledWith(itemA.id, sale.id, expect.any(AbortSignal), 'regular')
    expect(screen.getByTestId('acquisition-graph').getAttribute('data-method-id')).toBe(sale.id)
    expect(screen.getAllByText(/1000 ₽/).length).toBeGreaterThan(0)
  })

  it('switches acquisition methods, renders craft inputs, and clears the previous graph while loading', async () => {
    let finishCraft: ((response: AcquisitionPathResponse) => void) | undefined
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    vi.mocked(getAcquisitionMethods).mockResolvedValue({ item: itemA, summary: { acquisitionMethodCount: 2, questPathCount: 1 }, acquisitionMethods: [sale, craft] })
    vi.mocked(getAcquisitionPath).mockResolvedValueOnce(graph(sale)).mockReturnValueOnce(new Promise((resolve) => { finishCraft = resolve }))
    render(<App />)
    await search('blackout'); await settle(screen.getByRole('button', { name: /\.300 Blackout AP/ }))
    fireEvent.click(screen.getByRole('radio', { name: /Craft.*Workbench/ }))
    expect(screen.queryByTestId('acquisition-graph')).toBeNull()
    expect(screen.getByText('Loading acquisition path…')).toBeDefined()
    expect(screen.getByText((_, element) => element?.tagName === 'LI' && element.textContent === '2 × Roubles')).toBeDefined()
    await act(async () => { finishCraft?.(graph(craft)) })
    expect(screen.getByTestId('acquisition-graph').getAttribute('data-method-id')).toBe(craft.id)
  })

  it('shows an item-centered empty acquisition state', async () => {
    vi.mocked(searchItems).mockResolvedValue({ items: [itemB] })
    vi.mocked(getAcquisitionMethods).mockResolvedValue({ item: itemB, summary: { acquisitionMethodCount: 0, questPathCount: 0 }, acquisitionMethods: [] })
    render(<App />)
    await search('trader'); await settle(screen.getByRole('button', { name: /Trader-only item/ }))
    expect(screen.getByText('No supported acquisition path was found for this item.')).toBeDefined()
    expect(getAcquisitionPath).not.toHaveBeenCalled()
  })

  it('reports safe method and graph errors with retry actions', async () => {
    const { ApiClientError } = await import('./api/client')
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    vi.mocked(getAcquisitionMethods).mockRejectedValueOnce(new ApiClientError({ type: 'about:blank', title: 'private detail', status: 0, code: 'backend_unavailable' })).mockResolvedValueOnce({ item: itemA, summary: { acquisitionMethodCount: 1, questPathCount: 0 }, acquisitionMethods: [sale] })
    vi.mocked(getAcquisitionPath).mockRejectedValue(new ApiClientError({ type: 'about:blank', title: 'internal lookup', status: 404, code: 'acquisition_method_not_found' }))
    render(<App />)
    await search('blackout'); await settle(screen.getByRole('button', { name: /\.300 Blackout AP/ }))
    expect(screen.getByRole('alert').textContent).toContain('The backend is unavailable')
    expect(screen.getByRole('alert').textContent).not.toContain('private detail')
    await settle(screen.getByRole('button', { name: 'Retry acquisition methods' }))
    expect(screen.getByRole('alert').textContent).toContain('no longer available')
    expect(screen.getByRole('alert').textContent).not.toContain('internal lookup')
  })

  it('aborts stale item and method requests so late responses cannot replace current state', async () => {
    let finishOldMethods: ((value: Awaited<ReturnType<typeof getAcquisitionMethods>>) => void) | undefined
    const oldMethods = new Promise<Awaited<ReturnType<typeof getAcquisitionMethods>>>((resolve) => { finishOldMethods = resolve })
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA, itemB] })
    vi.mocked(getAcquisitionMethods).mockReturnValueOnce(oldMethods).mockResolvedValueOnce({ item: itemB, summary: { acquisitionMethodCount: 0, questPathCount: 0 }, acquisitionMethods: [] })
    render(<App />)
    await search('item'); await settle(screen.getByRole('button', { name: /\.300 Blackout AP/ }))
    const oldSignal = vi.mocked(getAcquisitionMethods).mock.calls[0]![1]!
    fireEvent.focus(screen.getByRole('searchbox', { name: 'Item name' }))
    await settle(screen.getByRole('button', { name: /Trader-only item/ }))
    expect(oldSignal.aborted).toBe(true)
    await act(async () => { finishOldMethods?.({ item: itemA, summary: { acquisitionMethodCount: 2, questPathCount: 1 }, acquisitionMethods: [sale, craft] }) })
    expect(screen.getByText('No supported acquisition path was found for this item.')).toBeDefined()
    expect(screen.queryByRole('radio')).toBeNull()
  })

  it('aborts a stale acquisition-path request when the selected method changes', async () => {
    let finishSale: ((value: AcquisitionPathResponse) => void) | undefined
    vi.mocked(searchItems).mockResolvedValue({ items: [itemA] })
    vi.mocked(getAcquisitionMethods).mockResolvedValue({ item: itemA, summary: { acquisitionMethodCount: 2, questPathCount: 1 }, acquisitionMethods: [sale, craft] })
    vi.mocked(getAcquisitionPath).mockReturnValueOnce(new Promise((resolve) => { finishSale = resolve })).mockResolvedValueOnce(graph(craft))
    render(<App />)
    await search('blackout'); await settle(screen.getByRole('button', { name: /\.300 Blackout AP/ }))
    const saleSignal = vi.mocked(getAcquisitionPath).mock.calls[0]![2]!
    await settle(screen.getByRole('radio', { name: /Craft.*Workbench/ }))
    expect(saleSignal.aborted).toBe(true)
    expect(screen.getByTestId('acquisition-graph').getAttribute('data-method-id')).toBe(craft.id)
    await act(async () => { finishSale?.(graph(sale)) })
    expect(screen.getByTestId('acquisition-graph').getAttribute('data-method-id')).toBe(craft.id)
  })
})
