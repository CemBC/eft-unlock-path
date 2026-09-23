import type { Edge, Node } from '@xyflow/react'
import type { AcquisitionGraphEdge, AcquisitionGraphNode, AcquisitionMethod, AcquisitionPathResponse, QuestAcquisitionGraphNode } from '../api/types'

export type AcquisitionFlowNodeData = {
  graphNode: AcquisitionGraphNode
  acquisitionMethod: AcquisitionMethod
  onSelectQuest?: (nodeId: string) => void
  onHoverQuest?: (nodeId: string | null) => void
  onFocusQuest?: (nodeId: string | null) => void
}
export type AcquisitionFlowNode = Node<AcquisitionFlowNodeData, 'quest' | 'item'>
export type AcquisitionFlowEdgeData = { semanticType: AcquisitionGraphEdge['type']; requiredStatuses: string[] }
export type AcquisitionFlowEdge = Edge<AcquisitionFlowEdgeData, 'straight'>

const nodeType = (node: AcquisitionGraphNode): AcquisitionFlowNode['type'] => node.nodeType === 'Quest' ? 'quest' : 'item'

/** Collapses backend acquisition entities into the selected item presentation node. */
export function toAcquisitionFlowGraph(response: AcquisitionPathResponse): { nodes: AcquisitionFlowNode[]; edges: AcquisitionFlowEdge[] } {
  const unique = new Map<string, AcquisitionGraphNode>()
  for (const node of response.nodes) if ((node.nodeType === 'Quest' || node.nodeType === 'Item') && !unique.has(node.id)) unique.set(node.id, node)
  const questNodes = [...unique.values()].filter((node): node is QuestAcquisitionGraphNode => node.nodeType === 'Quest')
  const maxQuestDepth = Math.max(0, ...questNodes.map((node) => node.dependencyDepth))
  const layerOf = (node: AcquisitionGraphNode): number => {
    if (node.nodeType === 'Quest') return maxQuestDepth - node.dependencyDepth
    return questNodes.length ? maxQuestDepth + 1 : 0
  }
  const layers = new Map<number, AcquisitionGraphNode[]>()
  for (const node of unique.values()) layers.set(layerOf(node), [...(layers.get(layerOf(node)) ?? []), node])
  const orderedLayers = [...layers.entries()].sort(([a], [b]) => a - b)
  for (const [, nodes] of orderedLayers) nodes.sort((a, b) => a.id.localeCompare(b.id))

  const incoming = new Map<string, string[]>(), outgoing = new Map<string, string[]>()
  const itemNode = [...unique.values()].find((node) => node.nodeType === 'Item')
  const acquisitionIds = new Set(response.nodes.filter((node) => node.nodeType !== 'Quest' && node.nodeType !== 'Item').map((node) => node.id))
  const collapsedEdges = response.edges.flatMap((edge): AcquisitionGraphEdge[] => {
    if (edge.type === 'AcquisitionProducesItem') return []
    if (edge.type === 'QuestUnlocksAcquisition' && acquisitionIds.has(edge.toNodeId) && itemNode) {
      return [{ ...edge, id: `collapsed:${edge.id}`, toNodeId: itemNode.id }]
    }
    return unique.has(edge.fromNodeId) && unique.has(edge.toNodeId) ? [edge] : []
  })
  for (const edge of collapsedEdges) {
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
  const edgeColors: Record<AcquisitionGraphEdge['type'], string> = { QuestPrerequisite: '#d0ddd5', QuestUnlocksAcquisition: '#56e6ad', AcquisitionProducesItem: '#56e6ad', QuestRewardsItem: '#56e6ad', QuestProvidesStartItem: '#56e6ad' }
  const edges: AcquisitionFlowEdge[] = [...collapsedEdges].sort((a, b) => a.id.localeCompare(b.id)).map((edge) => ({
    id: edge.id, source: edge.fromNodeId, target: edge.toNodeId, type: 'straight',
    markerEnd: { type: 'arrowclosed', color: edgeColors[edge.type], width: 26, height: 26 },
    style: { stroke: edgeColors[edge.type], strokeWidth: edge.type === 'QuestPrerequisite' ? 3 : 4 },
    data: { semanticType: edge.type, requiredStatuses: [...edge.requiredStatuses] },
  }))
  return { nodes, edges }
}
