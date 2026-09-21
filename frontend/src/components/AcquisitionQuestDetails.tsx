import type { AcquisitionPathResponse, QuestAcquisitionGraphNode, TaskObjectiveSummary } from '../api/types'

function safeWikiUrl(value: string | null): string | null {
  if (!value) return null
  try { const url = new URL(value); return url.protocol === 'https:' || url.protocol === 'http:' ? url.href : null } catch { return null }
}

function Objective({ objective }: { objective: TaskObjectiveSummary }) {
  const payload = typeof objective.rawPayload === 'object' && objective.rawPayload !== null && !Array.isArray(objective.rawPayload) ? objective.rawPayload as Record<string, unknown> : null
  const common = payload ? ['description', 'name', 'target', 'location', 'count'].flatMap((key) => typeof payload[key] === 'string' || typeof payload[key] === 'number' ? [[key, String(payload[key])]] : []) : []
  return <li className="objective-card"><strong>{objective.type}</strong>{common.length > 0 ? <dl>{common.map(([key, value]) => <div key={key}><dt>{key}</dt><dd>{value}</dd></div>)}</dl> : <p className="quiet">No common display fields are available for this objective type.</p>}<details><summary>Technical objective data</summary><pre>{JSON.stringify(objective.rawPayload, null, 2)}</pre></details></li>
}

export function AcquisitionQuestDetails({ node, result, onClose }: { node: QuestAcquisitionGraphNode | undefined; result: AcquisitionPathResponse; onClose: () => void }) {
  const quest = node?.quest
  const nodes = new Map(result.nodes.map((item) => [item.id, item]))
  const prerequisites = node ? result.edges.filter((edge) => edge.type === 'QuestPrerequisite' && edge.toNodeId === node.id) : []
  const wikiUrl = safeWikiUrl(quest?.wikiUrl ?? null)
  return <aside className="quest-details acquisition-details" aria-label="Quest details" aria-live="polite">
    {!node || !quest ? <><h2>Quest details</h2><p className="quiet">Select a quest node to pin its requirements and objectives here.</p></> : <>
      <div className="detail-heading"><div><p className="eyebrow">Selected quest</p><h2>{quest.name}</h2></div><button type="button" className="icon-button" onClick={onClose} aria-label="Close quest details">×</button></div>
      <dl><dt>Trader</dt><dd>{quest.trader?.name ?? 'Not listed'}</dd><dt>Minimum player level</dt><dd>{quest.minPlayerLevel ?? 'Not listed'}</dd></dl>
      <h3>Trader requirements</h3>{quest.traderRequirements.length === 0 ? <p>None listed.</p> : <ul>{quest.traderRequirements.map((requirement, index) => <li key={requirement.sourceRequirementId ?? index}>{requirement.trader.name}: {requirement.type} <code>{requirement.compareMethod} {requirement.value}</code></li>)}</ul>}
      <h3>Prerequisite quests</h3>{prerequisites.length === 0 ? <p>No explicit prerequisites in this graph.</p> : <ul>{prerequisites.map((edge) => { const source = nodes.get(edge.fromNodeId); return <li key={edge.id}><strong>{source?.nodeType === 'Quest' ? source.quest.name : edge.fromNodeId}</strong><div>Required statuses: {edge.requiredStatuses.length ? edge.requiredStatuses.map((status) => <code className="status-value" key={status}>{status}</code>) : 'None listed'}</div></li> })}</ul>}
      <h3>Additional availability gates</h3><p className="quiet">These are separate availability conditions, not prerequisite quest edges.</p>
      {!quest.additionalRequirements.hasAdditionalGates && <p>None listed.</p>}
      {quest.additionalRequirements.globalVariableRequirements.map((gate) => <section className="gate-detail" key={gate.sourceConditionId} aria-label="Global-variable requirement"><h4>Global variable</h4><dl><dt>Condition ID</dt><dd><code>{gate.sourceConditionId}</code></dd><dt>Variable ID</dt><dd><code>{gate.variableId}</code></dd><dt>Comparator</dt><dd><code>{gate.compareMethod}</code></dd><dt>Value</dt><dd><code>{gate.value}</code></dd></dl></section>)}
      {quest.additionalRequirements.dialogueRequirements.map((gate) => <section className="gate-detail" key={gate.sourceConditionId} aria-label="Dialogue requirement"><h4>Dialogue</h4><p>Condition ID: <code>{gate.sourceConditionId}</code></p>{gate.traders.length ? <ul aria-label="Dialogue trader references">{gate.traders.map((trader) => <li key={trader.id}>{trader.name}</li>)}</ul> : <p>No trader references listed.</p>}</section>)}
      <h3>Objectives</h3>{node.objectives.length ? <ul className="objective-list">{node.objectives.map((objective) => <Objective objective={objective} key={objective.objectiveId} />)}</ul> : <p>No objectives listed.</p>}
      {wikiUrl && <p><a href={wikiUrl} target="_blank" rel="noopener noreferrer">Open quest wiki (new tab)</a></p>}
    </>}
  </aside>
}
