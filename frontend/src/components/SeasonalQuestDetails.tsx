import type { SeasonalQuestlineQuest, SeasonalQuestlineResponse } from '../api/types'
import { SeasonalQuestText } from './SeasonalQuestText'

function safeSourceUrl(value: string): string | null {
  try {
    const url = new URL(value)
    return url.protocol === 'https:' || url.protocol === 'http:' ? url.href : null
  } catch { return null }
}

function DetailList({ kind, result, title, values }: { kind: 'objectives' | 'requirements'; result: SeasonalQuestlineResponse; title: string; values: string[] }) {
  if (!values.length) return null
  return <section><h4>{title} <span className="section-count">{values.length}</span></h4><ul className={kind === 'objectives' ? 'objective-list' : 'requirement-list'}>
    {values.map((value, index) => kind === 'objectives'
      ? <li className="objective-card" key={`${index}:${value}`}><div className="objective-primary seasonal-objective-text"><SeasonalQuestText text={value} result={result} /></div></li>
      : <li key={`${index}:${value}`}><SeasonalQuestText text={value} result={result} /></li>)}
  </ul></section>
}

function RewardList({ result, values }: { result: SeasonalQuestlineResponse; values: SeasonalQuestlineQuest['rewards'] }) {
  if (!values.length) return null
  return <section><h4>Rewards <span className="section-count">{values.length}</span></h4><ul className="requirement-list seasonal-reward-list">
    {values.map((reward, index) => <li key={`${index}:${reward.text}`}>{reward.item?.iconUrl && <img src={reward.item.iconUrl} alt="" loading="lazy" />}<span><SeasonalQuestText text={reward.text} result={result} /></span></li>)}
  </ul></section>
}

export function SeasonalQuestDetails({ quest, result, onClose }: {
  quest: SeasonalQuestlineQuest | undefined
  result: SeasonalQuestlineResponse
  onClose: () => void
}) {
  const byId = new Map(result.quests.map((item) => [item.id, item]))
  const previous = quest ? result.edges.filter((edge) => edge.toQuestId === quest.id) : []
  const next = quest ? result.edges.filter((edge) => edge.fromQuestId === quest.id) : []
  const sourceUrl = quest ? safeSourceUrl(quest.sourceUrl) : null
  return <aside className="quest-details acquisition-details seasonal-details" aria-label="Quest details" aria-live="polite">
    {!quest ? <><h2>Quest details</h2><p className="quiet">Select a seasonal quest to view its details.</p></> : <>
      <div className="detail-heading"><div><p className="eyebrow">Selected seasonal quest</p><h2>{quest.name}</h2></div>
        <button type="button" className="icon-button" onClick={onClose} aria-label="Close quest details">×</button></div>
      <section className="quest-overview"><dl><div><dt>Trader</dt><dd className="quest-trader">{quest.trader?.imageUrl && <img src={quest.trader.imageUrl} alt="" loading="lazy" />}{quest.trader?.name ?? '—'}</dd></div><div><dt>Source</dt><dd>WikiManual</dd></div></dl></section>
      {(previous.length > 0 || next.length > 0) && <section className="seasonal-relations" aria-label="Related quests"><ul className="requirement-list">
        {previous.map((edge) => <li key={`incoming:${edge.fromQuestId}:${edge.type}`} aria-label={`Comes from ${byId.get(edge.fromQuestId)?.name ?? edge.fromQuestId}`}>
          <span className="seasonal-relation-arrow" aria-hidden="true">←</span><strong>{byId.get(edge.fromQuestId)?.name ?? edge.fromQuestId}</strong>{edge.type === 'choice' && <span className="choice-badge">CHOICE</span>}
        </li>)}
        {next.map((edge) => <li key={`outgoing:${edge.toQuestId}:${edge.type}`} aria-label={`Leads to ${byId.get(edge.toQuestId)?.name ?? edge.toQuestId}`}>
          <span className="seasonal-relation-arrow" aria-hidden="true">→</span><strong>{byId.get(edge.toQuestId)?.name ?? edge.toQuestId}</strong>{edge.type === 'choice' && <span className="choice-badge">CHOICE</span>}
        </li>)}
      </ul></section>}
      <DetailList kind="objectives" result={result} title="Objectives" values={quest.objectives} />
      <DetailList kind="requirements" result={result} title="Requirements" values={quest.requirements} />
      <RewardList result={result} values={quest.rewards} />
      {sourceUrl && <p className="wiki-action"><a href={sourceUrl} target="_blank" rel="noopener noreferrer">Open quest wiki <span aria-hidden="true">↗</span></a><span className="wiki-disclaimer" role="note">Wiki or this source may be outdated</span></p>}
    </>}
  </aside>
}
