import { Handle, Position, type NodeProps } from '@xyflow/react'
import type { QuestFlowNode } from '../graph/toFlowGraph'

export function QuestNode({ id, data, selected }: NodeProps<QuestFlowNode>) {
  return (
    <div className="quest-node-shell">
      <Handle type="target" position={Position.Left} aria-label="Prerequisite input" />
      <button type="button" className={`quest-flow-node nodrag${data.isUnlockTask ? ' unlock-task' : ''}${selected ? ' selected' : ''}`}
        aria-label={`${data.label}${data.isUnlockTask ? ', unlock task' : ''}${data.minPlayerLevel !== null ? `, player level ${data.minPlayerLevel}` : ''}${data.hasTraderRequirements ? ', has trader requirements' : ''}${data.task.additionalRequirements.hasAdditionalGates ? ', has additional gates' : ''}`} aria-pressed={selected}
        onClick={(event) => { event.stopPropagation(); data.onSelect?.(id) }}
        onKeyDown={(event) => { if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); data.onSelect?.(id) } }}
        onMouseEnter={() => data.onHover?.(id)} onMouseLeave={() => data.onHover?.(null)}
        onFocus={() => data.onFocus?.(id)} onBlur={() => data.onFocus?.(null)}>
      <strong>{data.label}</strong>
      {data.traderName && <span className="quest-node-trader">{data.traderName}</span>}
      <div className="quest-node-badges">
        {data.minPlayerLevel !== null && <span>Player Lv {data.minPlayerLevel}</span>}
        {data.hasTraderRequirements && <span aria-label="Trader requirements exist">Trader req.</span>}
        {data.task.additionalRequirements.hasAdditionalGates && <span>Additional gates</span>}
        {data.isUnlockTask && <span className="unlock-badge">UNLOCK QUEST</span>}
      </div>
      </button>
      <Handle type="source" position={Position.Right} aria-label="Dependent quest output" />
    </div>
  )
}
