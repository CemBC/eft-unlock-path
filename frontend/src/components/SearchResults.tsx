import type { ItemSearchEntry } from '../api/types'

type SearchResultsProps = { items: ItemSearchEntry[]; onSelect: (item: ItemSearchEntry) => void; onDismiss?: () => void }

export function SearchResults({ items, onSelect, onDismiss }: SearchResultsProps) {
  if (items.length === 0) return <p className="quiet" role="status">No matching items found.</p>

  return (
    <ul className="search-results" id="item-search-results" aria-label="Matching items">
      {items.map((item, index) => (
        <li key={item.id}>
          <button className="item-result" id={`search-result-${index}`} type="button" onClick={() => onSelect(item)} onKeyDown={(event) => {
            if (event.key === 'Enter') {
              event.preventDefault(); onSelect(item)
            } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
              event.preventDefault()
              const next = event.key === 'ArrowDown' ? Math.min(index + 1, items.length - 1) : index - 1
              if (next < 0) document.getElementById('item-search')?.focus()
              else document.getElementById(`search-result-${next}`)?.focus()
            } else if (event.key === 'Escape') { document.getElementById('item-search')?.focus(); onDismiss?.() }
          }}>
            {item.iconUrl && <img src={item.iconUrl} alt="" loading="lazy" />}
            <span className="item-result-copy"><strong>{item.name}</strong>{item.shortName && <span>{item.shortName}</span>}</span>
            <span className="result-counts"><span>{item.acquisitionMethodCount} method{item.acquisitionMethodCount === 1 ? '' : 's'}</span><span>{item.questPathCount} quest path{item.questPathCount === 1 ? '' : 's'}</span></span>
          </button>
        </li>
      ))}
    </ul>
  )
}
