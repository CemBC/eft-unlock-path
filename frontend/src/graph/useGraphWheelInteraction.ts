import { useKeyPress } from '@xyflow/react'

export function useGraphWheelInteraction() {
  const isShiftPressed = useKeyPress('Shift')

  // React Flow must prevent the wheel event only while it owns Shift-activated zoom.
  return {
    zoomOnScroll: false,
    panOnScroll: false,
    zoomActivationKeyCode: 'Shift',
    preventScrolling: isShiftPressed,
  } as const
}
