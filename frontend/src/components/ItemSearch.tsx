import { useEffect, useState } from 'react'
import { ApiClientError, searchItems } from '../api/client'
import { errorMessage } from '../api/errorMessage'
import type { ItemSearchEntry } from '../api/types'
import { SearchResults } from './SearchResults'

type ItemSearchProps = { onSelect: (item: ItemSearchEntry) => void }

export function ItemSearch({ onSelect }: ItemSearchProps) {
  const [query, setQuery] = useState('')
  const [items, setItems] = useState<ItemSearchEntry[] | null>(null)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<ApiClientError | null>(null)
  const [retry, setRetry] = useState(0)

  useEffect(() => {
    const search = query.trim()
    if (!search) { setItems(null); setError(null); setLoading(false); return }
    if (search.length > 100) { setItems(null); setError(new ApiClientError({ type: 'about:blank', title: 'Search must be 100 characters or fewer', status: 400, code: 'invalid_search' })); setLoading(false); return }

    const controller = new AbortController()
    const timeout = window.setTimeout(() => {
      setLoading(true); setError(null)
      void searchItems(search, controller.signal).then((result) => {
        if (!controller.signal.aborted) setItems(result.items)
      }).catch((reason: unknown) => {
        if (!controller.signal.aborted) {
          setItems(null)
          setError(reason instanceof ApiClientError ? reason : new ApiClientError({ type: 'about:blank', title: 'Search failed', status: 0, code: 'request_failed' }))
        }
      }).finally(() => { if (!controller.signal.aborted) setLoading(false) })
    }, 250)
    return () => { window.clearTimeout(timeout); controller.abort() }
  }, [query, retry])

  function handleSearchKeyDown(event: React.KeyboardEvent<HTMLInputElement>) {
    if ((event.key === 'ArrowDown' || event.key === 'ArrowUp') && items?.length) {
      event.preventDefault()
      const index = event.key === 'ArrowDown' ? 0 : items.length - 1
      document.getElementById(`search-result-${index}`)?.focus()
    } else if (event.key === 'Escape') {
      setQuery(''); setItems(null); setError(null)
    }
  }

  return (
    <section aria-labelledby="search-heading" className="panel">
      <h2 id="search-heading">Find an item</h2>
      <label htmlFor="item-search">Item name</label>
      <input id="item-search" type="search" autoComplete="off" value={query} onChange={(event) => setQuery(event.target.value)} onKeyDown={handleSearchKeyDown} placeholder="Try Ammunition case" aria-describedby="search-hint" aria-invalid={error?.code === 'invalid_search'} />
      <p id="search-hint" className="quiet">Search by item name. Results show quest-gated trader unlocks.</p>
      {loading && <p role="status">Searching items…</p>}
      {error && <div className="inline-state error-state" role="alert"><p>{errorMessage(error)} <span className="error-code">({error.code})</span></p><button type="button" className="secondary-button" onClick={() => setRetry((value) => value + 1)}>Retry search</button></div>}
      {!loading && !error && items !== null && <SearchResults items={items} onSelect={onSelect} />}
      {!query.trim() && <p className="quiet" role="status">Enter an item name to start.</p>}
    </section>
  )
}
