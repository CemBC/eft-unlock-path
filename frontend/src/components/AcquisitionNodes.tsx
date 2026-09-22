import { Handle, Position, type NodeProps } from '@xyflow/react'
import type { AcquisitionFlowNode } from '../graph/toAcquisitionFlowGraph'
import { acquisitionLabel, acquisitionTypeLabel, minimumPlayerLevel } from './acquisitionPresentation'

export function AcquisitionQuestNode({ id, data, selected }: NodeProps<AcquisitionFlowNode>) {
  if (data.graphNode.nodeType !== 'Quest') return null
  const task = data.graphNode.quest
  const level = minimumPlayerLevel(task.minPlayerLevel)
  const traderRequirementCount = task.traderRequirements.length
  const additionalGateCount = task.additionalRequirements.globalVariableRequirements.length + task.additionalRequirements.dialogueRequirements.length
  return <div className="acquisition-node-shell quest-shell">
    <Handle type="target" position={Position.Top} aria-label="Prerequisite input" />
    <button type="button" className={`acquisition-quest-node nodrag${task.isUnlockTask ? ' root-quest' : ''}${selected ? ' selected' : ''}`}
      aria-label={`${task.name}, quest${task.isUnlockTask ? ', acquisition quest' : ''}${level ? `, player ${level.toLowerCase()}` : ''}`} aria-pressed={selected}
      onClick={(event) => { event.stopPropagation(); data.onSelectQuest?.(id) }}
      onKeyDown={(event) => { if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); data.onSelectQuest?.(id) } }}
      onMouseEnter={() => data.onHoverQuest?.(id)} onMouseLeave={() => data.onHoverQuest?.(null)} onFocus={() => data.onFocusQuest?.(id)} onBlur={() => data.onFocusQuest?.(null)}>
      <span className="node-kind">Quest</span><strong>{task.name}</strong>
      {task.trader && <span className="node-trader-line">{task.trader.imageUrl && <img src={task.trader.imageUrl} alt="" />}<span>{task.trader.name}</span></span>}
      <span className="node-badges">{level && <span>{level}</span>}{traderRequirementCount > 0 && <span>{traderRequirementCount} trader req.</span>}{additionalGateCount > 0 && <span>{additionalGateCount} extra gate{additionalGateCount === 1 ? '' : 's'}</span>}</span>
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
      <div><span className="node-kind">Selected item</span><strong>{item.name}</strong>{item.shortName && <span className="node-subtitle">{item.shortName}</span>}<span className={`result-method-badge ${data.acquisitionMethod.type.toLowerCase()}`}>{acquisitionLabel(data.acquisitionMethod)}</span></div>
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
      <span className="node-kind">Acquisition step</span>
      <strong>{acquisitionTypeLabel(node.nodeType)}</strong>
      {node.nodeType === 'TraderSale' && <span className="node-subtitle">{node.acquisition.trader.name} LL{node.acquisition.minTraderLevel} · {node.acquisition.price === null ? 'Price not listed' : `${node.acquisition.price} ${node.acquisition.currencyItem.shortName ?? node.acquisition.currencyItem.name}`}</span>}
      {node.nodeType === 'TraderBarter' && <><span className="node-subtitle">{node.acquisition.trader.name} LL{node.acquisition.minTraderLevel}</span><span className="node-cost-preview">{node.acquisition.costs.map((cost) => `${cost.quantity}× ${cost.item.shortName ?? cost.item.name}`).join(' · ')}</span></>}
      {node.nodeType === 'Craft' && <span className="node-subtitle">{node.acquisition.station.name} level {node.acquisition.stationLevel} · {node.acquisition.inputs.length} input{node.acquisition.inputs.length === 1 ? '' : 's'}</span>}
      {method.hasQuestPath && <span className="quest-path-badge">Unlocked by quest</span>}
    </article>
    <Handle type="source" position={Position.Bottom} aria-label="Item output" />
  </div>
}
