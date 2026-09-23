import { useEffect, useRef, type ReactNode } from 'react'

type InfoDialogProps = {
  children: ReactNode
  closeLabel: string
  eyebrow: string
  summaryId: string
  title: string
  titleId: string
  onClose: () => void
}

export function InfoDialog({ children, closeLabel, eyebrow, summaryId, title, titleId, onClose }: InfoDialogProps) {
  const closeButtonRef = useRef<HTMLButtonElement>(null)
  const previousFocusRef = useRef<HTMLElement | null>(null)

  useEffect(() => {
    previousFocusRef.current = document.activeElement instanceof HTMLElement ? document.activeElement : null
    closeButtonRef.current?.focus()

    function handleKeyDown(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        event.preventDefault()
        onClose()
      } else if (event.key === 'Tab') {
        event.preventDefault()
        closeButtonRef.current?.focus()
      }
    }

    document.addEventListener('keydown', handleKeyDown)
    return () => {
      document.removeEventListener('keydown', handleKeyDown)
      previousFocusRef.current?.focus()
    }
  }, [onClose])

  return <div className="data-info-backdrop" onMouseDown={(event) => { if (event.target === event.currentTarget) onClose() }}>
    <section className="data-info-dialog" role="dialog" aria-modal="true" aria-labelledby={titleId} aria-describedby={summaryId}>
      <header>
        <div><p className="eyebrow">{eyebrow}</p><h2 id={titleId}>{title}</h2></div>
        <button ref={closeButtonRef} type="button" className="data-info-close" onClick={onClose} aria-label={closeLabel}>×</button>
      </header>
      {children}
    </section>
  </div>
}
