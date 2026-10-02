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
  questlineId: 'wiki-manual:fandom-page:45602', name: 'Seasonal Questline', source: 'WikiManual',
  quests: [
    { id: 'tour', name: 'Tour', trader: null, objectives: ['Complete Tour'], requirements: [], rewards: [], sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Tour' },
    { id: 'final', name: 'Final Stretch', trader: 'Fence', objectives: ['Hand over the laptop'], requirements: ['Complete Sheep'], rewards: ['Experience'], sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Final_Stretch' },
    { id: 'consequences', name: 'Consequences of Our Decisions', trader: 'Mechanic', objectives: [], requirements: [], rewards: [], sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Consequences_of_Our_Decisions' },
    { id: 'desperate', name: 'Desperate Assault', trader: 'Mechanic', objectives: [], requirements: [], rewards: [], sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Desperate_Assault' },
  ],
  edges: [
    { fromQuestId: 'tour', toQuestId: 'final', type: 'normal' },
    { fromQuestId: 'final', toQuestId: 'consequences', type: 'choice' },
    { fromQuestId: 'final', toQuestId: 'desperate', type: 'normal' },
    { fromQuestId: 'consequences', toQuestId: 'desperate', type: 'normal' },
  ],
}

describe('SeasonalQuestlineGraph', () => {
  it('renders normal and labelled choice edges with one converged Desperate Assault node', () => {
    render(<SeasonalQuestlineGraph result={result} />)
    expect(screen.getAllByRole('button', { name: /^Desperate Assault, seasonal quest/ })).toHaveLength(1)
    const edges = JSON.parse(screen.getByTestId('edge-state').textContent ?? '[]') as { type: string; label?: string }[]
    expect(edges.filter((edge) => edge.type === 'choice')).toEqual([expect.objectContaining({ label: 'CHOICE' })])
    expect(edges.filter((edge) => edge.type === 'normal')).toHaveLength(3)
  })

  it('updates the shared right-side detail experience and shows the exact source warning', () => {
    render(<SeasonalQuestlineGraph result={result} />)
    fireEvent.click(screen.getByRole('button', { name: /^Final Stretch, seasonal quest/ }))
    const details = within(screen.getByRole('complementary', { name: 'Quest details' }))
    expect(details.getByRole('heading', { name: 'Final Stretch' })).toBeDefined()
    expect(details.getByText('Fence')).toBeDefined()
    expect(details.getByText('Hand over the laptop')).toBeDefined()
    expect(details.getByText('Complete Sheep')).toBeDefined()
    expect(details.getByText('Experience')).toBeDefined()
    expect(details.getByText('Consequences of Our Decisions').parentElement?.textContent).toContain('CHOICE')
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
