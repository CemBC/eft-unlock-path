import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import type { Edge, Node, ReactFlowProps } from '@xyflow/react'
import type { UnlockPathResponse } from '../api/types'
import { QuestGraph } from './QuestGraph'

vi.mock('@xyflow/react', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@xyflow/react')>()
  return {
    ...actual,
    ReactFlow: ({ nodes = [], edges = [], onNodeClick }: ReactFlowProps<Node, Edge>) => (
      <div data-testid="flow">
        {nodes.map((node) => <button key={node.id} type="button" onClick={(event) => onNodeClick?.(event, node)}>{String(node.data?.label ?? node.id)}</button>)}
        <output data-testid="edge-count">{edges.length}</output>
      </div>
    ),
    Background: () => null,
    Controls: () => null,
  }
})

const response: UnlockPathResponse = {
  item: { id: '1', tarkovId: 'item-1', name: 'Test item', shortName: null, iconUrl: null },
  offer: { id: '2', sourceType: 'Barter', externalOfferId: 'barter-1', trader: { id: '3', tarkovId: 'trader-3', name: 'Mechanic' }, loyaltyLevel: 2, buyLimit: null, currencyItem: null },
  unlockTask: { id: '4', tarkovId: 'task-4', name: 'Final quest', minPlayerLevel: 10, wikiUrl: null, additionalRequirements: { hasAdditionalGates: false, globalVariableRequirements: [], dialogueRequirements: [] } },
  graph: {
    nodes: [{ id: '4', tarkovId: 'task-4', name: 'Final quest', dependencyDepth: 0, minPlayerLevel: 10, trader: null, traderRequirements: [], wikiUrl: null, isUnlockTask: true, additionalRequirements: { hasAdditionalGates: true, globalVariableRequirements: [], dialogueRequirements: [] }, hasTraderRequirements: false }],
    edges: [],
    metadata: { hasAdditionalGates: true, isPartial: true, skippedCycleEdgeCount: 1 },
  },
}

describe('QuestGraph', () => {
  it('renders a single-node graph, discloses gates and cycle diagnostics, and tracks selected quest', () => {
    render(<QuestGraph result={response} />)
    expect(screen.getByTestId('edge-count').textContent).toBe('0')
    expect(screen.getByText('This unlock quest has no explicit prerequisite quests.')).toBeDefined()
    expect(screen.getByText(/Additional availability gates exist/)).toBeDefined()
    expect(screen.getByText(/backend omitted 1 cycle-causing edge/)).toBeDefined()
    fireEvent.click(screen.getByRole('button', { name: 'Final quest' }))
    expect(screen.getByText('Selected quest')).toBeDefined()
    expect(screen.getByText('Final quest', { selector: 'strong' })).toBeDefined()
  })
})
