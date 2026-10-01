import type { QuestGraph as QuestGraphData, QuestGraphNode } from '../api/types'

function safeWikiUrl(value: string | null): string | null {
  if (!value) return null
  try {
    const url = new URL(value)
    return url.protocol === 'https:' || url.protocol === 'http:' ? url.href : null
  } catch { return null }
}

export function QuestDetails({ task, graph, onClose }: { task: QuestGraphNode | undefined; graph: QuestGraphData; onClose: () => void }) {
  const tasks = new Map(graph.nodes.map((node) => [node.id, node]))
  const prerequisites = task ? graph.edges.filter((edge) => edge.toTaskId === task.id) : []
  const wikiUrl = safeWikiUrl(task?.wikiUrl ?? null)

  return (
    <aside className="quest-details" aria-label="Quest details" aria-live="polite">
      {!task ? <><h3 id="quest-details-heading">Quest details</h3><p className="quiet">Select a quest to view its requirements.</p></> : <>
        <div className="detail-heading">
          <div><p className="eyebrow">Selected quest</p><h3 id="quest-details-heading">{task.name}</h3></div>
          <button type="button" className="secondary-button" onClick={onClose} aria-label="Close quest details">Close</button>
        </div>
        {task.isUnlockTask && <p className="eyebrow">Unlock quest</p>}
        <dl>
          <dt>Trader</dt><dd>{task.trader?.name ?? 'Not listed'}</dd>
          <dt>Minimum player level</dt><dd>{task.minPlayerLevel ?? 'Not listed'}</dd>
        </dl>
        <h4>Trader requirements</h4>
        {task.traderRequirements.length === 0 ? <p>No trader requirements listed.</p> : <ul>
          {task.traderRequirements.map((requirement, index) => <li key={requirement.sourceRequirementId ?? index}>
            {requirement.trader.name}: {requirement.type} <code>{requirement.compareMethod} {requirement.value}</code>
          </li>)}
        </ul>}
        <h4>Prerequisite quests</h4>
        {prerequisites.length === 0 ? <p>No explicit prerequisites in this graph.</p> : <ul>
          {prerequisites.map((edge) => <li key={edge.fromTaskId}>
            <strong>{tasks.get(edge.fromTaskId)?.name ?? edge.fromTaskId}</strong>
            <div>Required statuses: {edge.requiredStatuses.length ? edge.requiredStatuses.map((status, index) => <code key={index} className="status-value">{status}</code>) : 'None listed'}</div>
          </li>)}
        </ul>}
        <h4>Additional availability gates</h4>
        <p className="quiet">These conditions are separate from prerequisite quest edges. Values and trader references are shown without interpreting their meaning.</p>
        {!task.additionalRequirements.hasAdditionalGates && <p>No additional gates listed for this quest.</p>}
        {task.additionalRequirements.globalVariableRequirements.map((gate) => <section className="gate-detail" key={gate.sourceConditionId} aria-label="Global-variable requirement">
          <h5>Global variable</h5>
          <dl>
            <dt>Condition ID</dt><dd><code>{gate.sourceConditionId}</code></dd>
            <dt>Variable ID</dt><dd><code>{gate.variableId}</code></dd>
            <dt>Comparator</dt><dd><code>{gate.compareMethod}</code></dd>
            <dt>Value</dt><dd><code>{gate.value}</code></dd>
          </dl>
        </section>)}
        {task.additionalRequirements.dialogueRequirements.map((gate) => <section className="gate-detail" key={gate.sourceConditionId} aria-label="Dialogue requirement">
          <h5>Dialogue</h5>
          <p>Condition ID: <code>{gate.sourceConditionId}</code></p>
          {gate.traders.length === 0 ? <p>No trader references listed.</p> : <ul aria-label="Dialogue trader references">
            {gate.traders.map((trader) => <li key={trader.id}><strong>{trader.name}</strong><div>ID: <code>{trader.id}</code></div><div>Tarkov ID: <code>{trader.tarkovId}</code></div></li>)}
          </ul>}
        </section>)}
        {wikiUrl && <p className="wiki-action"><a href={wikiUrl} target="_blank" rel="noopener noreferrer">Open quest wiki (new tab)</a><span className="wiki-disclaimer" role="note">Wiki or this source may be outdated</span></p>}
      </>}
    </aside>
  )
}
