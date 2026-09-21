import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { AcquisitionMethod } from '../api/types'
import { AcquisitionMethodDetails, AcquisitionMethodSelector } from './AcquisitionMethodSelector'

afterEach(cleanup)
const item = { id: '1', tarkovId: 'item-1', name: 'Item', shortName: null, iconUrl: null }
const trader = { id: '2', tarkovId: 'trader-2', name: 'Skier' }
const sourceTask = { id: '3', tarkovId: 'task-3', name: 'Signal', trader, minPlayerLevel: 12, wikiUrl: null }
const barter: AcquisitionMethod = { id: 'barter:1', type: 'TraderBarter', itemId: item.id, itemName: item.name, hasQuestPath: false, taskUnlock: null, externalBarterId: 'upstream-barter', trader, minTraderLevel: 2, outputQuantity: 1, buyLimit: null, restockAmount: null, costs: [{ item: { ...item, id: 'cost', name: 'Circuit board' }, quantity: 3 }] }
const finish: AcquisitionMethod = { id: 'reward:1', type: 'QuestCompletionReward', itemId: item.id, itemName: item.name, hasQuestPath: true, sourceTask, rewardState: 'Finish', quantity: 2 }
const start: AcquisitionMethod = { id: 'start:1', type: 'QuestStartItem', itemId: item.id, itemName: item.name, hasQuestPath: true, sourceTask, rewardState: 'Start', quantity: 1 }

describe('AcquisitionMethodSelector', () => {
  it('keeps barter, completion reward, and start item semantics distinct', () => {
    render(<AcquisitionMethodSelector methods={[barter, finish, start]} selectedMethodId={barter.id} onSelect={vi.fn()} />)
    expect(screen.getByRole('radio', { name: /Trader barter.*Skier/ })).toBeDefined()
    expect(screen.getByRole('radio', { name: /Quest reward.*Signal/ })).toBeDefined()
    expect(screen.getByRole('radio', { name: /Provided at quest start.*Signal/ })).toBeDefined()
  })

  it('shows full barter costs and reward quantities in selected method details', () => {
    const { rerender } = render(<AcquisitionMethodDetails method={barter} />)
    expect(screen.getByText('3 × Circuit board')).toBeDefined()
    rerender(<AcquisitionMethodDetails method={finish} />)
    expect(screen.getByRole('heading', { name: 'Quest reward' })).toBeDefined()
    expect(screen.getByText('Finish')).toBeDefined()
    expect(screen.getByText('2')).toBeDefined()
  })
})
