import { Handle, Position, type NodeProps } from '@xyflow/react'
import type { QuestFlowNode } from '../graph/toFlowGraph'

export function QuestNode({ data, selected }: NodeProps<QuestFlowNode>) {
  return (
    <button type="button" className={`quest-flow-node nodrag${data.isUnlockTask ? ' unlock-task' : ''}${selected ? ' selected' : ''}`} aria-label={`${data.label}${data.isUnlockTask ? ', unlock task' : ''}`} aria-pressed={selected}>
      <Handle type="target" position={Position.Left} aria-label="Prerequisite input" />
      <strong>{data.label}</strong>
      <div className="quest-node-badges">
        {data.minPlayerLevel !== null && <span>Player Lv {data.minPlayerLevel}</span>}
        {data.traderName && <span>{data.traderName}</span>}
        {data.hasTraderRequirements && <span aria-label="Trader requirements exist">Trader req.</span>}
        {data.isUnlockTask && <span className="unlock-badge">UNLOCK QUEST</span>}
      </div>
      <Handle type="source" position={Position.Right} aria-label="Dependent quest output" />
    </button>
  )
}
