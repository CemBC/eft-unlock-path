import type { ItemSearchEntry } from '../api/types'

type SearchResultsProps = { items: ItemSearchEntry[]; onSelect: (item: ItemSearchEntry) => void }

export function SearchResults({ items, onSelect }: SearchResultsProps) {
  if (items.length === 0) return <p className="quiet" role="status">No matching items found.</p>

  return (
    <ul className="search-results" aria-label="Matching items">
      {items.map((item) => (
        <li key={item.id}>
          <button className="item-result" type="button" onClick={() => onSelect(item)}>
            {item.iconUrl && <img src={item.iconUrl} alt="" loading="lazy" />}
            <span className="item-result-copy"><strong>{item.name}</strong>{item.shortName && <span>{item.shortName}</span>}</span>
            <span className="count-badge">{item.questGatedUnlockCount} unlock{item.questGatedUnlockCount === 1 ? '' : 's'}</span>
          </button>
        </li>
      ))}
    </ul>
  )
}
