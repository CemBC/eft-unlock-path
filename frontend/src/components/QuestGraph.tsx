import { useMemo, useState } from 'react'
import { Background, Controls, ReactFlow, type NodeTypes } from '@xyflow/react'
import '@xyflow/react/dist/style.css'
import type { UnlockPathResponse } from '../api/types'
import { toFlowGraph } from '../graph/toFlowGraph'
import { QuestNode } from './QuestNode'

const nodeTypes: NodeTypes = { quest: QuestNode }

export function QuestGraph({ result }: { result: UnlockPathResponse }) {
  const { nodes, edges } = useMemo(() => toFlowGraph(result), [result])
  const [selectedTaskId, setSelectedTaskId] = useState<string | null>(null)
  const selectedTask = nodes.find((node) => node.id === selectedTaskId)?.data.task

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
      <div className="graph-viewport" role="region" aria-label="Interactive quest graph">
        <ReactFlow
          nodes={nodes}
          edges={edges}
          nodeTypes={nodeTypes}
          fitView
          fitViewOptions={{ padding: 0.24, minZoom: 0.35, maxZoom: 1.3 }}
          minZoom={0.2}
          maxZoom={1.6}
          nodesConnectable={false}
          elementsSelectable
          onNodeClick={(_, node) => setSelectedTaskId(node.id)}
          onPaneClick={() => setSelectedTaskId(null)}
          ariaLabelConfig={{ 'node.a11yDescription.default': 'Quest node' }}
        >
          <Background color="#35413a" gap={24} size={1} />
          <Controls showInteractive={false} />
        </ReactFlow>
      </div>
      {selectedTask && <div className="selected-quest-summary" aria-live="polite">
        <p className="eyebrow">Selected quest</p>
        <strong>{selectedTask.name}</strong>
        <span>{selectedTask.minPlayerLevel === null ? 'No minimum player level listed' : `Minimum player level ${selectedTask.minPlayerLevel}`}</span>
        {selectedTask.trader && <span>Trader: {selectedTask.trader.name}</span>}
        {selectedTask.hasTraderRequirements && <span>Trader requirements are listed for this quest.</span>}
      </div>}
      {nodes.length === 1 && <p className="quiet single-node-note">This unlock quest has no explicit prerequisite quests.</p>}
    </section>
  )
}
