import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { ReactFlowProps } from '@xyflow/react'
import type { AcquisitionFlowEdge, AcquisitionFlowNode } from '../graph/toAcquisitionFlowGraph'
import type { AcquisitionPathResponse } from '../api/types'
import { AcquisitionGraph } from './AcquisitionGraph'
import { AcquisitionNode, AcquisitionQuestNode, ItemTargetNode } from './AcquisitionNodes'

afterEach(cleanup)
vi.mock('@xyflow/react', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@xyflow/react')>()
  return { ...actual,
    ReactFlow: ({ nodes = [], edges = [], onPaneClick }: ReactFlowProps<AcquisitionFlowNode, AcquisitionFlowEdge>) => <div data-testid="flow">
      {nodes.map((node) => {
        const props = { id: node.id, data: node.data, selected: node.selected ?? false, dragging: false, draggable: false, selectable: true, deletable: false, isConnectable: false, zIndex: 0, positionAbsoluteX: node.position.x, positionAbsoluteY: node.position.y }
        if (node.type === 'quest') return <AcquisitionQuestNode key={node.id} type="quest" {...props} />
        if (node.type === 'item') return <ItemTargetNode key={node.id} type="item" {...props} />
        return <AcquisitionNode key={node.id} type="acquisition" {...props} />
      })}
      <output data-testid="edge-count">{edges.length}</output><button type="button" onClick={onPaneClick}>Graph background</button>
    </div>, Background: () => null, Controls: () => null, Handle: () => null,
  }
})

const item = { id: '1', tarkovId: 'item-1', name: '.300 Blackout AP', shortName: 'AP', iconUrl: null }
const trader = { id: '2', tarkovId: 'trader-2', name: 'Mechanic' }
const task = { id: '9', tarkovId: 'task-9', name: 'The Worst Job in the World', dependencyDepth: 0, minPlayerLevel: 24, trader, traderRequirements: [{ sourceRequirementId: 'rep', type: 'reputation', compareMethod: '>=', value: .3, trader }], wikiUrl: 'https://example.com/quest', isUnlockTask: true, additionalRequirements: { hasAdditionalGates: true, globalVariableRequirements: [{ sourceConditionId: 'condition', variableId: 'opaque', compareMethod: '>=', value: 2 }], dialogueRequirements: [] }, hasTraderRequirements: true }
const craft = { id: 'craft:1', type: 'Craft' as const, itemId: item.id, itemName: item.name, hasQuestPath: true, taskUnlock: { id: task.id, tarkovId: task.tarkovId, name: task.name, trader, minPlayerLevel: task.minPlayerLevel, wikiUrl: task.wikiUrl }, externalCraftId: 'craft-live', outputQuantity: 120, station: { id: '3', tarkovId: 'workbench', name: 'Workbench' }, stationLevel: 3, durationSeconds: 7200, inputs: [] }
const response: AcquisitionPathResponse = { item, acquisitionMethod: craft, nodes: [
  { nodeType: 'Quest', id: 'quest:9', dependencyDepth: 0, quest: task, objectives: [{ objectiveId: 'objective-1', type: 'visit', rawPayload: { id: 'objective-1', zone: { id: 'raw-zone' } } }] },
  { nodeType: 'Craft', id: 'acquisition:craft:1', dependencyDepth: 1, acquisition: craft },
  { nodeType: 'Item', id: 'item:1', dependencyDepth: 2, item },
], edges: [
  { id: 'unlock', fromNodeId: 'quest:9', toNodeId: 'acquisition:craft:1', type: 'QuestUnlocksAcquisition', requiredStatuses: [] },
  { id: 'produce', fromNodeId: 'acquisition:craft:1', toNodeId: 'item:1', type: 'AcquisitionProducesItem', requiredStatuses: [] },
], metadata: { hasQuestPath: true, hasAdditionalGates: true, isPartial: true, skippedCycleEdgeCount: 1 } }

describe('AcquisitionGraph', () => {
  it('renders distinct item, acquisition and quest nodes plus backend diagnostics', () => {
    render(<AcquisitionGraph result={response} />)
    expect(screen.getByLabelText('Selected item: .300 Blackout AP')).toBeDefined()
    expect(screen.getByLabelText('Craft acquisition')).toBeDefined()
    expect(screen.getByRole('button', { name: /The Worst Job in the World, quest/ })).toBeDefined()
    expect(screen.getByTestId('edge-count').textContent).toBe('2')
    expect(screen.getByText(/additional availability gates/)).toBeDefined()
    expect(screen.getByText(/skipped 1 cycle-causing edge/)).toBeDefined()
  })

  it('supports hover, focus, keyboard pinning, and objective fallback details', () => {
    render(<AcquisitionGraph result={response} />)
    const quest = screen.getByRole('button', { name: /The Worst Job in the World, quest/ })
    fireEvent.mouseEnter(quest)
    expect(screen.getByRole('status', { name: 'Quest preview' }).textContent).toContain('Mechanic')
    fireEvent.mouseLeave(quest); fireEvent.focus(quest)
    expect(screen.getByRole('status', { name: 'Quest preview' }).textContent).toContain('Player Lv 24')
    fireEvent.keyDown(quest, { key: 'Enter' })
    expect(quest.getAttribute('aria-pressed')).toBe('true')
    const panel = within(screen.getByRole('complementary', { name: 'Quest details' }))
    expect(panel.getByRole('heading', { name: task.name })).toBeDefined()
    expect(panel.getByText('visit')).toBeDefined()
    expect(panel.getByText(/No common display fields/)).toBeDefined()
    expect(panel.getByText('opaque')).toBeDefined()
    expect(panel.getByRole('link', { name: /Open quest wiki/ }).getAttribute('rel')).toContain('noopener')
    fireEvent.click(screen.getByRole('button', { name: 'Graph background' }))
    expect(panel.queryByRole('heading', { name: task.name })).toBeNull()
  })

  it('clears a pinned quest when the acquisition method changes', () => {
    const { rerender } = render(<AcquisitionGraph result={response} />)
    fireEvent.click(screen.getByRole('button', { name: /The Worst Job in the World, quest/ }))
    expect(screen.getByRole('heading', { name: task.name })).toBeDefined()
    const next = { ...response, acquisitionMethod: { ...craft, id: 'craft:2' }, nodes: response.nodes.map((node) => node.nodeType === 'Craft' ? { ...node, id: 'acquisition:craft:2', acquisition: { ...craft, id: 'craft:2' } } : node) }
    rerender(<AcquisitionGraph result={next} />)
    expect(screen.queryByRole('heading', { name: task.name })).toBeNull()
  })
})
