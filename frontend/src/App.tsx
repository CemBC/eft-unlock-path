import { useCallback, useEffect, useState, type CSSProperties, type MouseEvent } from 'react'
import { ApiClientError, getAcquisitionMethods, getAcquisitionPath, getModeAvailability, getPublicFeatures, getSeasonalQuestline, resolveItem } from './api/client'
import { errorMessage } from './api/errorMessage'
import type { AcquisitionMethod, AcquisitionPathResponse, GameMode, ItemSearchEntry, SeasonalQuestlineResponse } from './api/types'
import { AcquisitionGraph } from './components/AcquisitionGraph'
import { AcquisitionMethodDetails, AcquisitionMethodSelector } from './components/AcquisitionMethodSelector'
import { DataInfoDialog } from './components/DataInfoDialog'
import { ItemSearch } from './components/ItemSearch'
import { ItemBrowser } from './components/ItemBrowser'
import { ReportIssueDialog } from './components/ReportIssueDialog'
import { ValueVariabilityDialog } from './components/ValueVariabilityDialog'
import { SeasonalQuestlineGraph } from './components/SeasonalQuestlineGraph'
import { AdminPage } from './AdminPage'
import seasonalQuestlineArt from './assets/seasonal-questline.svg?no-inline'

const requestError = (title: string) => new ApiClientError({ type: 'about:blank', title, status: 0, code: 'request_failed' })
const modeOptions = [['regular', 'PvP'], ['pvp-season', 'Seasonal PvP'], ['pve', 'PvE']] as const
type PublicView = 'items' | 'browser' | 'seasonal'
type PublicHistoryState = { eftUnlockPath?: { view: 'items' | 'browser'; detailItemId?: string } }
const normalizedPath = () => window.location.pathname.replace(/\/+$/, '') || '/'
const browserHistoryState = (detailItemId?: string): PublicHistoryState => ({ eftUnlockPath: { view: 'browser', ...(detailItemId ? { detailItemId } : {}) } })
function RequestError({ error, action, actionLabel }: { error: ApiClientError; action: () => void; actionLabel: string }) {
  return <div className="inline-state error-state" role="alert"><p>{errorMessage(error)} <span className="error-code">({error.code})</span></p><button type="button" className="secondary-button" onClick={action}>{actionLabel}</button></div>
}

function NotFoundPage() {
  useEffect(() => {
    const previousTitle = document.title
    const existingRobots = document.querySelector<HTMLMetaElement>('meta[name="robots"]')
    const robots = existingRobots ?? document.createElement('meta')
    const previousRobots = existingRobots?.content
    if (!existingRobots) {
      robots.name = 'robots'
      document.head.append(robots)
    }
    document.title = 'Page not found — EFT Unlock Path'
    robots.content = 'noindex, nofollow'
    return () => {
      document.title = previousTitle
      if (existingRobots) existingRobots.content = previousRobots ?? ''
      else robots.remove()
    }
  }, [])

  return <main className="app-shell">
    <header className="top-bar not-found-header"><a className="brand" href="/"><span className="brand-mark">EFT</span><span>Unlock Path</span></a></header>
    <section className="centered-state not-found-state" aria-labelledby="not-found-title">
      <div>
        <p className="not-found-code">404</p>
        <h1 id="not-found-title">Page not found</h1>
        <p>The path you followed does not exist.</p>
        <a className="secondary-button not-found-link" href="/">Return home</a>
      </div>
    </section>
    <footer className="public-footer"><span>EFT Unlock Path</span></footer>
  </main>
}

function PublicApp() {
  const initialBrowserRoute = normalizedPath() === '/items'
  const initialHistoryState = window.history.state as PublicHistoryState | null
  const [publicView, setPublicView] = useState<PublicView>(initialBrowserRoute ? 'browser' : 'items')
  const [browserDetailId, setBrowserDetailId] = useState<string | null>(initialBrowserRoute ? initialHistoryState?.eftUnlockPath?.detailItemId ?? null : null)
  const [seasonalQuestlineEnabled, setSeasonalQuestlineEnabled] = useState(false)
  const [seasonalQuestline, setSeasonalQuestline] = useState<SeasonalQuestlineResponse | null>(null)
  const [seasonalLoading, setSeasonalLoading] = useState(false)
  const [seasonalError, setSeasonalError] = useState<ApiClientError | null>(null)
  const [seasonalRetry, setSeasonalRetry] = useState(0)
  const [gameMode, setGameMode] = useState<GameMode>('regular')
  const [modeAvailability, setModeAvailability] = useState<Record<GameMode, boolean | null>>({ regular: null, 'pvp-season': null, pve: null })
  const [item, setItem] = useState<ItemSearchEntry | null>(null)
  const [pendingModeItem, setPendingModeItem] = useState<{ tarkovId: string; name: string } | null>(null)
  const [unavailableItemName, setUnavailableItemName] = useState<string | null>(null)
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
  const [reportIssueOpen, setReportIssueOpen] = useState(false)
  const [searchSession, setSearchSession] = useState(0)
  const closeDataInfo = useCallback(() => setDataInfoOpen(false), [])
  const closeValueVariability = useCallback(() => setValueVariabilityOpen(false), [])
  const closeReportIssue = useCallback(() => setReportIssueOpen(false), [])

  const showHome = useCallback(() => {
    if (normalizedPath() !== '/') window.history.pushState({ eftUnlockPath: { view: 'items' } } satisfies PublicHistoryState, '', '/')
    setBrowserDetailId(null)
    setPublicView('items')
  }, [])
  const showBrowser = useCallback(() => {
    if (normalizedPath() !== '/items') window.history.pushState(browserHistoryState(), '', '/items')
    setBrowserDetailId(null)
    setPublicView('browser')
  }, [])
  const changeBrowserDetail = useCallback((itemId: string | null) => {
    const currentState = window.history.state as PublicHistoryState | null
    if (itemId) {
      if (currentState?.eftUnlockPath?.view === 'browser' && currentState.eftUnlockPath.detailItemId) window.history.replaceState(browserHistoryState(itemId), '', '/items')
      else window.history.pushState(browserHistoryState(itemId), '', '/items')
      setBrowserDetailId(itemId)
      return
    }
    if (!browserDetailId) return
    setBrowserDetailId(null)
    if (currentState?.eftUnlockPath?.view === 'browser' && currentState.eftUnlockPath.detailItemId) window.history.back()
    else window.history.replaceState(browserHistoryState(), '', '/items')
  }, [browserDetailId])

  useEffect(() => {
    const handlePopState = (event: PopStateEvent) => {
      if (normalizedPath() === '/items') {
        const state = event.state as PublicHistoryState | null
        setBrowserDetailId(state?.eftUnlockPath?.detailItemId ?? null)
        setPublicView('browser')
      } else {
        setBrowserDetailId(null)
        setPublicView('items')
      }
    }
    window.addEventListener('popstate', handlePopState)
    return () => window.removeEventListener('popstate', handlePopState)
  }, [])

  useEffect(() => {
    const controller = new AbortController()
    void getPublicFeatures(controller.signal).then((features) => {
      if (!controller.signal.aborted) setSeasonalQuestlineEnabled(features.seasonalQuestline)
    }).catch(() => { /* feature discovery fails closed */ })
    return () => controller.abort()
  }, [])

  useEffect(() => {
    if (publicView !== 'seasonal' || !seasonalQuestlineEnabled) return
    const controller = new AbortController()
    setSeasonalLoading(true); setSeasonalError(null)
    void getSeasonalQuestline(controller.signal).then((response) => {
      if (!controller.signal.aborted) setSeasonalQuestline(response)
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setSeasonalError(reason instanceof ApiClientError ? reason : requestError('Seasonal questline is temporarily unavailable'))
    }).finally(() => { if (!controller.signal.aborted) setSeasonalLoading(false) })
    return () => controller.abort()
  }, [publicView, seasonalQuestlineEnabled, seasonalRetry])

  useEffect(() => {
    const controller = new AbortController()
    for (const [mode] of modeOptions) {
      void getModeAvailability(mode, controller.signal).then((available) => {
        if (!controller.signal.aborted) setModeAvailability((current) => ({ ...current, [mode]: available }))
      }).catch(() => { /* aborted checks do not change availability */ })
    }
    return () => controller.abort()
  }, [])

  useEffect(() => {
    if (!item) return
    const controller = new AbortController()
    setMethodsLoading(true); setMethodsLoaded(false); setMethodsError(null); setMethods([])
    setSelectedMethodId(null); setPath(null); setGraphLoading(false); setGraphError(null)
    void getAcquisitionMethods(item.id, controller.signal, gameMode).then((response) => {
      if (controller.signal.aborted) return
      setMethods(response.acquisitionMethods); setMethodsLoaded(true)
      setSelectedMethodId(response.acquisitionMethods[0]?.id ?? null)
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setMethodsError(reason instanceof ApiClientError ? reason : requestError('Could not load acquisition methods'))
    }).finally(() => { if (!controller.signal.aborted) setMethodsLoading(false) })
    return () => controller.abort()
  }, [gameMode, item, methodsRetry])

  useEffect(() => {
    if (!item || !selectedMethodId) return
    const controller = new AbortController()
    setPath(null); setGraphError(null); setGraphLoading(true)
    void getAcquisitionPath(item.id, selectedMethodId, controller.signal, gameMode).then((response) => {
      if (!controller.signal.aborted) setPath(response)
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setGraphError(reason instanceof ApiClientError ? reason : requestError('Could not load acquisition path'))
    }).finally(() => { if (!controller.signal.aborted) setGraphLoading(false) })
    return () => controller.abort()
  }, [gameMode, item, selectedMethodId, graphRetry])

  useEffect(() => {
    if (!pendingModeItem) return
    const controller = new AbortController()
    void resolveItem(pendingModeItem.tarkovId, gameMode, controller.signal).then((resolved) => {
      if (controller.signal.aborted) return
      if (resolved) setItem(resolved)
      else setUnavailableItemName(pendingModeItem.name)
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) {
        setUnavailableItemName(pendingModeItem.name)
        setMethodsError(reason instanceof ApiClientError ? reason : requestError('Could not resolve this item in the selected mode'))
      }
    }).finally(() => { if (!controller.signal.aborted) setPendingModeItem(null) })
    return () => controller.abort()
  }, [gameMode, pendingModeItem])

  function selectItem(next: ItemSearchEntry) {
    if (publicView === 'browser' || normalizedPath() === '/items') showHome()
    else setPublicView('items')
    if (item?.id === next.id) return
    setUnavailableItemName(null); setItem(next); setMethods([]); setMethodsLoaded(false); setMethodsLoading(true); setMethodsError(null)
    setSelectedMethodId(null); setPath(null); setGraphLoading(false); setGraphError(null)
  }
  function selectGameMode(next: GameMode) {
    if (next === gameMode) return
    const previous = item
    setGameMode(next); setPendingModeItem(previous ? { tarkovId: previous.tarkovId, name: previous.name } : null)
    setUnavailableItemName(null); setItem(null); setMethods([]); setMethodsLoaded(false); setMethodsLoading(false); setMethodsError(null)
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
  const handleBrandClick = (event: MouseEvent<HTMLAnchorElement>) => {
    if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return
    event.preventDefault()
    showHome()
    setItem(null); setPendingModeItem(null); setUnavailableItemName(null); setMethods([]); setMethodsLoaded(false); setMethodsLoading(false); setMethodsError(null)
    setSelectedMethodId(null); setPath(null); setGraphLoading(false); setGraphError(null); setSearchSession((value) => value + 1)
  }

  return <main className="app-shell">
    <header className="top-bar"><div className="brand-cluster"><a className="brand" href="/" onClick={handleBrandClick}><span className="brand-mark">EFT</span><span>Unlock Path</span></a><div className="header-info-actions"><button type="button" className="data-info-button" onClick={() => setDataInfoOpen(true)} aria-label="About the data">?</button><button type="button" className="data-info-button data-context-button" onClick={() => setValueVariabilityOpen(true)} aria-label="About context-sensitive values"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="m12 3 8 4-8 4-8-4 8-4Z"/><path d="m4 12 8 4 8-4M4 17l8 4 8-4"/></svg></button><button type="button" className="data-info-button report-issue-button" onClick={() => setReportIssueOpen(true)} aria-label="Report an issue"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 8a3 3 0 0 1 6 0v1a4 4 0 0 1 2 3v4a5 5 0 0 1-10 0v-4a4 4 0 0 1 2-3V8Z"/><path d="M3 10h4m10 0h4M3 17h4m10 0h4M9 4 7 2m8 2 2-2M9 13h6"/></svg></button></div></div><div className="browse-search-cluster"><button type="button" className={`item-browser-entry${publicView === 'browser' ? ' active' : ''}`} aria-label="Browse all items" aria-pressed={publicView === 'browser'} onClick={showBrowser}><svg viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="3" width="7" height="7"/><rect x="14" y="3" width="7" height="7"/><rect x="3" y="14" width="7" height="7"/><rect x="14" y="14" width="7" height="7"/></svg><span>Item Browser</span></button><ItemSearch key={`${gameMode}:${searchSession}`} gameMode={gameMode} onSelect={selectItem} /></div><div className="mode-seasonal-controls"><div className="mode-control" role="group" aria-label="Game mode">{modeOptions.map(([value, label]) => { const available = modeAvailability[value]; return <button key={value} type="button" aria-pressed={gameMode === value} className={gameMode === value ? 'active-mode' : ''} disabled={available !== true} title={available === null ? `${label} availability is being checked` : available ? undefined : `${label} data is unavailable`} onClick={() => selectGameMode(value)}>{label}{available === false ? ' unavailable' : ''}</button> })}</div>
      {seasonalQuestlineEnabled && <button type="button" className={`kord-breach-button${publicView === 'seasonal' ? ' active' : ''}`} aria-label="Open Kord Breach seasonal questline" aria-pressed={publicView === 'seasonal'} onClick={() => setPublicView('seasonal')} style={{ '--kord-breach-art': `url(${seasonalQuestlineArt})` } as CSSProperties} />}
    </div></header>
    <section className="canvas-shell" aria-label={publicView === 'seasonal' ? 'Seasonal Questline workspace' : publicView === 'browser' ? 'Item Browser workspace' : 'Acquisition path workspace'} aria-busy={publicView === 'seasonal' ? seasonalLoading : publicView === 'items' ? methodsLoading || graphLoading || pendingModeItem !== null : false}>
      {publicView === 'browser' ? <ItemBrowser gameMode={gameMode} onClose={showHome} onOpenAcquisition={selectItem} cardDetailId={browserDetailId} onCardDetailChange={changeBrowserDetail} /> : publicView === 'seasonal' ? <>
        {seasonalLoading && !seasonalQuestline && <div className="graph-loading" role="status"><span className="loading-orbit" aria-hidden="true" />Loading Seasonal Questline…</div>}
        {seasonalError && <div className="centered-state"><div className="inline-state error-state" role="alert"><p>Seasonal questline is temporarily unavailable.</p><button type="button" className="secondary-button" onClick={() => setSeasonalRetry((value) => value + 1)}>Retry Seasonal Questline</button></div></div>}
        {seasonalQuestline && !seasonalError && <SeasonalQuestlineGraph result={seasonalQuestline} />}
      </> : <>
      {pendingModeItem && <div className="centered-state" role="status"><p>Loading {pendingModeItem.name} for the selected modeâ€¦</p></div>}
      {!pendingModeItem && unavailableItemName && <div className="centered-state" role="status"><h2>{unavailableItemName}</h2><p>This item is not available in the selected mode.</p></div>}
      {!item && !pendingModeItem && !unavailableItemName && <div className="entrance-state" role="status"><p>Select an item above to map its acquisition paths.</p></div>}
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
      </>}
    </section>
    <footer className="public-footer"><span>EFT Unlock Path</span></footer>
    {dataInfoOpen && <DataInfoDialog onClose={closeDataInfo} />}
    {valueVariabilityOpen && <ValueVariabilityDialog onClose={closeValueVariability} />}
    {reportIssueOpen && <ReportIssueDialog onClose={closeReportIssue} />}
  </main>
}

export default function App() {
  const path = normalizedPath()
  if (/^\/admin$/.test(path)) return <AdminPage />
  if (path !== '/' && path !== '/items') return <NotFoundPage />
  return <PublicApp />
}
