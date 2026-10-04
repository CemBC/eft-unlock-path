import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { ReactFlowProps } from '@xyflow/react'
import type { SeasonalQuestlineResponse } from '../api/types'
import type { SeasonalFlowEdge, SeasonalFlowNode } from '../graph/toSeasonalFlowGraph'
import { SeasonalQuestNode } from './SeasonalQuestNode'
import { SeasonalQuestlineGraph } from './SeasonalQuestlineGraph'

afterEach(cleanup)

vi.mock('@xyflow/react', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@xyflow/react')>()
  return {
    ...actual,
    ReactFlow: ({ nodes = [], edges = [], onPaneClick, zoomOnScroll, panOnScroll, zoomActivationKeyCode, preventScrolling }: ReactFlowProps<SeasonalFlowNode, SeasonalFlowEdge>) => <div data-testid="flow">
      {nodes.map((node) => <SeasonalQuestNode key={node.id} id={node.id} type="seasonalQuest" data={node.data} selected={node.selected ?? false} dragging={false} draggable={false} selectable deletable={false} isConnectable={false} zIndex={0} positionAbsoluteX={node.position.x} positionAbsoluteY={node.position.y} />)}
      <button type="button" onClick={onPaneClick}>Graph background</button>
      <output data-testid="edge-state">{JSON.stringify(edges.map((edge) => ({ type: edge.data?.type, label: edge.label, markerEnd: edge.markerEnd })))}</output>
      <output data-testid="wheel-config">{JSON.stringify({ zoomOnScroll, panOnScroll, zoomActivationKeyCode, preventScrolling })}</output>
    </div>,
    Background: () => null,
    Controls: () => null,
    Handle: () => null,
  }
})

const result: SeasonalQuestlineResponse = {
  questlineId: 'wiki-manual:fandom-page:45602', name: 'Kord Breach', source: 'WikiManual',
  quests: [
    { id: 'tour', name: 'Tour', trader: null, objectives: ['Complete Tour'], requirements: [], rewards: [], sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Tour', position: null },
    { id: 'final', name: 'Final Stretch', trader: { id: 'fence', name: 'Fence', imageUrl: 'https://assets.example/fence.webp' }, objectives: [
      "Read the data recovered from Fence's laptop",
      'Eliminate 15 Black Division operatives in The Lab',
      'Destroy the transmitter on the power line tower on Customs',
      'Locate the hidden relay station on Woods',
    ], requirements: ['Complete Tour', 'Bring supplies without delay'], rewards: [{ text: 'Experience', item: null }, { text: '1× THICC Weapon case', item: { id: '1', tarkovId: 'case', name: 'THICC Weapon case', shortName: null, iconUrl: 'https://assets.example/case.webp' } }], sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Final_Stretch', position: null },
    { id: 'consequences', name: 'Consequences of Our Decisions', trader: { id: 'mechanic', name: 'Mechanic', imageUrl: null }, objectives: [], requirements: [], rewards: [], sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Consequences_of_Our_Decisions', position: null },
    { id: 'desperate', name: 'Desperate Assault', trader: { id: 'mechanic', name: 'Mechanic', imageUrl: null }, objectives: [], requirements: [], rewards: [], sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Desperate_Assault', position: null },
    { id: 'stay', name: 'Stay Clear of Blast Zone', trader: null, objectives: [], requirements: [], rewards: [], sourceUrl: 'https://example.com/stay', position: null },
    { id: 'break', name: 'Break the Chain', trader: null, objectives: [], requirements: [], rewards: [], sourceUrl: 'https://example.com/break', position: null },
  ],
  edges: [
    { fromQuestId: 'tour', toQuestId: 'final', type: 'normal' },
    { fromQuestId: 'final', toQuestId: 'consequences', type: 'choice' },
    { fromQuestId: 'final', toQuestId: 'desperate', type: 'normal' },
    { fromQuestId: 'consequences', toQuestId: 'desperate', type: 'normal' },
    { fromQuestId: 'desperate', toQuestId: 'stay', type: 'normal' },
    { fromQuestId: 'desperate', toQuestId: 'break', type: 'normal' },
  ],
}

describe('SeasonalQuestlineGraph', () => {
  it('renders normal and labelled choice edges with one converged Desperate Assault node', () => {
    render(<SeasonalQuestlineGraph result={result} />)
    expect(screen.getAllByRole('button', { name: /^Desperate Assault, seasonal quest/ })).toHaveLength(1)
    const edges = JSON.parse(screen.getByTestId('edge-state').textContent ?? '[]') as { type: string; label?: string }[]
    expect(edges.filter((edge) => edge.type === 'choice')).toEqual([expect.objectContaining({ label: 'CHOICE' })])
    expect(edges.filter((edge) => edge.type === 'normal')).toHaveLength(5)
  })

  it('updates the shared right-side detail experience and shows the exact source warning', () => {
    render(<SeasonalQuestlineGraph result={result} />)
    fireEvent.click(screen.getByRole('button', { name: /^Final Stretch, seasonal quest/ }))
    const detailsPanel = screen.getByRole('complementary', { name: 'Quest details' })
    const details = within(detailsPanel)
    expect(details.getByRole('heading', { name: 'Final Stretch' })).toBeDefined()
    const traderSummary = detailsPanel.querySelector('.quest-trader')!
    expect(traderSummary.textContent).toBe('Fence')
    const objectives = [...detailsPanel.querySelectorAll('.seasonal-objective-text')]
    expect(objectives.map((objective) => objective.textContent)).toEqual([
      "Read the data recovered from Fence's laptop",
      'Eliminate 15 Black Division operatives in The Lab',
      'Destroy the transmitter on the power line tower on Customs',
      'Locate the hidden relay station on Woods',
    ])
    for (const value of ['Fence', 'The Lab', 'Customs', 'Woods']) {
      const semantic = objectives.flatMap((objective) => [...objective.querySelectorAll<HTMLElement>('[data-semantic]')]).find((element) => element.textContent === value)
      expect(semantic?.parentElement?.classList.contains('seasonal-semantic-text')).toBe(true)
    }
    expect(objectives.flatMap((objective) => [...objective.querySelectorAll('[data-semantic]')])).toHaveLength(4)
    expect(detailsPanel.querySelector('strong[data-semantic="quest"]')?.textContent).toBe('Tour')
    const plainRequirement = details.getByText('Bring supplies without delay')
    expect(plainRequirement.querySelector('[data-semantic]')).toBeNull()
    expect(details.getByText('Experience')).toBeDefined()
    expect(details.getByText('THICC Weapon case').closest('strong')?.dataset.semantic).toBe('item')
    expect(details.getByText('THICC Weapon case').closest('li')?.querySelector('img')?.getAttribute('src')).toContain('case.webp')
    expect(traderSummary.querySelector('img')?.getAttribute('src')).toContain('fence.webp')
    expect(details.queryByRole('heading', { name: 'Previous' })).toBeNull()
    expect(details.queryByRole('heading', { name: 'Next' })).toBeNull()
    expect(details.getByRole('listitem', { name: 'Comes from Tour' })).toBeDefined()
    expect(details.getByRole('listitem', { name: 'Leads to Consequences of Our Decisions' })).toBeDefined()
    expect(details.getByText('Consequences of Our Decisions').parentElement?.textContent).toContain('CHOICE')
    expect([...detailsPanel.querySelectorAll('.section-count')].map((badge) => badge.textContent)).toEqual(['4', '2', '2'])
    expect(detailsPanel.classList.contains('seasonal-details')).toBe(true)
    expect(detailsPanel.classList.contains('acquisition-details')).toBe(true)
    expect(details.getByRole('link', { name: /Open quest wiki/ }).getAttribute('href')).toContain('/wiki/Final_Stretch')
    expect(details.getByRole('note').textContent).toBe('Wiki or this source may be outdated')
    fireEvent.click(screen.getByRole('button', { name: /^Tour, seasonal quest/ }))
    expect(details.getByText('—')).toBeDefined()
  })

  it('preserves page wheel scrolling and Shift plus wheel graph zoom', () => {
    render(<SeasonalQuestlineGraph result={result} />)
    expect(JSON.parse(screen.getByTestId('wheel-config').textContent ?? '{}')).toEqual({ zoomOnScroll: false, panOnScroll: false, zoomActivationKeyCode: 'Shift', preventScrolling: false })
    fireEvent.keyDown(document, { key: 'Shift', code: 'ShiftLeft' })
    expect(JSON.parse(screen.getByTestId('wheel-config').textContent ?? '{}').preventScrolling).toBe(true)
    fireEvent.keyUp(document, { key: 'Shift', code: 'ShiftLeft' })
    expect(JSON.parse(screen.getByTestId('wheel-config').textContent ?? '{}').preventScrolling).toBe(false)
    expect(screen.getByText('Shift + scroll to zoom')).toBeDefined()
  })
})
