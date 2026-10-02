import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App'
import { ApiClientError, getAdminCsrf, getAdminSession, getAdminStatus, getModeAvailability, getSeasonalQuestlineEditor, getSeasonalQuestlineSetting, importSeasonalWiki, loginAdmin, logoutAdmin, previewSeasonalWiki, resetSeasonalQuestlineEdges, resetSeasonalQuestlineLayout, resetSeasonalQuestlineTrader, saveSeasonalQuestlineEdges, saveSeasonalQuestlineLayout, saveSeasonalQuestlineTrader, setSeasonalQuestlineSetting, triggerAdminSync } from './api/client'
import type { AdminSeasonalQuestlineEditor, AdminSessionResponse, AdminStatusResponse, SeasonalWikiPreviewResponse } from './api/types'

vi.mock('./api/client', async (loadOriginal) => {
  const actual = await loadOriginal<typeof import('./api/client')>()
  return {
    ...actual,
    getAdminCsrf: vi.fn(), getAdminSession: vi.fn(), getAdminStatus: vi.fn(), loginAdmin: vi.fn(), logoutAdmin: vi.fn(),
    triggerAdminSync: vi.fn(), getModeAvailability: vi.fn(), getSeasonalQuestlineSetting: vi.fn(), previewSeasonalWiki: vi.fn(),
    importSeasonalWiki: vi.fn(), setSeasonalQuestlineSetting: vi.fn(), getSeasonalQuestlineEditor: vi.fn(),
    saveSeasonalQuestlineEdges: vi.fn(), resetSeasonalQuestlineEdges: vi.fn(), saveSeasonalQuestlineLayout: vi.fn(),
    resetSeasonalQuestlineLayout: vi.fn(), saveSeasonalQuestlineTrader: vi.fn(), resetSeasonalQuestlineTrader: vi.fn(),
  }
})
vi.mock('./components/AdminSeasonalGraphEditor', () => ({ AdminSeasonalGraphEditor: ({ onSaveEdges, onResetEdges, onSaveLayout, onResetLayout, onSaveTrader, onResetTrader }: {
  onSaveEdges: (edges: never[]) => Promise<void>; onResetEdges: () => Promise<void>; onSaveLayout: (positions: { questId: string; x: number; y: number }[]) => Promise<void>; onResetLayout: () => Promise<void>; onSaveTrader: (questId: string, traderId: string) => Promise<void>; onResetTrader: (questId: string) => Promise<void>
}) => <div data-testid="admin-seasonal-editor"><button onClick={() => void onSaveEdges([])}>Test save edges</button><button onClick={() => void onResetEdges()}>Test reset edges</button><button onClick={() => void onSaveLayout([{ questId: 'quest-a', x: 1, y: 2 }])}>Test save layout</button><button onClick={() => void onResetLayout()}>Test reset layout</button><button onClick={() => void onSaveTrader('quest-a', 'fence')}>Test save trader</button><button onClick={() => void onResetTrader('quest-a')}>Test reset trader</button></div> }))

const session: AdminSessionResponse = { username: 'configured-owner', expiresAt: '2026-10-01T20:00:00Z', csrfToken: 'test-csrf-token' }
const status: AdminStatusResponse = {
  generatedAt: '2026-10-01T12:30:00Z',
  modes: [
    { gameMode: 'regular', latestSuccessfulSyncAt: '2026-10-01T12:00:00Z', latestStatus: 'Succeeded', latestRun: { syncRunId: '31', gameMode: 'regular', status: 'Succeeded', startedAt: '2026-10-01T11:59:00Z', completedAt: '2026-10-01T12:00:00Z', durationSeconds: 60 } },
    { gameMode: 'pvp-season', latestSuccessfulSyncAt: '2026-09-30T12:00:00Z', latestStatus: 'Unchanged', latestRun: { syncRunId: '30', gameMode: 'pvp-season', status: 'Unchanged', startedAt: '2026-09-30T11:59:20Z', completedAt: '2026-09-30T12:00:00Z', durationSeconds: 40 } },
    { gameMode: 'pve', latestSuccessfulSyncAt: null, latestStatus: 'Failed', latestRun: { syncRunId: '29', gameMode: 'pve', status: 'Failed', startedAt: '2026-09-29T12:00:00Z', completedAt: '2026-09-29T12:00:05Z', durationSeconds: 5 } },
  ],
  recentRuns: [],
}
const wikiPreview: SeasonalWikiPreviewResponse = {
  previewId: 'preview-1', expiresAt: '2026-10-01T13:15:00Z', existingImportedQuestline: false,
  startUrl: 'https://escapefromtarkov.fandom.com/wiki/Quest_A', questlineKey: 'wiki-manual:fandom-page:1', contentHash: 'abc',
  quests: [
    { canonicalKey: 'fandom-page:1', name: 'Quest A', trader: 'Prapor', objectives: ['Do A'], requirements: [], rewards: ['Reward A'], sourceType: 'WikiManual', sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Quest_A', pageId: 1 },
    { canonicalKey: 'fandom-page:2', name: 'Quest B', trader: null, objectives: [], requirements: [], rewards: [], sourceType: 'WikiManual', sourceUrl: 'https://escapefromtarkov.fandom.com/wiki/Quest_B', pageId: 2 },
  ], edges: [{ fromCanonicalKey: 'fandom-page:1', fromName: 'Quest A', outcome: 'Choice', toCanonicalKey: 'fandom-page:2', toName: 'Quest B' }],
  warnings: ['One field was unresolved'], unresolvedLinks: [], crawlStats: { pagesFetched: 2, duplicatePagesSkipped: 1, durationMilliseconds: 1250 },
}
const editor: AdminSeasonalQuestlineEditor = {
  questlineId: 'wiki-manual:test', source: 'WikiManual',
  quests: [{ id: 'quest-a', name: 'Quest A', importedTrader: null, trader: null, traderOverrideId: null, objectives: [], requirements: [], rewards: [], sourceUrl: 'https://example.com/a', position: null }],
  sourceEdges: [], effectiveEdges: [], traders: [{ id: 'fence', name: 'Fence', imageUrl: null }],
}

beforeEach(() => {
  window.history.replaceState({}, '', '/admin')
  vi.mocked(getModeAvailability).mockResolvedValue(true)
  vi.mocked(getAdminStatus).mockResolvedValue(status)
  vi.mocked(getAdminCsrf).mockResolvedValue('anonymous-csrf')
  vi.mocked(loginAdmin).mockResolvedValue({ username: session.username, expiresAt: session.expiresAt })
  vi.mocked(logoutAdmin).mockResolvedValue()
  vi.mocked(triggerAdminSync).mockResolvedValue({ syncRunId: '32', gameMode: 'regular', status: 'Succeeded' })
  vi.mocked(getSeasonalQuestlineSetting).mockResolvedValue({ enabled: false, hasImportedData: false, updatedAt: null })
  vi.mocked(previewSeasonalWiki).mockResolvedValue(wikiPreview)
  vi.mocked(importSeasonalWiki).mockResolvedValue({ importRunId: '4', status: 'Succeeded', questCount: 2, edgeCount: 1, completedAt: '2026-10-01T12:45:00Z' })
  vi.mocked(setSeasonalQuestlineSetting).mockResolvedValue({ enabled: true, hasImportedData: true, updatedAt: '2026-10-01T12:46:00Z' })
  vi.mocked(getSeasonalQuestlineEditor).mockResolvedValue(editor)
  vi.mocked(saveSeasonalQuestlineEdges).mockResolvedValue(editor)
  vi.mocked(resetSeasonalQuestlineEdges).mockResolvedValue(editor)
  vi.mocked(saveSeasonalQuestlineLayout).mockResolvedValue(editor)
  vi.mocked(resetSeasonalQuestlineLayout).mockResolvedValue(editor)
  vi.mocked(saveSeasonalQuestlineTrader).mockResolvedValue(editor)
  vi.mocked(resetSeasonalQuestlineTrader).mockResolvedValue(editor)
})

afterEach(() => {
  cleanup()
  vi.clearAllMocks()
  window.history.replaceState({}, '', '/')
})

describe('admin console', () => {
  it('routes unauthenticated /admin visitors to a minimal login with no account creation UI', async () => {
    vi.mocked(getAdminSession).mockRejectedValue(new ApiClientError({ type: 'about:blank', title: 'Admin authorization failed', status: 401, code: 'admin_unauthorized' }))
    render(<App />)

    expect(await screen.findByRole('heading', { name: 'Admin Console' })).toBeDefined()
    expect(screen.getByLabelText('Username')).toBeDefined()
    expect(screen.getByLabelText('Password')).toBeDefined()
    expect(screen.getByRole('button', { name: 'Log in' })).toBeDefined()
    expect(screen.queryByText(/register|sign up|forgot password|create account/i)).toBeNull()
    expect(document.querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('noindex, nofollow')
  })

  it('shows the three synchronization controls and latest statuses for an authenticated session', async () => {
    vi.mocked(getAdminSession).mockResolvedValue(session)
    render(<App />)

    expect(await screen.findByRole('heading', { name: 'Data Synchronization' })).toBeDefined()
    expect(screen.getByRole('heading', { name: 'Regular PvP' })).toBeDefined()
    expect(screen.getByRole('heading', { name: 'Seasonal PvP' })).toBeDefined()
    expect(screen.getByRole('heading', { name: 'PvE' })).toBeDefined()
    expect(screen.getAllByRole('button', { name: 'Fetch Now' })).toHaveLength(3)
    expect(await screen.findByText('Succeeded')).toBeDefined()
    expect(screen.getByText('Unchanged')).toBeDefined()
    expect(screen.getByText('Failed')).toBeDefined()
  })

  it('logs in through CSRF-protected API calls without storing credentials', async () => {
    vi.mocked(getAdminSession)
      .mockRejectedValueOnce(new ApiClientError({ type: 'about:blank', title: 'Admin authorization failed', status: 401, code: 'admin_unauthorized' }))
      .mockResolvedValueOnce(session)
    render(<App />)

    fireEvent.change(await screen.findByLabelText('Username'), { target: { value: 'owner-test-value' } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'password-test-value' } })
    fireEvent.click(screen.getByRole('button', { name: 'Log in' }))

    await screen.findByRole('heading', { name: 'Data Synchronization' })
    expect(getAdminCsrf).toHaveBeenCalledOnce()
    expect(loginAdmin).toHaveBeenCalledWith('owner-test-value', 'password-test-value', 'anonymous-csrf')
    expect(window.localStorage.length).toBe(0)
    expect(window.sessionStorage.length).toBe(0)
  })

  it('shows Syncing and disables every sync action while a request is active', async () => {
    vi.mocked(getAdminSession).mockResolvedValue(session)
    let finish!: (value: { syncRunId: string; gameMode: 'regular'; status: string }) => void
    vi.mocked(triggerAdminSync).mockReturnValue(new Promise((resolve) => { finish = resolve }))
    render(<App />)
    const buttons = await screen.findAllByRole('button', { name: 'Fetch Now' })

    fireEvent.click(buttons[0])
    expect(await screen.findByRole('button', { name: 'Syncing…' })).toBeDefined()
    expect(screen.getAllByRole('button', { name: /Syncing…|Fetch Now/ }).every((button) => (button as HTMLButtonElement).disabled)).toBe(true)

    await act(async () => { finish({ syncRunId: '32', gameMode: 'regular', status: 'Succeeded' }) })
    await waitFor(() => expect(screen.getAllByRole('button', { name: 'Fetch Now' })).toHaveLength(3))
    expect(screen.getByText(/Regular PvP sync succeeded/i)).toBeDefined()
  })

  it('logs out and returns to the login screen', async () => {
    vi.mocked(getAdminSession).mockResolvedValue(session)
    render(<App />)
    fireEvent.click(await screen.findByRole('button', { name: 'Log out' }))

    await screen.findByRole('button', { name: 'Log in' })
    expect(logoutAdmin).toHaveBeenCalledWith(session.csrfToken)
  })

  it('previews a seasonal questline before exposing the import action', async () => {
    vi.mocked(getAdminSession).mockResolvedValue(session)
    render(<App />)
    expect(await screen.findByRole('heading', { name: 'Seasonal Quest Import' })).toBeDefined()
    expect(screen.queryByRole('button', { name: 'Import Questline' })).toBeNull()
    fireEvent.change(screen.getByLabelText('Starting quest URL'), { target: { value: wikiPreview.startUrl } })
    fireEvent.click(screen.getByRole('button', { name: 'Preview Questline' }))
    expect((await screen.findAllByText('Quest A')).length).toBeGreaterThan(0)
    expect(screen.getByText('choice')).toBeDefined()
    expect(screen.getByRole('columnheader', { name: 'Type' })).toBeDefined()
    expect(screen.getByText('One field was unresolved')).toBeDefined()
    expect(screen.getByText('1.3s')).toBeDefined()
    expect(screen.getAllByRole('link', { name: wikiPreview.quests[0].sourceUrl })).toHaveLength(2)
    expect(screen.getByRole('button', { name: 'Import Questline' })).toBeDefined()
    expect(previewSeasonalWiki).toHaveBeenCalledWith(wikiPreview.startUrl, session.csrfToken)
  })

  it('identifies seasonal preview throttling instead of reporting a backend outage', async () => {
    vi.mocked(getAdminSession).mockResolvedValue(session)
    vi.mocked(previewSeasonalWiki).mockRejectedValue(new ApiClientError({
      type: 'about:blank', title: 'Seasonal admin request rate limit reached', status: 429, code: 'seasonal_admin_rate_limit_exceeded',
    }))
    render(<App />)
    fireEvent.change(await screen.findByLabelText('Starting quest URL'), { target: { value: wikiPreview.startUrl } })
    fireEvent.click(screen.getByRole('button', { name: 'Preview Questline' }))
    expect((await screen.findByRole('alert')).textContent).toContain('Seasonal preview/import rate limit reached. Wait a few seconds and try again.')
    expect(screen.getByRole('alert').textContent).not.toContain('backend is unavailable')
  })

  it('shows preview loading, imports explicitly, and refreshes feature preconditions', async () => {
    vi.mocked(getAdminSession).mockResolvedValue(session)
    let finish!: (value: SeasonalWikiPreviewResponse) => void
    vi.mocked(previewSeasonalWiki).mockReturnValue(new Promise((resolve) => { finish = resolve }))
    vi.mocked(getSeasonalQuestlineSetting)
      .mockResolvedValueOnce({ enabled: false, hasImportedData: false, updatedAt: null })
      .mockResolvedValueOnce({ enabled: false, hasImportedData: true, updatedAt: '2026-10-01T12:45:00Z' })
    render(<App />)
    fireEvent.change(await screen.findByLabelText('Starting quest URL'), { target: { value: wikiPreview.startUrl } })
    fireEvent.click(screen.getByRole('button', { name: 'Preview Questline' }))
    expect(await screen.findByRole('button', { name: 'Previewing…' })).toBeDefined()
    await act(async () => { finish(wikiPreview) })
    fireEvent.click(await screen.findByRole('button', { name: 'Import Questline' }))
    expect(await screen.findByText('Imported 2 quests and 1 relationships.')).toBeDefined()
    expect(importSeasonalWiki).toHaveBeenCalledWith('preview-1', session.csrfToken)
  })

  it('keeps the feature inactive and blocks enable until imported data exists', async () => {
    vi.mocked(getAdminSession).mockResolvedValue(session)
    render(<App />)
    expect(await screen.findByText('INACTIVE')).toBeDefined()
    expect((screen.getByRole('button', { name: 'Enable' }) as HTMLButtonElement).disabled).toBe(true)
    expect(await screen.findByText(/Import and verify a valid seasonal questline/i)).toBeDefined()
  })

  it('enables and disables the persisted feature control', async () => {
    vi.mocked(getAdminSession).mockResolvedValue(session)
    vi.mocked(getSeasonalQuestlineSetting).mockResolvedValue({ enabled: false, hasImportedData: true, updatedAt: null })
    vi.mocked(setSeasonalQuestlineSetting)
      .mockResolvedValueOnce({ enabled: true, hasImportedData: true, updatedAt: '2026-10-01T12:46:00Z' })
      .mockResolvedValueOnce({ enabled: false, hasImportedData: true, updatedAt: '2026-10-01T12:47:00Z' })
    render(<App />)
    const enable = await screen.findByRole('button', { name: 'Enable' })
    await waitFor(() => expect((enable as HTMLButtonElement).disabled).toBe(false))
    fireEvent.click(enable)
    expect(await screen.findByText('ACTIVE')).toBeDefined()
    fireEvent.click(screen.getByRole('button', { name: 'Disable' }))
    await waitFor(() => expect(screen.getByText('INACTIVE')).toBeDefined())
    expect(setSeasonalQuestlineSetting).toHaveBeenNthCalledWith(1, true, session.csrfToken)
    expect(setSeasonalQuestlineSetting).toHaveBeenNthCalledWith(2, false, session.csrfToken)
  })

  it('loads the seasonal editor and routes each explicit save/reset through CSRF-protected clients', async () => {
    vi.mocked(getAdminSession).mockResolvedValue(session)
    render(<App />)
    expect(await screen.findByRole('heading', { name: 'Seasonal Questline Editor' })).toBeDefined()
    await screen.findByTestId('admin-seasonal-editor')
    fireEvent.click(screen.getByRole('button', { name: 'Test save edges' }))
    await waitFor(() => expect(saveSeasonalQuestlineEdges).toHaveBeenCalledOnce())
    fireEvent.click(screen.getByRole('button', { name: 'Test reset edges' }))
    await waitFor(() => expect(resetSeasonalQuestlineEdges).toHaveBeenCalledOnce())
    fireEvent.click(screen.getByRole('button', { name: 'Test save layout' }))
    await waitFor(() => expect(saveSeasonalQuestlineLayout).toHaveBeenCalledOnce())
    fireEvent.click(screen.getByRole('button', { name: 'Test reset layout' }))
    await waitFor(() => expect(resetSeasonalQuestlineLayout).toHaveBeenCalledOnce())
    fireEvent.click(screen.getByRole('button', { name: 'Test save trader' }))
    await waitFor(() => expect(saveSeasonalQuestlineTrader).toHaveBeenCalledOnce())
    fireEvent.click(screen.getByRole('button', { name: 'Test reset trader' }))
    await waitFor(() => expect(resetSeasonalQuestlineTrader).toHaveBeenCalledOnce())
    expect(saveSeasonalQuestlineEdges).toHaveBeenCalledWith([], session.csrfToken)
    expect(resetSeasonalQuestlineEdges).toHaveBeenCalledWith(session.csrfToken)
    expect(saveSeasonalQuestlineLayout).toHaveBeenCalledWith([{ questId: 'quest-a', x: 1, y: 2 }], session.csrfToken)
    expect(resetSeasonalQuestlineLayout).toHaveBeenCalledWith(session.csrfToken)
    expect(saveSeasonalQuestlineTrader).toHaveBeenCalledWith('quest-a', 'fence', session.csrfToken)
    expect(resetSeasonalQuestlineTrader).toHaveBeenCalledWith('quest-a', session.csrfToken)
  })

  it('does not expose an Admin link in the public footer', async () => {
    window.history.replaceState({}, '', '/')
    render(<App />)
    await act(async () => { await Promise.resolve() })
    expect(screen.queryByRole('link', { name: 'Admin' })).toBeNull()
    expect(document.querySelector('.public-footer')?.textContent).toBe('EFT Unlock Path')
  })
})
