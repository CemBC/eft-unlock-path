import { useMemo, useState } from 'react'
import { Background, Controls, ReactFlow, type NodeTypes } from '@xyflow/react'
import '@xyflow/react/dist/style.css'
import type { UnlockPathResponse } from '../api/types'
import { toFlowGraph } from '../graph/toFlowGraph'
import { useGraphWheelInteraction } from '../graph/useGraphWheelInteraction'
import { QuestNode } from './QuestNode'
import { QuestDetails } from './QuestDetails'

const nodeTypes: NodeTypes = { quest: QuestNode }

export function QuestGraph({ result }: { result: UnlockPathResponse }) {
  return <QuestGraphView key={`${result.item.id}:${result.offer.id}`} result={result} />
}

function QuestGraphView({ result }: { result: UnlockPathResponse }) {
  const flow = useMemo(() => toFlowGraph(result), [result])
  const wheelInteraction = useGraphWheelInteraction()
  const [selectedTaskId, setSelectedTaskId] = useState<string | null>(null)
  const [hoveredTaskId, setHoveredTaskId] = useState<string | null>(null)
  const [focusedTaskId, setFocusedTaskId] = useState<string | null>(null)
  const nodes = useMemo(() => flow.nodes.map((node) => ({
    ...node,
    selected: node.id === selectedTaskId,
    data: { ...node.data, onSelect: setSelectedTaskId, onHover: setHoveredTaskId, onFocus: setFocusedTaskId },
  })), [flow.nodes, selectedTaskId])
  const edges = flow.edges
  const selectedTask = nodes.find((node) => node.id === selectedTaskId)?.data.task
  const previewTask = nodes.find((node) => node.id === (hoveredTaskId ?? focusedTaskId))?.data.task

  return (
    <section className="quest-graph-section" aria-label="Prerequisite quest graph">
      <div className="graph-context">
        <div>
          <p className="eyebrow">Target item</p>
          <strong>{result.item.name}</strong>
        </div>
        {result.graph.metadata.hasAdditionalGates && <p className="graph-notice" role="note">Additional availability gates exist. This prerequisite graph does not show every availability condition.</p>}
        {result.graph.metadata.skippedCycleEdgeCount > 0 && <p className="graph-warning" role="status">Source data contains a prerequisite cycle. The backend omitted {result.graph.metadata.skippedCycleEdgeCount} cycle-causing edge{result.graph.metadata.skippedCycleEdgeCount === 1 ? '' : 's'}.</p>}
      </div>
      <div className="graph-workspace">
      <div className="graph-column">
      <p className="sr-only" id="graph-help">Use Tab to focus quest nodes. Press Enter or Space to select a quest and show its details. Hold Shift while scrolling to zoom the graph.</p>
      <div className="quest-preview" role="status" aria-label="Quest preview">
        {previewTask ? <><strong>{previewTask.name}</strong><span>{previewTask.trader?.name ?? 'Trader not listed'}</span><span>{previewTask.minPlayerLevel === null ? 'Minimum level not listed' : `Player Lv ${previewTask.minPlayerLevel}`}</span>{previewTask.hasTraderRequirements && <span>Trader requirements</span>}</> : <span className="quiet">Hover or focus a quest for a preview. Select it to view all requirements.</span>}
      </div>
      <div className="graph-viewport" role="region" aria-label="Interactive quest graph" aria-describedby="graph-help">
        <ReactFlow
          nodes={nodes}
          edges={edges}
          nodeTypes={nodeTypes}
          fitView
          fitViewOptions={{ padding: 0.18, minZoom: 0.05, maxZoom: 1 }}
          minZoom={0.05}
          maxZoom={1.6}
          {...wheelInteraction}
          nodesConnectable={false}
          nodesDraggable={false}
          nodesFocusable={false}
          edgesFocusable={false}
          deleteKeyCode={null}
          elementsSelectable
          onNodeClick={(_, node) => setSelectedTaskId(node.id)}
          onPaneClick={() => setSelectedTaskId(null)}
          ariaLabelConfig={{ 'node.a11yDescription.default': 'Quest node' }}
        >
          <Background color="#35413a" gap={24} size={1} />
          <Controls showInteractive={false} />
        </ReactFlow>
        <span className="graph-zoom-hint" aria-hidden="true">Shift + scroll to zoom</span>
      </div>
      {nodes.length === 1 && <p className="quiet single-node-note">{result.graph.metadata.skippedCycleEdgeCount > 0 ? 'No prerequisite edges remain in this graph after cycle handling.' : 'This unlock quest has no explicit prerequisite quests.'}</p>}
      </div>
      <QuestDetails task={selectedTask} graph={result.graph} onClose={() => setSelectedTaskId(null)} />
      </div>
    </section>
  )
}
