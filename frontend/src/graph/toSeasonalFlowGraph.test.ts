import { describe, expect, it } from 'vitest'
import type { SeasonalQuestlineQuest, SeasonalQuestlineResponse } from '../api/types'
import { toSeasonalFlowGraph } from './toSeasonalFlowGraph'

const quest = (id: string, name: string): SeasonalQuestlineQuest => ({ id, name, trader: null, objectives: [], requirements: [], rewards: [], sourceUrl: `https://example.com/${id}`, position: null })
const response: SeasonalQuestlineResponse = {
  questlineId: 'wiki-manual:fandom-page:45602', name: 'Seasonal Questline', source: 'WikiManual',
  quests: [quest('final', 'Final Stretch'), quest('consequences', 'Consequences of Our Decisions'), quest('desperate', 'Desperate Assault'), quest('desperate', 'Desperate Assault duplicate'), quest('break', 'Break the Chain')],
  edges: [
    { fromQuestId: 'final', toQuestId: 'consequences', type: 'choice' },
    { fromQuestId: 'final', toQuestId: 'desperate', type: 'normal' },
    { fromQuestId: 'consequences', toQuestId: 'desperate', type: 'normal' },
    { fromQuestId: 'desperate', toQuestId: 'break', type: 'normal' },
  ],
}

describe('toSeasonalFlowGraph', () => {
  it('deduplicates converging quests and lays the DAG out from earlier to later quests', () => {
    const flow = toSeasonalFlowGraph(response)
    expect(flow.nodes).toHaveLength(4)
    expect(flow.nodes.filter((node) => node.id === 'desperate')).toHaveLength(1)
    const x = (id: string) => flow.nodes.find((node) => node.id === id)!.position.x
    expect(x('final')).toBeLessThan(x('consequences'))
    expect(x('final')).toBeLessThan(x('desperate'))
    expect(x('consequences')).toBeLessThan(x('desperate'))
    expect(x('desperate')).toBeLessThan(x('break'))
  })

  it('labels and colors choice edges without changing normal-edge semantics', () => {
    const edges = toSeasonalFlowGraph(response).edges
    const choice = edges.find((edge) => edge.data?.type === 'choice')!
    const normal = edges.find((edge) => edge.data?.type === 'normal')!
    expect(choice.label).toBe('CHOICE')
    expect(choice.style).toMatchObject({ stroke: '#b88746' })
    expect(choice.markerEnd).toMatchObject({ color: '#b88746' })
    expect(normal.label).toBeUndefined()
    expect(normal.markerEnd).toEqual({ type: 'arrowclosed' })
  })

  it('routes failure edges through centered vertical handles and supports a clean self-loop', () => {
    const failed = { ...response, edges: [...response.edges, { fromQuestId: 'final', toQuestId: 'final', type: 'failure' as const }] }
    const failure = toSeasonalFlowGraph(failed).edges.find((edge) => edge.data?.type === 'failure')!
    expect(failure.type).toBe('seasonalSelf')
    expect(failure.sourceHandle).toBe('failure-source')
    expect(failure.targetHandle).toBe('failure-target')
    expect(failure.label).toBe('FAILURE')
    expect(failure.style).toMatchObject({ stroke: '#a96872' })
  })

  it('renders success as a labelled muted-green semantic edge', () => {
    const succeeded = { ...response, edges: [...response.edges, { fromQuestId: 'desperate', toQuestId: 'final', type: 'success' as const }] }
    const success = toSeasonalFlowGraph(succeeded).edges.find((edge) => edge.data?.type === 'success')!
    expect(success.label).toBe('SUCCESS')
    expect(success.style).toMatchObject({ stroke: '#5f9f86' })
    expect(success.markerEnd).toMatchObject({ color: '#5f9f86' })
  })

  it('puts an alternate branch on a separate lane and honors a saved admin position', () => {
    const flow = toSeasonalFlowGraph(response)
    const final = flow.nodes.find((node) => node.id === 'final')!
    const consequences = flow.nodes.find((node) => node.id === 'consequences')!
    const desperate = flow.nodes.find((node) => node.id === 'desperate')!
    expect(consequences.position.y).not.toBe(final.position.y)
    expect(desperate.position.y).toBe(final.position.y)
    const saved = { ...response, quests: response.quests.map((item) => item.id === 'consequences' ? { ...item, position: { x: 123, y: 456 } } : item) }
    expect(toSeasonalFlowGraph(saved).nodes.find((node) => node.id === 'consequences')?.position).toEqual({ x: 123, y: 456 })
  })

  it('is deterministic without mutating API data', () => {
    const original = structuredClone(response)
    const first = toSeasonalFlowGraph(response)
    const shuffled = { ...response, quests: [...response.quests].reverse(), edges: [...response.edges].reverse() }
    expect(toSeasonalFlowGraph(shuffled).nodes).toEqual(first.nodes)
    expect(response).toEqual(original)
  })
})
