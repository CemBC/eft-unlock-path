import type { AcquisitionPathResponse, QuestAcquisitionGraphNode, TaskObjectiveSummary } from '../api/types'
import { acquisitionLabel, minimumPlayerLevel, traderRequirementLabel } from './acquisitionPresentation'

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

function Objective({ objective }: { objective: TaskObjectiveSummary }) {
  const payload = typeof objective.rawPayload === 'object' && objective.rawPayload !== null && !Array.isArray(objective.rawPayload) ? objective.rawPayload as Record<string, unknown> : null
  const description = displayValue(payload?.description) ?? displayValue(payload?.name)
  const fields = payload ? [
    ['Target', payload.targetNames ?? payload.target], ['Location', payload.location], ['Quantity', payload.count], ['Found in raid', payload.foundInRaid], ['Required status', payload.statuses ?? payload.taskStatus], ['Optional', payload.optional],
  ].flatMap(([label, value]) => { const text = displayValue(value); return text === null ? [] : [[String(label), text]] }) : []
  return <li className="objective-card">
    <strong>{objectiveLabels[objective.type] ?? objective.type.replace(/([a-z])([A-Z])/g, '$1 $2')}</strong>
    {description && <p>{description}</p>}
    {fields.length > 0 ? <dl>{fields.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl> : !description && <p className="quiet">The source identifies this objective but does not provide a simple display description.</p>}
    <details><summary>Source objective details</summary><pre>{JSON.stringify(objective.rawPayload, null, 2)}</pre></details>
  </li>
}

function AcquisitionContext({ result, questId }: { result: AcquisitionPathResponse; questId: string }) {
  const method = result.acquisitionMethod
  const sourceTask = method.type === 'QuestCompletionReward' || method.type === 'QuestStartItem' ? method.sourceTask : method.taskUnlock
  if (sourceTask?.id !== questId) return null
  if (method.type === 'QuestCompletionReward') return <section className="quest-context-card reward"><strong>Quest completion reward</strong><p>Completing this quest awards {method.quantity} × {method.itemName}.</p></section>
  if (method.type === 'QuestStartItem') return <section className="quest-context-card start"><strong>Provided at quest start</strong><p>Starting this quest provides {method.quantity} × {method.itemName}.</p></section>
  return <section className="quest-context-card"><strong>Unlocks the selected {acquisitionLabel(method).toLowerCase()}</strong><p>Complete this quest to make the selected acquisition method available.</p></section>
}

export function AcquisitionQuestDetails({ node, result, onClose }: { node: QuestAcquisitionGraphNode | undefined; result: AcquisitionPathResponse; onClose: () => void }) {
  const quest = node?.quest
  const nodes = new Map(result.nodes.map((item) => [item.id, item]))
  const prerequisites = node ? result.edges.filter((edge) => edge.type === 'QuestPrerequisite' && edge.toNodeId === node.id) : []
  const wikiUrl = safeWikiUrl(quest?.wikiUrl ?? null)
  const level = minimumPlayerLevel(quest?.minPlayerLevel ?? null)
  return <aside className="quest-details acquisition-details" aria-label="Quest details" aria-live="polite">
    {!node || !quest ? <><h2>Quest details</h2><p className="quiet">Select a quest node to pin its requirements and objectives here.</p></> : <>
      <div className="detail-heading"><div><p className="eyebrow">Quest guide</p><h2>{quest.name}</h2></div><button type="button" className="icon-button" onClick={onClose} aria-label="Close quest details">×</button></div>
      <AcquisitionContext result={result} questId={quest.id} />
      <section className="quest-overview" aria-labelledby="quest-overview-heading"><h3 id="quest-overview-heading">Overview</h3><dl><div><dt>Trader / giver</dt><dd>{quest.trader?.name ?? 'Not listed'}</dd></div><div><dt>Minimum player level</dt><dd>{level ?? 'Not specified by the structured source'}</dd></div></dl></section>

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

      <section aria-labelledby="objectives-heading"><h3 id="objectives-heading">Objectives <span className="section-count">{node.objectives.length}</span></h3>{node.objectives.length ? <ul className="objective-list">{node.objectives.map((objective) => <Objective objective={objective} key={objective.objectiveId} />)}</ul> : <p className="quiet">No objectives listed.</p>}</section>
      {wikiUrl && <p className="wiki-action"><a href={wikiUrl} target="_blank" rel="noopener noreferrer">Open quest wiki <span aria-hidden="true">↗</span></a></p>}
    </>}
  </aside>
}
