import type { Edge, Node } from '@xyflow/react'
import type { AcquisitionGraphEdge, AcquisitionGraphNode, AcquisitionMethod, AcquisitionPathResponse, QuestAcquisitionGraphNode } from '../api/types'

export type AcquisitionFlowNodeData = {
  graphNode: AcquisitionGraphNode
  acquisitionMethod: AcquisitionMethod
  onSelectQuest?: (nodeId: string) => void
  onHoverQuest?: (nodeId: string | null) => void
  onFocusQuest?: (nodeId: string | null) => void
}
export type AcquisitionFlowNode = Node<AcquisitionFlowNodeData, 'quest' | 'item' | 'acquisition'>
export type AcquisitionFlowEdgeData = { semanticType: AcquisitionGraphEdge['type']; requiredStatuses: string[] }
export type AcquisitionFlowEdge = Edge<AcquisitionFlowEdgeData, 'smoothstep'>

const nodeType = (node: AcquisitionGraphNode): AcquisitionFlowNode['type'] => node.nodeType === 'Quest' ? 'quest' : node.nodeType === 'Item' ? 'item' : 'acquisition'

/** Uses backend topology verbatim and backend quest depth only to assign visual layers. */
export function toAcquisitionFlowGraph(response: AcquisitionPathResponse): { nodes: AcquisitionFlowNode[]; edges: AcquisitionFlowEdge[] } {
  const unique = new Map<string, AcquisitionGraphNode>()
  for (const node of response.nodes) if (!unique.has(node.id)) unique.set(node.id, node)
  const questNodes = [...unique.values()].filter((node): node is QuestAcquisitionGraphNode => node.nodeType === 'Quest')
  const maxQuestDepth = Math.max(0, ...questNodes.map((node) => node.dependencyDepth))
  const hasAcquisitionNode = [...unique.values()].some((node) => node.nodeType === 'TraderSale' || node.nodeType === 'TraderBarter' || node.nodeType === 'Craft')
  const acquisitionLayer = questNodes.length ? maxQuestDepth + 1 : 0
  const layerOf = (node: AcquisitionGraphNode): number => {
    if (node.nodeType === 'Quest') return maxQuestDepth - node.dependencyDepth
    if (node.nodeType === 'Item') return hasAcquisitionNode ? acquisitionLayer + 1 : questNodes.length ? maxQuestDepth + 1 : 0
    return acquisitionLayer
  }
  const layers = new Map<number, AcquisitionGraphNode[]>()
  for (const node of unique.values()) layers.set(layerOf(node), [...(layers.get(layerOf(node)) ?? []), node])
  const orderedLayers = [...layers.entries()].sort(([a], [b]) => a - b)
  for (const [, nodes] of orderedLayers) nodes.sort((a, b) => a.id.localeCompare(b.id))

  const incoming = new Map<string, string[]>(), outgoing = new Map<string, string[]>()
  for (const edge of response.edges) {
    incoming.set(edge.toNodeId, [...(incoming.get(edge.toNodeId) ?? []), edge.fromNodeId])
    outgoing.set(edge.fromNodeId, [...(outgoing.get(edge.fromNodeId) ?? []), edge.toNodeId])
  }
  const ranks = new Map<string, number>()
  const update = (nodes: AcquisitionGraphNode[]) => nodes.forEach((node, index) => ranks.set(node.id, index - (nodes.length - 1) / 2))
  for (const [, nodes] of orderedLayers) update(nodes)
  const sweep = (source: typeof orderedLayers, neighbors: Map<string, string[]>) => {
    for (const [, nodes] of source) {
      const previous = new Map(nodes.map((node, index) => [node.id, index]))
      const center = (node: AcquisitionGraphNode) => {
        const values = (neighbors.get(node.id) ?? []).flatMap((id) => ranks.has(id) ? [ranks.get(id)!] : [])
        return values.length ? values.reduce((sum, value) => sum + value, 0) / values.length : ranks.get(node.id)!
      }
      nodes.sort((a, b) => center(a) - center(b) || previous.get(a.id)! - previous.get(b.id)!)
      update(nodes)
    }
  }
  for (let pass = 0; pass < 4; pass++) { sweep(orderedLayers, incoming); sweep([...orderedLayers].reverse(), outgoing) }

  const nodes: AcquisitionFlowNode[] = orderedLayers.flatMap(([layer, layerNodes]) => layerNodes.map((graphNode, index) => ({
    id: graphNode.id,
    type: nodeType(graphNode),
    position: { x: (index - (layerNodes.length - 1) / 2) * 360, y: layer * 250 },
    data: { graphNode, acquisitionMethod: response.acquisitionMethod },
  })))
  const edgeColors: Record<AcquisitionGraphEdge['type'], string> = { QuestPrerequisite: '#93a39a', QuestUnlocksAcquisition: '#d7aa54', AcquisitionProducesItem: '#50d6a0', QuestRewardsItem: '#65c7ff', QuestProvidesStartItem: '#b99cff' }
  const labels: Partial<Record<AcquisitionGraphEdge['type'], string>> = { QuestRewardsItem: 'Quest reward', QuestProvidesStartItem: 'Provided at quest start' }
  const edges: AcquisitionFlowEdge[] = [...response.edges].sort((a, b) => a.id.localeCompare(b.id)).map((edge) => ({
    id: edge.id, source: edge.fromNodeId, target: edge.toNodeId, type: 'smoothstep',
    markerEnd: { type: 'arrowclosed', color: edgeColors[edge.type] },
    style: { stroke: edgeColors[edge.type], strokeWidth: edge.type === 'QuestPrerequisite' ? 2 : 3 },
    label: labels[edge.type], labelStyle: { fill: '#e9eee9', fontWeight: 700 }, labelBgStyle: { fill: '#151b18', fillOpacity: .9 },
    data: { semanticType: edge.type, requiredStatuses: [...edge.requiredStatuses] },
  }))
  return { nodes, edges }
}
