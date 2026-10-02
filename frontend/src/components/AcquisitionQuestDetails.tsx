import type { AcquisitionPathResponse, ObjectivePresentation, ObjectiveReference, QuestAcquisitionGraphNode, TaskObjectiveSummary } from '../api/types'
import { minimumPlayerLevel, traderRequirementLabel } from './acquisitionPresentation'
import { LoyaltyLevelIcon } from './LoyaltyLevelIcon'

function safeWikiUrl(value: string | null): string | null {
  if (!value) return null
  try { const url = new URL(value); return url.protocol === 'https:' || url.protocol === 'http:' ? url.href : null } catch { return null }
}

const statusLabels: Record<string, string> = { active: 'Started', failed: 'Failed' }
const broadItemSetThreshold = 100
const fallbackObjectiveLabels: Record<string, string> = {
  shoot: 'Eliminate targets', findItem: 'Find the required item', findQuestItem: 'Find the required quest item', giveItem: 'Hand over the required item', giveQuestItem: 'Hand over the required quest item',
  visit: 'Visit the required location', extract: 'Extract successfully', plantItem: 'Plant the required item', plantQuestItem: 'Plant the required quest item', mark: 'Mark the required location',
  buildWeapon: 'Build the required weapon', useItem: 'Use the required item', sellItem: 'Sell the required item', skill: 'Reach the required skill level', experience: 'Gain the required experience',
}

function names(values: ObjectiveReference[] | null): string[] {
  return (values ?? []).flatMap((value) => value.resolved && value.name ? [value.name] : [])
}

function isBroadItemSet(objective: TaskObjectiveSummary, presentation: ObjectivePresentation): boolean {
  const itemCount = presentation.items?.length ?? 0
  return itemCount >= broadItemSetThreshold || (objective.type === 'sellItem' && itemCount !== 1 && /\bany items?\b/i.test(presentation.instruction ?? ''))
}

function itemInstruction(objective: TaskObjectiveSummary, presentation: ObjectivePresentation): string | null {
  const type = objective.type
  const verbs: Record<string, string> = { plantItem: 'Plant', plantQuestItem: 'Plant', giveItem: 'Hand over', giveQuestItem: 'Hand over', findItem: 'Find', findQuestItem: 'Find', useItem: 'Use', sellItem: 'Sell' }
  const verb = verbs[type]
  if (!verb) return null
  const broadItemSet = isBroadItemSet(objective, presentation)
  if (broadItemSet) {
    const instruction = presentation.instruction ?? `${verb} any items`
    return presentation.count === null ? instruction : instruction.replace(/\bany items\b/i, `any ${presentation.count.toLocaleString('en-US')} items`)
  }
  const itemNames = names(presentation.items)
  const resolvedNames = itemNames.length ? itemNames : objective.referencedItems.map((item) => item.name)
  const subject = resolvedNames.length ? resolvedNames.join(' or ') : 'the required item'
  return `${verb} ${presentation.count === null ? '' : `${presentation.count.toLocaleString('en-US')} × `}${subject}`
}

function localizedInstruction(objective: TaskObjectiveSummary, presentation: ObjectivePresentation): string | null {
  const instruction = presentation.instruction?.trim()
  if (!instruction) return null
  if (!isBroadItemSet(objective, presentation) || presentation.count === null) return instruction
  return instruction.replace(/\bany items\b/i, `any ${presentation.count.toLocaleString('en-US')} items`)
}

function uniqueObjectives(objectives: TaskObjectiveSummary[]): TaskObjectiveSummary[] {
  const seenSourceIds = new Set<string>()
  return objectives.filter((objective) => {
    const sourceId = objective.objectiveId.trim()
    if (!sourceId) return true
    if (seenSourceIds.has(sourceId)) return false
    seenSourceIds.add(sourceId)
    return true
  })
}

function distanceValue(presentation: ObjectivePresentation): string | null {
  if (!presentation.distance || presentation.distance.value <= 0) return null
  const value = `${presentation.distance.value.toLocaleString('en-US')}m`
  const formatted: Record<string, string> = { '>=': `${value}+`, '>': `>${value}`, '<=': `≤${value}`, '<': `<${value}`, '=': value, '==': value }
  return formatted[presentation.distance.compareMethod] ?? value
}

function HighlightedPrimary({ text, count }: { text: string; count: number | null }) {
  if (count === null) return <strong>{text}</strong>
  const quantity = count.toLocaleString('en-US')
  const index = text.indexOf(quantity)
  if (index < 0) return <strong>{text}</strong>
  return <strong>{text.slice(0, index)}<span className="quantity-value">{quantity}</span>{text.slice(index + quantity.length)}</strong>
}

function Objective({ objective }: { objective: TaskObjectiveSummary }) {
  const presentation = objective.presentation
  if (!presentation) return <li className="objective-card"><strong>{fallbackObjectiveLabels[objective.type] ?? 'Complete this quest objective'}</strong></li>
  const targetNames = names(presentation.targets)
  const mapNames = names(presentation.maps)
  const allowedWeapons = (presentation.weapons ?? []).filter((reference) => reference.resolved && reference.name)
  const broadItemSet = isBroadItemSet(objective, presentation)
  const primary = localizedInstruction(objective, presentation) ?? (() => {
    if (objective.type === 'shoot') {
      const action = presentation.shotType === 'hit' ? 'Hit' : 'Eliminate'
      const target = targetNames.length === 1 ? targetNames[0] : 'targets'
      return `${action} ${presentation.count === null ? '' : `${presentation.count.toLocaleString('en-US')} `}${target}`
    }
    if (objective.type === 'extract') return `Extract successfully${presentation.count !== null && presentation.count > 1 ? ` ${presentation.count.toLocaleString('en-US')} times` : ''}`
    return itemInstruction(objective, presentation) ?? presentation.label ?? fallbackObjectiveLabels[objective.type] ?? 'Complete this quest objective'
  })()
  const specificReferences = broadItemSet ? [] : presentation.items ?? []
  const hasItemTarget = ['plantItem', 'plantQuestItem', 'giveItem', 'giveQuestItem', 'findItem', 'findQuestItem', 'useItem', 'sellItem'].includes(objective.type)
  const picturedItems = specificReferences
    .flatMap((reference) => reference.item ? [reference.item] : [])
    .concat(!hasItemTarget || broadItemSet || specificReferences.some((reference) => reference.item) ? [] : objective.referencedItems)
    .filter((item, index, values) => values.findIndex((candidate) => candidate.id === item.id) === index)
  return <li className="objective-card">
    <div className="objective-primary">{picturedItems.map((item) => item.iconUrl && <img src={item.iconUrl} alt="" key={item.id} />)}<HighlightedPrimary text={primary} count={presentation.count} /></div>
    {(mapNames.length > 0 || targetNames.length > 1 || distanceValue(presentation) || allowedWeapons.length > 0 || (presentation.weaponModGroups ?? []).some((group) => names(group).length > 0) || Boolean(presentation.bodyParts?.length)) && <div className="objective-qualifiers">
      {mapNames.length > 0 && <div className="objective-locations"><span>On </span>{mapNames.map((name, index) => <span key={`${name}:${index}`}>{index > 0 && <span className="location-separator" aria-hidden="true"> · </span>}<span className="location-value">{name}</span></span>)}</div>}
      {targetNames.length > 1 && <span>Targets: {targetNames.join(', ')}</span>}
      {distanceValue(presentation) && <span>Distance: <b className="distance-value">{distanceValue(presentation)}</b></span>}
      {allowedWeapons.length > 0 && <div className="allowed-weapons"><strong>Allowed weapons <span className="quantity-value">({allowedWeapons.length})</span></strong><ul className="allowed-weapon-list">{allowedWeapons.map((weapon) => <li key={weapon.sourceId}>{weapon.item?.iconUrl && <img src={weapon.item.iconUrl} alt="" />}<span>{weapon.name}</span></li>)}</ul></div>}
      {(presentation.weaponModGroups ?? []).map((group, index) => { const groupNames = names(group); return groupNames.length ? <span key={index}><b>Required attachment:</b> {groupNames.join(' or ')}</span> : null })}
      {presentation.bodyParts && presentation.bodyParts.length > 0 && <span>Target: {presentation.bodyParts.join(', ')}</span>}
    </div>}
  </li>
}

function ItemGrants({ title, values }: { title: string; values: QuestAcquisitionGraphNode['completionRewards'] }) {
  if (values.length === 0) return null
  return <section><h3>{title}</h3><ul className="quest-item-list">{values.map((grant, index) => <li key={`${grant.item.id}:${index}`}>
    {grant.item.iconUrl && <img src={grant.item.iconUrl} alt="" />}<span><strong><span className="quantity-value">{grant.quantity.toLocaleString('en-US')}</span> × {grant.item.name}</strong></span>
  </li>)}</ul></section>
}

export function AcquisitionQuestDetails({ node, result, onClose }: { node: QuestAcquisitionGraphNode | undefined; result: AcquisitionPathResponse; onClose: () => void }) {
  const quest = node?.quest
  const graphNodes = new Map(result.nodes.map((item) => [item.id, item]))
  const prerequisites = node ? result.edges.filter((edge) => edge.type === 'QuestPrerequisite' && edge.toNodeId === node.id) : []
  const wikiUrl = safeWikiUrl(quest?.wikiUrl ?? null)
  const level = minimumPlayerLevel(quest?.minPlayerLevel ?? null)
  const presentedTraderRequirements = node?.requirements?.traderRequirements ?? []
  const traderRequirements = quest ? (presentedTraderRequirements.length ? presentedTraderRequirements : quest.traderRequirements.map((source) => ({ source, label: null }))) : []
  const objectives = uniqueObjectives(node?.objectives ?? [])
  return <aside className="quest-details acquisition-details" aria-label="Quest details" aria-live="polite">
    {!node || !quest ? <><h2>Quest details</h2><p className="quiet">Select a quest node to pin its requirements and objectives here.</p></> : <>
      <div className="detail-heading"><div><p className="eyebrow">Quest guide</p><h2>{quest.name}</h2></div><button type="button" className="icon-button" onClick={onClose} aria-label="Close quest details">×</button></div>
      {(quest.trader || level) && <section className="quest-overview" aria-labelledby="quest-overview-heading"><h3 id="quest-overview-heading">Overview</h3><dl>
        {quest.trader && <div><dt>Trader / giver</dt><dd className="quest-trader">{quest.trader.imageUrl && <img src={quest.trader.imageUrl} alt="" />}{quest.trader.name}</dd></div>}
        {level && <div><dt>Minimum player level</dt><dd className="level-value">{level}</dd></div>}
      </dl></section>}

      {traderRequirements.length > 0 && <section aria-labelledby="trader-requirements-heading"><h3 id="trader-requirements-heading">Trader requirements</h3><ul className="requirement-list trader-requirement-list">{traderRequirements.map((requirement, index) => <li key={requirement.source.sourceRequirementId ?? index}>{requirement.source.trader.imageUrl && <img src={requirement.source.trader.imageUrl} alt="" />}<strong>{requirement.source.trader.name}</strong>{requirement.source.type === 'level' && requirement.source.value > 0 ? <LoyaltyLevelIcon level={requirement.source.value} /> : <span>{traderRequirementLabel(requirement.source.type)} {requirement.source.compareMethod} {requirement.source.value}</span>}</li>)}</ul></section>}

      {prerequisites.length > 0 && <section aria-labelledby="prerequisites-heading"><h3 id="prerequisites-heading">Prerequisite quests</h3><ul className="requirement-list">{prerequisites.map((edge) => { const source = graphNodes.get(edge.fromNodeId); const complete = edge.requiredStatuses.some((status) => status.toLowerCase() === 'complete'); const otherStatuses = edge.requiredStatuses.filter((status) => status.toLowerCase() !== 'complete'); return <li key={edge.id}><strong>{source?.nodeType === 'Quest' ? source.quest.name : 'Prerequisite quest'}</strong>{complete && <span className="prerequisite-check" aria-label="Completed" title="Completed">✓</span>}{otherStatuses.length > 0 && <span>{otherStatuses.map((status) => statusLabels[status.toLowerCase()] ?? status).join(' or ')}</span>}</li> })}</ul></section>}

      {objectives.length > 0 && <section aria-labelledby="objectives-heading"><h3 id="objectives-heading">Objectives</h3><ul className="objective-list">{objectives.map((objective, index) => <Objective objective={objective} key={objective.objectiveId || index} />)}</ul></section>}
      <ItemGrants title="Rewards" values={node.completionRewards} />
      <ItemGrants title="Initial equipment" values={node.startItems} />
      {wikiUrl && <p className="wiki-action"><a href={wikiUrl} target="_blank" rel="noopener noreferrer">Open quest wiki <span aria-hidden="true">↗</span></a><span className="wiki-disclaimer" role="note">Wiki or this source may be outdated</span></p>}
    </>}
  </aside>
}
