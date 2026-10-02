import { describe, expect, it } from 'vitest'
import type { SeasonalQuestlineQuest, SeasonalQuestlineResponse } from '../api/types'
import { toSeasonalFlowGraph } from './toSeasonalFlowGraph'

const quest = (id: string, name: string): SeasonalQuestlineQuest => ({ id, name, trader: null, objectives: [], requirements: [], rewards: [], sourceUrl: `https://example.com/${id}` })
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

  it('is deterministic without mutating API data', () => {
    const original = structuredClone(response)
    const first = toSeasonalFlowGraph(response)
    const shuffled = { ...response, quests: [...response.quests].reverse(), edges: [...response.edges].reverse() }
    expect(toSeasonalFlowGraph(shuffled).nodes).toEqual(first.nodes)
    expect(response).toEqual(original)
  })
})
