import type { Edge, Node } from '@xyflow/react'
import type { SeasonalQuestlineEdge, SeasonalQuestlineQuest, SeasonalQuestlineResponse } from '../api/types'

export type SeasonalFlowNodeData = {
  quest: SeasonalQuestlineQuest
  onSelect?: (questId: string) => void
  onHover?: (questId: string | null) => void
  onFocus?: (questId: string | null) => void
}
export type SeasonalFlowEdgeData = { type: SeasonalQuestlineEdge['type'] }
export type SeasonalFlowNode = Node<SeasonalFlowNodeData, 'seasonalQuest'>
export type SeasonalFlowEdge = Edge<SeasonalFlowEdgeData, 'smoothstep'>

const compareQuests = (left: SeasonalQuestlineQuest, right: SeasonalQuestlineQuest) =>
  left.name.localeCompare(right.name) || left.id.localeCompare(right.id)

export function toSeasonalFlowGraph(response: SeasonalQuestlineResponse): { nodes: SeasonalFlowNode[]; edges: SeasonalFlowEdge[] } {
  const quests = new Map<string, SeasonalQuestlineQuest>()
  for (const quest of response.quests) {
    const existing = quests.get(quest.id)
    if (!existing || compareQuests(quest, existing) < 0) quests.set(quest.id, quest)
  }
  const validEdges = response.edges.filter((edge) => quests.has(edge.fromQuestId) && quests.has(edge.toQuestId))

  const incoming = new Map([...quests.keys()].map((id) => [id, 0]))
  const outgoing = new Map<string, string[]>()
  for (const edge of validEdges) {
    incoming.set(edge.toQuestId, (incoming.get(edge.toQuestId) ?? 0) + 1)
    outgoing.set(edge.fromQuestId, [...(outgoing.get(edge.fromQuestId) ?? []), edge.toQuestId])
  }

  const depths = new Map([...quests.keys()].map((id) => [id, 0]))
  const queue = [...quests.values()].filter((quest) => incoming.get(quest.id) === 0).sort(compareQuests)
  while (queue.length) {
    const quest = queue.shift()!
    for (const targetId of [...(outgoing.get(quest.id) ?? [])].sort()) {
      depths.set(targetId, Math.max(depths.get(targetId) ?? 0, (depths.get(quest.id) ?? 0) + 1))
      incoming.set(targetId, (incoming.get(targetId) ?? 1) - 1)
      if (incoming.get(targetId) === 0) {
        queue.push(quests.get(targetId)!)
        queue.sort(compareQuests)
      }
    }
  }

  const layers = new Map<number, SeasonalQuestlineQuest[]>()
  for (const quest of quests.values()) {
    const depth = depths.get(quest.id) ?? 0
    layers.set(depth, [...(layers.get(depth) ?? []), quest])
  }
  const orderedLayers = [...layers.entries()].sort(([left], [right]) => left - right)
  for (const [, layer] of orderedLayers) layer.sort(compareQuests)

  const predecessors = new Map<string, string[]>()
  const successors = new Map<string, string[]>()
  for (const edge of validEdges) {
    predecessors.set(edge.toQuestId, [...(predecessors.get(edge.toQuestId) ?? []), edge.fromQuestId])
    successors.set(edge.fromQuestId, [...(successors.get(edge.fromQuestId) ?? []), edge.toQuestId])
  }
  const ranks = new Map<string, number>()
  const updateRanks = (layer: SeasonalQuestlineQuest[]) => layer.forEach((quest, index) => ranks.set(quest.id, index - (layer.length - 1) / 2))
  for (const [, layer] of orderedLayers) updateRanks(layer)
  const sweep = (ordered: typeof orderedLayers, neighbors: Map<string, string[]>) => {
    for (const [, layer] of ordered) {
      const previous = new Map(layer.map((quest, index) => [quest.id, index]))
      const centers = new Map(layer.map((quest) => {
        const positions = (neighbors.get(quest.id) ?? []).flatMap((id) => ranks.has(id) ? [ranks.get(id)!] : [])
        return [quest.id, positions.length ? positions.reduce((sum, rank) => sum + rank, 0) / positions.length : ranks.get(quest.id)!]
      }))
      layer.sort((left, right) => centers.get(left.id)! - centers.get(right.id)! || previous.get(left.id)! - previous.get(right.id)!)
      updateRanks(layer)
    }
  }
  for (let pass = 0; pass < 4; pass++) {
    sweep(orderedLayers, predecessors)
    sweep([...orderedLayers].reverse(), successors)
  }

  const nodes = orderedLayers.flatMap(([depth, layer]) => layer.map((quest, index): SeasonalFlowNode => ({
    id: quest.id,
    type: 'seasonalQuest',
    position: { x: depth * 400, y: (index - (layer.length - 1) / 2) * 230 },
    data: { quest },
  })))
  const edges = validEdges.map((edge): SeasonalFlowEdge => {
    const choice = edge.type === 'choice'
    return {
      id: `${edge.fromQuestId}->${edge.toQuestId}:${edge.type}`,
      source: edge.fromQuestId,
      target: edge.toQuestId,
      type: 'smoothstep',
      label: choice ? 'CHOICE' : undefined,
      labelStyle: choice ? { fill: '#e0b36a', fontWeight: 800, fontSize: 12 } : undefined,
      labelBgStyle: choice ? { fill: '#241f18', fillOpacity: 0.95 } : undefined,
      labelBgPadding: choice ? [6, 4] : undefined,
      labelBgBorderRadius: choice ? 4 : undefined,
      style: choice ? { stroke: '#b88746', strokeWidth: 2.4 } : undefined,
      markerEnd: choice ? { type: 'arrowclosed', color: '#b88746' } : { type: 'arrowclosed' },
      data: { type: edge.type },
    }
  })
  return { nodes, edges }
}
