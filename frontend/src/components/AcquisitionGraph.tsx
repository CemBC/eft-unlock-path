import { useMemo, useState } from 'react'
import { Background, Controls, ReactFlow, type NodeTypes } from '@xyflow/react'
import '@xyflow/react/dist/style.css'
import type { AcquisitionPathResponse, QuestAcquisitionGraphNode } from '../api/types'
import { toAcquisitionFlowGraph } from '../graph/toAcquisitionFlowGraph'
import { useGraphWheelInteraction } from '../graph/useGraphWheelInteraction'
import { AcquisitionQuestNode, ItemTargetNode } from './AcquisitionNodes'
import { AcquisitionQuestDetails } from './AcquisitionQuestDetails'
import { minimumPlayerLevel } from './acquisitionPresentation'

const nodeTypes: NodeTypes = { quest: AcquisitionQuestNode, item: ItemTargetNode }

export function AcquisitionGraph({ result }: { result: AcquisitionPathResponse }) {
  return <AcquisitionGraphView key={`${result.item.id}:${result.acquisitionMethod.id}`} result={result} />
}

function AcquisitionGraphView({ result }: { result: AcquisitionPathResponse }) {
  const flow = useMemo(() => toAcquisitionFlowGraph(result), [result])
  const wheelInteraction = useGraphWheelInteraction()
  const [selectedNodeId, setSelectedNodeId] = useState<string | null>(null)
  const [hoveredNodeId, setHoveredNodeId] = useState<string | null>(null)
  const [focusedNodeId, setFocusedNodeId] = useState<string | null>(null)
  const nodes = useMemo(() => flow.nodes.map((node) => ({ ...node, selected: node.id === selectedNodeId, data: { ...node.data, onSelectQuest: setSelectedNodeId, onHoverQuest: setHoveredNodeId, onFocusQuest: setFocusedNodeId } })), [flow.nodes, selectedNodeId])
  const activeNodeId = selectedNodeId ?? hoveredNodeId ?? focusedNodeId
  const edges = useMemo(() => {
    if (!activeNodeId) return flow.edges
    const activeEdges = new Set<string>()
    const visit = (nodeId: string, direction: 'incoming' | 'outgoing', seen = new Set<string>()) => {
      if (seen.has(nodeId)) return
      seen.add(nodeId)
      for (const edge of flow.edges) {
        const matches = direction === 'incoming' ? edge.target === nodeId : edge.source === nodeId
        if (!matches) continue
        activeEdges.add(edge.id)
        visit(direction === 'incoming' ? edge.source : edge.target, direction, seen)
      }
    }
    visit(activeNodeId, 'incoming'); visit(activeNodeId, 'outgoing')
    return flow.edges.map((edge) => activeEdges.has(edge.id) ? { ...edge, className: 'active-path-edge', style: { ...edge.style, filter: 'brightness(1.25) drop-shadow(0 0 4px currentColor)' } } : edge)
  }, [activeNodeId, flow.edges])
  const questNode = (id: string | null): QuestAcquisitionGraphNode | undefined => { const node = nodes.find((candidate) => candidate.id === id)?.data.graphNode; return node?.nodeType === 'Quest' ? node : undefined }
  const selected = questNode(selectedNodeId)
  const preview = questNode(hoveredNodeId ?? focusedNodeId)
  const questCount = result.nodes.filter((node) => node.nodeType === 'Quest').length
  return <section className="acquisition-graph-section" aria-label="Item acquisition path">
    <div className="graph-disclosures">
      {result.metadata.hasAdditionalGates && <p className="graph-notice" role="note">Some quests have an additional game-state requirement.</p>}
    </div>
    <div className="graph-workspace">
      <div className="graph-column">
        <p className="sr-only" id="acquisition-graph-help">Use Tab to focus quest nodes. Press Enter or Space to pin quest details. Hold Shift while scrolling to zoom the graph.</p>
        <div className="quest-preview" role="status" aria-label="Quest preview">{preview ? <><strong>{preview.quest.name}</strong>{preview.quest.trader && <span>{preview.quest.trader.name}</span>}{minimumPlayerLevel(preview.quest.minPlayerLevel) && <span>Player {minimumPlayerLevel(preview.quest.minPlayerLevel)}</span>}{preview.quest.traderRequirements.length > 0 && <span>{preview.quest.traderRequirements.length} trader requirement{preview.quest.traderRequirements.length === 1 ? '' : 's'}</span>}</> : <span className="quiet">Hover or focus a quest for a preview. Click to pin details.</span>}</div>
        <div className="graph-viewport acquisition-viewport" role="region" aria-label="Interactive acquisition graph" aria-describedby="acquisition-graph-help">
          <ReactFlow nodes={nodes} edges={edges} nodeTypes={nodeTypes} fitView fitViewOptions={{ padding: .24, minZoom: .08, maxZoom: 1 }} minZoom={.05} maxZoom={1.7} {...wheelInteraction} nodesConnectable={false} nodesDraggable={false} nodesFocusable={false} edgesFocusable={false} deleteKeyCode={null} elementsSelectable onNodeClick={(_, node) => { if (node.data.graphNode.nodeType === 'Quest') setSelectedNodeId(node.id) }} onPaneClick={() => setSelectedNodeId(null)}>
            <Background color="#33423b" gap={28} size={1} /><Controls showInteractive={false} />
          </ReactFlow>
          <span className="graph-zoom-hint" aria-hidden="true">Shift + scroll to zoom</span>
        </div>
        {questCount === 0 && <p className="canvas-caption">This acquisition does not depend on a quest.</p>}
        {questCount === 1 && result.edges.every((edge) => edge.type !== 'QuestPrerequisite') && <p className="canvas-caption">This quest has no explicit prerequisites in the current data.</p>}
      </div>
      <AcquisitionQuestDetails node={selected} result={result} onClose={() => setSelectedNodeId(null)} />
    </div>
  </section>
}
