import { useCallback, useEffect, useState } from 'react'
import { ApiClientError, getAcquisitionMethods, getAcquisitionPath } from './api/client'
import { errorMessage } from './api/errorMessage'
import type { AcquisitionMethod, AcquisitionPathResponse, ItemSearchEntry } from './api/types'
import { AcquisitionGraph } from './components/AcquisitionGraph'
import { AcquisitionMethodDetails, AcquisitionMethodSelector } from './components/AcquisitionMethodSelector'
import { DataInfoDialog } from './components/DataInfoDialog'
import { ItemSearch } from './components/ItemSearch'
import { ValueVariabilityDialog } from './components/ValueVariabilityDialog'

const requestError = (title: string) => new ApiClientError({ type: 'about:blank', title, status: 0, code: 'request_failed' })
function RequestError({ error, action, actionLabel }: { error: ApiClientError; action: () => void; actionLabel: string }) {
  return <div className="inline-state error-state" role="alert"><p>{errorMessage(error)} <span className="error-code">({error.code})</span></p><button type="button" className="secondary-button" onClick={action}>{actionLabel}</button></div>
}

export default function App() {
  const [item, setItem] = useState<ItemSearchEntry | null>(null)
  const [methods, setMethods] = useState<AcquisitionMethod[]>([])
  const [methodsLoaded, setMethodsLoaded] = useState(false)
  const [methodsLoading, setMethodsLoading] = useState(false)
  const [methodsError, setMethodsError] = useState<ApiClientError | null>(null)
  const [methodsRetry, setMethodsRetry] = useState(0)
  const [selectedMethodId, setSelectedMethodId] = useState<string | null>(null)
  const [path, setPath] = useState<AcquisitionPathResponse | null>(null)
  const [graphLoading, setGraphLoading] = useState(false)
  const [graphError, setGraphError] = useState<ApiClientError | null>(null)
  const [graphRetry, setGraphRetry] = useState(0)
  const [dataInfoOpen, setDataInfoOpen] = useState(false)
  const [valueVariabilityOpen, setValueVariabilityOpen] = useState(false)
  const closeDataInfo = useCallback(() => setDataInfoOpen(false), [])
  const closeValueVariability = useCallback(() => setValueVariabilityOpen(false), [])

  useEffect(() => {
    if (!item) return
    const controller = new AbortController()
    setMethodsLoading(true); setMethodsLoaded(false); setMethodsError(null); setMethods([])
    setSelectedMethodId(null); setPath(null); setGraphLoading(false); setGraphError(null)
    void getAcquisitionMethods(item.id, controller.signal).then((response) => {
      if (controller.signal.aborted) return
      setMethods(response.acquisitionMethods); setMethodsLoaded(true)
      setSelectedMethodId(response.acquisitionMethods[0]?.id ?? null)
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setMethodsError(reason instanceof ApiClientError ? reason : requestError('Could not load acquisition methods'))
    }).finally(() => { if (!controller.signal.aborted) setMethodsLoading(false) })
    return () => controller.abort()
  }, [item, methodsRetry])

  useEffect(() => {
    if (!item || !selectedMethodId) return
    const controller = new AbortController()
    setPath(null); setGraphError(null); setGraphLoading(true)
    void getAcquisitionPath(item.id, selectedMethodId, controller.signal).then((response) => {
      if (!controller.signal.aborted) setPath(response)
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setGraphError(reason instanceof ApiClientError ? reason : requestError('Could not load acquisition path'))
    }).finally(() => { if (!controller.signal.aborted) setGraphLoading(false) })
    return () => controller.abort()
  }, [item, selectedMethodId, graphRetry])

  function selectItem(next: ItemSearchEntry) {
    if (item?.id === next.id) return
    setItem(next); setMethods([]); setMethodsLoaded(false); setMethodsLoading(true); setMethodsError(null)
    setSelectedMethodId(null); setPath(null); setGraphLoading(false); setGraphError(null)
  }
  function selectMethod(method: AcquisitionMethod) {
    if (method.id === selectedMethodId) return
    setSelectedMethodId(method.id); setPath(null); setGraphLoading(true); setGraphError(null)
  }
  function reloadMethods() {
    setSelectedMethodId(null); setPath(null); setGraphLoading(false); setGraphError(null); setMethodsRetry((value) => value + 1)
  }
  const selectedMethod = methods.find((method) => method.id === selectedMethodId)

  return <main className="app-shell">
    <header className="top-bar"><div className="brand-cluster"><div className="brand"><span className="brand-mark">EFT</span><span>Unlock Path</span></div><div className="header-info-actions"><button type="button" className="data-info-button" onClick={() => setDataInfoOpen(true)} aria-label="About the data">?</button><button type="button" className="data-info-button data-context-button" onClick={() => setValueVariabilityOpen(true)} aria-label="About context-sensitive values"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="m12 3 8 4-8 4-8-4 8-4Z"/><path d="m4 12 8 4 8-4M4 17l8 4 8-4"/></svg></button></div></div><ItemSearch onSelect={selectItem} /><div className="mode-control" role="group" aria-label="Game mode"><span className="active-mode" aria-current="true">Regular PvP</span><button type="button" disabled title="PvE data is not supported yet">PvE unavailable</button></div></header>
    <section className="canvas-shell" aria-label="Acquisition path workspace" aria-busy={methodsLoading || graphLoading}>
      {!item && <div className="entrance-state" role="status"><p>Select an item above to map its acquisition paths.</p></div>}
      {item && <>
        <div className="selection-toolbar">
          <div className="selected-result-context">
            <div className="selected-item-compact">{item.iconUrl && <img src={item.iconUrl} alt="" />}<div><span>Selected item</span><strong>{item.name}</strong><small>{item.acquisitionMethodCount} method{item.acquisitionMethodCount === 1 ? '' : 's'} · {item.questPathCount} quest path{item.questPathCount === 1 ? '' : 's'}</small></div></div>
            {selectedMethod && <AcquisitionMethodDetails method={selectedMethod} />}
          </div>
          {methodsLoading && <p className="loading-state" role="status">Loading acquisition methods…</p>}
          {methodsError && <RequestError error={methodsError} action={() => setMethodsRetry((value) => value + 1)} actionLabel="Retry acquisition methods" />}
          {methodsLoaded && methods.length > 0 && <AcquisitionMethodSelector methods={methods} selectedMethodId={selectedMethodId} onSelect={selectMethod} />}
        </div>
        {!methodsLoading && methodsLoaded && methods.length === 0 && !methodsError && <div className="centered-state" role="status"><h2>{item.name}</h2><p>No supported acquisition path was found for this item.</p></div>}
        {graphLoading && <div className="graph-loading" role="status"><span className="loading-orbit" aria-hidden="true" />Loading acquisition path…</div>}
        {graphError && <RequestError error={graphError} action={graphError.code === 'acquisition_method_not_found' ? reloadMethods : () => setGraphRetry((value) => value + 1)} actionLabel={graphError.code === 'acquisition_method_not_found' ? 'Reload acquisition methods' : 'Retry acquisition path'} />}
        {path && selectedMethodId && !graphError && <AcquisitionGraph result={path} />}
      </>}
    </section>
    {dataInfoOpen && <DataInfoDialog onClose={closeDataInfo} />}
    {valueVariabilityOpen && <ValueVariabilityDialog onClose={closeValueVariability} />}
  </main>
}
