import { useEffect, useRef, useState } from 'react'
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
  const suppressSelectedItemSearch = useRef(false)

  useEffect(() => {
    const search = query.trim()
    if (suppressSelectedItemSearch.current) { suppressSelectedItemSearch.current = false; setLoading(false); return }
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

  function select(item: ItemSearchEntry) {
    suppressSelectedItemSearch.current = true
    setQuery(item.name)
    setItems(null)
    setError(null)
    onSelect(item)
  }

  return (
    <section aria-labelledby="search-heading" className="search-surface">
      <h2 id="search-heading" className="sr-only">Find an item</h2>
      <label htmlFor="item-search" className="sr-only">Item name</label>
      <span className="search-icon" aria-hidden="true">⌕</span>
      <input id="item-search" type="search" autoComplete="off" value={query} onChange={(event) => setQuery(event.target.value)} onKeyDown={handleSearchKeyDown} placeholder="Search items…" aria-describedby="search-hint" aria-invalid={error?.code === 'invalid_search'} aria-controls="item-search-results" />
      <p id="search-hint" className="sr-only">Search items by name. Results include all supported acquisition methods and quest paths.</p>
      {loading && <p role="status">Searching items…</p>}
      {error && <div className="inline-state error-state" role="alert"><p>{errorMessage(error)} <span className="error-code">({error.code})</span></p><button type="button" className="secondary-button" onClick={() => setRetry((value) => value + 1)}>Retry search</button></div>}
      {!loading && !error && items !== null && <SearchResults items={items} onSelect={select} />}
    </section>
  )
}
