import type { ReactNode } from 'react'
import type { SeasonalQuestlineResponse } from '../api/types'

type SemanticKind = 'item' | 'location' | 'quest' | 'trader'
type SemanticTerm = { kind: SemanticKind; lower: string; text: string }

// WikiManual seasonal objectives are plain text. Keep location recognition exact
// and limited to the same canonical map names presented by structured objectives.
const canonicalLocations = [
  'Streets of Tarkov', 'Ground Zero', 'Interchange', 'Lighthouse', 'Shoreline',
  'Customs', 'Factory', 'Reserve', 'The Lab', 'Woods',
]

function isBoundary(value: string | undefined) {
  return value === undefined || !/[A-Za-z0-9]/.test(value)
}

function matchesAt(text: string, lowerText: string, cursor: number, term: SemanticTerm) {
  const matchesText = term.kind === 'location' ? text.startsWith(term.text, cursor) : lowerText.startsWith(term.lower, cursor)
  const end = cursor + term.text.length
  return matchesText && isBoundary(text[cursor - 1]) && isBoundary(text[end])
}

function semanticTerms(result: SeasonalQuestlineResponse): SemanticTerm[] {
  const terms = new Map<string, SemanticTerm>()
  const add = (text: string | null | undefined, kind: SemanticKind) => {
    const normalized = text?.trim()
    if (!normalized) return
    const lower = normalized.toLocaleLowerCase('en-US')
    if (!terms.has(lower)) terms.set(lower, { kind, lower, text: normalized })
  }
  for (const quest of result.quests) for (const reward of quest.rewards) add(reward.item?.name, 'item')
  for (const quest of result.quests) add(quest.name, 'quest')
  for (const quest of result.quests) add(quest.trader?.name, 'trader')
  for (const location of canonicalLocations) add(location, 'location')
  return [...terms.values()].sort((left, right) => right.text.length - left.text.length || left.text.localeCompare(right.text))
}

export function SeasonalQuestText({ text, result }: { text: string; result: SeasonalQuestlineResponse }) {
  const lowerText = text.toLocaleLowerCase('en-US')
  const terms = semanticTerms(result)
  const values: ReactNode[] = []
  let cursor = 0
  while (cursor < text.length) {
    const matched = terms.find((term) => matchesAt(text, lowerText, cursor, term)) ?? null
    if (!matched) {
      const start = cursor
      cursor++
      while (cursor < text.length && !terms.some((term) => matchesAt(text, lowerText, cursor, term))) cursor++
      values.push(text.slice(start, cursor))
      continue
    }
    const value = text.slice(cursor, cursor + matched.text.length)
    values.push(matched.kind === 'location'
      ? <span className="location-value" data-semantic="location" key={`${cursor}:${matched.lower}`}>{value}</span>
      : <strong data-semantic={matched.kind} key={`${cursor}:${matched.lower}`}>{value}</strong>)
    cursor += matched.text.length
  }
  return <span className="seasonal-semantic-text">{values}</span>
}
