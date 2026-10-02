import { BaseEdge, EdgeLabelRenderer, type EdgeProps } from '@xyflow/react'
import type { SeasonalFlowEdge } from '../graph/toSeasonalFlowGraph'

export function SeasonalSelfEdge({ id, sourceX, sourceY, markerEnd, style, label, labelStyle }: EdgeProps<SeasonalFlowEdge>) {
  const radius = 72
  const path = `M ${sourceX} ${sourceY} C ${sourceX + radius} ${sourceY - radius}, ${sourceX + radius} ${sourceY + radius}, ${sourceX} ${sourceY + 4}`
  return <>
    <BaseEdge id={id} path={path} markerEnd={markerEnd} style={style} />
    {label && <EdgeLabelRenderer><span className="seasonal-self-edge-label" style={{ color: labelStyle?.fill as string | undefined, transform: `translate(-50%, -50%) translate(${sourceX + radius}px, ${sourceY}px)` }}>{label}</span></EdgeLabelRenderer>}
  </>
}
