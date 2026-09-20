import type { UnlockOption } from '../api/types'

type UnlockOptionSelectorProps = { options: UnlockOption[]; selectedOfferId: string | null; onSelect: (option: UnlockOption) => void }

export function UnlockOptionSelector({ options, selectedOfferId, onSelect }: UnlockOptionSelectorProps) {
  return (
    <fieldset className="option-list">
      <legend>{options.length === 1 ? 'Quest-gated trader option' : 'Choose an unlock option'}</legend>
      {options.map((option) => (
        <label className={`option-card${selectedOfferId === option.offerId ? ' selected' : ''}`} key={option.offerId}>
          <input type="radio" name="unlock-option" value={option.offerId} checked={selectedOfferId === option.offerId} onChange={() => onSelect(option)} />
          <span className="option-copy">
            <strong>{option.trader.name} LL{option.loyaltyLevel}</strong>
            <span>{option.sourceType === 'MoneySale' ? 'Trader sale' : 'Barter'} · unlocked by {option.unlockTask.name}</span>
            {option.sourceType === 'Barter' && option.externalOfferId && <span className="quiet">Barter offer {option.externalOfferId}</span>}
          </span>
        </label>
      ))}
    </fieldset>
  )
}
