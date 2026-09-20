import type { Edge, Node } from '@xyflow/react'
import type { QuestGraphEdge, QuestGraphNode, UnlockPathResponse } from '../api/types'

export type QuestFlowNodeData = {
  task: QuestGraphNode
  label: string
  isUnlockTask: boolean
  hasTraderRequirements: boolean
  minPlayerLevel: number | null
  traderName: string | null
}

export type QuestFlowEdgeData = { requiredStatuses: string[] }
export type QuestFlowNode = Node<QuestFlowNodeData, 'quest'>
export type QuestFlowEdge = Edge<QuestFlowEdgeData, 'smoothstep'>

function compareTaskIds(left: string, right: string): number {
  try {
    const a = BigInt(left)
    const b = BigInt(right)
    return a < b ? -1 : a > b ? 1 : 0
  } catch {
    return left.localeCompare(right)
  }
}

/** Maps backend topology directly; dependencyDepth is only used to place layers. */
export function toFlowGraph(response: UnlockPathResponse): { nodes: QuestFlowNode[]; edges: QuestFlowEdge[] } {
  const uniqueTasks = new Map<string, QuestGraphNode>()
  for (const task of response.graph.nodes) {
    if (!uniqueTasks.has(task.id)) uniqueTasks.set(task.id, task)
  }

  const tasksByDepth = new Map<number, QuestGraphNode[]>()
  for (const task of uniqueTasks.values()) {
    const layer = tasksByDepth.get(task.dependencyDepth) ?? []
    layer.push(task)
    tasksByDepth.set(task.dependencyDepth, layer)
  }

  const maxDepth = Math.max(0, ...tasksByDepth.keys())
  const nodes: QuestFlowNode[] = []
  for (const [depth, tasks] of [...tasksByDepth.entries()].sort(([a], [b]) => a - b)) {
    tasks.sort((a, b) => compareTaskIds(a.id, b.id))
    const layerHeight = tasks.length * 170
    tasks.forEach((task, index) => {
      nodes.push({
        id: task.id,
        type: 'quest',
        position: { x: (maxDepth - depth) * 340, y: index * 170 - layerHeight / 2 },
        data: {
          task,
          label: task.name,
          isUnlockTask: task.isUnlockTask,
          hasTraderRequirements: task.hasTraderRequirements,
          minPlayerLevel: task.minPlayerLevel,
          traderName: task.trader?.name ?? null,
        },
      })
    })
  }

  const edges: QuestFlowEdge[] = response.graph.edges.map((edge: QuestGraphEdge) => ({
    id: `${edge.fromTaskId}->${edge.toTaskId}`,
    source: edge.fromTaskId,
    target: edge.toTaskId,
    type: 'smoothstep',
    markerEnd: { type: 'arrowclosed' },
    data: { requiredStatuses: [...edge.requiredStatuses] },
  }))

  return { nodes, edges }
}
