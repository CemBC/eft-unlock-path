import { useMemo, useState } from 'react'
import { Background, Controls, ReactFlow, type EdgeTypes, type NodeTypes } from '@xyflow/react'
import '@xyflow/react/dist/style.css'
import type { SeasonalQuestlineResponse } from '../api/types'
import { toSeasonalFlowGraph } from '../graph/toSeasonalFlowGraph'
import { useGraphWheelInteraction } from '../graph/useGraphWheelInteraction'
import { SeasonalQuestDetails } from './SeasonalQuestDetails'
import { SeasonalQuestNode } from './SeasonalQuestNode'
import { SeasonalSelfEdge } from './SeasonalSelfEdge'

const nodeTypes: NodeTypes = { seasonalQuest: SeasonalQuestNode }
const edgeTypes: EdgeTypes = { seasonalSelf: SeasonalSelfEdge }

export function SeasonalQuestlineGraph({ result }: { result: SeasonalQuestlineResponse }) {
  return <SeasonalQuestlineGraphView key={result.questlineId} result={result} />
}

function SeasonalQuestlineGraphView({ result }: { result: SeasonalQuestlineResponse }) {
  const flow = useMemo(() => toSeasonalFlowGraph(result), [result])
  const wheelInteraction = useGraphWheelInteraction()
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [hoveredId, setHoveredId] = useState<string | null>(null)
  const [focusedId, setFocusedId] = useState<string | null>(null)
  const nodes = useMemo(() => flow.nodes.map((node) => ({
    ...node,
    selected: node.id === selectedId,
    data: { ...node.data, onSelect: setSelectedId, onHover: setHoveredId, onFocus: setFocusedId },
  })), [flow.nodes, selectedId])
  const selected = nodes.find((node) => node.id === selectedId)?.data.quest
  const preview = nodes.find((node) => node.id === (hoveredId ?? focusedId))?.data.quest

  return <section className="seasonal-questline-section acquisition-graph-section" aria-label="Seasonal Questline graph">
    <div className="seasonal-heading"><div><p className="eyebrow">Seasonal Questline</p><h1>{result.name}</h1></div><p>{result.quests.length} quests · {result.edges.length} relationships · Imported WikiManual data</p></div>
    <div className="graph-workspace">
      <div className="graph-column">
        <p className="sr-only" id="seasonal-graph-help">Use Tab to focus quest nodes. Press Enter or Space to select a quest. Choice relationships are labelled CHOICE. Hold Shift while scrolling to zoom the graph.</p>
        <div className="quest-preview" role="status" aria-label="Quest preview">
          {preview ? <><strong>{preview.name}</strong><span>{preview.trader?.name ?? 'Trader —'}</span><span>{preview.objectives.length} objectives</span><span>{preview.rewards.length} rewards</span></> : <span className="quiet">Hover or focus a quest for a preview. Select it to view objectives, rewards, and source details.</span>}
        </div>
        <div className="graph-viewport acquisition-viewport seasonal-viewport" role="region" aria-label="Interactive Seasonal Questline graph" aria-describedby="seasonal-graph-help">
          <ReactFlow nodes={nodes} edges={flow.edges} nodeTypes={nodeTypes} edgeTypes={edgeTypes} fitView fitViewOptions={{ padding: .2, minZoom: .05, maxZoom: 1 }} minZoom={.05} maxZoom={1.6}
            {...wheelInteraction} nodesConnectable={false} nodesDraggable={false} nodesFocusable={false} edgesFocusable={false} deleteKeyCode={null} elementsSelectable
            onNodeClick={(_, node) => setSelectedId(node.id)} onPaneClick={() => setSelectedId(null)} ariaLabelConfig={{ 'node.a11yDescription.default': 'Seasonal quest node' }}>
            <Background color="#35413a" gap={24} size={1} /><Controls showInteractive={false} />
          </ReactFlow>
          <span className="graph-zoom-hint" aria-hidden="true">Shift + scroll to zoom</span>
        </div>
      </div>
      <SeasonalQuestDetails quest={selected} result={result} onClose={() => setSelectedId(null)} />
    </div>
  </section>
}
