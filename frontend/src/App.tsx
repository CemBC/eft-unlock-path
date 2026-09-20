import { useEffect, useState } from 'react'
import { ApiClientError, getUnlockOptions, getUnlockPath } from './api/client'
import { errorMessage } from './api/errorMessage'
import type { ItemSearchEntry, UnlockOption, UnlockPathResponse } from './api/types'
import { ItemSearch } from './components/ItemSearch'
import { QuestGraph } from './components/QuestGraph'
import { UnlockOptionSelector } from './components/UnlockOptionSelector'

const requestError = (title: string) => new ApiClientError({ type: 'about:blank', title, status: 0, code: 'request_failed' })

function RequestError({ error, action, actionLabel }: { error: ApiClientError; action: () => void; actionLabel: string }) {
  return <div className="inline-state error-state" role="alert"><p>{errorMessage(error)} <span className="error-code">({error.code})</span></p><button type="button" className="secondary-button" onClick={action}>{actionLabel}</button></div>
}

export default function App() {
  const [item, setItem] = useState<ItemSearchEntry | null>(null)
  const [options, setOptions] = useState<UnlockOption[]>([])
  const [optionsLoaded, setOptionsLoaded] = useState(false)
  const [optionsLoading, setOptionsLoading] = useState(false)
  const [optionsError, setOptionsError] = useState<ApiClientError | null>(null)
  const [optionsRetry, setOptionsRetry] = useState(0)
  const [selectedOfferId, setSelectedOfferId] = useState<string | null>(null)
  const [path, setPath] = useState<UnlockPathResponse | null>(null)
  const [graphLoading, setGraphLoading] = useState(false)
  const [graphError, setGraphError] = useState<ApiClientError | null>(null)
  const [graphRetry, setGraphRetry] = useState(0)

  useEffect(() => {
    if (!item) return
    const controller = new AbortController()
    setOptionsLoading(true); setOptionsError(null); setOptionsLoaded(false); setOptions([])
    setSelectedOfferId(null); setPath(null); setGraphLoading(false); setGraphError(null)
    void getUnlockOptions(item.id, controller.signal).then((response) => {
      if (controller.signal.aborted) return
      setOptions(response.unlockOptions)
      setOptionsLoaded(true)
      if (response.unlockOptions.length === 1) setSelectedOfferId(response.unlockOptions[0]!.offerId)
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setOptionsError(reason instanceof ApiClientError ? reason : requestError('Could not load trader options'))
    }).finally(() => { if (!controller.signal.aborted) setOptionsLoading(false) })
    return () => controller.abort()
  }, [item, optionsRetry])

  useEffect(() => {
    if (!item || !selectedOfferId) return
    const controller = new AbortController()
    setPath(null); setGraphError(null); setGraphLoading(true)
    void getUnlockPath(item.id, selectedOfferId, controller.signal).then((response) => {
      if (!controller.signal.aborted) setPath(response)
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setGraphError(reason instanceof ApiClientError ? reason : requestError('Could not load quest path'))
    }).finally(() => { if (!controller.signal.aborted) setGraphLoading(false) })
    return () => controller.abort()
  }, [item, selectedOfferId, graphRetry])

  function selectItem(next: ItemSearchEntry) {
    if (item?.id === next.id) return
    setItem(next); setOptions([]); setOptionsLoaded(false); setOptionsLoading(true); setOptionsError(null)
    setSelectedOfferId(null); setPath(null); setGraphLoading(false); setGraphError(null)
  }

  function selectOption(option: UnlockOption) {
    setSelectedOfferId(option.offerId); setPath(null); setGraphLoading(true); setGraphError(null)
  }

  function reloadOptions() {
    setSelectedOfferId(null); setPath(null); setGraphLoading(false); setGraphError(null)
    setOptionsRetry((value) => value + 1)
  }

  return (
    <main className="app-shell">
      <header className="page-header"><p className="eyebrow">Trader unlock lookup</p><h1>EFT Unlock Path</h1><p>Find the quest-gated trader offer behind an item.</p></header>
      <ItemSearch onSelect={selectItem} />
      {item && <section className="panel selection" aria-labelledby="selected-item-heading" aria-busy={optionsLoading || graphLoading}>
        <div className="selected-item-heading">
          {item.iconUrl && <img className="selected-item-icon" src={item.iconUrl} alt="" />}
          <div><p className="eyebrow">Selected item</p><h2 id="selected-item-heading">{item.name}</h2>{item.shortName && <p className="quiet">{item.shortName}</p>}</div>
          <span className="count-badge">{item.questGatedUnlockCount} quest-gated unlock{item.questGatedUnlockCount === 1 ? '' : 's'}</span>
        </div>
        {optionsLoading && <p className="loading-state" role="status">Loading trader options…</p>}
        {optionsError && <RequestError error={optionsError} action={() => setOptionsRetry((value) => value + 1)} actionLabel="Retry trader options" />}
        {!optionsLoading && optionsLoaded && options.length === 0 && !optionsError && <p className="empty-state" role="status">This item has no quest-gated trader unlocks.</p>}
        {optionsLoaded && options.length > 0 && <UnlockOptionSelector options={options} selectedOfferId={selectedOfferId} onSelect={selectOption} />}
        {graphLoading && <p className="loading-state" role="status">Loading the selected quest path…</p>}
        {graphError && <RequestError error={graphError} action={graphError.code === 'unlock_option_not_found' ? reloadOptions : () => setGraphRetry((value) => value + 1)} actionLabel={graphError.code === 'unlock_option_not_found' ? 'Reload trader options' : 'Retry quest path'} />}
        {path && selectedOfferId && !graphError && <QuestGraph key={`${item.id}:${selectedOfferId}`} result={path} />}
      </section>}
    </main>
  )
}
