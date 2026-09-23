import type { AcquisitionMethod } from '../api/types'
import { acquisitionLabel, acquisitionSummary, formatCraftDuration, shouldDisplayRestock } from './acquisitionPresentation'
import { LoyaltyLevelIcon } from './LoyaltyLevelIcon'

export function AcquisitionMethodSelector({ methods, selectedMethodId, onSelect }: { methods: AcquisitionMethod[]; selectedMethodId: string | null; onSelect: (method: AcquisitionMethod) => void }) {
  return <fieldset className="method-selector">
    <legend>Acquisition method</legend>
    <div className="method-options">{methods.map((method) => {
      const loyaltyLevel = method.type === 'TraderSale' || method.type === 'TraderBarter' ? method.minTraderLevel : null
      return <label className={`method-option${selectedMethodId === method.id ? ' selected' : ''}`} key={method.id}>
        <input type="radio" name="acquisition-method" value={method.id} checked={selectedMethodId === method.id} onChange={() => onSelect(method)} />
        <span><strong>{acquisitionLabel(method)}</strong><small className="method-option-summary"><span>{acquisitionSummary(method)}</span>{loyaltyLevel !== null && <LoyaltyLevelIcon level={loyaltyLevel} />}</small></span>
        {method.hasQuestPath && <span className="quest-path-badge">Quest path</span>}
      </label>
    })}</div>
  </fieldset>
}

function MethodHeader({ method }: { method: AcquisitionMethod }) {
  return <div className="method-heading">
    <span className={`method-type-badge ${method.type.toLowerCase()}`}>{acquisitionLabel(method)}</span>
    <span className={`path-kind-badge ${method.hasQuestPath ? 'quest-linked' : 'direct'}`}>{method.hasQuestPath ? 'Quest-linked path' : 'No quest required'}</span>
  </div>
}

function QuantityList({ title, values }: { title: string; values: { item: { id: string; name: string; iconUrl: string | null }; quantity: number }[] }) {
  return <div className="acquisition-costs"><strong>{title}</strong><ul>{values.map((value, index) => <li key={`${value.item.id}:${index}`}>{value.item.iconUrl && <img src={value.item.iconUrl} alt="" />}<span><b>{value.quantity} ×</b> {value.item.name}</span></li>)}</ul></div>
}

export function AcquisitionMethodDetails({ method }: { method: AcquisitionMethod }) {
  return <section className="method-details" aria-label="Selected acquisition details">
    <MethodHeader method={method} />
    {method.type === 'TraderSale' && <>
      <p className="method-summary"><strong className="method-trader-summary">Buy from {method.trader.name} <LoyaltyLevelIcon level={method.minTraderLevel} /></strong>{method.taskUnlock && <> after <b>{method.taskUnlock.name}</b></>}</p>
      <dl className="acquisition-facts"><div><dt>Price</dt><dd className="currency-value">{method.price === null ? 'Not supplied by source' : `${method.price} ${method.currencyItem.shortName ?? method.currencyItem.name}`}</dd></div><div><dt>Output</dt><dd className="quantity-value">{method.outputQuantity}</dd></div><div><dt>Buy limit</dt><dd className="quantity-value">{method.buyLimit ?? 'Not listed'}</dd></div>{shouldDisplayRestock(method.restockAmount) && <div><dt>Restock</dt><dd className="quantity-value">{method.restockAmount}</dd></div>}</dl>
    </>}
    {method.type === 'TraderBarter' && <>
      <p className="method-summary"><strong className="method-trader-summary">Barter with {method.trader.name} <LoyaltyLevelIcon level={method.minTraderLevel} /></strong>{method.taskUnlock && <> after <b>{method.taskUnlock.name}</b></>}</p>
      <dl className="acquisition-facts"><div><dt>Output</dt><dd className="quantity-value">{method.outputQuantity}</dd></div><div><dt>Buy limit</dt><dd className="quantity-value">{method.buyLimit ?? 'Not listed'}</dd></div>{shouldDisplayRestock(method.restockAmount) && <div><dt>Restock</dt><dd className="quantity-value">{method.restockAmount}</dd></div>}</dl>
      <QuantityList title="Full barter cost" values={method.costs} />
    </>}
    {method.type === 'Craft' && <>
      <p className="method-summary"><strong>Craft at {method.station.name} level <span className="level-value">{method.stationLevel}</span></strong>{method.taskUnlock && <> after <b>{method.taskUnlock.name}</b></>}</p>
      <dl className="acquisition-facts"><div><dt>Output</dt><dd className="quantity-value">{method.outputQuantity}</dd></div><div><dt>Duration</dt><dd className="duration-value">{method.durationSeconds === null ? 'Not listed' : formatCraftDuration(method.durationSeconds)}</dd></div></dl>
      <QuantityList title="Craft inputs" values={method.inputs} />
    </>}
    {method.type === 'QuestCompletionReward' && <>
      <p className="method-summary provenance"><strong>Complete {method.sourceTask.name}</strong> to receive this item as a quest reward.</p>
      <dl className="acquisition-facts"><div><dt>Reward timing</dt><dd>Quest completion</dd></div><div><dt>Quantity</dt><dd className="quantity-value">{method.quantity}</dd></div></dl>
    </>}
    {method.type === 'QuestStartItem' && <>
      <p className="method-summary provenance"><strong>Start {method.sourceTask.name}</strong> to receive this quest-provided item.</p>
      <dl className="acquisition-facts"><div><dt>Provided</dt><dd>At quest start</dd></div><div><dt>Quantity</dt><dd className="quantity-value">{method.quantity}</dd></div></dl>
    </>}
  </section>
}
