import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { searchItems } from '../api/client'
import type { ItemSearchEntry } from '../api/types'
import { ItemSearch } from './ItemSearch'

vi.mock('../api/client', async (loadOriginal) => {
  const actual = await loadOriginal<typeof import('../api/client')>()
  return { ...actual, searchItems: vi.fn() }
})

const alpha: ItemSearchEntry = { id: '1', tarkovId: 'alpha', name: 'Alpha item', shortName: 'Alpha', iconUrl: null, category: 'ammo', acquisitionMethodCount: 2, questPathCount: 1, questGatedUnlockCount: 1 }
const beta: ItemSearchEntry = { id: '2', tarkovId: 'beta', name: 'Beta item', shortName: 'Beta', iconUrl: null, category: 'barter', acquisitionMethodCount: 1, questPathCount: 0, questGatedUnlockCount: 0 }

beforeEach(() => vi.useFakeTimers())
afterEach(() => { cleanup(); vi.clearAllMocks(); vi.useRealTimers() })
const flush = async () => { await act(async () => { await vi.advanceTimersByTimeAsync(251) }) }

describe('ItemSearch browse and categories', () => {
  it('browses an alphabetic bounded response without requiring text', async () => {
    vi.mocked(searchItems).mockResolvedValue({ items: [alpha, beta], categories: ['ammo', 'barter', 'specialSlot'] })
    render(<ItemSearch onSelect={vi.fn()} />)
    await flush()
    expect(searchItems).toHaveBeenCalledWith('', expect.any(AbortSignal), null, 'regular')
    fireEvent.focus(screen.getByRole('searchbox', { name: 'Item name' }))
    expect(screen.getByRole('button', { name: 'Special Slot' })).toBeDefined()
    const results = screen.getAllByRole('button', { name: /item.*method/i })
    expect(results.map((result) => result.textContent)).toEqual([
      expect.stringContaining('Alpha item'),
      expect.stringContaining('Beta item'),
    ])
    fireEvent.keyDown(screen.getByRole('searchbox', { name: 'Item name' }), { key: 'ArrowDown' })
    fireEvent.keyDown(results[0]!, { key: 'Escape' })
    expect(screen.queryByRole('list', { name: 'Matching items' })).toBeNull()
    expect(document.activeElement).toBe(screen.getByRole('searchbox', { name: 'Item name' }))
  })

  it('clears an old query when the category changes and restores the category preview', async () => {
    vi.mocked(searchItems).mockResolvedValue({ items: [alpha, beta], categories: ['ammo', 'barter'] })
    render(<ItemSearch onSelect={vi.fn()} />)
    await flush()
    fireEvent.click(screen.getByRole('button', { name: 'Ammo' })); await flush()
    expect(searchItems).toHaveBeenLastCalledWith('', expect.any(AbortSignal), 'ammo', 'regular')
    expect(screen.getByRole('button', { name: 'Ammo' }).getAttribute('aria-pressed')).toBe('true')
    expect(screen.getByRole('button', { name: 'Clear tags' }).getAttribute('title')).toBe('Clear tags')
    fireEvent.change(screen.getByRole('searchbox', { name: 'Item name' }), { target: { value: 'alpha' } }); await flush()
    expect(searchItems).toHaveBeenLastCalledWith('alpha', expect.any(AbortSignal), 'ammo', 'regular')
    fireEvent.click(screen.getByRole('button', { name: 'Barter' })); await flush()
    expect(screen.getByRole('searchbox', { name: 'Item name' }).getAttribute('value')).toBe('')
    expect(searchItems).toHaveBeenLastCalledWith('', expect.any(AbortSignal), 'barter', 'regular')
    expect(screen.getByRole('list', { name: 'Matching items' })).toBeDefined()
    fireEvent.click(screen.getByRole('button', { name: 'Clear tags' })); await flush()
    expect(searchItems).toHaveBeenLastCalledWith('', expect.any(AbortSignal), null, 'regular')
    expect(screen.queryByRole('button', { name: 'Clear tags' })).toBeNull()
  })

  it('keeps selected item state out of the user-entered query', async () => {
    const onSelect = vi.fn()
    vi.mocked(searchItems).mockResolvedValue({ items: [alpha], categories: ['ammo'] })
    render(<ItemSearch onSelect={onSelect} />)
    await flush()
    const input = screen.getByRole('searchbox', { name: 'Item name' })
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: 'alp' } }); await flush()
    fireEvent.click(screen.getByRole('button', { name: /Alpha item.*method/i }))
    expect(onSelect).toHaveBeenCalledWith(alpha)
    expect(input.getAttribute('value')).toBe('alp')
    expect(input.getAttribute('value')).not.toBe(alpha.name)
  })

  it('preserves intentional token-aware query text', async () => {
    vi.mocked(searchItems).mockResolvedValue({ items: [alpha], categories: ['ammo'] })
    render(<ItemSearch onSelect={vi.fn()} />)
    await flush()
    fireEvent.change(screen.getByRole('searchbox', { name: 'Item name' }), { target: { value: 'sig mcx' } }); await flush()
    expect(searchItems).toHaveBeenLastCalledWith('sig mcx', expect.any(AbortSignal), null, 'regular')
  })

  it('closes results on outside click and Escape, then reopens on input focus', async () => {
    vi.mocked(searchItems).mockResolvedValue({ items: [alpha], categories: ['ammo'] })
    render(<><ItemSearch onSelect={vi.fn()} /><button type="button">Outside</button></>)
    await flush()
    const input = screen.getByRole('searchbox', { name: 'Item name' })
    fireEvent.focus(input)
    expect(screen.getByRole('list', { name: 'Matching items' })).toBeDefined()
    fireEvent.pointerDown(screen.getByRole('button', { name: 'Outside' }))
    expect(screen.queryByRole('list', { name: 'Matching items' })).toBeNull()
    fireEvent.focus(input)
    expect(screen.getByRole('list', { name: 'Matching items' })).toBeDefined()
    fireEvent.keyDown(input, { key: 'Escape' })
    expect(screen.queryByRole('list', { name: 'Matching items' })).toBeNull()
  })
})
