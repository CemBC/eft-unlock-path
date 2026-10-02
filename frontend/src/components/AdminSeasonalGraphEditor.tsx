import { useEffect, useMemo, useState } from 'react'
import { Background, Controls, Handle, Position, ReactFlow, useNodesState, type EdgeTypes, type NodeProps, type NodeTypes } from '@xyflow/react'
import type { AdminSeasonalQuestlineEdge, AdminSeasonalQuestlineEditor, SeasonalQuestlineResponse } from '../api/types'
import { toSeasonalFlowGraph, type SeasonalFlowNode } from '../graph/toSeasonalFlowGraph'
import { SeasonalSelfEdge } from './SeasonalSelfEdge'

type EditorNode = SeasonalFlowNode

function AdminQuestNode({ data, selected }: NodeProps<EditorNode>) {
  return <div className={`admin-seasonal-node${selected ? ' selected' : ''}`}>
    <Handle type="target" position={Position.Left} />
    <Handle id="failure-target" type="target" position={Position.Top} className="seasonal-failure-handle" />
    <span className="node-kind">Seasonal quest</span>
    <strong>{data.quest.name}</strong>
    <small>{data.quest.trader?.name ?? 'Trader —'}</small>
    <Handle type="source" position={Position.Right} />
    <Handle id="failure-source" type="source" position={Position.Bottom} className="seasonal-failure-handle" />
  </div>
}

const nodeTypes: NodeTypes = { seasonalQuest: AdminQuestNode }
const edgeTypes: EdgeTypes = { seasonalSelf: SeasonalSelfEdge }
const relationshipTypes = ['normal', 'choice', 'success', 'failure'] as const

export function AdminSeasonalGraphEditor({ editor, busy, onSaveEdges, onResetEdges, onSaveLayout, onResetLayout,
  onSaveTrader, onResetTrader }: {
  editor: AdminSeasonalQuestlineEditor
  busy: boolean
  onSaveEdges: (edges: AdminSeasonalQuestlineEdge[]) => Promise<void>
  onResetEdges: () => Promise<void>
  onSaveLayout: (positions: { questId: string; x: number; y: number }[]) => Promise<void>
  onResetLayout: () => Promise<void>
  onSaveTrader: (questId: string, traderId: string) => Promise<void>
  onResetTrader: (questId: string) => Promise<void>
}) {
  const graph = useMemo<SeasonalQuestlineResponse>(() => ({
    questlineId: editor.questlineId, name: 'Kord Breach', source: editor.source,
    quests: editor.quests.map((quest) => ({ id: quest.id, name: quest.name, trader: quest.trader, objectives: quest.objectives,
      requirements: quest.requirements, rewards: quest.rewards, sourceUrl: quest.sourceUrl, position: quest.position })),
    edges: editor.effectiveEdges,
  }), [editor])
  const flow = useMemo(() => toSeasonalFlowGraph(graph), [graph])
  const [nodes, setNodes, onNodesChange] = useNodesState<EditorNode>(flow.nodes)
  const [selectedId, setSelectedId] = useState<string | null>(flow.nodes[0]?.id ?? null)
  const [edges, setEdges] = useState<AdminSeasonalQuestlineEdge[]>(editor.effectiveEdges)
  const [layoutDirty, setLayoutDirty] = useState(false)
  const [edgesDirty, setEdgesDirty] = useState(false)
  const displayEdges = useMemo(() => toSeasonalFlowGraph({ ...graph, edges }).edges, [edges, graph])
  const selected = editor.quests.find((quest) => quest.id === selectedId)
  const outgoing = edges.map((edge, index) => ({ edge, index })).filter(({ edge }) => edge.fromQuestId === selectedId)
  const selectedTraderId = selected?.traderOverrideId ?? selected?.trader?.id ?? ''

  useEffect(() => {
    setNodes(flow.nodes); setEdges(editor.effectiveEdges); setLayoutDirty(false); setEdgesDirty(false)
    setSelectedId((current) => current && editor.quests.some((quest) => quest.id === current) ? current : editor.quests[0]?.id ?? null)
  }, [editor, flow.nodes, setNodes])

  function updateEdge(index: number, patch: Partial<AdminSeasonalQuestlineEdge>) {
    setEdges((current) => current.map((edge, edgeIndex) => edgeIndex === index ? { ...edge, ...patch, origin: 'manual' } : edge))
    setEdgesDirty(true)
  }
  function removeEdge(index: number) {
    setEdges((current) => current.filter((_, edgeIndex) => edgeIndex !== index)); setEdgesDirty(true)
  }
  function addEdge() {
    if (!selectedId || editor.quests.length === 0) return
    setEdges((current) => [...current, { fromQuestId: selectedId, toQuestId: selectedId, type: 'normal', origin: 'manual' }])
    setEdgesDirty(true)
  }

  return <div className="admin-editor-grid">
    <div className="admin-editor-canvas">
      <ReactFlow nodes={nodes} edges={displayEdges} nodeTypes={nodeTypes} edgeTypes={edgeTypes} fitView minZoom={.05} maxZoom={1.8}
        onNodesChange={onNodesChange} nodesDraggable nodesConnectable={false} deleteKeyCode={null}
        onNodeClick={(_, node) => setSelectedId(node.id)} onNodeDragStop={() => setLayoutDirty(true)}>
        <Background color="#35413a" gap={24} size={1} /><Controls showInteractive={false} />
      </ReactFlow>
      <p className="admin-editor-hint">Drag nodes locally, then save. Relationship edits are also staged until saved.</p>
      <div className="admin-editor-actions">
        <button type="button" className="admin-primary" disabled={busy || !layoutDirty} onClick={() => void onSaveLayout(nodes.map((node) => ({ questId: node.id, x: node.position.x, y: node.position.y })))}>Save layout</button>
        <button type="button" className="admin-secondary" disabled={busy} onClick={() => void onResetLayout()}>Reset layout</button>
      </div>
    </div>
    <aside className="admin-editor-sidebar" aria-label="Seasonal relationship editor">
      {!selected ? <p className="quiet">Select a quest node to edit it.</p> : <>
        <p className="eyebrow">Selected quest</p><h3>{selected.name}</h3>
        <dl className="admin-source-summary"><div><dt>Imported trader</dt><dd>{selected.importedTrader ?? 'Unresolved'}</dd></div></dl>
        <label htmlFor="seasonal-editor-trader">Effective trader</label>
        <select id="seasonal-editor-trader" value={selectedTraderId} onChange={(event) => {
          if (event.target.value) void onSaveTrader(selected.id, event.target.value)
        }} disabled={busy}>
          <option value="">Unresolved</option>
          {editor.traders.map((trader) => <option key={trader.id} value={trader.id}>{trader.name}</option>)}
        </select>
        {selected.traderOverrideId && <button type="button" className="admin-secondary admin-inline-action" disabled={busy} onClick={() => void onResetTrader(selected.id)}>Reset trader to imported source</button>}

        <h4>Outgoing relationships</h4>
        <div className="admin-edge-list">
          {outgoing.map(({ edge, index }) => <article key={`${index}:${edge.fromQuestId}:${edge.toQuestId}:${edge.type}`} className="admin-edge-card">
            <span className={`admin-origin-badge ${edge.origin}`}>{edge.origin === 'source' ? 'SOURCE · WikiManual' : 'MANUAL OVERRIDE'}</span>
            <label>Target<select value={edge.toQuestId} onChange={(event) => updateEdge(index, { toQuestId: event.target.value })} disabled={busy}>
              {editor.quests.map((quest) => <option key={quest.id} value={quest.id}>{quest.name}</option>)}
            </select></label>
            <label>Type<select value={edge.type} onChange={(event) => updateEdge(index, { type: event.target.value as AdminSeasonalQuestlineEdge['type'] })} disabled={busy}>
              {relationshipTypes.map((type) => <option key={type} value={type}>{type[0].toUpperCase() + type.slice(1)}</option>)}
            </select></label>
            <button type="button" className="admin-secondary" disabled={busy} onClick={() => removeEdge(index)}>Remove / override</button>
          </article>)}
          {outgoing.length === 0 && <p className="quiet">No outgoing relationships.</p>}
        </div>
        <button type="button" className="admin-secondary" disabled={busy} onClick={addEdge}>+ Add relationship</button>
        <div className="admin-editor-actions">
          <button type="button" className="admin-primary" disabled={busy || !edgesDirty} onClick={() => void onSaveEdges(edges)}>Save relationship changes</button>
          <button type="button" className="admin-secondary" disabled={busy} onClick={() => void onResetEdges()}>Reset all relationships to imported source</button>
        </div>
      </>}
    </aside>
  </div>
}
