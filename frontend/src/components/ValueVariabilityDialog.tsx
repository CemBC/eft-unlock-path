import { InfoDialog } from './InfoDialog'

export function ValueVariabilityDialog({ onClose }: { onClose: () => void }) {
  return <InfoDialog closeLabel="Close context-sensitive values" eyebrow="Value context" summaryId="value-variability-summary" title="Context-sensitive values" titleId="value-variability-title" onClose={onClose}>
    <p id="value-variability-summary">Some values in EFT can change depending on your current game state.</p>
    <p>Item purchase prices and craft durations may vary based on:</p>
    <ul className="data-variability-list">
      <li>seasonal modifiers</li>
      <li>your trader loyalty level</li>
      <li>your Hideout Management skill</li>
      <li>your Crafting skill</li>
    </ul>
    <p className="quiet">Displayed values are best treated as reference values and may differ from your exact in-game account state.</p>
  </InfoDialog>
}
