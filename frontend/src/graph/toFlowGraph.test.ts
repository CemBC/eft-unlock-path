import { describe, expect, it } from 'vitest'
import type { QuestGraphNode, UnlockPathResponse } from '../api/types'
import { toFlowGraph } from './toFlowGraph'

const task = (id: string, dependencyDepth: number, isUnlockTask = false, additional = false): QuestGraphNode => ({
  id,
  tarkovId: `task-${id}`,
  name: `Quest ${id}`,
  dependencyDepth,
  minPlayerLevel: null,
  trader: null,
  traderRequirements: [],
  wikiUrl: null,
  isUnlockTask,
  additionalRequirements: { hasAdditionalGates: additional, globalVariableRequirements: [], dialogueRequirements: [] },
  hasTraderRequirements: false,
})

const graph = (nodes: QuestGraphNode[], edges: UnlockPathResponse['graph']['edges']): UnlockPathResponse => ({
  item: { id: '20', tarkovId: 'item-20', name: 'Item', shortName: null, iconUrl: null },
  offer: { id: '30', sourceType: 'MoneySale', externalOfferId: null, trader: { id: '2', tarkovId: 'trader', name: 'Trader' }, loyaltyLevel: 1, buyLimit: null, currencyItem: null },
  unlockTask: { id: '3', tarkovId: 'task-3', name: 'Quest 3', minPlayerLevel: null, wikiUrl: null, additionalRequirements: { hasAdditionalGates: false, globalVariableRequirements: [], dialogueRequirements: [] } },
  graph: { nodes, edges, metadata: { hasAdditionalGates: false, isPartial: false, skippedCycleEdgeCount: 0 } },
})

describe('toFlowGraph', () => {
  it('maps backend nodes and edges while preserving identity and RequiredStatuses', () => {
    const response = graph([task('1', 1), task('2', 0, true)], [{ fromTaskId: '1', toTaskId: '2', requiredStatuses: ['active', 'complete'] }])
    const flow = toFlowGraph(response)
    expect(flow.nodes.map(({ id }) => id)).toEqual(['2', '1'])
    expect(flow.edges).toEqual([expect.objectContaining({ source: '1', target: '2', data: { requiredStatuses: ['active', 'complete'] } })])
    expect(flow.edges[0]?.markerEnd).toEqual({ type: 'arrowclosed' })
  })

  it('keeps duplicate shared task IDs as one node and places increasing depths toward prerequisites', () => {
    const response = graph([task('1', 2), task('2', 1), task('2', 1), task('3', 0, true)], [
      { fromTaskId: '1', toTaskId: '2', requiredStatuses: ['complete'] },
      { fromTaskId: '2', toTaskId: '3', requiredStatuses: ['complete'] },
    ])
    const flow = toFlowGraph(response)
    const positions = Object.fromEntries(flow.nodes.map(({ id, position }) => [id, position.x]))
    expect(flow.nodes).toHaveLength(3)
    expect(positions['1']).toBeLessThan(positions['2']!)
    expect(positions['2']).toBeLessThan(positions['3']!)
  })

  it('renders a branching prerequisite DAG with one node for its shared ancestor', () => {
    const response = graph([task('1', 2), task('2', 1), task('3', 1), task('4', 0, true)], [
      { fromTaskId: '1', toTaskId: '2', requiredStatuses: ['complete'] },
      { fromTaskId: '1', toTaskId: '3', requiredStatuses: ['complete'] },
      { fromTaskId: '2', toTaskId: '4', requiredStatuses: ['complete'] },
      { fromTaskId: '3', toTaskId: '4', requiredStatuses: ['complete'] },
    ])
    const flow = toFlowGraph(response)
    expect(flow.nodes.map(({ id }) => id)).toEqual(['4', '2', '3', '1'])
    expect(flow.edges.map(({ source, target }) => `${source}->${target}`)).toEqual(['1->2', '1->3', '2->4', '3->4'])
    expect(flow.nodes.find(({ id }) => id === '1')?.position.x).toBe(0)
  })

  it('marks the unlock task and never turns additional gates into edges', () => {
    const response = graph([task('4', 0, true, true)], [])
    const flow = toFlowGraph(response)
    expect(flow.nodes[0]?.data.isUnlockTask).toBe(true)
    expect(flow.nodes[0]?.data.task.additionalRequirements.hasAdditionalGates).toBe(true)
    expect(flow.edges).toEqual([])
  })

  it('places tasks in each depth layer deterministically without overlap', () => {
    const flow = toFlowGraph(graph([task('9', 1), task('3', 1), task('12', 0, true)], []))
    const prereqs = flow.nodes.filter(({ data }) => data.task.dependencyDepth === 1)
    expect(prereqs.map(({ id }) => id)).toEqual(['3', '9'])
    expect(prereqs[0]?.position.y).not.toBe(prereqs[1]?.position.y)
  })
})
