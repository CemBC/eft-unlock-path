import { cleanup, fireEvent, render, screen, within } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { AdminSeasonalQuestlineEditor } from '../api/types'
import { AdminSeasonalGraphEditor } from './AdminSeasonalGraphEditor'

afterEach(cleanup)

vi.mock('@xyflow/react', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@xyflow/react')>()
  type MockNode = { id: string; data: { quest: { name: string } } }
  type MockProps = { nodes?: MockNode[]; onNodeClick?: (event: unknown, node: MockNode) => void; onNodesChange?: (changes: { id: string; type: string; position?: { x: number; y: number } }[]) => void; onNodeDragStop?: (event: unknown, node: MockNode) => void; children?: ReactNode }
  return {
    ...actual,
    ReactFlow: ({ nodes = [], onNodeClick, onNodesChange, onNodeDragStop, children }: MockProps) => <div data-testid="admin-flow">
      {nodes.map((node) => <button key={node.id} onClick={(event) => onNodeClick?.(event, node)}>{node.data.quest.name}</button>)}
      <button onClick={() => { onNodesChange?.([{ id: nodes[0].id, type: 'position', position: { x: 55, y: 66 } }]); onNodeDragStop?.({}, nodes[0]) }}>Drag first node</button>
      {children}
    </div>,
    Background: () => null,
    Controls: () => null,
    Handle: () => null,
    BaseEdge: () => null,
    EdgeLabelRenderer: ({ children }: { children?: ReactNode }) => children,
  }
})

const editor: AdminSeasonalQuestlineEditor = {
  questlineId: 'wiki-manual:test', source: 'WikiManual',
  quests: [
    { id: 'a', name: 'Quest A', importedTrader: null, trader: null, traderOverrideId: null, objectives: [], requirements: [], rewards: [], sourceUrl: 'https://example.com/a', position: null },
    { id: 'b', name: 'Quest B', importedTrader: 'Fence', trader: { id: 'fence', name: 'Fence', imageUrl: 'fence.webp' }, traderOverrideId: null, objectives: [], requirements: [], rewards: [], sourceUrl: 'https://example.com/b', position: null },
  ],
  sourceEdges: [{ fromQuestId: 'a', toQuestId: 'b', type: 'normal', origin: 'source' }],
  effectiveEdges: [{ fromQuestId: 'a', toQuestId: 'b', type: 'normal', origin: 'source' }],
  traders: [{ id: 'fence', name: 'Fence', imageUrl: 'fence.webp' }],
}

describe('AdminSeasonalGraphEditor', () => {
  it('stages source-edge edits, additions including self-edges, and explicit save/reset actions', () => {
    const saveEdges = vi.fn().mockResolvedValue(undefined)
    const resetEdges = vi.fn().mockResolvedValue(undefined)
    const saveLayout = vi.fn().mockResolvedValue(undefined)
    const resetLayout = vi.fn().mockResolvedValue(undefined)
    const saveTrader = vi.fn().mockResolvedValue(undefined)
    const resetTrader = vi.fn().mockResolvedValue(undefined)
    render(<AdminSeasonalGraphEditor editor={editor} busy={false} onSaveEdges={saveEdges} onResetEdges={resetEdges}
      onSaveLayout={saveLayout} onResetLayout={resetLayout} onSaveTrader={saveTrader} onResetTrader={resetTrader} />)

    expect(screen.getByText('SOURCE · WikiManual')).toBeDefined()
    const selects = screen.getAllByRole('combobox')
    expect(within(selects[2]).getByRole('option', { name: 'Normal' })).toBeDefined()
    expect(within(selects[2]).getByRole('option', { name: 'Choice' })).toBeDefined()
    expect(within(selects[2]).getByRole('option', { name: 'Success' })).toBeDefined()
    expect(within(selects[2]).getByRole('option', { name: 'Failure' })).toBeDefined()
    fireEvent.change(selects[1], { target: { value: 'a' } })
    fireEvent.change(screen.getAllByRole('combobox')[2], { target: { value: 'success' } })
    expect(screen.getByText('MANUAL OVERRIDE')).toBeDefined()
    fireEvent.click(screen.getByRole('button', { name: '+ Add relationship' }))
    fireEvent.click(screen.getByRole('button', { name: 'Save relationship changes' }))
    expect(saveEdges).toHaveBeenCalledOnce()
    expect(saveEdges.mock.calls[0][0]).toEqual(expect.arrayContaining([
      expect.objectContaining({ fromQuestId: 'a', toQuestId: 'a', type: 'success', origin: 'manual' }),
      expect.objectContaining({ fromQuestId: 'a', toQuestId: 'a', type: 'normal', origin: 'manual' }),
    ]))
    fireEvent.click(screen.getByRole('button', { name: 'Reset all relationships to imported source' }))
    expect(resetEdges).toHaveBeenCalledOnce()

    fireEvent.click(screen.getByRole('button', { name: 'Drag first node' }))
    fireEvent.click(screen.getByRole('button', { name: 'Save layout' }))
    expect(saveLayout).toHaveBeenCalledWith(expect.arrayContaining([expect.objectContaining({ questId: 'a', x: 55, y: 66 })]))
    fireEvent.click(screen.getByRole('button', { name: 'Reset layout' }))
    expect(resetLayout).toHaveBeenCalledOnce()

    fireEvent.change(screen.getByLabelText('Effective trader'), { target: { value: 'fence' } })
    expect(saveTrader).toHaveBeenCalledWith('a', 'fence')
  })

  it('removes an effective edge locally without mutating source data before save', () => {
    const saveEdges = vi.fn().mockResolvedValue(undefined)
    render(<AdminSeasonalGraphEditor editor={editor} busy={false} onSaveEdges={saveEdges} onResetEdges={vi.fn()}
      onSaveLayout={vi.fn()} onResetLayout={vi.fn()} onSaveTrader={vi.fn()} onResetTrader={vi.fn()} />)
    fireEvent.click(screen.getByRole('button', { name: 'Remove / override' }))
    fireEvent.click(screen.getByRole('button', { name: 'Save relationship changes' }))
    expect(saveEdges).toHaveBeenCalledWith([])
    expect(editor.sourceEdges).toHaveLength(1)
  })
})
