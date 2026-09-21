import { useMemo, useState } from 'react'
import { Background, Controls, ReactFlow, type NodeTypes } from '@xyflow/react'
import '@xyflow/react/dist/style.css'
import type { AcquisitionPathResponse, QuestAcquisitionGraphNode } from '../api/types'
import { toAcquisitionFlowGraph } from '../graph/toAcquisitionFlowGraph'
import { AcquisitionNode, AcquisitionQuestNode, ItemTargetNode } from './AcquisitionNodes'
import { AcquisitionQuestDetails } from './AcquisitionQuestDetails'
import { minimumPlayerLevel } from './acquisitionPresentation'

const nodeTypes: NodeTypes = { quest: AcquisitionQuestNode, item: ItemTargetNode, acquisition: AcquisitionNode }

export function AcquisitionGraph({ result }: { result: AcquisitionPathResponse }) {
  return <AcquisitionGraphView key={`${result.item.id}:${result.acquisitionMethod.id}`} result={result} />
}

function AcquisitionGraphView({ result }: { result: AcquisitionPathResponse }) {
  const flow = useMemo(() => toAcquisitionFlowGraph(result), [result])
  const [selectedNodeId, setSelectedNodeId] = useState<string | null>(null)
  const [hoveredNodeId, setHoveredNodeId] = useState<string | null>(null)
  const [focusedNodeId, setFocusedNodeId] = useState<string | null>(null)
  const nodes = useMemo(() => flow.nodes.map((node) => ({ ...node, selected: node.id === selectedNodeId, data: { ...node.data, onSelectQuest: setSelectedNodeId, onHoverQuest: setHoveredNodeId, onFocusQuest: setFocusedNodeId } })), [flow.nodes, selectedNodeId])
  const questNode = (id: string | null): QuestAcquisitionGraphNode | undefined => { const node = nodes.find((candidate) => candidate.id === id)?.data.graphNode; return node?.nodeType === 'Quest' ? node : undefined }
  const selected = questNode(selectedNodeId)
  const preview = questNode(hoveredNodeId ?? focusedNodeId)
  const questCount = result.nodes.filter((node) => node.nodeType === 'Quest').length
  return <section className="acquisition-graph-section" aria-label="Item acquisition path">
    <div className="graph-disclosures">
      {result.metadata.hasAdditionalGates && <p className="graph-notice" role="note">Some quests have additional availability gates outside the prerequisite edges.</p>}
      {result.metadata.skippedCycleEdgeCount > 0 && <p className="graph-warning" role="status">The backend skipped {result.metadata.skippedCycleEdgeCount} cycle-causing edge{result.metadata.skippedCycleEdgeCount === 1 ? '' : 's'}.</p>}
    </div>
    <div className="graph-workspace">
      <div className="graph-column">
        <p className="sr-only" id="acquisition-graph-help">Use Tab to focus quest nodes. Press Enter or Space to pin quest details.</p>
        <div className="quest-preview" role="status" aria-label="Quest preview">{preview ? <><strong>{preview.quest.name}</strong><span>{preview.quest.trader?.name ?? 'Trader not listed'}</span><span>{minimumPlayerLevel(preview.quest.minPlayerLevel) ? `Player ${minimumPlayerLevel(preview.quest.minPlayerLevel)}` : 'Minimum level not specified'}</span>{preview.quest.traderRequirements.length > 0 && <span>{preview.quest.traderRequirements.length} trader requirement{preview.quest.traderRequirements.length === 1 ? '' : 's'}</span>}</> : <span className="quiet">Hover or focus a quest for a preview. Click to pin details.</span>}</div>
        <div className="graph-viewport acquisition-viewport" role="region" aria-label="Interactive acquisition graph" aria-describedby="acquisition-graph-help">
          <ReactFlow nodes={nodes} edges={flow.edges} nodeTypes={nodeTypes} fitView fitViewOptions={{ padding: .24, minZoom: .08, maxZoom: 1 }} minZoom={.05} maxZoom={1.7} nodesConnectable={false} nodesDraggable={false} nodesFocusable={false} edgesFocusable={false} deleteKeyCode={null} elementsSelectable onNodeClick={(_, node) => { if (node.data.graphNode.nodeType === 'Quest') setSelectedNodeId(node.id) }} onPaneClick={() => setSelectedNodeId(null)}>
            <Background color="#33423b" gap={28} size={1} /><Controls showInteractive={false} />
          </ReactFlow>
        </div>
        {questCount === 0 && <p className="canvas-caption">This acquisition does not depend on a quest. The graph shows the acquisition method leading directly to the item.</p>}
        {questCount === 1 && result.edges.every((edge) => edge.type !== 'QuestPrerequisite') && <p className="canvas-caption">This quest has no explicit prerequisites in the current data.</p>}
      </div>
      <AcquisitionQuestDetails node={selected} result={result} onClose={() => setSelectedNodeId(null)} />
    </div>
  </section>
}
