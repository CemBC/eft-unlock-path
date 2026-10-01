import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { ReactFlowProps } from '@xyflow/react'
import type { QuestFlowNode, QuestFlowEdge } from '../graph/toFlowGraph'
import type { UnlockPathResponse } from '../api/types'
import { QuestGraph } from './QuestGraph'
import { QuestNode } from './QuestNode'

afterEach(cleanup)

vi.mock('@xyflow/react', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@xyflow/react')>()
  return {
    ...actual,
    ReactFlow: ({ nodes = [], edges = [], onPaneClick, zoomOnScroll, panOnScroll, zoomActivationKeyCode, preventScrolling }: ReactFlowProps<QuestFlowNode, QuestFlowEdge>) => (
      <div data-testid="flow">
        {nodes.map((node) => <QuestNode key={node.id} id={node.id} type="quest" data={node.data} selected={node.selected ?? false} dragging={false} draggable={false} selectable deletable={false} isConnectable={false} zIndex={0} positionAbsoluteX={node.position.x} positionAbsoluteY={node.position.y} />)}
        <button type="button" onClick={onPaneClick}>Graph background</button>
        <output data-testid="edge-count">{edges.length}</output>
        <output data-testid="wheel-config">{JSON.stringify({ zoomOnScroll, panOnScroll, zoomActivationKeyCode, preventScrolling })}</output>
      </div>
    ),
    Background: () => null,
    Controls: () => null,
    Handle: () => null,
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
    expect(screen.getByText('No prerequisite edges remain in this graph after cycle handling.')).toBeDefined()
    expect(screen.getByText(/Additional availability gates exist/)).toBeDefined()
    expect(screen.getByText(/backend omitted 1 cycle-causing edge/)).toBeDefined()
    expect(JSON.parse(screen.getByTestId('wheel-config').textContent ?? '{}')).toEqual({ zoomOnScroll: false, panOnScroll: false, zoomActivationKeyCode: 'Shift', preventScrolling: false })
    fireEvent.keyDown(document, { key: 'Shift', code: 'ShiftLeft' })
    expect(JSON.parse(screen.getByTestId('wheel-config').textContent ?? '{}')).toEqual({ zoomOnScroll: false, panOnScroll: false, zoomActivationKeyCode: 'Shift', preventScrolling: true })
    fireEvent.keyUp(document, { key: 'Shift', code: 'ShiftLeft' })
    expect(JSON.parse(screen.getByTestId('wheel-config').textContent ?? '{}')).toEqual({ zoomOnScroll: false, panOnScroll: false, zoomActivationKeyCode: 'Shift', preventScrolling: false })
    expect(screen.getByText('Shift + scroll to zoom')).toBeDefined()
    fireEvent.click(screen.getByRole('button', { name: /^Final quest, unlock task/ }))
    expect(screen.getByText('Selected quest')).toBeDefined()
    expect(screen.getByRole('heading', { name: 'Final quest' })).toBeDefined()
  })
})

const trader = { id: '3', tarkovId: 'trader-3', name: 'Mechanic' }
const detailedResponse: UnlockPathResponse = {
  ...response,
  graph: {
    ...response.graph,
    nodes: [
      { ...response.graph.nodes[0]!, trader, hasTraderRequirements: true, wikiUrl: 'https://example.com/quest',
        traderRequirements: [{ sourceRequirementId: 'req-1', trader, type: 'reputation', compareMethod: '>=', value: 0.3 }],
        additionalRequirements: { hasAdditionalGates: true,
          globalVariableRequirements: [{ sourceConditionId: 'condition-raw', variableId: 'opaque-variable', compareMethod: '!=', value: 7.25 }],
          dialogueRequirements: [{ sourceConditionId: 'dialogue-raw', traders: [trader] }, { sourceConditionId: 'empty-dialogue', traders: [] }],
        },
      },
      { ...response.graph.nodes[0]!, id: '5', name: 'Earlier quest', dependencyDepth: 1, isUnlockTask: false, additionalRequirements: { hasAdditionalGates: false, globalVariableRequirements: [], dialogueRequirements: [] } },
    ],
    edges: [{ fromTaskId: '5', toTaskId: '4', requiredStatuses: ['active', 'failed'] }],
  },
}

describe('quest detail interactions', () => {
  it('shows exact trader requirements, statuses, opaque global values, dialogue references, and wiki', () => {
    render(<QuestGraph result={detailedResponse} />)
    fireEvent.click(screen.getByRole('button', { name: /^Final quest, unlock task/ }))
    const panel = within(screen.getByRole('complementary', { name: 'Quest details' }))
    expect(panel.getByText(/Mechanic: reputation/).textContent).toContain('>= 0.3')
    expect(panel.getByText('Earlier quest')).toBeDefined()
    expect(panel.getByText('active')).toBeDefined()
    expect(panel.getByText('failed')).toBeDefined()
    const variable = within(panel.getByRole('region', { name: 'Global-variable requirement' }))
    for (const text of ['condition-raw', 'opaque-variable', '!=', '7.25']) expect(variable.getByText(text)).toBeDefined()
    expect(panel.queryByText(/complete 7/)).toBeNull()
    expect(panel.getByText('dialogue-raw')).toBeDefined()
    expect(panel.getByText('trader-3')).toBeDefined()
    expect(panel.getByRole('list', { name: 'Dialogue trader references' }).textContent).toContain('Mechanic')
    expect(panel.getByText('No trader references listed.')).toBeDefined()
    expect(panel.getByRole('link', { name: /Open quest wiki/ }).getAttribute('href')).toBe('https://example.com/quest')
    expect(panel.getByRole('note').textContent).toBe('Wiki or this source may be outdated')
    expect(screen.getByTestId('edge-count').textContent).toBe('1')
  })

  it('updates and highlights selection, retains it on ordinary rerenders, and clears on background click', () => {
    const { rerender } = render(<QuestGraph result={detailedResponse} />)
    const final = screen.getByRole('button', { name: /^Final quest, unlock task/ })
    fireEvent.click(final)
    expect(final.getAttribute('aria-pressed')).toBe('true')
    expect(final.className).toContain('unlock-task')
    rerender(<QuestGraph result={{ ...detailedResponse }} />)
    expect(screen.getByRole('heading', { name: 'Final quest' })).toBeDefined()
    fireEvent.click(screen.getByRole('button', { name: /^Earlier quest/ }))
    expect(screen.getByRole('heading', { name: 'Earlier quest' })).toBeDefined()
    expect(screen.queryByRole('heading', { name: 'Final quest' })).toBeNull()
    expect(final.getAttribute('aria-pressed')).toBe('false')
    expect(screen.getByText('No trader requirements listed.')).toBeDefined()
    fireEvent.click(screen.getByRole('button', { name: 'Graph background' }))
    expect(screen.queryByRole('heading', { name: 'Earlier quest' })).toBeNull()
  })

  it.each(['item', 'offer'] as const)('clears a selected quest when the %s changes, even if task IDs are shared', (field) => {
    const { rerender } = render(<QuestGraph result={detailedResponse} />)
    fireEvent.click(screen.getByRole('button', { name: /^Final quest, unlock task/ }))
    rerender(<QuestGraph result={{ ...detailedResponse, [field]: { ...detailedResponse[field], id: '99' } }} />)
    expect(screen.queryByRole('heading', { name: 'Final quest' })).toBeNull()
    expect(screen.getByText('Select a quest to view its requirements.')).toBeDefined()
  })

  it('previews hover and keyboard focus without replacing the clicked quest details', () => {
    render(<QuestGraph result={detailedResponse} />)
    const final = screen.getByRole('button', { name: /^Final quest, unlock task/ })
    const earlier = screen.getByRole('button', { name: /^Earlier quest/ })
    const preview = screen.getByRole('status', { name: 'Quest preview' })
    fireEvent.click(final)
    fireEvent.mouseEnter(earlier)
    expect(preview.textContent).toContain('Earlier quest')
    expect(screen.getByRole('heading', { name: 'Final quest' })).toBeDefined()
    fireEvent.mouseLeave(earlier)
    expect(preview.textContent).toContain('Hover or focus')
    fireEvent.focus(final)
    expect(preview.textContent).toContain('Mechanic')
    expect(preview.textContent).toContain('Player Lv 10')
    expect(preview.textContent).toContain('Trader requirements')
    fireEvent.blur(final)
    expect(preview.textContent).toContain('Hover or focus')
    expect(final.textContent).toContain('Additional gates')
  })

  it('does not turn non-web wiki URLs into executable links', () => {
    render(<QuestGraph result={{ ...detailedResponse, graph: { ...detailedResponse.graph, nodes: detailedResponse.graph.nodes.map((node) => ({ ...node, wikiUrl: 'javascript:alert(1)' })) } }} />)
    fireEvent.click(screen.getByRole('button', { name: /^Final quest, unlock task/ }))
    expect(screen.queryByRole('link')).toBeNull()
  })

  it('previews another hovered quest while the clicked quest retains focus and pinned details', () => {
    render(<QuestGraph result={detailedResponse} />)
    const final = screen.getByRole('button', { name: /^Final quest, unlock task/ })
    const earlier = screen.getByRole('button', { name: /^Earlier quest/ })
    const preview = screen.getByRole('status', { name: 'Quest preview' })
    fireEvent.focus(final)
    fireEvent.click(final)
    fireEvent.mouseEnter(earlier)
    expect(preview.textContent).toContain('Earlier quest')
    expect(screen.getByRole('heading', { name: 'Final quest' })).toBeDefined()
    fireEvent.mouseLeave(earlier)
    expect(preview.textContent).toContain('Final quest')
  })

  it.each(['Enter', ' '])('selects a focused graph node with %s', (key) => {
    render(<QuestGraph result={detailedResponse} />)
    const earlier = screen.getByRole('button', { name: /^Earlier quest/ })
    earlier.focus()
    fireEvent.keyDown(earlier, { key })
    expect(earlier.getAttribute('aria-pressed')).toBe('true')
    expect(screen.getByRole('heading', { name: 'Earlier quest' })).toBeDefined()
  })
})
