import { type FormEvent, useEffect, useState } from 'react'
import { ApiClientError, getAdminCsrf, getAdminSession, getAdminStatus, loginAdmin, logoutAdmin, triggerAdminSync } from './api/client'
import { errorMessage } from './api/errorMessage'
import type { AdminSessionResponse, AdminStatusResponse, GameMode } from './api/types'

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
  </main>
}
