import type { Edge, Node } from '@xyflow/react'
import type { QuestGraphEdge, QuestGraphNode, UnlockPathResponse } from '../api/types'

export type QuestFlowNodeData = {
  task: QuestGraphNode
  label: string
  isUnlockTask: boolean
  hasTraderRequirements: boolean
  minPlayerLevel: number | null
  traderName: string | null
  onSelect?: (taskId: string) => void
  onHover?: (taskId: string | null) => void
  onFocus?: (taskId: string | null) => void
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
    return left < right ? -1 : left > right ? 1 : 0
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

  const layers = [...tasksByDepth.entries()].sort(([a], [b]) => a - b)
  for (const [, tasks] of layers) tasks.sort((a, b) => compareTaskIds(a.id, b.id))

  // Only direct returned edges inform visual ordering, including edges that skip
  // layers. No traversal or depth calculation takes place here.
  const prerequisites = new Map<string, string[]>()
  const dependents = new Map<string, string[]>()
  for (const edge of response.graph.edges) {
    prerequisites.set(edge.toTaskId, [...(prerequisites.get(edge.toTaskId) ?? []), edge.fromTaskId])
    dependents.set(edge.fromTaskId, [...(dependents.get(edge.fromTaskId) ?? []), edge.toTaskId])
  }
  const ranks = new Map<string, number>()
  const updateRanks = (tasks: QuestGraphNode[]) => tasks.forEach((task, index) => ranks.set(task.id, index - (tasks.length - 1) / 2))
  for (const [, tasks] of layers) updateRanks(tasks)
  const sweep = (orderedLayers: typeof layers, neighbors: Map<string, string[]>) => {
    for (const [, tasks] of orderedLayers) {
      const previous = new Map(tasks.map((task, index) => [task.id, index]))
      const centers = new Map(tasks.map((task) => {
        const positions = (neighbors.get(task.id) ?? []).flatMap((id) => ranks.has(id) ? [ranks.get(id)!] : [])
        return [task.id, positions.length ? positions.reduce((sum, rank) => sum + rank, 0) / positions.length : ranks.get(task.id)!]
      }))
      tasks.sort((a, b) => centers.get(a.id)! - centers.get(b.id)! || previous.get(a.id)! - previous.get(b.id)!)
      updateRanks(tasks)
    }
  }
  for (let pass = 0; pass < 4; pass++) {
    sweep(layers, dependents)
    sweep([...layers].reverse(), prerequisites)
  }

  const maxDepth = Math.max(0, ...tasksByDepth.keys())
  const nodes: QuestFlowNode[] = []
  for (const [depth, tasks] of layers) {
    tasks.forEach((task, index) => {
      nodes.push({
        id: task.id,
        type: 'quest',
        // Matches the bounded card dimensions in styles.css: 280 x 180 px.
        position: { x: (maxDepth - depth) * 400, y: (index - (tasks.length - 1) / 2) * 230 },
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
