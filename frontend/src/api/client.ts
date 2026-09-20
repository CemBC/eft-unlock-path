import type { AdditionalRequirements, ItemSearchEntry, ItemSummary, ItemSearchResponse, ProblemDetails, QuestGraphNode, TraderSummary, UnlockOption, UnlockOptionsResponse, UnlockPathResponse, UnlockTaskSummary } from './types'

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
const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value)
const isString = (value: unknown): value is string => typeof value === 'string'
const isNumber = (value: unknown): value is number => typeof value === 'number' && Number.isFinite(value)
const isBoolean = (value: unknown): value is boolean => typeof value === 'boolean'
const nullable = <T>(value: unknown, check: (candidate: unknown) => candidate is T): value is T | null => value === null || check(value)
const arrayOf = <T>(value: unknown, check: (candidate: unknown) => candidate is T): value is T[] => Array.isArray(value) && value.every(check)

const isItemSummary = (value: unknown): value is ItemSummary => isRecord(value) && isString(value.id) && isString(value.tarkovId) && isString(value.name) && nullable(value.shortName, isString) && nullable(value.iconUrl, isString)
const isItemSearchEntry = (value: unknown): value is ItemSearchEntry => isItemSummary(value) && isNumber((value as Record<string, unknown>).questGatedUnlockCount)
const isTrader = (value: unknown): value is TraderSummary => isRecord(value) && isString(value.id) && isString(value.tarkovId) && isString(value.name)
const isAdditionalRequirements = (value: unknown): value is AdditionalRequirements => isRecord(value) && isBoolean(value.hasAdditionalGates)
  && arrayOf(value.globalVariableRequirements, (gate): gate is AdditionalRequirements['globalVariableRequirements'][number] => isRecord(gate) && isString(gate.sourceConditionId) && isString(gate.variableId) && isString(gate.compareMethod) && isNumber(gate.value))
  && arrayOf(value.dialogueRequirements, (gate): gate is AdditionalRequirements['dialogueRequirements'][number] => isRecord(gate) && isString(gate.sourceConditionId) && arrayOf(gate.traders, isTrader))
const isUnlockTask = (value: unknown): value is UnlockTaskSummary => isRecord(value) && isString(value.id) && isString(value.tarkovId) && isString(value.name) && nullable(value.minPlayerLevel, isNumber) && nullable(value.wikiUrl, isString) && isAdditionalRequirements(value.additionalRequirements)
const isUnlockOption = (value: unknown): value is UnlockOption => isRecord(value) && isString(value.offerId) && (value.sourceType === 'MoneySale' || value.sourceType === 'Barter') && nullable(value.externalOfferId, isString) && isTrader(value.trader) && isNumber(value.loyaltyLevel) && nullable(value.buyLimit, isNumber) && nullable(value.currencyItem, isItemSummary) && isUnlockTask(value.unlockTask)
const isGraphNode = (value: unknown): value is QuestGraphNode => isRecord(value) && isString(value.id) && isString(value.tarkovId) && isString(value.name) && isNumber(value.dependencyDepth) && nullable(value.minPlayerLevel, isNumber) && nullable(value.trader, isTrader)
  && arrayOf(value.traderRequirements, (requirement): requirement is QuestGraphNode['traderRequirements'][number] => isRecord(requirement) && nullable(requirement.sourceRequirementId, isString) && isString(requirement.type) && isString(requirement.compareMethod) && isNumber(requirement.value) && isTrader(requirement.trader))
  && nullable(value.wikiUrl, isString) && isBoolean(value.isUnlockTask) && isAdditionalRequirements(value.additionalRequirements) && isBoolean(value.hasTraderRequirements)
const isItemSearchResponse = (value: unknown): value is ItemSearchResponse => isRecord(value) && arrayOf(value.items, isItemSearchEntry)
const isUnlockOptionsResponse = (value: unknown): value is UnlockOptionsResponse => isRecord(value) && isItemSummary(value.item) && arrayOf(value.unlockOptions, isUnlockOption)
const isUnlockPathResponse = (value: unknown): value is UnlockPathResponse => isRecord(value) && isItemSummary(value.item) && isRecord(value.offer) && isString(value.offer.id) && (value.offer.sourceType === 'MoneySale' || value.offer.sourceType === 'Barter') && nullable(value.offer.externalOfferId, isString) && isTrader(value.offer.trader) && isNumber(value.offer.loyaltyLevel) && nullable(value.offer.buyLimit, isNumber) && nullable(value.offer.currencyItem, isItemSummary) && isUnlockTask(value.unlockTask)
  && isRecord(value.graph) && arrayOf(value.graph.nodes, isGraphNode)
  && arrayOf(value.graph.edges, (edge): edge is UnlockPathResponse['graph']['edges'][number] => isRecord(edge) && isString(edge.fromTaskId) && isString(edge.toTaskId) && arrayOf(edge.requiredStatuses, isString))
  && isRecord(value.graph.metadata) && isBoolean(value.graph.metadata.hasAdditionalGates) && isBoolean(value.graph.metadata.isPartial) && isNumber(value.graph.metadata.skippedCycleEdgeCount)

async function get<T>(path: string, validate: (value: unknown) => value is T, signal?: AbortSignal): Promise<T> {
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

  try {
    const body: unknown = await response.json()
    if (!validate(body)) throw new Error('Unexpected response shape')
    return body
  } catch {
    throw new ApiClientError({ type: 'about:blank', title: 'The backend returned an invalid response', status: response.status, code: 'invalid_response' })
  }
}

export function searchItems(search: string, signal?: AbortSignal): Promise<ItemSearchResponse> {
  return get(`/api/items?${new URLSearchParams({ search, limit: '20' })}`, isItemSearchResponse, signal)
}

export function getUnlockOptions(itemId: string, signal?: AbortSignal): Promise<UnlockOptionsResponse> {
  return get(`/api/items/${encodeURIComponent(itemId)}/unlock-options`, isUnlockOptionsResponse, signal)
}

export function getUnlockPath(itemId: string, offerId: string, signal?: AbortSignal): Promise<UnlockPathResponse> {
  return get(`/api/items/${encodeURIComponent(itemId)}/unlock-path?${new URLSearchParams({ offerId })}`, isUnlockPathResponse, signal)
}
