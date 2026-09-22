import type { AcquisitionPathResponse, ItemSummary, QuestAcquisitionGraphNode, TaskObjectiveSummary } from '../api/types'
import { minimumPlayerLevel, traderRequirementLabel } from './acquisitionPresentation'

function safeWikiUrl(value: string | null): string | null {
  if (!value) return null
  try { const url = new URL(value); return url.protocol === 'https:' || url.protocol === 'http:' ? url.href : null } catch { return null }
}

const objectiveLabels: Record<string, string> = {
  shoot: 'Eliminate targets', findItem: 'Find an item', findQuestItem: 'Find a quest item', giveItem: 'Hand over an item', giveQuestItem: 'Hand over a quest item',
  visit: 'Visit a location', extract: 'Extract or survive', plantItem: 'Plant or place an item', taskStatus: 'Reach a quest status', traderLevel: 'Reach trader loyalty', traderStanding: 'Reach trader reputation',
}
const statusLabels: Record<string, string> = { complete: 'Completed', active: 'Started', failed: 'Failed' }

function displayValue(value: unknown): string | null {
  if (typeof value === 'string' && value.trim()) return value
  if (typeof value === 'number' || typeof value === 'boolean') return String(value)
  if (Array.isArray(value) && value.every((item) => typeof item === 'string')) return value.join(', ')
  return null
}

function Objective({ objective, items }: { objective: TaskObjectiveSummary; items: Map<string, ItemSummary> }) {
  const payload = typeof objective.rawPayload === 'object' && objective.rawPayload !== null && !Array.isArray(objective.rawPayload) ? objective.rawPayload as Record<string, unknown> : null
  const rawDescription = displayValue(payload?.description) ?? displayValue(payload?.name)
  const description = rawDescription && !/^[a-f0-9]{24}$/i.test(rawDescription) ? rawDescription : null
  const count = typeof payload?.count === 'number' ? payload.count : null
  const referencedIds = Array.isArray(payload?.items) ? payload.items.filter((value): value is string => typeof value === 'string') : typeof payload?.questItem === 'string' ? [payload.questItem] : []
  const objectiveItems = new Map(objective.referencedItems.map((item) => [item.tarkovId, item]))
  const names = referencedIds.map((id) => objectiveItems.get(id)?.name ?? items.get(id)?.name).filter((name): name is string => Boolean(name))
  const itemText = names.length ? names.join(' or ') : referencedIds.length === 1 ? 'the referenced item' : referencedIds.length > 1 ? 'a qualifying item' : 'the required item'
  const targets = displayValue(payload?.targetNames)
  const distance = typeof payload?.distance === 'object' && payload.distance !== null && !Array.isArray(payload.distance) ? payload.distance as Record<string, unknown> : null
  const summary = (() => {
    if (objective.type === 'giveItem' || objective.type === 'giveQuestItem') return `Hand over ${count ?? ''}${count !== null ? ' × ' : ''}${itemText}`
    if (objective.type === 'findItem' || objective.type === 'findQuestItem') return `Find ${count ?? ''}${count !== null ? ' × ' : ''}${itemText}`
    if (objective.type === 'plantItem' || objective.type === 'plantQuestItem') return `Plant ${count ?? ''}${count !== null ? ' × ' : ''}${itemText}`
    if (objective.type === 'shoot') return `Eliminate ${count ?? ''}${count !== null ? ' × ' : ''}${targets ?? 'target'}${distance && typeof distance.value === 'number' ? ` from ${displayValue(distance.compareMethod) ?? '>='} ${distance.value} m` : ''}`
    if (objective.type === 'extract') return `Extract successfully${count && count > 1 ? ` ${count} times` : ''}`
    if (objective.type === 'visit') return 'Visit the required location'
    return null
  })()
  const fields = payload ? [
    ['Target', payload.targetNames ?? payload.target], ['Location', payload.location], ['Found in raid', payload.foundInRaid], ['Required status', payload.statuses ?? payload.taskStatus], ['Optional', payload.optional],
  ].flatMap(([label, value]) => { const text = displayValue(value); return text === null ? [] : [[String(label), text]] }) : []
  return <li className="objective-card">
    <strong>{objectiveLabels[objective.type] ?? objective.type.replace(/([a-z])([A-Z])/g, '$1 $2')}</strong>
    <p>{description ?? summary ?? 'Complete this source-defined objective.'}</p>
    {fields.length > 0 && <dl>{fields.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>}
    <details><summary>Source objective details</summary><pre>{JSON.stringify(objective.rawPayload, null, 2)}</pre></details>
  </li>
}

function AcquisitionContext({ result, questId }: { result: AcquisitionPathResponse; questId: string }) {
  const method = result.acquisitionMethod
  const sourceTask = method.type === 'QuestCompletionReward' || method.type === 'QuestStartItem' ? method.sourceTask : method.taskUnlock
  if (sourceTask?.id !== questId) return null
  const item = <span className="context-item">{result.item.iconUrl && <img src={result.item.iconUrl} alt="" />}<b>{method.itemName}</b></span>
  if (method.type === 'QuestCompletionReward') return <section className="quest-context-card reward"><strong>Quest completion reward</strong><p>Completing {method.sourceTask.name} rewards {method.quantity} × {item}.</p></section>
  if (method.type === 'QuestStartItem') return <section className="quest-context-card start"><strong>Provided at quest start</strong><p>{item} is provided when {method.sourceTask.name} starts. Quantity: {method.quantity}.</p></section>
  if (method.type === 'TraderSale') return <section className="quest-context-card"><strong>Unlocks purchase</strong><p>Completing {sourceTask.name} unlocks {method.itemName} for purchase from {method.trader.name} LL{method.minTraderLevel}.</p></section>
  if (method.type === 'TraderBarter') return <section className="quest-context-card"><strong>Unlocks barter</strong><p>Completing {sourceTask.name} unlocks this barter from {method.trader.name} LL{method.minTraderLevel}. The barter costs remain separate requirements.</p></section>
  return <section className="quest-context-card"><strong>Unlocks craft</strong><p>Completing {sourceTask.name} unlocks this craft at {method.station.name} level {method.stationLevel}.</p></section>
}

function ItemGrants({ title, empty, values }: { title: string; empty: string; values: QuestAcquisitionGraphNode['completionRewards'] }) {
  return <section><h3>{title} <span className="section-count">{values.length}</span></h3>
    {values.length === 0 ? <p className="quiet">{empty}</p> : <ul className="quest-item-list">{values.map((grant, index) => <li key={`${grant.item.id}:${index}`}>
      {grant.item.iconUrl && <img src={grant.item.iconUrl} alt="" />}<span><strong>{grant.item.name}</strong><small>{grant.quantity} ×</small></span>
    </li>)}</ul>}
  </section>
}

export function AcquisitionQuestDetails({ node, result, onClose }: { node: QuestAcquisitionGraphNode | undefined; result: AcquisitionPathResponse; onClose: () => void }) {
  const quest = node?.quest
  const nodes = new Map(result.nodes.map((item) => [item.id, item]))
  const prerequisites = node ? result.edges.filter((edge) => edge.type === 'QuestPrerequisite' && edge.toNodeId === node.id) : []
  const wikiUrl = safeWikiUrl(quest?.wikiUrl ?? null)
  const level = minimumPlayerLevel(quest?.minPlayerLevel ?? null)
  const itemLookup = new Map<string, ItemSummary>([[result.item.tarkovId, result.item]])
  const method = result.acquisitionMethod
  if (method.type === 'TraderSale') itemLookup.set(method.currencyItem.tarkovId, method.currencyItem)
  if (method.type === 'TraderBarter') method.costs.forEach((cost) => itemLookup.set(cost.item.tarkovId, cost.item))
  if (method.type === 'Craft') method.inputs.forEach((input) => itemLookup.set(input.item.tarkovId, input.item))
  return <aside className="quest-details acquisition-details" aria-label="Quest details" aria-live="polite">
    {!node || !quest ? <><h2>Quest details</h2><p className="quiet">Select a quest node to pin its requirements and objectives here.</p></> : <>
      <div className="detail-heading"><div><p className="eyebrow">Quest guide</p><h2>{quest.name}</h2></div><button type="button" className="icon-button" onClick={onClose} aria-label="Close quest details">×</button></div>
      <AcquisitionContext result={result} questId={quest.id} />
      <section className="quest-overview" aria-labelledby="quest-overview-heading"><h3 id="quest-overview-heading">Overview</h3><dl><div><dt>Trader / giver</dt><dd className="quest-trader">{quest.trader?.imageUrl && <img src={quest.trader.imageUrl} alt="" />}{quest.trader?.name ?? 'Not listed'}</dd></div><div><dt>Minimum player level</dt><dd>{level ?? 'Not specified by the structured source'}</dd></div></dl></section>

      <section aria-labelledby="trader-requirements-heading"><h3 id="trader-requirements-heading">Trader requirements <span className="section-count">{quest.traderRequirements.length}</span></h3>
        {quest.traderRequirements.length === 0 ? <p className="quiet">No trader requirements listed.</p> : <ul className="requirement-list">{quest.traderRequirements.map((requirement, index) => <li key={requirement.sourceRequirementId ?? index}><strong>{requirement.trader.name}</strong><span>{traderRequirementLabel(requirement.type)} {requirement.compareMethod} {requirement.value}</span></li>)}</ul>}
      </section>

      <section aria-labelledby="prerequisites-heading"><h3 id="prerequisites-heading">Prerequisite quests <span className="section-count">{prerequisites.length}</span></h3>
        {prerequisites.length === 0 ? <p className="quiet">No explicit prerequisite quests in this path.</p> : <ul className="requirement-list">{prerequisites.map((edge) => { const source = nodes.get(edge.fromNodeId); return <li key={edge.id}><strong>{source?.nodeType === 'Quest' ? source.quest.name : edge.fromNodeId}</strong><span>{edge.requiredStatuses.length ? edge.requiredStatuses.map((status) => statusLabels[status.toLowerCase()] ?? status).join(' or ') : 'No status supplied'}</span></li> })}</ul>}
      </section>

      <section aria-labelledby="additional-gates-heading"><h3 id="additional-gates-heading">Additional availability gates <span className="section-count">{quest.additionalRequirements.globalVariableRequirements.length + quest.additionalRequirements.dialogueRequirements.length}</span></h3><p className="quiet">These conditions are separate from prerequisite quests.</p>
        {!quest.additionalRequirements.hasAdditionalGates && <p className="quiet">No additional gates listed.</p>}
        {quest.additionalRequirements.globalVariableRequirements.map((gate) => <article className="gate-detail" key={gate.sourceConditionId}><h4>Game-state condition</h4><p>A source-defined condition must satisfy <b>{gate.compareMethod} {gate.value}</b>. Its gameplay meaning is not defined by the structured data.</p><details><summary>Source condition details</summary><dl><dt>Condition ID</dt><dd><code>{gate.sourceConditionId}</code></dd><dt>Variable ID</dt><dd><code>{gate.variableId}</code></dd></dl></details></article>)}
        {quest.additionalRequirements.dialogueRequirements.map((gate) => <article className="gate-detail" key={gate.sourceConditionId}><h4>Dialogue condition</h4>{gate.traders.length ? <p>Associated trader{gate.traders.length === 1 ? '' : 's'}: <b>{gate.traders.map((trader) => trader.name).join(', ')}</b></p> : <p>A dialogue condition is required; no trader reference is listed.</p>}<details><summary>Source condition details</summary><code>{gate.sourceConditionId}</code></details></article>)}
      </section>

      <section aria-labelledby="objectives-heading"><h3 id="objectives-heading">Objectives <span className="section-count">{node.objectives.length}</span></h3>{node.objectives.length ? <ul className="objective-list">{node.objectives.map((objective) => <Objective objective={objective} items={itemLookup} key={objective.objectiveId} />)}</ul> : <p className="quiet">No objectives listed.</p>}</section>
      <ItemGrants title="Rewards" empty="No item completion rewards listed." values={node.completionRewards} />
      <ItemGrants title="Initial equipment" empty="No items are explicitly provided at quest start." values={node.startItems} />
      {wikiUrl && <p className="wiki-action"><a href={wikiUrl} target="_blank" rel="noopener noreferrer">Open quest wiki <span aria-hidden="true">↗</span></a></p>}
    </>}
  </aside>
}
