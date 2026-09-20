import type { UnlockPathResponse } from '../api/types'

export function GraphPlaceholder({ result }: { result: UnlockPathResponse }) {
  const { nodes, edges, metadata } = result.graph
  return (
    <section className="panel graph-placeholder" aria-live="polite">
      <h3>Quest path ready</h3>
      <p>Graph data loaded: <strong>{nodes.length}</strong> quests, <strong>{edges.length}</strong> prerequisite edges.</p>
      <p>Unlock task: <strong>{result.unlockTask.name}</strong></p>
      {metadata.isPartial && <p className="quiet">Additional availability gates or skipped cycle edges are included in this graph response.</p>}
    </section>
  )
}
