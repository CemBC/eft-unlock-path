import { useEffect, useState } from 'react'
import { ApiClientError, getUnlockOptions, getUnlockPath } from './api/client'
import type { ItemSearchEntry, UnlockOption, UnlockOptionsResponse, UnlockPathResponse } from './api/types'
import { ItemSearch } from './components/ItemSearch'
import { QuestGraph } from './components/QuestGraph'
import { UnlockOptionSelector } from './components/UnlockOptionSelector'

export default function App() {
  const [item, setItem] = useState<ItemSearchEntry | null>(null)
  const [options, setOptions] = useState<UnlockOption[]>([])
  const [optionsLoaded, setOptionsLoaded] = useState(false)
  const [selectedOfferId, setSelectedOfferId] = useState<string | null>(null)
  const [path, setPath] = useState<UnlockPathResponse | null>(null)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<ApiClientError | null>(null)
  const [retry, setRetry] = useState(0)

  useEffect(() => {
    if (!item) return
    const controller = new AbortController()
    setLoading(true); setError(null); setOptionsLoaded(false); setOptions([]); setSelectedOfferId(null); setPath(null)
    void getUnlockOptions(item.id, controller.signal).then((response: UnlockOptionsResponse) => {
      if (controller.signal.aborted) return
      setOptions(response.unlockOptions)
      setOptionsLoaded(true)
      if (response.unlockOptions.length === 1) setSelectedOfferId(response.unlockOptions[0]!.offerId)
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setError(reason instanceof ApiClientError ? reason : new ApiClientError({ type: 'about:blank', title: 'Could not load trader options', status: 0, code: 'request_failed' }))
    }).finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [item, retry])

  useEffect(() => {
    if (!item || !selectedOfferId) return
    const controller = new AbortController()
    setPath(null); setError(null); setLoading(true)
    void getUnlockPath(item.id, selectedOfferId, controller.signal).then((response) => {
      if (!controller.signal.aborted) setPath(response)
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setError(reason instanceof ApiClientError ? reason : new ApiClientError({ type: 'about:blank', title: 'Could not load quest path', status: 0, code: 'request_failed' }))
    }).finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => controller.abort()
  }, [item, selectedOfferId])

  function selectItem(next: ItemSearchEntry) {
    setItem(next); setOptions([]); setOptionsLoaded(false); setSelectedOfferId(null); setPath(null); setError(null)
  }

  function selectOption(option: UnlockOption) {
    // Carry the backend identifier exactly; the API client uses it for unlock-path.
    setSelectedOfferId(option.offerId); setPath(null); setError(null)
  }

  return (
    <main className="app-shell">
      <header className="page-header"><p className="eyebrow">Trader unlock lookup</p><h1>EFT Unlock Path</h1><p>Find the quest-gated trader offer behind an item.</p></header>
      <ItemSearch onSelect={selectItem} />
      {item && <section className="panel selection" aria-labelledby="selected-item-heading">
        <div className="selected-item-heading">
          {item.iconUrl && <img className="selected-item-icon" src={item.iconUrl} alt="" />}
          <div><p className="eyebrow">Selected item</p><h2 id="selected-item-heading">{item.name}</h2>{item.shortName && <p className="quiet">{item.shortName}</p>}</div>
          <span className="count-badge">{item.questGatedUnlockCount} quest-gated unlock{item.questGatedUnlockCount === 1 ? '' : 's'}</span>
        </div>
        {loading && <p role="status">{optionsLoaded ? 'Loading quest path…' : 'Loading trader options…'}</p>}
        {error && <div role="alert"><p>{error.title} <span className="error-code">({error.code})</span></p><button type="button" className="secondary-button" onClick={() => setRetry((value) => value + 1)}>Retry</button></div>}
        {!loading && optionsLoaded && options.length === 0 && !error && <p role="status">This item has no quest-gated trader unlocks.</p>}
        {!loading && optionsLoaded && options.length > 0 && <UnlockOptionSelector options={options} selectedOfferId={selectedOfferId} onSelect={selectOption} />}
        {loading && selectedOfferId && <p role="status">Loading the selected quest path…</p>}
        {path && selectedOfferId && <QuestGraph key={`${item.id}:${selectedOfferId}`} result={path} />}
      </section>}
    </main>
  )
}
