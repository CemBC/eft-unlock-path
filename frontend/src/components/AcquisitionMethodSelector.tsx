import type { AcquisitionMethod } from '../api/types'
import { acquisitionLabel, acquisitionSummary } from './acquisitionPresentation'

export function AcquisitionMethodSelector({ methods, selectedMethodId, onSelect }: { methods: AcquisitionMethod[]; selectedMethodId: string | null; onSelect: (method: AcquisitionMethod) => void }) {
  return (
    <fieldset className="method-selector">
      <legend>Acquisition method</legend>
      <div className="method-options">
        {methods.map((method) => <label className={`method-option${selectedMethodId === method.id ? ' selected' : ''}`} key={method.id}>
          <input type="radio" name="acquisition-method" value={method.id} checked={selectedMethodId === method.id} onChange={() => onSelect(method)} />
          <span><strong>{acquisitionLabel(method)}</strong><small>{acquisitionSummary(method)}</small></span>
          {method.hasQuestPath && <span className="quest-path-badge">Quest path</span>}
        </label>)}
      </div>
    </fieldset>
  )
}

export function AcquisitionMethodDetails({ method }: { method: AcquisitionMethod }) {
  return <section className="method-details" aria-label="Selected acquisition details">
    <div><p className="eyebrow">Selected method</p><h2>{acquisitionLabel(method)}</h2><p>{acquisitionSummary(method)}</p></div>
    {method.type === 'TraderSale' && <dl><dt>Output</dt><dd>{method.outputQuantity}</dd>{method.buyLimit !== null && <><dt>Buy limit</dt><dd>{method.buyLimit}</dd></>}{method.restockAmount !== null && <><dt>Restock amount</dt><dd>{method.restockAmount}</dd></>}</dl>}
    {method.type === 'TraderBarter' && <div><strong>Barter costs</strong><ul>{method.costs.map((cost, index) => <li key={`${cost.item.id}:${index}`}>{cost.quantity} × {cost.item.name}</li>)}</ul></div>}
    {method.type === 'Craft' && <div><dl><dt>Output</dt><dd>{method.outputQuantity}</dd>{method.durationSeconds !== null && <><dt>Duration</dt><dd>{method.durationSeconds} seconds</dd></>}</dl><strong>Craft inputs</strong><ul>{method.inputs.map((input, index) => <li key={`${input.item.id}:${index}`}>{input.quantity} × {input.item.name}</li>)}</ul></div>}
    {(method.type === 'QuestCompletionReward' || method.type === 'QuestStartItem') && <dl><dt>Source quest</dt><dd>{method.sourceTask.name}</dd><dt>Reward state</dt><dd>{method.rewardState}</dd><dt>Quantity</dt><dd>{method.quantity}</dd></dl>}
  </section>
}
