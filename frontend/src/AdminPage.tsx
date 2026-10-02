import { type FormEvent, useEffect, useState } from 'react'
import { ApiClientError, getAdminCsrf, getAdminSession, getAdminStatus, getSeasonalQuestlineEditor, getSeasonalQuestlineSetting, importSeasonalWiki, loginAdmin, logoutAdmin, previewSeasonalWiki, resetSeasonalQuestlineEdges, resetSeasonalQuestlineLayout, resetSeasonalQuestlineTrader, saveSeasonalQuestlineEdges, saveSeasonalQuestlineLayout, saveSeasonalQuestlineTrader, setSeasonalQuestlineSetting, triggerAdminSync } from './api/client'
import { errorMessage } from './api/errorMessage'
import type { AdminSeasonalQuestlineEdge, AdminSeasonalQuestlineEditor, AdminSessionResponse, AdminStatusResponse, GameMode, SeasonalQuestlineFeatureState, SeasonalWikiPreviewResponse } from './api/types'
import { AdminSeasonalGraphEditor } from './components/AdminSeasonalGraphEditor'

const modes: { gameMode: GameMode; label: string; description: string }[] = [
  { gameMode: 'regular', label: 'Regular PvP', description: 'Standard persistent PvP data' },
  { gameMode: 'pvp-season', label: 'Seasonal PvP', description: 'Current seasonal PvP data' },
  { gameMode: 'pve', label: 'PvE', description: 'Persistent PvE data' },
]

const asClientError = (reason: unknown, title: string) => reason instanceof ApiClientError
  ? reason
  : new ApiClientError({ type: 'about:blank', title, status: 0, code: 'request_failed' })

function formatTime(value: string | null): string {
  if (!value) return 'Never'
  const date = new Date(value)
  if (Number.isNaN(date.valueOf())) return 'Unavailable'
  return new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' }).format(date)
}

function formatDuration(value: number | null): string | null {
  if (value === null) return null
  if (value < 60) return `${Math.round(value)}s`
  const minutes = Math.floor(value / 60)
  const seconds = Math.round(value % 60)
  return `${minutes}m ${seconds}s`
}

function PreviewValues({ values }: { values: string[] }) {
  if (values.length === 0) return <>0</>
  return <details className="admin-preview-values"><summary>{values.length}</summary><ul>{values.map((value) => <li key={value}>{value}</li>)}</ul></details>
}

export function AdminPage() {
  const [session, setSession] = useState<AdminSessionResponse | null>(null)
  const [checkingSession, setCheckingSession] = useState(true)
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [loggingIn, setLoggingIn] = useState(false)
  const [authError, setAuthError] = useState<ApiClientError | null>(null)
  const [status, setStatus] = useState<AdminStatusResponse | null>(null)
  const [statusLoading, setStatusLoading] = useState(false)
  const [statusError, setStatusError] = useState<ApiClientError | null>(null)
  const [syncingMode, setSyncingMode] = useState<GameMode | null>(null)
  const [operationMessage, setOperationMessage] = useState<string | null>(null)
  const [loggingOut, setLoggingOut] = useState(false)
  const [seedUrl, setSeedUrl] = useState('')
  const [preview, setPreview] = useState<SeasonalWikiPreviewResponse | null>(null)
  const [previewLoading, setPreviewLoading] = useState(false)
  const [previewError, setPreviewError] = useState<ApiClientError | null>(null)
  const [importing, setImporting] = useState(false)
  const [importMessage, setImportMessage] = useState<string | null>(null)
  const [feature, setFeature] = useState<SeasonalQuestlineFeatureState | null>(null)
  const [featureLoading, setFeatureLoading] = useState(false)
  const [featureError, setFeatureError] = useState<ApiClientError | null>(null)
  const [editor, setEditor] = useState<AdminSeasonalQuestlineEditor | null>(null)
  const [editorLoading, setEditorLoading] = useState(false)
  const [editorError, setEditorError] = useState<ApiClientError | null>(null)
  const [editorMessage, setEditorMessage] = useState<string | null>(null)

  useEffect(() => {
    const existing = document.querySelector<HTMLMetaElement>('meta[name="robots"]')
    const meta = existing ?? document.createElement('meta')
    if (!existing) { meta.name = 'robots'; document.head.append(meta) }
    const previous = meta.content
    const previousTitle = document.title
    meta.content = 'noindex, nofollow'
    document.title = 'Admin Console — EFT Unlock Path'
    return () => {
      document.title = previousTitle
      if (existing) meta.content = previous
      else meta.remove()
    }
  }, [])

  useEffect(() => {
    let active = true
    void getAdminSession().then((current) => {
      if (active) setSession(current)
    }).catch((reason: unknown) => {
      if (active && (!(reason instanceof ApiClientError) || reason.status !== 401))
        setAuthError(asClientError(reason, 'Could not check the admin session'))
    }).finally(() => { if (active) setCheckingSession(false) })
    return () => { active = false }
  }, [])

  useEffect(() => {
    if (!session) { setStatus(null); return }
    let active = true
    setStatusLoading(true); setStatusError(null)
    void getAdminStatus().then((next) => { if (active) setStatus(next) })
      .catch((reason: unknown) => { if (active) setStatusError(asClientError(reason, 'Could not load synchronization status')) })
      .finally(() => { if (active) setStatusLoading(false) })
    return () => { active = false }
  }, [session])

  useEffect(() => {
    if (!session) { setEditor(null); return }
    let active = true
    setEditorLoading(true); setEditorError(null)
    void getSeasonalQuestlineEditor().then((next) => { if (active) setEditor(next) })
      .catch((reason: unknown) => {
        if (active) {
          const error = asClientError(reason, 'Could not load the seasonal graph editor')
          if (error.status !== 404) setEditorError(error)
        }
      }).finally(() => { if (active) setEditorLoading(false) })
    return () => { active = false }
  }, [session])

  useEffect(() => {
    if (!session) { setFeature(null); return }
    let active = true
    setFeatureLoading(true); setFeatureError(null)
    void getSeasonalQuestlineSetting().then((next) => { if (active) setFeature(next) })
      .catch((reason: unknown) => { if (active) setFeatureError(asClientError(reason, 'Could not load feature state')) })
      .finally(() => { if (active) setFeatureLoading(false) })
    return () => { active = false }
  }, [session])

  async function submitLogin(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (loggingIn) return
    setLoggingIn(true); setAuthError(null)
    try {
      const csrf = await getAdminCsrf()
      await loginAdmin(username, password, csrf)
      const current = await getAdminSession()
      setSession(current); setPassword('')
    } catch (reason) {
      setAuthError(asClientError(reason, 'Login failed'))
    } finally { setLoggingIn(false) }
  }

  async function sync(gameMode: GameMode) {
    if (!session || syncingMode) return
    setSyncingMode(gameMode); setStatusError(null); setOperationMessage(null)
    try {
      const result = await triggerAdminSync(gameMode, session.csrfToken)
      const next = await getAdminStatus()
      setStatus(next)
      const run = next.modes.find((entry) => entry.gameMode === gameMode)?.latestRun
      const timing = run?.completedAt ? ` Completed ${formatTime(run.completedAt)}${formatDuration(run.durationSeconds) ? ` in ${formatDuration(run.durationSeconds)}` : ''}.` : ''
      setOperationMessage(`${modes.find((entry) => entry.gameMode === gameMode)?.label} sync ${result.status.toLowerCase()}.${timing}`)
    } catch (reason) {
      const error = asClientError(reason, 'Synchronization failed')
      if (error.status === 401) setSession(null)
      else {
        setStatusError(error)
        try { setStatus(await getAdminStatus()) } catch { /* preserve the original sync error */ }
      }
    } finally { setSyncingMode(null) }
  }

  async function logout() {
    if (!session || loggingOut) return
    setLoggingOut(true); setAuthError(null)
    try { await logoutAdmin(session.csrfToken) }
    catch (reason) { setAuthError(asClientError(reason, 'Logout failed')) }
    finally {
      setSession(null); setStatus(null); setLoggingOut(false); setOperationMessage(null)
    }
  }

  async function runPreview(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!session || previewLoading || importing) return
    setPreviewLoading(true); setPreviewError(null); setPreview(null); setImportMessage(null)
    try { setPreview(await previewSeasonalWiki(seedUrl, session.csrfToken)) }
    catch (reason) { setPreviewError(asClientError(reason, 'Wiki preview failed')) }
    finally { setPreviewLoading(false) }
  }

  async function importPreview() {
    if (!session || !preview || importing) return
    setImporting(true); setPreviewError(null); setImportMessage(null)
    try {
      const result = await importSeasonalWiki(preview.previewId, session.csrfToken)
      setImportMessage(`Imported ${result.questCount} quests and ${result.edgeCount} relationships.`)
      setFeature(await getSeasonalQuestlineSetting())
      setEditor(await getSeasonalQuestlineEditor())
    } catch (reason) { setPreviewError(asClientError(reason, 'Wiki import failed')) }
    finally { setImporting(false) }
  }

  async function toggleFeature() {
    if (!session || !feature || featureLoading) return
    setFeatureLoading(true); setFeatureError(null)
    try { setFeature(await setSeasonalQuestlineSetting(!feature.enabled, session.csrfToken)) }
    catch (reason) { setFeatureError(asClientError(reason, 'Feature update failed')) }
    finally { setFeatureLoading(false) }
  }

  async function updateEditor(action: () => Promise<AdminSeasonalQuestlineEditor>, message: string) {
    if (editorLoading) return
    setEditorLoading(true); setEditorError(null); setEditorMessage(null)
    try { setEditor(await action()); setEditorMessage(message) }
    catch (reason) { setEditorError(asClientError(reason, 'Seasonal graph update failed')) }
    finally { setEditorLoading(false) }
  }

  if (checkingSession) return <main className="admin-page"><div className="admin-panel admin-loading" role="status">Checking admin session…</div></main>

  if (!session) return <main className="admin-page">
    <section className="admin-panel admin-login" aria-labelledby="admin-login-title">
      <a className="admin-brand" href="/"><span className="brand-mark">EFT</span><span>Unlock Path</span></a>
      <p className="eyebrow">Private administration</p>
      <h1 id="admin-login-title">Admin Console</h1>
      <p className="quiet">Log in with the configured owner credentials.</p>
      <form onSubmit={submitLogin}>
        <label htmlFor="admin-username">Username</label>
        <input id="admin-username" name="username" autoComplete="username" required value={username} onChange={(event) => setUsername(event.target.value)} />
        <label htmlFor="admin-password">Password</label>
        <input id="admin-password" name="password" type="password" autoComplete="current-password" required value={password} onChange={(event) => setPassword(event.target.value)} />
        {authError && <p className="admin-error" role="alert">{errorMessage(authError)}</p>}
        <button className="admin-primary" type="submit" disabled={loggingIn}>{loggingIn ? 'Logging in…' : 'Log in'}</button>
      </form>
    </section>
  </main>

  return <main className="admin-page">
    <header className="admin-header">
      <div><a className="admin-brand" href="/"><span className="brand-mark">EFT</span><span>Unlock Path</span></a><p className="eyebrow">Private administration</p><h1>Admin Console</h1></div>
      <button type="button" className="admin-secondary" disabled={loggingOut || syncingMode !== null} onClick={() => void logout()}>{loggingOut ? 'Logging out…' : 'Log out'}</button>
    </header>
    <section className="admin-panel admin-sync-panel" aria-labelledby="sync-heading" aria-busy={statusLoading || syncingMode !== null}>
      <div className="admin-section-heading"><div><p className="eyebrow">Production data</p><h2 id="sync-heading">Data Synchronization</h2></div><button type="button" className="admin-refresh" disabled={statusLoading || syncingMode !== null} onClick={() => {
        setStatusLoading(true); setStatusError(null)
        void getAdminStatus().then(setStatus).catch((reason: unknown) => setStatusError(asClientError(reason, 'Could not load synchronization status'))).finally(() => setStatusLoading(false))
      }}>{statusLoading ? 'Refreshing…' : 'Refresh status'}</button></div>
      {operationMessage && <p className="admin-success" role="status">{operationMessage}</p>}
      {statusError && <p className="admin-error" role="alert">{errorMessage(statusError)}</p>}
      <div className="admin-mode-list">
        {modes.map(({ gameMode, label, description }) => {
          const modeStatus = status?.modes.find((entry) => entry.gameMode === gameMode)
          const run = modeStatus?.latestRun
          return <article className="admin-mode-card" key={gameMode}>
            <div><h3>{label}</h3><p>{description}</p></div>
            <dl>
              <div><dt>Latest successful sync</dt><dd>{formatTime(modeStatus?.latestSuccessfulSyncAt ?? null)}</dd></div>
              <div><dt>Latest status</dt><dd><span className={`sync-status ${(modeStatus?.latestStatus ?? 'unknown').toLowerCase()}`}>{modeStatus?.latestStatus ?? 'Unknown'}</span></dd></div>
              {run && <div><dt>Latest run</dt><dd>{formatTime(run.startedAt)}{formatDuration(run.durationSeconds) ? ` · ${formatDuration(run.durationSeconds)}` : ''}</dd></div>}
            </dl>
            <button type="button" className="admin-primary" disabled={syncingMode !== null || statusLoading} onClick={() => void sync(gameMode)}>{syncingMode === gameMode ? 'Syncing…' : 'Fetch Now'}</button>
          </article>
        })}
      </div>
      <p className="admin-footnote">Only one synchronization can run at a time. A failed import leaves the last-known-good dataset active.</p>
    </section>
    <section className="admin-panel admin-wiki-panel" aria-labelledby="wiki-heading" aria-busy={previewLoading || importing}>
      <div className="admin-section-heading"><div><p className="eyebrow">Wiki manual import</p><h2 id="wiki-heading">Seasonal Quest Import</h2></div></div>
      <p className="quiet">Enter one EFT Wiki quest URL. Preview crawls only structured quest relationships and never imports automatically.</p>
      <form className="admin-wiki-form" onSubmit={runPreview}>
        <label htmlFor="seasonal-seed-url">Starting quest URL</label>
        <input id="seasonal-seed-url" type="url" required placeholder="https://escapefromtarkov.fandom.com/wiki/..." value={seedUrl} onChange={(event) => setSeedUrl(event.target.value)} />
        <button className="admin-primary" type="submit" disabled={previewLoading || importing}>{previewLoading ? 'Previewing…' : 'Preview Questline'}</button>
      </form>
      {previewError && <p className="admin-error" role="alert">{errorMessage(previewError)}</p>}
      {importMessage && <p className="admin-success" role="status">{importMessage}</p>}
      {preview && <div className="admin-preview">
        {preview.existingImportedQuestline && <p className="admin-warning">Existing imported questline detected. Importing this preview will update/replace it atomically.</p>}
        <dl className="admin-preview-identity">
          <div><dt>Seed</dt><dd><a href={preview.startUrl} target="_blank" rel="noreferrer">{preview.startUrl}</a></dd></div>
          <div><dt>Questline key</dt><dd><code>{preview.questlineKey}</code></dd></div>
          <div><dt>Preview expires</dt><dd>{formatTime(preview.expiresAt)}</dd></div>
        </dl>
        <dl className="admin-preview-stats">
          <div><dt>Discovered quests</dt><dd>{preview.quests.length}</dd></div>
          <div><dt>Relationships</dt><dd>{preview.edges.length}</dd></div>
          <div><dt>Warnings</dt><dd>{preview.warnings.length}</dd></div>
          <div><dt>Unresolved links</dt><dd>{preview.unresolvedLinks.length}</dd></div>
          <div><dt>Pages fetched</dt><dd>{preview.crawlStats.pagesFetched}</dd></div>
          <div><dt>Duplicates skipped</dt><dd>{preview.crawlStats.duplicatePagesSkipped}</dd></div>
          <div><dt>Duration</dt><dd>{(preview.crawlStats.durationMilliseconds / 1000).toFixed(1)}s</dd></div>
        </dl>
        <h3>Quest review</h3>
        <div className="admin-table-wrap"><table><thead><tr><th>Quest</th><th>Trader</th><th>Objectives</th><th>Requirements</th><th>Rewards</th><th>Source</th></tr></thead><tbody>
          {preview.quests.map((quest) => <tr key={quest.canonicalKey}><td>{quest.name}</td><td>{quest.trader ?? 'Unresolved'}</td><td><PreviewValues values={quest.objectives} /></td><td><PreviewValues values={quest.requirements} /></td><td><PreviewValues values={quest.rewards} /></td><td><a href={quest.sourceUrl} target="_blank" rel="noreferrer">{quest.sourceUrl}</a></td></tr>)}
        </tbody></table></div>
        <h3>Relationship review</h3>
        <div className="admin-table-wrap"><table><thead><tr><th>From</th><th>Type</th><th>To</th></tr></thead><tbody>
          {preview.edges.map((edge) => <tr key={`${edge.fromCanonicalKey}:${edge.outcome}:${edge.toCanonicalKey}`}><td>{edge.fromName}</td><td>{edge.outcome.toLowerCase()}</td><td>{edge.toName}</td></tr>)}
        </tbody></table></div>
        {(preview.warnings.length > 0 || preview.unresolvedLinks.length > 0) && <div className="admin-warning-list"><h3>Warnings and unresolved links</h3><ul>
          {preview.warnings.map((warning) => <li key={warning}>{warning}</li>)}
          {preview.unresolvedLinks.map((link) => <li key={`${link.url}:${link.reason}`}>{link.sourceQuest}: {link.reason} — {link.url}</li>)}
        </ul></div>}
        <button className="admin-primary" type="button" disabled={importing || previewLoading} onClick={() => void importPreview()}>{importing ? 'Importing…' : 'Import Questline'}</button>
      </div>}
    </section>
    <section className="admin-panel admin-feature-panel" aria-labelledby="feature-heading">
      <div className="admin-section-heading"><div><p className="eyebrow">Public visibility</p><h2 id="feature-heading">Feature Controls</h2></div></div>
      <div className="admin-feature-row"><div><h3>Seasonal Questline</h3><p>Status: <strong>{feature?.enabled ? 'ACTIVE' : 'INACTIVE'}</strong></p><p className="quiet">This changes public visibility only. It does not crawl, import, delete data, or change Scheduler jobs.</p></div>
        <button className="admin-secondary" type="button" disabled={featureLoading || !feature || (!feature.enabled && !feature.hasImportedData)} onClick={() => void toggleFeature()}>{featureLoading ? 'Updating…' : feature?.enabled ? 'Disable' : 'Enable'}</button></div>
      {feature && !feature.hasImportedData && <p className="admin-footnote">Import and verify a valid seasonal questline before enabling.</p>}
      {featureError && <p className="admin-error" role="alert">{errorMessage(featureError)}</p>}
    </section>
    <section className="admin-panel admin-editor-panel" aria-labelledby="editor-heading" aria-busy={editorLoading}>
      <div className="admin-section-heading"><div><p className="eyebrow">Effective imported + override graph</p><h2 id="editor-heading">Seasonal Questline Editor</h2></div><button type="button" className="admin-refresh" disabled={editorLoading} onClick={() => {
        setEditorLoading(true); setEditorError(null); setEditorMessage(null)
        void getSeasonalQuestlineEditor().then(setEditor).catch((reason: unknown) => setEditorError(asClientError(reason, 'Could not load the seasonal graph editor'))).finally(() => setEditorLoading(false))
      }}>{editorLoading ? 'Loading…' : 'Reload editor'}</button></div>
      <p className="quiet">Source Wiki relationships remain unchanged. Saved changes are separate production overrides used to build the effective public graph.</p>
      {editorMessage && <p className="admin-success" role="status">{editorMessage}</p>}
      {editorError && <p className="admin-error" role="alert">{errorMessage(editorError)}</p>}
      {!editor && !editorLoading && !editorError && <p className="admin-footnote">Import a seasonal questline before using the editor.</p>}
      {editor && <AdminSeasonalGraphEditor editor={editor} busy={editorLoading}
        onSaveEdges={(edges: AdminSeasonalQuestlineEdge[]) => updateEditor(() => saveSeasonalQuestlineEdges(edges, session.csrfToken), 'Relationship overrides saved.')}
        onResetEdges={() => updateEditor(() => resetSeasonalQuestlineEdges(session.csrfToken), 'Relationships reset to imported source.')}
        onSaveLayout={(positions) => updateEditor(() => saveSeasonalQuestlineLayout(positions, session.csrfToken), 'Layout overrides saved.')}
        onResetLayout={() => updateEditor(() => resetSeasonalQuestlineLayout(session.csrfToken), 'Layout reset to automatic positioning.')}
        onSaveTrader={(questId, traderId) => updateEditor(() => saveSeasonalQuestlineTrader(questId, traderId, session.csrfToken), 'Trader override saved.')}
        onResetTrader={(questId) => updateEditor(() => resetSeasonalQuestlineTrader(questId, session.csrfToken), 'Trader reset to imported source.')}/>}
    </section>
  </main>
}
