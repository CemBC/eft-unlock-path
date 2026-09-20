import type { ItemSearchResponse, ProblemDetails, UnlockOptionsResponse, UnlockPathResponse } from './types'

export class ApiClientError extends Error {
  readonly status: number
  readonly code: string
  readonly title: string

  constructor(problem: ProblemDetails) {
    super(problem.title)
    this.name = 'ApiClientError'
    this.status = problem.status
    this.code = problem.code
    this.title = problem.title
  }
}

const apiBaseUrl = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '')

async function get<T>(path: string, signal?: AbortSignal): Promise<T> {
  let response: Response
  try {
    response = await fetch(`${apiBaseUrl}${path}`, { method: 'GET', headers: { Accept: 'application/json, application/problem+json' }, signal })
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error
    throw new ApiClientError({ type: 'about:blank', title: 'The backend is unavailable', status: 0, code: 'backend_unavailable' })
  }

  if (!response.ok) {
    let problem: Partial<ProblemDetails> = {}
    try { problem = await response.json() as Partial<ProblemDetails> } catch { /* use a safe fallback */ }
    throw new ApiClientError({
      type: typeof problem.type === 'string' ? problem.type : 'about:blank',
      title: typeof problem.title === 'string' ? problem.title : `Request failed (${response.status})`,
      status: typeof problem.status === 'number' ? problem.status : response.status,
      code: typeof problem.code === 'string' ? problem.code : 'request_failed',
    })
  }

  try { return await response.json() as T } catch {
    throw new ApiClientError({ type: 'about:blank', title: 'The backend returned an invalid response', status: response.status, code: 'invalid_response' })
  }
}

export function searchItems(search: string, signal?: AbortSignal): Promise<ItemSearchResponse> {
  const query = new URLSearchParams({ search, limit: '20' })
  return get(`/api/items?${query}`, signal)
}

export function getUnlockOptions(itemId: string, signal?: AbortSignal): Promise<UnlockOptionsResponse> {
  return get(`/api/items/${encodeURIComponent(itemId)}/unlock-options`, signal)
}

export function getUnlockPath(itemId: string, offerId: string, signal?: AbortSignal): Promise<UnlockPathResponse> {
  const query = new URLSearchParams({ offerId })
  return get(`/api/items/${encodeURIComponent(itemId)}/unlock-path?${query}`, signal)
}
