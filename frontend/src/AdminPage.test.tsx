import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App'
import { ApiClientError, getAdminCsrf, getAdminSession, getAdminStatus, getModeAvailability, loginAdmin, logoutAdmin, triggerAdminSync } from './api/client'
import type { AdminSessionResponse, AdminStatusResponse } from './api/types'

vi.mock('./api/client', async (loadOriginal) => {
  const actual = await loadOriginal<typeof import('./api/client')>()
  return {
    ...actual,
    getAdminCsrf: vi.fn(), getAdminSession: vi.fn(), getAdminStatus: vi.fn(), loginAdmin: vi.fn(), logoutAdmin: vi.fn(),
    triggerAdminSync: vi.fn(), getModeAvailability: vi.fn(),
  }
})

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

beforeEach(() => {
  window.history.replaceState({}, '', '/admin')
  vi.mocked(getModeAvailability).mockResolvedValue(true)
  vi.mocked(getAdminStatus).mockResolvedValue(status)
  vi.mocked(getAdminCsrf).mockResolvedValue('anonymous-csrf')
  vi.mocked(loginAdmin).mockResolvedValue({ username: session.username, expiresAt: session.expiresAt })
  vi.mocked(logoutAdmin).mockResolvedValue()
  vi.mocked(triggerAdminSync).mockResolvedValue({ syncRunId: '32', gameMode: 'regular', status: 'Succeeded' })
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

  it('keeps the Admin entry low priority in the public footer', async () => {
    window.history.replaceState({}, '', '/')
    render(<App />)
    await act(async () => { await Promise.resolve() })
    const link = screen.getByRole('link', { name: 'Admin' })
    expect(link.getAttribute('href')).toBe('/admin')
    expect(link.closest('footer')?.className).toContain('public-footer')
  })
})
