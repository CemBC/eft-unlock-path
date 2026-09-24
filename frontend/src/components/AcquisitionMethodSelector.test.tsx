import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { AcquisitionMethod } from '../api/types'
import { AcquisitionMethodDetails, AcquisitionMethodSelector } from './AcquisitionMethodSelector'

afterEach(cleanup)
const item = { id: '1', tarkovId: 'item-1', name: 'Item', shortName: null, iconUrl: null }
const trader = { id: '2', tarkovId: 'trader-2', name: 'Skier' }
const sourceTask = { id: '3', tarkovId: 'task-3', name: 'Signal', trader, minPlayerLevel: 12, wikiUrl: null }
const barter: AcquisitionMethod = { id: 'barter:1', type: 'TraderBarter', itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct', hasQuestPath: false, taskUnlock: null, externalBarterId: 'upstream-barter', trader, minTraderLevel: 2, outputQuantity: 1, buyLimit: null, restockAmount: null, costs: [{ item: { ...item, id: 'cost', name: 'Circuit board' }, quantity: 3 }, { item: { ...item, id: 'cost-2', name: 'Bolts' }, quantity: 1.5 }] }
const sale: AcquisitionMethod = { id: 'sale:1', type: 'TraderSale', itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct', hasQuestPath: true, taskUnlock: sourceTask, trader, minTraderLevel: 2, currencyItem: { ...item, id: 'rub', name: 'Roubles', shortName: 'RUB' }, price: null, outputQuantity: 1, buyLimit: 2, restockAmount: null }
const finish: AcquisitionMethod = { id: 'reward:1', type: 'QuestCompletionReward', itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct', hasQuestPath: true, sourceTask, rewardState: 'Finish', quantity: 2 }
const start: AcquisitionMethod = { id: 'start:1', type: 'QuestStartItem', itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct', hasQuestPath: true, sourceTask, rewardState: 'Start', quantity: 1 }

describe('AcquisitionMethodSelector', () => {
  it('keeps barter, completion reward, and start item semantics distinct', () => {
    render(<AcquisitionMethodSelector methods={[barter, finish, start]} selectedMethodId={barter.id} onSelect={vi.fn()} />)
    expect(screen.getByRole('radio', { name: /Trader barter.*Skier/ })).toBeDefined()
    expect(screen.getByRole('radio', { name: /Quest reward.*Signal/ })).toBeDefined()
    expect(screen.getByRole('radio', { name: /Provided at quest start.*Signal/ })).toBeDefined()
  })

  it('shows full barter costs and reward quantities in selected method details', () => {
    const { rerender } = render(<AcquisitionMethodDetails method={barter} />)
    expect(screen.getByText((_, element) => element?.tagName === 'LI' && element.textContent === '3 × Circuit board')).toBeDefined()
    expect(screen.getByText((_, element) => element?.tagName === 'LI' && element.textContent === '1.5 × Bolts')).toBeDefined()
    expect(screen.getByText('No quest required')).toBeDefined()
    rerender(<AcquisitionMethodDetails method={finish} />)
    expect(screen.getByText('Quest reward')).toBeDefined()
    expect(screen.getByText(/receive this item as a quest reward/)).toBeDefined()
    expect(screen.getByText('Quest completion')).toBeDefined()
    expect(screen.getByText('2')).toBeDefined()
    rerender(<AcquisitionMethodDetails method={start} />)
    expect(screen.getByText('Provided at quest start')).toBeDefined()
    expect(screen.getByText(/receive this quest-provided item/)).toBeDefined()
  })

  it('renders normalized GP coin quantities as whole items', () => {
    const gpBarter: AcquisitionMethod = { ...barter, costs: [
      { item: { ...item, tarkovId: '5d235b4d86f7742e017bc88a', name: 'GP coin' }, quantity: 94 },
    ] }
    render(<AcquisitionMethodDetails method={gpBarter} />)
    const cost = screen.getByText((_, element) => element?.tagName === 'LI' && element.textContent?.includes('GP coin') === true)
    expect(cost.textContent).toContain('94 × GP coin')
    expect(cost.textContent).not.toMatch(/94\.0|93\.57/)
  })

  it('keeps quest-gated barter costs and unlock context visible together', () => {
    const questBarter: AcquisitionMethod = { ...barter, id: 'barter:quest', hasQuestPath: true, taskUnlock: sourceTask }
    render(<AcquisitionMethodDetails method={questBarter} />)
    expect(screen.getByText('Quest-linked path')).toBeDefined()
    expect(screen.getByText((_, element) => element?.tagName === 'P' && element.textContent?.includes('Barter with Skier') === true && element.textContent.includes('after Signal'))).toBeDefined()
    expect(screen.getByRole('img', { name: 'Loyalty level 2' }).getAttribute('src')).toContain('loyalty-2.png')
    expect(screen.getByText((_, element) => element?.tagName === 'LI' && element.textContent === '3 × Circuit board')).toBeDefined()
    expect(screen.getByText((_, element) => element?.tagName === 'LI' && element.textContent === '1.5 × Bolts')).toBeDefined()
  })

  it('keeps trader-sale commerce separate from its quest unlock context', () => {
    render(<AcquisitionMethodDetails method={sale} />)
    expect(screen.getByText('Trader sale')).toBeDefined()
    expect(screen.getByText('Quest-linked path')).toBeDefined()
    expect(screen.getByText((_, element) => element?.tagName === 'P' && element.textContent?.includes('Buy from Skier') === true && element.textContent.includes('after Signal'))).toBeDefined()
    expect(screen.getByRole('img', { name: 'Loyalty level 2' }).getAttribute('src')).toContain('loyalty-2.png')
    expect(screen.getByText('Not supplied by source')).toBeDefined()
    expect(screen.queryByText('Restock')).toBeNull()
  })
})
