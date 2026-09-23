import { describe, expect, it } from 'vitest'
import type { AcquisitionMethod, AcquisitionPathResponse, QuestGraphNode } from '../api/types'
import { toAcquisitionFlowGraph } from './toAcquisitionFlowGraph'

const item = { id: '1', tarkovId: 'item-1', name: 'Target item', shortName: 'Target', iconUrl: null }
const trader = { id: '2', tarkovId: 'trader-2', name: 'Mechanic' }
const currency = { id: '3', tarkovId: 'roubles', name: 'Roubles', shortName: '₽', iconUrl: null }
const sale: AcquisitionMethod = { id: 'sale:1', type: 'TraderSale', itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct', hasQuestPath: false, taskUnlock: null, trader, minTraderLevel: 2, currencyItem: currency, price: 100, outputQuantity: 1, buyLimit: null, restockAmount: null }
const quest = (id: string, depth: number, root = false): QuestGraphNode => ({ id, tarkovId: `task-${id}`, name: `Quest ${id}`, dependencyDepth: depth, minPlayerLevel: null, trader, traderRequirements: [], wikiUrl: null, isUnlockTask: root, additionalRequirements: { hasAdditionalGates: false, globalVariableRequirements: [], dialogueRequirements: [] }, hasTraderRequirements: false })
const base = (nodes: AcquisitionPathResponse['nodes'], edges: AcquisitionPathResponse['edges'], method: AcquisitionMethod = sale): AcquisitionPathResponse => ({ item, acquisitionMethod: method, nodes, edges, metadata: { hasQuestPath: method.hasQuestPath, hasAdditionalGates: false, isPartial: false, skippedCycleEdgeCount: 0 } })

describe('toAcquisitionFlowGraph', () => {
  it('collapses a direct trader sale into exactly one final item node', () => {
    const result = base([
      { nodeType: 'TraderSale', id: 'acquisition:sale:1', dependencyDepth: 0, acquisition: sale },
      { nodeType: 'Item', id: 'item:1', dependencyDepth: 1, item },
      { nodeType: 'Item', id: 'item:1', dependencyDepth: 1, item },
    ], [{ id: 'edge:produce', fromNodeId: 'acquisition:sale:1', toNodeId: 'item:1', type: 'AcquisitionProducesItem', requiredStatuses: [] }])
    const flow = toAcquisitionFlowGraph(result)
    expect(flow.nodes).toHaveLength(1)
    expect(flow.nodes.filter((node) => node.type === 'item')).toHaveLength(1)
    expect(flow.nodes.filter((node) => node.type === 'quest')).toHaveLength(0)
    expect(flow.edges).toHaveLength(0)
  })

  it('preserves branching, shared ancestors, status data, and deterministic vertical layers', () => {
    const gated = { ...sale, id: 'sale:gated', hasQuestPath: true, taskUnlock: { id: '40', tarkovId: 'task-40', name: 'Quest 40', trader, minPlayerLevel: null, wikiUrl: null } }
    const nodes: AcquisitionPathResponse['nodes'] = [
      { nodeType: 'Quest', id: 'quest:1', dependencyDepth: 2, quest: quest('1', 2), objectives: [], completionRewards: [], startItems: [] },
      { nodeType: 'Quest', id: 'quest:2', dependencyDepth: 1, quest: quest('2', 1), objectives: [], completionRewards: [], startItems: [] },
      { nodeType: 'Quest', id: 'quest:3', dependencyDepth: 1, quest: quest('3', 1), objectives: [], completionRewards: [], startItems: [] },
      { nodeType: 'Quest', id: 'quest:40', dependencyDepth: 0, quest: quest('40', 0, true), objectives: [], completionRewards: [], startItems: [] },
      { nodeType: 'TraderSale', id: 'acquisition:sale:gated', dependencyDepth: 1, acquisition: gated },
      { nodeType: 'Item', id: 'item:1', dependencyDepth: 2, item },
    ]
    const edges: AcquisitionPathResponse['edges'] = [
      { id: 'a', fromNodeId: 'quest:1', toNodeId: 'quest:2', type: 'QuestPrerequisite', requiredStatuses: ['active'] },
      { id: 'b', fromNodeId: 'quest:1', toNodeId: 'quest:3', type: 'QuestPrerequisite', requiredStatuses: ['complete'] },
      { id: 'c', fromNodeId: 'quest:2', toNodeId: 'quest:40', type: 'QuestPrerequisite', requiredStatuses: ['complete'] },
      { id: 'd', fromNodeId: 'quest:3', toNodeId: 'quest:40', type: 'QuestPrerequisite', requiredStatuses: ['failed'] },
      { id: 'e', fromNodeId: 'quest:40', toNodeId: 'acquisition:sale:gated', type: 'QuestUnlocksAcquisition', requiredStatuses: [] },
      { id: 'f', fromNodeId: 'acquisition:sale:gated', toNodeId: 'item:1', type: 'AcquisitionProducesItem', requiredStatuses: [] },
    ]
    const response = base(nodes, edges, gated)
    const first = toAcquisitionFlowGraph(response), second = toAcquisitionFlowGraph({ ...response, nodes: [...nodes].reverse(), edges: [...edges].reverse() })
    expect(first.nodes.filter((node) => node.id === 'quest:1')).toHaveLength(1)
    expect(first.nodes.some((node) => node.id === 'acquisition:sale:gated')).toBe(false)
    expect(first.nodes.map(({ id, position }) => ({ id, position }))).toEqual(second.nodes.map(({ id, position }) => ({ id, position })))
    expect(first.edges.find((edge) => edge.id === 'a')?.data).toEqual({ semanticType: 'QuestPrerequisite', requiredStatuses: ['active'] })
    const y = (id: string) => first.nodes.find((node) => node.id === id)!.position.y
    expect(y('quest:1')).toBeLessThan(y('quest:40')); expect(y('quest:40')).toBeLessThan(y('item:1'))
    expect(first.edges.find((edge) => edge.data?.semanticType === 'QuestUnlocksAcquisition')).toMatchObject({ source: 'quest:40', target: 'item:1', type: 'straight' })
    expect(first.edges.every((edge) => edge.label === undefined)).toBe(true)
  })

  it('keeps reward and start-item edge semantics without inventing an acquisition node', () => {
    for (const type of ['QuestRewardsItem', 'QuestProvidesStartItem'] as const) {
      const reward = type === 'QuestRewardsItem'
        ? { id: 'reward:1', type: 'QuestCompletionReward' as const, itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct' as const, hasQuestPath: true, sourceTask: { id: '9', tarkovId: 'task-9', name: 'Reward quest', trader, minPlayerLevel: null, wikiUrl: null }, rewardState: 'Finish' as const, quantity: 1 }
        : { id: 'start:1', type: 'QuestStartItem' as const, itemId: item.id, itemName: item.name, producedItem: item, selectedItemRelation: 'Direct' as const, hasQuestPath: true, sourceTask: { id: '9', tarkovId: 'task-9', name: 'Start quest', trader, minPlayerLevel: null, wikiUrl: null }, rewardState: 'Start' as const, quantity: 1 }
      const flow = toAcquisitionFlowGraph(base([{ nodeType: 'Quest', id: 'quest:9', dependencyDepth: 0, quest: quest('9', 0, true), objectives: [], completionRewards: [], startItems: [] }, { nodeType: 'Item', id: 'item:1', dependencyDepth: 1, item }], [{ id: type, fromNodeId: 'quest:9', toNodeId: 'item:1', type, requiredStatuses: [] }], reward))
      expect(flow.nodes).toHaveLength(2)
      expect(flow.edges[0]?.data?.semanticType).toBe(type)
      expect(flow.edges[0]?.label).toBeUndefined()
      expect(flow.edges[0]?.type).toBe('straight')
    }
  })
})
