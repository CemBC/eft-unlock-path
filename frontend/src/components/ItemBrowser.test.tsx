import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { getItemBrowser } from '../api/client'
import type { ItemBrowserEntry, ItemBrowserResponse } from '../api/types'
import { formatCaliberLabel } from './caliberLabel'
import { ItemBrowser } from './ItemBrowser'

vi.mock('../api/client', async (loadOriginal) => {
  const actual = await loadOriginal<typeof import('../api/client')>()
  return { ...actual, getItemBrowser: vi.fn() }
})

const ammo: ItemBrowserEntry = {
  id: '1', tarkovId: 'ammo-ap', name: 'AP round', shortName: 'AP', iconUrl: null, category: 'ammo', description: 'A test round.',
  hasAcquisitionData: true, acquisitionMethodCount: 2, questPathCount: 1,
  stats: { caliber: 'Caliber762x39', damage: 50, penetrationPower: 40, armorDamage: 60, initialSpeed: 800, fragmentationChance: .2, coverage: [], cures: [], stimEffects: [], effects: [] },
}
const ammoB: ItemBrowserEntry = {
  ...ammo, id: '8', tarkovId: 'ammo-b', name: 'B round', shortName: 'B',
  stats: { ...ammo.stats, caliber: 'Caliber545x39' },
}
const rifle: ItemBrowserEntry = {
  id: '2', tarkovId: 'rifle-a', name: 'Rifle Alpha', shortName: 'Alpha', iconUrl: null, category: 'weapons', description: 'A rifle.',
  hasAcquisitionData: true, acquisitionMethodCount: 1, questPathCount: 0,
  stats: { caliber: 'CaliberB', ergonomics: 45, recoilVertical: 70, weight: 3.1, coverage: [], cures: [], stimEffects: [], effects: [] },
}
const noData: ItemBrowserEntry = {
  id: '3', tarkovId: 'rifle-b', name: 'Rifle Beta', shortName: null, iconUrl: null, category: 'weapons', description: null,
  hasAcquisitionData: false, acquisitionMethodCount: 0, questPathCount: 0,
  stats: { caliber: 'CaliberB', coverage: [], cures: [], stimEffects: [], effects: [] },
}
const armor: ItemBrowserEntry = {
  id: '4', tarkovId: 'armor-a', name: 'Armor Alpha', shortName: 'Armor', iconUrl: null, category: 'wearable-armor', description: null,
  hasAcquisitionData: false, acquisitionMethodCount: 0, questPathCount: 0,
  stats: { itemType: 'Body Armor', armorClass: 5, durability: 60, material: 'Aramid', weight: 8, speedPenalty: -.08, ergoPenalty: -.04, coverage: [], cures: [], stimEffects: [], effects: [] },
}
const backpack: ItemBrowserEntry = {
  id: '5', tarkovId: 'pack-a', name: 'Pack Alpha', shortName: 'Pack', iconUrl: null, category: 'backpacks', description: 'A test backpack.',
  hasAcquisitionData: true, acquisitionMethodCount: 1, questPathCount: 0,
  stats: { capacity: 35, width: 4, height: 5, externalSize: 20, weight: 2.1, speedPenalty: -.03, ergoPenalty: -.02, gridDimensions: '5×5 + 2×5', coverage: [], cures: [], stimEffects: [], effects: [] },
}
const food: ItemBrowserEntry = {
  id: '6', tarkovId: 'food-a', name: 'Food Alpha', shortName: 'Food', iconUrl: null, category: 'food-drink', description: 'A test ration.',
  hasAcquisitionData: false, acquisitionMethodCount: 0, questPathCount: 0,
  stats: { energy: 45, hydration: -5, units: 2, coverage: [], cures: [], stimEffects: [], effects: [] },
}
const medical: ItemBrowserEntry = {
  id: '7', tarkovId: 'stim-a', name: 'Stim Alpha', shortName: 'Stim', iconUrl: null, category: 'medical', description: 'A test stim.',
  hasAcquisitionData: true, acquisitionMethodCount: 1, questPathCount: 0,
  stats: { itemType: 'Stim', uses: 1, useTime: 2, energyImpact: -10, coverage: [], cures: ['Pain'], stimEffects: [], effects: [
    { name: 'Strength', value: 10, percent: false, durationSeconds: 300, delaySeconds: 1, chance: 1, classification: 'positive' },
    { name: 'HydrationRate', value: -0.25, percent: false, durationSeconds: 120, delaySeconds: 120, chance: .5, classification: 'negative' },
    { name: 'HandsTremor', value: 0, percent: false, durationSeconds: 30, delaySeconds: 270, chance: 1, classification: 'other' },
  ] },
}
const response = (category: ItemBrowserResponse['category'], items: ItemBrowserEntry[], presentation: ItemBrowserResponse['presentation'], page = 1, totalPages = 1): ItemBrowserResponse => ({
  category, presentation, items, page, pageSize: presentation === 'cards' ? 20 : items.length, totalItems: presentation === 'cards' ? 22 : items.length,
  totalPages, filters: { calibers: ['Caliber762x39', 'Caliber545x39'], materials: ['Aramid'], armorClasses: [5], itemTypes: ['Body Armor'] },
})

beforeEach(() => vi.useFakeTimers())
afterEach(() => { cleanup(); vi.clearAllMocks(); vi.useRealTimers() })
const settle = async () => { await act(async () => { for (let index = 0; index < 8; index++) await Promise.resolve() }) }

describe('Item Browser', () => {
  it('formats persisted caliber values as readable labels', () => {
    expect(formatCaliberLabel('Caliber762x39')).toBe('7.62x39')
    expect(formatCaliberLabel('Caliber545x39')).toBe('5.45x39')
    expect(formatCaliberLabel('Caliber556x45NATO')).toBe('5.56x45 NATO')
    expect(formatCaliberLabel('Caliber1143x23ACP')).toBe('11.43x23 ACP')
    expect(formatCaliberLabel('Caliber366TKM')).toBe('.366 TKM')
  })

  it('filters Ammo by multiple calibers alongside search and numeric filters without changing the API contract', async () => {
    const open = vi.fn()
    vi.mocked(getItemBrowser).mockResolvedValue(response('ammo', [ammo, ammoB], 'comparison'))
    const { container } = render(<ItemBrowser gameMode="regular" onClose={vi.fn()} onOpenAcquisition={open} />)
    await settle()
    fireEvent.click(screen.getByRole('button', { name: 'Ammo' })); await settle()
    expect(screen.getByRole('columnheader', { name: /Penetration/ })).toBeDefined()
    expect(screen.queryByRole('columnheader', { name: 'Caliber' })).toBeNull()
    expect(screen.getByRole('group', { name: 'Caliber' })).toBeDefined()
    expect(container.querySelector('.browser-caliber-filter details')).not.toBeNull()
    expect(container.querySelector('#ammo-caliber-value')?.textContent).toBe('All')
    expect((screen.getByRole('checkbox', { name: 'All' }) as HTMLInputElement).checked).toBe(true)
    expect(screen.getByText('7.62x39')).toBeDefined()
    expect(screen.getByText('5.45x39')).toBeDefined()
    expect(screen.queryByText('Caliber762x39')).toBeNull()
    expect(screen.getByText('AP round')).toBeDefined()
    expect(screen.getByText('B round')).toBeDefined()
    fireEvent.click(screen.getByRole('checkbox', { name: '7.62x39' }))
    expect(container.querySelector('#ammo-caliber-value')?.textContent).toBe('7.62x39')
    expect(screen.getByText('AP round')).toBeDefined()
    expect(screen.queryByText('B round')).toBeNull()
    fireEvent.click(screen.getByRole('checkbox', { name: '5.45x39' }))
    expect(container.querySelector('#ammo-caliber-value')?.textContent).toBe('2 calibers')
    expect(screen.getByText('AP round')).toBeDefined()
    expect(screen.getByText('B round')).toBeDefined()
    fireEvent.click(screen.getByRole('checkbox', { name: '7.62x39' }))
    expect(screen.queryByText('AP round')).toBeNull()
    expect(screen.getByText('B round')).toBeDefined()
    fireEvent.click(screen.getByRole('checkbox', { name: 'All' }))
    expect(container.querySelector('#ammo-caliber-value')?.textContent).toBe('All')
    expect(screen.getByText('AP round')).toBeDefined()
    expect(screen.getByText('B round')).toBeDefined()
    expect((screen.getByRole('checkbox', { name: 'All' }) as HTMLInputElement).checked).toBe(true)
    fireEvent.click(screen.getByRole('checkbox', { name: '7.62x39' }))
    fireEvent.change(screen.getByRole('searchbox', { name: 'Search this category' }), { target: { value: 'AP' } })
    await act(async () => { await vi.advanceTimersByTimeAsync(251) }); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ category: 'ammo', search: 'AP' }), expect.any(AbortSignal))
    expect(vi.mocked(getItemBrowser).mock.calls.at(-1)?.[0].caliber).toBeUndefined()
    expect(screen.getByText('AP round')).toBeDefined()
    expect(screen.queryByText('B round')).toBeNull()
    expect(screen.queryByRole('spinbutton', { name: 'Velocity minimum' })).toBeNull()
    expect(screen.getByRole('columnheader', { name: /Velocity/ })).toBeDefined()
    expect(screen.queryByRole('navigation', { name: 'Item Browser pages' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Velocity' })); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ category: 'ammo', sort: 'velocity', direction: 'desc' }), expect.any(AbortSignal))
    fireEvent.change(screen.getByRole('spinbutton', { name: 'Damage minimum' }), { target: { value: '40' } }); await settle()
    fireEvent.change(screen.getByRole('spinbutton', { name: 'Penetration maximum' }), { target: { value: '50' } }); await settle()
    fireEvent.change(screen.getByRole('spinbutton', { name: 'Armor Damage minimum' }), { target: { value: '20' } }); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ minDamage: 40, maxPenetration: 50, minArmorDamage: 20 }), expect.any(AbortSignal))
    fireEvent.click(screen.getByText('AP round').closest('tr')!); await settle()
    expect(screen.getByRole('region', { name: 'AP round details' }).textContent).toContain('A test round.')
    fireEvent.click(screen.getAllByRole('button', { name: 'Open node graph' })[0]!)
    expect(open).toHaveBeenCalledWith(expect.objectContaining({ id: '1', tarkovId: 'ammo-ap' }))
  })

  it('removes material and weight filters while retaining compact armor filters', async () => {
    vi.mocked(getItemBrowser).mockImplementation(async (request) => response(request.category, [armor], 'comparison'))
    render(<ItemBrowser gameMode="regular" onClose={vi.fn()} onOpenAcquisition={vi.fn()} />)
    await settle()
    for (const [category, remaining] of [['Armor Plates', 'Armor Class minimum'], ['Wearable Armor', 'Type'], ['Helmets', 'Armor Class minimum']] as const) {
      fireEvent.click(screen.getByRole('button', { name: category })); await settle()
      expect(screen.queryByRole('combobox', { name: 'Material' })).toBeNull()
      expect(screen.queryByRole('spinbutton', { name: 'Weight minimum' })).toBeNull()
      expect(screen.getByLabelText(remaining)).toBeDefined()
      expect(screen.getByRole('columnheader', { name: /Material/ })).toBeDefined()
      expect(screen.getByRole('columnheader', { name: /Weight/ })).toBeDefined()
    }
    expect(screen.queryByLabelText('Blocks Headset')).toBeNull()
    expect(vi.mocked(getItemBrowser).mock.calls.at(-1)?.[0].blocksHeadset).toBeUndefined()
    fireEvent.click(screen.getByRole('button', { name: 'Weight' })); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ category: 'helmets', sort: 'weight' }), expect.any(AbortSignal))
  })

  it('uses a no-pagination backpack comparison table with source-defined sizing and sorting', async () => {
    const open = vi.fn()
    vi.mocked(getItemBrowser).mockImplementation(async (request) => response(request.category, [backpack], 'comparison'))
    render(<ItemBrowser gameMode="regular" onClose={vi.fn()} onOpenAcquisition={open} />)
    await settle(); fireEvent.click(screen.getByRole('button', { name: 'Backpacks' })); await settle()
    expect(screen.getByRole('columnheader', { name: /Capacity/ })).toBeDefined()
    expect(screen.getByText('4×5 (20 cells)')).toBeDefined()
    expect(screen.getByRole('table').parentElement?.classList.contains('browser-table-scroll')).toBe(true)
    expect(screen.queryByRole('navigation', { name: 'Item Browser pages' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Capacity' })); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ category: 'backpacks', sort: 'capacity', direction: 'desc' }), expect.any(AbortSignal))
    fireEvent.click(screen.getByText('Pack Alpha').closest('tr')!); await settle()
    expect(screen.getByRole('region', { name: 'Pack Alpha details' }).textContent).toContain('5×5 + 2×5')
    fireEvent.click(screen.getAllByRole('button', { name: 'Open node graph' })[0]!)
    expect(open).toHaveBeenCalledWith(expect.objectContaining({ tarkovId: 'pack-a' }))
  })

  it('keeps food paginated, sends nutrition sorts to the API, and preserves signed values', async () => {
    vi.mocked(getItemBrowser).mockImplementation(async (request) => response(request.category, [food], 'cards', 1, 2))
    render(<ItemBrowser gameMode="regular" onClose={vi.fn()} onOpenAcquisition={vi.fn()} />)
    await settle(); fireEvent.click(screen.getByRole('button', { name: 'Food & Drink' })); await settle()
    fireEvent.change(screen.getByRole('combobox', { name: 'Sort by' }), { target: { value: 'energy:desc' } }); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ sort: 'energy', direction: 'desc', page: 1 }), expect.any(AbortSignal))
    fireEvent.change(screen.getByRole('combobox', { name: 'Sort by' }), { target: { value: 'hydration:asc' } }); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ sort: 'hydration', direction: 'asc', page: 1 }), expect.any(AbortSignal))
    expect(screen.getByText('+45 Energy')).toBeDefined()
    expect(screen.getByText('-5 Hydration')).toBeDefined()
    fireEvent.click(screen.getByRole('button', { name: /Food Alpha/ })); await settle()
    expect(screen.getByRole('region', { name: 'Food Alpha details' }).textContent).toContain('+45')
  })

  it('keeps medical paginated and renders subtype-specific structured effects safely', async () => {
    vi.mocked(getItemBrowser).mockImplementation(async (request) => response(request.category, [medical], 'cards', 1, 2))
    render(<ItemBrowser gameMode="regular" onClose={vi.fn()} onOpenAcquisition={vi.fn()} />)
    await settle(); fireEvent.click(screen.getByRole('button', { name: 'Medical' })); await settle()
    fireEvent.change(screen.getByRole('combobox', { name: 'Sort by' }), { target: { value: 'uses:desc' } }); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ sort: 'uses', direction: 'desc', page: 1 }), expect.any(AbortSignal))
    fireEvent.click(screen.getByRole('button', { name: /Stim Alpha/ })); await settle()
    const detail = screen.getByRole('region', { name: 'Stim Alpha details' })
    expect(detail.textContent).toContain('Stim')
    expect(detail.textContent).toContain('Positive effects')
    expect(detail.textContent).toContain('Strength')
    expect(detail.textContent).toContain('Negative effects')
    expect(detail.textContent).toContain('HydrationRate')
    expect(detail.textContent).toContain('Chance: 50%')
    expect(detail.textContent).toContain('Other effects')
    expect(detail.textContent).toContain('HandsTremor')
    expect(detail.textContent).not.toContain('{"name"')
  })

  it('renders paginated cards, keeps search local, expands details, and disables acquisition for missing data', async () => {
    vi.mocked(getItemBrowser).mockImplementation(async (request) => request.category === 'weapons'
      ? response('weapons', [rifle, noData], 'cards', request.page ?? 1, 2)
      : response('all', [rifle, noData], 'cards', request.page ?? 1, 2))
    const { container } = render(<ItemBrowser gameMode="pve" onClose={vi.fn()} onOpenAcquisition={vi.fn()} />)
    await settle()
    expect(screen.getByText('No acquisition data')).toBeDefined()
    fireEvent.click(screen.getByRole('button', { name: /Rifle Alpha/ })); await settle()
    const detail = screen.getByRole('region', { name: 'Rifle Alpha details' })
    expect(detail.textContent).toContain('A rifle.')
    const controls = container.querySelector('.browser-controls')!
    const grid = container.querySelector('.browser-card-grid')!
    expect(controls.compareDocumentPosition(detail) & Node.DOCUMENT_POSITION_FOLLOWING).not.toBe(0)
    expect(detail.compareDocumentPosition(grid) & Node.DOCUMENT_POSITION_FOLLOWING).not.toBe(0)
    const detailAction = detail.querySelector('.browser-detail-action')!
    expect(detailAction.querySelector('.browser-acquisition-button')).not.toBeNull()
    expect(detailAction.getAttribute('style')).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: /Rifle Beta/ })); await settle()
    expect(screen.getByRole('region', { name: 'Rifle Beta details' }).querySelector('.browser-acquisition-button')).toBeNull()
    fireEvent.change(screen.getByRole('searchbox', { name: 'Search this category' }), { target: { value: 'Rifle' } })
    await act(async () => { await vi.advanceTimersByTimeAsync(251) }); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ gameMode: 'pve', category: 'all', search: 'Rifle', page: 1 }), expect.any(AbortSignal))
    fireEvent.click(screen.getByRole('button', { name: 'Next' })); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2 }), expect.any(AbortSignal))
  })
})
