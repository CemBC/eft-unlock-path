import { useEffect, useRef } from 'react'

export function DataInfoDialog({ onClose }: { onClose: () => void }) {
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
    <section className="data-info-dialog" role="dialog" aria-modal="true" aria-labelledby="data-info-title" aria-describedby="data-info-summary">
      <header>
        <div><p className="eyebrow">Data information</p><h2 id="data-info-title">About EFT Unlock Path data</h2></div>
        <button ref={closeButtonRef} type="button" className="data-info-close" onClick={onClose} aria-label="Close data information">×</button>
      </header>
      <p id="data-info-summary">EFT Unlock Path primarily uses structured game data provided through tarkov.dev.</p>
      <dl>
        <div><dt>Why this source?</dt><dd>Whenever possible, tarkov.dev derives its data from the game itself, helping it track the current in-game state after patches.</dd></div>
        <div><dt>Known limitations</dt><dd>No external source is perfect. Some values may be missing, outdated, ambiguous, or difficult to verify directly. EFT Unlock Path does not invent missing values; unreliable details may be omitted or shown with a limited fallback.</dd></div>
        <div><dt>Wiki usage</dt><dd>The Escape from Tarkov Wiki is a useful reference, but it is not the application's production source of truth.</dd></div>
      </dl>
      <p className="quiet">Data may change after game updates and wipes.</p>
    </section>
  </div>
}
