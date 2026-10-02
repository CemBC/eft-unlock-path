import type { Edge, Node } from '@xyflow/react'
import type { SeasonalQuestlineEdge, SeasonalQuestlineQuest, SeasonalQuestlineResponse } from '../api/types'

export type SeasonalFlowNodeData = {
  quest: SeasonalQuestlineQuest
  onSelect?: (questId: string) => void
  onHover?: (questId: string | null) => void
  onFocus?: (questId: string | null) => void
}
export type SeasonalFlowEdgeData = { type: SeasonalQuestlineEdge['type']; selfLoop: boolean }
export type SeasonalFlowNode = Node<SeasonalFlowNodeData, 'seasonalQuest'>
export type SeasonalFlowEdge = Edge<SeasonalFlowEdgeData, 'smoothstep' | 'seasonalSelf'>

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

  // Put the intermediate side of a shortcut/alternate route on its own lane.
  // This is topology-driven: it makes any direct edge plus longer alternate path
  // read as a branch and convergence without naming a particular questline.
  const reaches = (from: string, target: string): boolean => {
    const pending = [...(outgoing.get(from) ?? [])]
    const visited = new Set<string>()
    while (pending.length) {
      const current = pending.pop()!
      if (current === target) return true
      if (visited.has(current)) continue
      visited.add(current); pending.push(...(outgoing.get(current) ?? []))
    }
    return false
  }
  const branchLane = new Set<string>()
  for (const edge of validEdges) {
    const fromDepth = depths.get(edge.fromQuestId) ?? 0
    const toDepth = depths.get(edge.toQuestId) ?? 0
    if (toDepth - fromDepth < 2) continue
    for (const quest of quests.values()) {
      const depth = depths.get(quest.id) ?? 0
      if (depth > fromDepth && depth < toDepth && reaches(edge.fromQuestId, quest.id) && reaches(quest.id, edge.toQuestId))
        branchLane.add(quest.id)
    }
  }

  const nodes = orderedLayers.flatMap(([depth, layer]) => layer.map((quest, index): SeasonalFlowNode => ({
    id: quest.id,
    type: 'seasonalQuest',
    position: quest.position ?? { x: depth * 400, y: (index - (layer.length - 1) / 2) * 230 - (branchLane.has(quest.id) ? 190 : 0) },
    data: { quest },
  })))
  const edges = validEdges.map((edge): SeasonalFlowEdge => {
    const choice = edge.type === 'choice'
    const success = edge.type === 'success'
    const failure = edge.type === 'failure'
    const semanticColor = choice ? '#b88746' : success ? '#5f9f86' : failure ? '#a96872' : undefined
    return {
      id: `${edge.fromQuestId}->${edge.toQuestId}:${edge.type}`,
      source: edge.fromQuestId,
      target: edge.toQuestId,
      sourceHandle: failure ? 'failure-source' : undefined,
      targetHandle: failure ? 'failure-target' : undefined,
      type: edge.fromQuestId === edge.toQuestId ? 'seasonalSelf' : 'smoothstep',
      label: choice ? 'CHOICE' : success ? 'SUCCESS' : failure ? 'FAILURE' : undefined,
      labelStyle: semanticColor ? { fill: choice ? '#e0b36a' : success ? '#9bd8c0' : '#d8a2aa', fontWeight: 800, fontSize: 12 } : undefined,
      labelBgStyle: semanticColor ? { fill: '#241f18', fillOpacity: 0.95 } : undefined,
      labelBgPadding: semanticColor ? [6, 4] : undefined,
      labelBgBorderRadius: semanticColor ? 4 : undefined,
      style: semanticColor ? { stroke: semanticColor, strokeWidth: 2.4 } : undefined,
      markerEnd: semanticColor ? { type: 'arrowclosed', color: semanticColor } : { type: 'arrowclosed' },
      data: { type: edge.type, selfLoop: edge.fromQuestId === edge.toQuestId },
    }
  })
  return { nodes, edges }
}
