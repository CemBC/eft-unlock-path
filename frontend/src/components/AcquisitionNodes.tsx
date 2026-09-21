import { Handle, Position, type NodeProps } from '@xyflow/react'
import type { AcquisitionFlowNode } from '../graph/toAcquisitionFlowGraph'
import { acquisitionTypeLabel } from './acquisitionPresentation'

export function AcquisitionQuestNode({ id, data, selected }: NodeProps<AcquisitionFlowNode>) {
  if (data.graphNode.nodeType !== 'Quest') return null
  const task = data.graphNode.quest
  return <div className="acquisition-node-shell quest-shell">
    <Handle type="target" position={Position.Top} aria-label="Prerequisite input" />
    <button type="button" className={`acquisition-quest-node nodrag${task.isUnlockTask ? ' root-quest' : ''}${selected ? ' selected' : ''}`}
      aria-label={`${task.name}, quest${task.isUnlockTask ? ', acquisition quest' : ''}${task.minPlayerLevel !== null ? `, player level ${task.minPlayerLevel}` : ''}`} aria-pressed={selected}
      onClick={(event) => { event.stopPropagation(); data.onSelectQuest?.(id) }}
      onKeyDown={(event) => { if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); data.onSelectQuest?.(id) } }}
      onMouseEnter={() => data.onHoverQuest?.(id)} onMouseLeave={() => data.onHoverQuest?.(null)} onFocus={() => data.onFocusQuest?.(id)} onBlur={() => data.onFocusQuest?.(null)}>
      <span className="node-kind">Quest</span><strong>{task.name}</strong>
      {task.trader && <span className="node-subtitle">{task.trader.name}</span>}
      <span className="node-badges">{task.minPlayerLevel !== null && <span>Lv {task.minPlayerLevel}</span>}{task.hasTraderRequirements && <span>Trader req.</span>}{task.additionalRequirements.hasAdditionalGates && <span>Extra gates</span>}</span>
    </button>
    <Handle type="source" position={Position.Bottom} aria-label="Quest output" />
  </div>
}

export function ItemTargetNode({ data }: NodeProps<AcquisitionFlowNode>) {
  if (data.graphNode.nodeType !== 'Item') return null
  const item = data.graphNode.item
  return <div className="acquisition-node-shell item-shell">
    <Handle type="target" position={Position.Top} aria-label="Acquisition input" />
    <article className="item-target-node" aria-label={`Selected item: ${item.name}`}>
      {item.iconUrl ? <img src={item.iconUrl} alt="" /> : <span className="item-image-placeholder" aria-hidden="true">◆</span>}
      <div><span className="node-kind">Selected item</span><strong>{item.name}</strong>{item.shortName && <span className="node-subtitle">{item.shortName}</span>}</div>
    </article>
  </div>
}

export function AcquisitionNode({ data }: NodeProps<AcquisitionFlowNode>) {
  const node = data.graphNode
  if (node.nodeType === 'Item' || node.nodeType === 'Quest') return null
  const method = node.acquisition
  return <div className="acquisition-node-shell method-shell">
    <Handle type="target" position={Position.Top} aria-label="Quest input" />
    <article className={`acquisition-method-node ${node.nodeType.toLowerCase()}`} aria-label={`${acquisitionTypeLabel(node.nodeType)} acquisition`}>
      <span className="node-kind">{acquisitionTypeLabel(node.nodeType)}</span>
      {node.nodeType === 'TraderSale' && <><strong>{node.acquisition.trader.name} LL{node.acquisition.minTraderLevel}</strong><span className="node-subtitle">{node.acquisition.price === null ? 'Price not listed' : `${node.acquisition.price} ${node.acquisition.currencyItem.shortName ?? node.acquisition.currencyItem.name}`}</span></>}
      {node.nodeType === 'TraderBarter' && <><strong>{node.acquisition.trader.name} LL{node.acquisition.minTraderLevel}</strong><span className="node-subtitle">{node.acquisition.costs.length} barter cost{node.acquisition.costs.length === 1 ? '' : 's'}</span></>}
      {node.nodeType === 'Craft' && <><strong>{node.acquisition.station.name} level {node.acquisition.stationLevel}</strong><span className="node-subtitle">Produces {node.acquisition.outputQuantity}</span></>}
      {method.hasQuestPath && <span className="quest-path-badge">Quest-linked</span>}
    </article>
    <Handle type="source" position={Position.Bottom} aria-label="Item output" />
  </div>
}
