import { useEffect, useRef, useState } from 'react'
import { ApiClientError, searchItems } from '../api/client'
import { errorMessage } from '../api/errorMessage'
import type { GameMode, ItemSearchEntry } from '../api/types'
import { SearchResults } from './SearchResults'

type ItemSearchProps = { gameMode?: GameMode; onSelect: (item: ItemSearchEntry) => void }

function categoryLabel(value: string): string {
  return value.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/[-_]+/g, ' ').replace(/^./, (letter) => letter.toUpperCase())
}

export function ItemSearch({ gameMode = 'regular', onSelect }: ItemSearchProps) {
  const [query, setQuery] = useState('')
  const [category, setCategory] = useState<string | null>(null)
  const [categories, setCategories] = useState<string[]>([])
  const [items, setItems] = useState<ItemSearchEntry[] | null>(null)
  const [open, setOpen] = useState(false)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<ApiClientError | null>(null)
  const [retry, setRetry] = useState(0)
  const suppressSelectedItemSearch = useRef(false)
  const searchSurface = useRef<HTMLElement>(null)

  useEffect(() => {
    if (!open) return
    function closeOnOutsidePointer(event: PointerEvent) {
      if (event.target instanceof Node && !searchSurface.current?.contains(event.target)) setOpen(false)
    }
    document.addEventListener('pointerdown', closeOnOutsidePointer)
    return () => document.removeEventListener('pointerdown', closeOnOutsidePointer)
  }, [open])

  useEffect(() => {
    const search = query.trim()
    if (suppressSelectedItemSearch.current) { suppressSelectedItemSearch.current = false; setLoading(false); return }
    if (search.length > 100) { setItems(null); setError(new ApiClientError({ type: 'about:blank', title: 'Search must be 100 characters or fewer', status: 400, code: 'invalid_search' })); setLoading(false); return }
    const controller = new AbortController()
    const timeout = window.setTimeout(() => {
      setLoading(true); setError(null)
      void searchItems(search, controller.signal, category, gameMode).then((result) => {
        if (controller.signal.aborted) return
        setItems(result.items)
        if (result.categories) setCategories(result.categories)
      }).catch((reason: unknown) => {
        if (!controller.signal.aborted) {
          setItems(null)
          setError(reason instanceof ApiClientError ? reason : new ApiClientError({ type: 'about:blank', title: 'Search failed', status: 0, code: 'request_failed' }))
        }
      }).finally(() => { if (!controller.signal.aborted) setLoading(false) })
    }, 250)
    return () => { window.clearTimeout(timeout); controller.abort() }
  }, [query, category, gameMode, retry])

  function handleSearchKeyDown(event: React.KeyboardEvent<HTMLInputElement>) {
    if ((event.key === 'ArrowDown' || event.key === 'ArrowUp') && items?.length && open) {
      event.preventDefault()
      document.getElementById(`search-result-${event.key === 'ArrowDown' ? 0 : items.length - 1}`)?.focus()
    } else if (event.key === 'Escape') {
      setOpen(false)
    }
  }

  function select(item: ItemSearchEntry) {
    suppressSelectedItemSearch.current = true
    setQuery(item.name); setItems(null); setOpen(false); setError(null)
    onSelect(item)
  }

  function chooseCategory(next: string | null) {
    setCategory(next); setOpen(true)
  }

  return <section ref={searchSurface} aria-labelledby="search-heading" className="search-surface">
    <h2 id="search-heading" className="sr-only">Find an item</h2>
    <div className="category-strip" role="group" aria-label="Item category">
      <div className="category-options"><button type="button" aria-pressed={category === null} className={category === null ? 'active' : ''} onClick={() => chooseCategory(null)}>All</button>
        {categories.map((value) => <button type="button" key={value} aria-pressed={category === value} className={category === value ? 'active' : ''} onClick={() => chooseCategory(value)}>{categoryLabel(value)}</button>)}</div>
      {category !== null && <button type="button" className="category-reset" aria-label="Reset category filter" title="Show all categories" onClick={() => chooseCategory(null)}>×</button>}
    </div>
    <div className="search-input-wrap">
      <label htmlFor="item-search" className="sr-only">Item name</label><span className="search-icon" aria-hidden="true">⌕</span>
      <input id="item-search" type="search" autoComplete="off" value={query} onFocus={() => setOpen(true)} onChange={(event) => { setQuery(event.target.value); setOpen(true) }} onKeyDown={handleSearchKeyDown} placeholder="Browse or search items…" aria-describedby="search-hint" aria-invalid={error?.code === 'invalid_search'} aria-controls="item-search-results" aria-expanded={open} />
    </div>
    <p id="search-hint" className="sr-only">Browse alphabetically or search by item name. Use category filters to narrow results.</p>
    {open && loading && <p role="status">Loading items…</p>}
    {open && error && <div className="inline-state error-state" role="alert"><p>{errorMessage(error)} <span className="error-code">({error.code})</span></p><button type="button" className="secondary-button" onClick={() => setRetry((value) => value + 1)}>Retry search</button></div>}
    {open && !loading && !error && items !== null && <SearchResults items={items} onSelect={select} onDismiss={() => setOpen(false)} />}
  </section>
}
