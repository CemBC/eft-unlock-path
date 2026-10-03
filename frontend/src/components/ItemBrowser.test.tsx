import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { getItemBrowser } from '../api/client'
import type { ItemBrowserEntry, ItemBrowserResponse } from '../api/types'
import { ItemBrowser } from './ItemBrowser'

vi.mock('../api/client', async (loadOriginal) => {
  const actual = await loadOriginal<typeof import('../api/client')>()
  return { ...actual, getItemBrowser: vi.fn() }
})

const ammo: ItemBrowserEntry = {
  id: '1', tarkovId: 'ammo-ap', name: 'AP round', shortName: 'AP', iconUrl: null, category: 'ammo', description: 'A test round.',
  hasAcquisitionData: true, acquisitionMethodCount: 2, questPathCount: 1,
  stats: { caliber: 'CaliberA', damage: 50, penetrationPower: 40, armorDamage: 60, initialSpeed: 800, fragmentationChance: .2, coverage: [], cures: [], stimEffects: [] },
}
const rifle: ItemBrowserEntry = {
  id: '2', tarkovId: 'rifle-a', name: 'Rifle Alpha', shortName: 'Alpha', iconUrl: null, category: 'weapons', description: 'A rifle.',
  hasAcquisitionData: true, acquisitionMethodCount: 1, questPathCount: 0,
  stats: { caliber: 'CaliberB', ergonomics: 45, recoilVertical: 70, weight: 3.1, coverage: [], cures: [], stimEffects: [] },
}
const noData: ItemBrowserEntry = {
  id: '3', tarkovId: 'rifle-b', name: 'Rifle Beta', shortName: null, iconUrl: null, category: 'weapons', description: null,
  hasAcquisitionData: false, acquisitionMethodCount: 0, questPathCount: 0,
  stats: { caliber: 'CaliberB', coverage: [], cures: [], stimEffects: [] },
}
const response = (category: ItemBrowserResponse['category'], items: ItemBrowserEntry[], presentation: ItemBrowserResponse['presentation'], page = 1, totalPages = 1): ItemBrowserResponse => ({
  category, presentation, items, page, pageSize: presentation === 'cards' ? 20 : items.length, totalItems: presentation === 'cards' ? 22 : items.length,
  totalPages, filters: { calibers: ['CaliberA', 'CaliberB'], materials: [], armorClasses: [] },
})

beforeEach(() => vi.useFakeTimers())
afterEach(() => { cleanup(); vi.clearAllMocks(); vi.useRealTimers() })
const settle = async () => { await act(async () => { for (let index = 0; index < 8; index++) await Promise.resolve() }) }

describe('Item Browser', () => {
  it('renders the ammo comparison table, filters, sorts, expands, and has no pagination', async () => {
    const open = vi.fn()
    vi.mocked(getItemBrowser).mockResolvedValue(response('ammo', [ammo], 'comparison'))
    render(<ItemBrowser gameMode="regular" onClose={vi.fn()} onOpenAcquisition={open} />)
    await settle()
    fireEvent.click(screen.getByRole('button', { name: 'Ammo' })); await settle()
    expect(screen.getByRole('columnheader', { name: /Penetration/ })).toBeDefined()
    expect(screen.queryByRole('navigation', { name: 'Item Browser pages' })).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Damage' })); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ category: 'ammo', sort: 'damage', direction: 'desc' }), expect.any(AbortSignal))
    fireEvent.change(screen.getByRole('combobox', { name: 'Caliber' }), { target: { value: 'CaliberA' } }); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ caliber: 'CaliberA' }), expect.any(AbortSignal))
    fireEvent.click(screen.getByText('AP round').closest('tr')!); await settle()
    expect(screen.getByRole('region', { name: 'AP round details' }).textContent).toContain('A test round.')
    fireEvent.click(screen.getAllByRole('button', { name: 'Open node graph' })[0]!)
    expect(open).toHaveBeenCalledWith(expect.objectContaining({ id: '1', tarkovId: 'ammo-ap' }))
  })

  it('renders paginated cards, keeps search local, expands details, and disables acquisition for missing data', async () => {
    vi.mocked(getItemBrowser).mockImplementation(async (request) => request.category === 'weapons'
      ? response('weapons', [rifle, noData], 'cards', request.page ?? 1, 2)
      : response('all', [rifle, noData], 'cards', request.page ?? 1, 2))
    render(<ItemBrowser gameMode="pve" onClose={vi.fn()} onOpenAcquisition={vi.fn()} />)
    await settle()
    expect(screen.getByText('No acquisition data')).toBeDefined()
    fireEvent.click(screen.getByRole('button', { name: /Rifle Alpha/ })); await settle()
    expect(screen.getByRole('region', { name: 'Rifle Alpha details' }).textContent).toContain('A rifle.')
    fireEvent.change(screen.getByRole('searchbox', { name: 'Search this category' }), { target: { value: 'Rifle' } })
    await act(async () => { await vi.advanceTimersByTimeAsync(251) }); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ gameMode: 'pve', category: 'all', search: 'Rifle', page: 1 }), expect.any(AbortSignal))
    fireEvent.click(screen.getByRole('button', { name: 'Next' })); await settle()
    expect(getItemBrowser).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2 }), expect.any(AbortSignal))
  })
})
