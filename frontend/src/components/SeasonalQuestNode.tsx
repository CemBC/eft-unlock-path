import { Handle, Position, type NodeProps } from '@xyflow/react'
import type { SeasonalFlowNode } from '../graph/toSeasonalFlowGraph'

export function SeasonalQuestNode({ id, data, selected }: NodeProps<SeasonalFlowNode>) {
  const quest = data.quest
  return <div className="quest-node-shell">
    <Handle type="target" position={Position.Left} aria-label="Previous quest input" />
    <Handle id="failure-target" type="target" position={Position.Top} className="seasonal-failure-handle" aria-label="Failure relationship input" />
    <button type="button" className={`quest-flow-node seasonal-quest-node nodrag${selected ? ' selected' : ''}`}
      aria-label={`${quest.name}, seasonal quest${quest.trader ? `, trader ${quest.trader}` : ', trader unknown'}`}
      aria-pressed={selected}
      onClick={(event) => { event.stopPropagation(); data.onSelect?.(id) }}
      onKeyDown={(event) => { if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); data.onSelect?.(id) } }}
      onMouseEnter={() => data.onHover?.(id)} onMouseLeave={() => data.onHover?.(null)}
      onFocus={() => data.onFocus?.(id)} onBlur={() => data.onFocus?.(null)}>
      <span className="node-kind">Seasonal quest</span>
      <strong>{quest.name}</strong>
      <span className="quest-node-trader seasonal-node-trader">{quest.trader?.imageUrl && <img src={quest.trader.imageUrl} alt="" loading="lazy" />}{quest.trader?.name ?? 'Trader —'}</span>
      <div className="quest-node-badges">
        <span>{quest.objectives.length} objective{quest.objectives.length === 1 ? '' : 's'}</span>
        <span>{quest.rewards.length} reward{quest.rewards.length === 1 ? '' : 's'}</span>
      </div>
    </button>
    <Handle type="source" position={Position.Right} aria-label="Next quest output" />
    <Handle id="failure-source" type="source" position={Position.Bottom} className="seasonal-failure-handle" aria-label="Failure relationship output" />
  </div>
}
