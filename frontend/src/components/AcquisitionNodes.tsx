import { useState } from 'react'
import { Handle, Position, type NodeProps } from '@xyflow/react'
import type { AcquisitionMethod, AcquisitionRequirement } from '../api/types'
import type { AcquisitionFlowNode } from '../graph/toAcquisitionFlowGraph'
import { acquisitionLabel, formatCraftDuration, minimumPlayerLevel, shouldDisplayRestock } from './acquisitionPresentation'
import { LoyaltyLevelIcon } from './LoyaltyLevelIcon'

function QuantityRows({ values }: { values: AcquisitionRequirement[] }) {
  return <ul className="final-node-costs">{values.map((value, index) => <li key={`${value.item.id}:${index}`}>
    {value.item.iconUrl && <img src={value.item.iconUrl} alt="" />}
    <span><b className="quantity-value">{value.quantity.toLocaleString('en-US')} ×</b> {value.item.name}</span>
  </li>)}</ul>
}

function AcquisitionDetails({ method }: { method: AcquisitionMethod }) {
  if (method.type === 'TraderSale') return <div className="final-acquisition-details">
    <span className="final-node-trader"><strong>{method.trader.name}</strong><LoyaltyLevelIcon level={method.minTraderLevel} /></span>
    <b className="final-node-price currency-value">{method.price === null ? 'Price not listed' : `${method.price.toLocaleString('en-US')} ${method.currencyItem.shortName ?? method.currencyItem.name}`}</b>
    <div className="final-node-constraints">{method.buyLimit !== null && <span>Buy limit: <b className="quantity-value">{method.buyLimit.toLocaleString('en-US')}</b></span>}{shouldDisplayRestock(method.restockAmount) && <span>Restock: <b className="quantity-value">{method.restockAmount.toLocaleString('en-US')}</b></span>}{method.outputQuantity !== 1 && <span>Quantity: <b className="quantity-value">{method.outputQuantity.toLocaleString('en-US')}</b></span>}</div>
  </div>
  if (method.type === 'TraderBarter') return <div className="final-acquisition-details">
    <span className="final-node-trader"><strong>{method.trader.name}</strong><LoyaltyLevelIcon level={method.minTraderLevel} /></span>
    {method.costs.length > 0 && <><b className="final-node-section-label">Requires</b><QuantityRows values={method.costs} /></>}
    <div className="final-node-constraints">{method.buyLimit !== null && <span>Buy limit: <b className="quantity-value">{method.buyLimit.toLocaleString('en-US')}</b></span>}{shouldDisplayRestock(method.restockAmount) && <span>Restock: <b className="quantity-value">{method.restockAmount.toLocaleString('en-US')}</b></span>}</div>
  </div>
  if (method.type === 'Craft') return <div className="final-acquisition-details">
    <strong>{method.station.name}</strong><span>Station level <b className="level-value">{method.stationLevel}</b></span>
    {method.durationSeconds !== null && <span>Duration: <b className="duration-value">{formatCraftDuration(method.durationSeconds)}</b></span>}
    {method.inputs.length > 0 && <><b className="final-node-section-label">Requires</b><QuantityRows values={method.inputs} /></>}
  </div>
  if (method.type === 'QuestCompletionReward') return <div className="final-acquisition-details"><span>Reward from</span><strong>{method.sourceTask.name}</strong><span>Quantity: <b className="quantity-value">{method.quantity.toLocaleString('en-US')}</b></span></div>
  return <div className="final-acquisition-details"><span>Provided by</span><strong>{method.sourceTask.name}</strong><span>Quantity: <b className="quantity-value">{method.quantity.toLocaleString('en-US')}</b></span></div>
}

export function AcquisitionQuestNode({ id, data, selected }: NodeProps<AcquisitionFlowNode>) {
  const [active, setActive] = useState(false)
  if (data.graphNode.nodeType !== 'Quest') return null
  const task = data.graphNode.quest
  const level = minimumPlayerLevel(task.minPlayerLevel)
  const traderRequirementCount = task.traderRequirements.length
  const hasAdditionalGates = task.additionalRequirements.hasAdditionalGates
  return <div className="acquisition-node-shell quest-shell">
    <Handle type="target" position={Position.Top} aria-label="Prerequisite input" />
    <button type="button" className={`acquisition-quest-node nodrag${task.isUnlockTask ? ' root-quest' : ''}${selected ? ' selected' : ''}`}
      aria-label={`${task.name}, quest${task.isUnlockTask ? ', acquisition quest' : ''}${level ? `, player ${level.toLowerCase()}` : ''}`} aria-pressed={selected}
      onClick={(event) => { event.stopPropagation(); data.onSelectQuest?.(id) }}
      onKeyDown={(event) => { if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); data.onSelectQuest?.(id) } }}
      onMouseEnter={() => { setActive(true); data.onHoverQuest?.(id) }} onMouseLeave={() => { setActive(false); data.onHoverQuest?.(null) }}
      onFocus={() => { setActive(true); data.onFocusQuest?.(id) }} onBlur={() => { setActive(false); data.onFocusQuest?.(null) }}>
      <span className="node-kind">Quest</span><strong>{task.name}</strong>
      {task.trader && <span className="node-trader-line">{task.trader.imageUrl && <img src={task.trader.imageUrl} alt="" />}<span>{task.trader.name}</span></span>}
      <span className="node-badges">{level && <span>{level}</span>}{traderRequirementCount > 0 && <span>{traderRequirementCount} trader requirement{traderRequirementCount === 1 ? '' : 's'}</span>}</span>
    </button>
    {hasAdditionalGates && (active || selected) && <aside className="quest-gate-callout" role="note" aria-label="Additional requirement"><strong>Additional requirement</strong><span>This quest has an additional game-state requirement that is not described by the source data.</span></aside>}
    <Handle type="source" position={Position.Bottom} aria-label="Quest output" />
  </div>
}

export function ItemTargetNode({ data }: NodeProps<AcquisitionFlowNode>) {
  if (data.graphNode.nodeType !== 'Item') return null
  const item = data.graphNode.item
  const method = data.acquisitionMethod
  return <div className="acquisition-node-shell item-shell">
    <Handle type="target" position={Position.Top} aria-label="Acquisition input" />
    <article className="item-target-node" aria-label={`Selected item: ${item.name}`}>
      <div className="final-item-heading">{item.iconUrl ? <img src={item.iconUrl} alt="" /> : <span className="item-image-placeholder" aria-hidden="true">◆</span>}
        <div><strong>{item.name}</strong>{item.shortName && item.shortName !== item.name && <span className="node-subtitle">{item.shortName}</span>}</div>
      </div>
      <span className={`result-method-badge ${method.type.toLowerCase()}`}>{acquisitionLabel(method)}</span>
      {method.selectedItemRelation === 'AssembledPreset' && <div className="assembled-preset-summary">
        <span className="final-node-section-label">Receives assembled build</span>
        <span className="assembled-preset-item">{method.producedItem.iconUrl && <img src={method.producedItem.iconUrl} alt="" />}<strong>{method.producedItem.name}</strong></span>
        <span>Includes selected base weapon</span>
      </div>}
      <AcquisitionDetails method={method} />
    </article>
  </div>
}
