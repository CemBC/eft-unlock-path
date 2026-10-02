import { BaseEdge, EdgeLabelRenderer, type EdgeProps } from '@xyflow/react'
import type { SeasonalFlowEdge } from '../graph/toSeasonalFlowGraph'

export function SeasonalSelfEdge({ id, sourceX, sourceY, targetX, targetY, markerEnd, style, label, labelStyle }: EdgeProps<SeasonalFlowEdge>) {
  const radius = 84
  const path = `M ${sourceX} ${sourceY} C ${sourceX + radius} ${sourceY + radius}, ${targetX + radius} ${targetY - radius}, ${targetX} ${targetY}`
  const labelX = Math.max(sourceX, targetX) + radius
  const labelY = (sourceY + targetY) / 2
  return <>
    <BaseEdge id={id} path={path} markerEnd={markerEnd} style={style} />
    {label && <EdgeLabelRenderer><span className="seasonal-self-edge-label" style={{ color: labelStyle?.fill as string | undefined, transform: `translate(-50%, -50%) translate(${labelX}px, ${labelY}px)` }}>{label}</span></EdgeLabelRenderer>}
  </>
}
