import { InfoDialog } from './InfoDialog'

export function DataInfoDialog({ onClose }: { onClose: () => void }) {
  return <InfoDialog closeLabel="Close data information" eyebrow="Data information" summaryId="data-info-summary" title="About EFT Unlock Path data" titleId="data-info-title" onClose={onClose}>
      <p id="data-info-summary">EFT Unlock Path primarily uses structured game data provided through tarkov.dev.</p>
      <dl>
        <div><dt>Why this source?</dt><dd>Whenever possible, tarkov.dev derives its data from the game itself, helping it track the current in-game state after patches.</dd></div>
        <div><dt>Known limitations</dt><dd>No external source is perfect. Some values may be missing, outdated, ambiguous, or difficult to verify directly. EFT Unlock Path does not invent missing values; unreliable details may be omitted or shown with a limited fallback.</dd></div>
        <div><dt>Wiki usage</dt><dd>The Escape from Tarkov Wiki is a useful reference, but it is not the application's production source of truth.</dd></div>
      </dl>
      <p className="quiet">Data may change after game updates and wipes.</p>
    </InfoDialog>
}
