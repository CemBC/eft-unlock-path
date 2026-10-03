import type { AcquisitionGraphNode, AcquisitionMethod, AcquisitionMethodsResponse, AcquisitionPathResponse, AdditionalRequirements, AdminLoginResponse, AdminModeSyncStatus, AdminSeasonalQuestlineEdge, AdminSeasonalQuestlineEditor, AdminSeasonalQuestlineQuest, AdminSessionResponse, AdminStatusResponse, AdminSyncResponse, AdminSyncRun, GameMode, ItemBrowserEntry, ItemBrowserRequest, ItemBrowserResponse, ItemBrowserStats, ItemSearchEntry, ItemSummary, ItemSearchResponse, ProblemDetails, PublicFeatureState, QuestGraphNode, QuestItemGrantSummary, SeasonalQuestlineEdge, SeasonalQuestlineFeatureState, SeasonalQuestlinePosition, SeasonalQuestlineQuest, SeasonalQuestlineResponse, SeasonalQuestlineReward, SeasonalQuestlineTrader, SeasonalWikiEdgePreview, SeasonalWikiImportResponse, SeasonalWikiPreviewResponse, SeasonalWikiQuestPreview, SeasonalWikiUnresolvedLink, TaskObjectiveSummary, TraderSummary, UnlockOption, UnlockOptionsResponse, UnlockPathResponse, UnlockTaskSummary } from './types'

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
const isItemSearchEntry = (value: unknown): value is ItemSearchEntry => isItemSummary(value) && (!('category' in value) || nullable(value.category, isString)) && isNumber((value as Record<string, unknown>).acquisitionMethodCount) && isNumber((value as Record<string, unknown>).questPathCount) && isNumber((value as Record<string, unknown>).questGatedUnlockCount)
const isTrader = (value: unknown): value is TraderSummary => isRecord(value) && isString(value.id) && isString(value.tarkovId) && isString(value.name) && (!('imageUrl' in value) || nullable(value.imageUrl, isString))
const isAdditionalRequirements = (value: unknown): value is AdditionalRequirements => isRecord(value) && isBoolean(value.hasAdditionalGates)
  && arrayOf(value.globalVariableRequirements, (gate): gate is AdditionalRequirements['globalVariableRequirements'][number] => isRecord(gate) && isString(gate.sourceConditionId) && isString(gate.variableId) && isString(gate.compareMethod) && isNumber(gate.value))
  && arrayOf(value.dialogueRequirements, (gate): gate is AdditionalRequirements['dialogueRequirements'][number] => isRecord(gate) && isString(gate.sourceConditionId) && arrayOf(gate.traders, isTrader))
const isUnlockTask = (value: unknown): value is UnlockTaskSummary => isRecord(value) && isString(value.id) && isString(value.tarkovId) && isString(value.name) && nullable(value.minPlayerLevel, isNumber) && nullable(value.wikiUrl, isString) && isAdditionalRequirements(value.additionalRequirements)
const isUnlockOption = (value: unknown): value is UnlockOption => isRecord(value) && isString(value.offerId) && (value.sourceType === 'MoneySale' || value.sourceType === 'Barter') && nullable(value.externalOfferId, isString) && isTrader(value.trader) && isNumber(value.loyaltyLevel) && nullable(value.buyLimit, isNumber) && nullable(value.currencyItem, isItemSummary) && isUnlockTask(value.unlockTask)
const isGraphNode = (value: unknown): value is QuestGraphNode => isRecord(value) && isString(value.id) && isString(value.tarkovId) && isString(value.name) && isNumber(value.dependencyDepth) && nullable(value.minPlayerLevel, isNumber) && nullable(value.trader, isTrader)
  && arrayOf(value.traderRequirements, (requirement): requirement is QuestGraphNode['traderRequirements'][number] => isRecord(requirement) && nullable(requirement.sourceRequirementId, isString) && isString(requirement.type) && isString(requirement.compareMethod) && isNumber(requirement.value) && isTrader(requirement.trader))
  && nullable(value.wikiUrl, isString) && isBoolean(value.isUnlockTask) && isAdditionalRequirements(value.additionalRequirements) && isBoolean(value.hasTraderRequirements)
const isItemSearchResponse = (value: unknown): value is ItemSearchResponse => isRecord(value) && arrayOf(value.items, isItemSearchEntry) && (!('categories' in value) || arrayOf(value.categories, isString))
const optionalProperty = (value: Record<string, unknown>, name: string, check: (candidate: unknown) => boolean) => !(name in value) || check(value[name])
const isItemBrowserEffect = (value: unknown): value is ItemBrowserStats['effects'][number] => isRecord(value) && isString(value.name) && nullable(value.value, isNumber)
  && isBoolean(value.percent) && nullable(value.durationSeconds, isNumber) && nullable(value.delaySeconds, isNumber)
  && nullable(value.chance, isNumber) && ['positive', 'negative', 'other'].includes(String(value.classification))
const isItemBrowserStats = (value: unknown): value is ItemBrowserStats => {
  if (!isRecord(value) || !arrayOf(value.coverage, isString) || !arrayOf(value.cures, isString) || !arrayOf(value.stimEffects, isString)
    || !arrayOf(value.effects, isItemBrowserEffect)) return false
  const numeric = ['weight', 'width', 'height', 'basePrice', 'damage', 'penetrationPower', 'armorDamage', 'initialSpeed', 'fragmentationChance',
    'accuracyModifier', 'recoilModifier', 'armorClass', 'durability', 'bluntThroughput', 'speedPenalty', 'turnPenalty', 'ergoPenalty',
    'ricochetX', 'ricochetY', 'ricochetZ', 'ambientVolume', 'distanceModifier', 'ergonomics', 'recoilVertical', 'recoilHorizontal',
    'fireRate', 'uses', 'useTime', 'painkillerDuration', 'energyImpact', 'hydrationImpact', 'hitpoints', 'maxHealPerUse',
    'hpCostLightBleeding', 'hpCostHeavyBleeding', 'minLimbHealth', 'maxLimbHealth', 'energy', 'hydration', 'units', 'capacity', 'externalSize']
  return numeric.every((name) => optionalProperty(value, name, isNumber))
    && ['itemType', 'caliber', 'material', 'gridDimensions'].every((name) => optionalProperty(value, name, isString))
    && optionalProperty(value, 'blocksHeadset', isBoolean)
}
const isItemBrowserEntry = (value: unknown): value is ItemBrowserEntry => {
  if (!isRecord(value) || !isItemSummary(value)) return false
  const candidate = value as unknown as Record<string, unknown>
  return isString(candidate.category) && nullable(candidate.description, isString) && isBoolean(candidate.hasAcquisitionData)
    && isNumber(candidate.acquisitionMethodCount) && isNumber(candidate.questPathCount) && isItemBrowserStats(candidate.stats)
}
const browserCategories = new Set(['all', 'ammo', 'armor-plates', 'wearable-armor', 'helmets', 'headphones', 'weapons', 'weapon-mods', 'medical', 'food-drink', 'keys', 'backpacks', 'containers', 'barter-items', 'other'])
const isItemBrowserResponse = (value: unknown): value is ItemBrowserResponse => isRecord(value) && isString(value.category)
  && browserCategories.has(value.category) && (value.presentation === 'comparison' || value.presentation === 'cards')
  && arrayOf(value.items, isItemBrowserEntry) && isNumber(value.page) && isNumber(value.pageSize) && isNumber(value.totalItems)
  && isNumber(value.totalPages) && isRecord(value.filters) && arrayOf(value.filters.calibers, isString)
  && arrayOf(value.filters.materials, isString) && arrayOf(value.filters.armorClasses, isNumber) && arrayOf(value.filters.itemTypes, isString)

function normalizeItemBrowser(value: unknown): unknown {
  if (!isRecord(value) || !Array.isArray(value.items)) return value
  return {
    ...value,
    filters: isRecord(value.filters) ? { ...value.filters, itemTypes: Array.isArray(value.filters.itemTypes) ? value.filters.itemTypes : [] } : value.filters,
    items: value.items.map((item) => isRecord(item) && isRecord(item.stats)
      ? { ...item, stats: { ...item.stats, effects: Array.isArray(item.stats.effects) ? item.stats.effects : [] } }
      : item),
  }
}
const isUnlockOptionsResponse = (value: unknown): value is UnlockOptionsResponse => isRecord(value) && isItemSummary(value.item) && arrayOf(value.unlockOptions, isUnlockOption)
const isUnlockPathResponse = (value: unknown): value is UnlockPathResponse => isRecord(value) && isItemSummary(value.item) && isRecord(value.offer) && isString(value.offer.id) && (value.offer.sourceType === 'MoneySale' || value.offer.sourceType === 'Barter') && nullable(value.offer.externalOfferId, isString) && isTrader(value.offer.trader) && isNumber(value.offer.loyaltyLevel) && nullable(value.offer.buyLimit, isNumber) && nullable(value.offer.currencyItem, isItemSummary) && isUnlockTask(value.unlockTask)
  && isRecord(value.graph) && arrayOf(value.graph.nodes, isGraphNode)
  && arrayOf(value.graph.edges, (edge): edge is UnlockPathResponse['graph']['edges'][number] => isRecord(edge) && isString(edge.fromTaskId) && isString(edge.toTaskId) && arrayOf(edge.requiredStatuses, isString))
  && isRecord(value.graph.metadata) && isBoolean(value.graph.metadata.hasAdditionalGates) && isBoolean(value.graph.metadata.isPartial) && isNumber(value.graph.metadata.skippedCycleEdgeCount)

const isAcquisitionTask = (value: unknown): value is NonNullable<Extract<AcquisitionMethod, { type: 'TraderSale' }>['taskUnlock']> => isRecord(value) && isString(value.id) && isString(value.tarkovId) && isString(value.name) && nullable(value.trader, isTrader) && nullable(value.minPlayerLevel, isNumber) && nullable(value.wikiUrl, isString)
const isRequirement = (value: unknown): value is Extract<AcquisitionMethod, { type: 'TraderBarter' }>['costs'][number] => isRecord(value) && isItemSummary(value.item) && isNumber(value.quantity)
const isMethodBase = (value: Record<string, unknown>): boolean => isString(value.id) && isString(value.itemId) && isString(value.itemName) && isBoolean(value.hasQuestPath)
const isTraderSaleFields = (value: Record<string, unknown>): boolean => isMethodBase(value) && nullable(value.taskUnlock, isAcquisitionTask) && isTrader(value.trader) && isNumber(value.minTraderLevel) && isItemSummary(value.currencyItem) && nullable(value.price, isNumber) && isNumber(value.outputQuantity) && nullable(value.buyLimit, isNumber) && nullable(value.restockAmount, isNumber)
const isTraderBarterFields = (value: Record<string, unknown>): boolean => isMethodBase(value) && nullable(value.taskUnlock, isAcquisitionTask) && isString(value.externalBarterId) && isTrader(value.trader) && isNumber(value.minTraderLevel) && isNumber(value.outputQuantity) && nullable(value.buyLimit, isNumber) && nullable(value.restockAmount, isNumber) && arrayOf(value.costs, isRequirement)
const isCraftFields = (value: Record<string, unknown>): boolean => isMethodBase(value) && nullable(value.taskUnlock, isAcquisitionTask) && isString(value.externalCraftId) && isNumber(value.outputQuantity) && isRecord(value.station) && isString(value.station.id) && isString(value.station.tarkovId) && isString(value.station.name) && isNumber(value.stationLevel) && nullable(value.durationSeconds, isNumber) && arrayOf(value.inputs, isRequirement)
const isAcquisitionMethod = (value: unknown): value is AcquisitionMethod => {
  if (!isRecord(value) || !isMethodBase(value) || !isString(value.type)) return false
  if (value.type === 'TraderSale') return isTraderSaleFields(value)
  if (value.type === 'TraderBarter') return isTraderBarterFields(value)
  if (value.type === 'Craft') return isCraftFields(value)
  if (value.type === 'QuestCompletionReward') return isAcquisitionTask(value.sourceTask) && value.rewardState === 'Finish' && isNumber(value.quantity)
  if (value.type === 'QuestStartItem') return isAcquisitionTask(value.sourceTask) && value.rewardState === 'Start' && isNumber(value.quantity)
  return false
}
const isAcquisitionMethodsResponse = (value: unknown): value is AcquisitionMethodsResponse => isRecord(value) && isItemSummary(value.item) && isRecord(value.summary) && isNumber(value.summary.acquisitionMethodCount) && isNumber(value.summary.questPathCount) && arrayOf(value.acquisitionMethods, isAcquisitionMethod)
const isObjectiveReference = (value: unknown): boolean => isRecord(value) && isString(value.sourceId) && nullable(value.name, isString) && isBoolean(value.resolved) && nullable(value.item, isItemSummary)
const isPresentation = (value: unknown): boolean => isRecord(value) && nullable(value.label, isString) && nullable(value.instruction, isString) && isBoolean(value.isPartial)
  && nullable(value.count, isNumber) && nullable(value.optional, isBoolean) && nullable(value.foundInRaid, isBoolean) && nullable(value.shotType, isString)
  && (value.distance === null || (isRecord(value.distance) && isString(value.distance.compareMethod) && isNumber(value.distance.value)))
  && ['items', 'maps', 'targets', 'weapons', 'notWearing'].every((key) => value[key] === null || (Array.isArray(value[key]) && value[key].every(isObjectiveReference)))
  && ['weaponModGroups', 'wearingGroups'].every((key) => value[key] === null || (Array.isArray(value[key]) && value[key].every((group) => Array.isArray(group) && group.every(isObjectiveReference))))
  && ['bodyParts', 'zoneIds'].every((key) => value[key] === null || arrayOf(value[key], isString))
  && arrayOf(value.sourceFields, isString) && arrayOf(value.unhandledFields, isString)
  && Array.isArray(value.constraints) && value.constraints.every((constraint) => isRecord(constraint) && isString(constraint.field) && 'value' in constraint)
const isPresentedRequirements = (value: unknown): boolean => isRecord(value) && nullable(value.minimumPlayerLevel, isNumber)
  && Array.isArray(value.traderRequirements) && value.traderRequirements.every((entry) => isRecord(entry) && isString(entry.kind) && isBoolean(entry.resolved) && nullable(entry.label, isString)
    && isRecord(entry.source) && nullable(entry.source.sourceRequirementId, isString) && isString(entry.source.type) && isString(entry.source.compareMethod) && isNumber(entry.source.value) && isTrader(entry.source.trader))
  && Array.isArray(value.prerequisiteQuests) && value.prerequisiteQuests.every((entry) => isRecord(entry) && isString(entry.taskId) && isString(entry.tarkovId) && isString(entry.name) && arrayOf(entry.requiredStatuses, isString))
  && Array.isArray(value.additionalGates) && value.additionalGates.every((entry) => isRecord(entry) && isString(entry.kind) && isBoolean(entry.resolved) && nullable(entry.label, isString) && isString(entry.sourceConditionId)
    && nullable(entry.variableId, isString) && nullable(entry.compareMethod, isString) && nullable(entry.value, isNumber) && arrayOf(entry.traders, isTrader))
const isObjective = (value: unknown): value is TaskObjectiveSummary => isRecord(value) && isString(value.objectiveId) && isString(value.type) && 'rawPayload' in value && arrayOf(value.referencedItems, isItemSummary)
  && (!('presentation' in value) || value.presentation === null || isPresentation(value.presentation))
const isItemGrant = (value: unknown): value is QuestItemGrantSummary => isRecord(value) && isItemSummary(value.item) && isNumber(value.quantity)
const hasMatchingOptionalType = (value: Record<string, unknown>, type: 'TraderSale' | 'TraderBarter' | 'Craft'): boolean => !('type' in value) || value.type === type
const isAcquisitionGraphNode = (value: unknown): value is AcquisitionGraphNode => {
  if (!isRecord(value) || !isString(value.id) || !isNumber(value.dependencyDepth) || !isString(value.nodeType)) return false
  if (value.nodeType === 'Item') return isItemSummary(value.item)
  if (value.nodeType === 'Quest') return isGraphNode(value.quest) && arrayOf(value.objectives, isObjective)
    && arrayOf(value.completionRewards, isItemGrant) && arrayOf(value.startItems, isItemGrant)
    && (!('requirements' in value) || value.requirements === null || isPresentedRequirements(value.requirements))
  if (value.nodeType === 'TraderSale') return isRecord(value.acquisition) && hasMatchingOptionalType(value.acquisition, 'TraderSale') && isTraderSaleFields(value.acquisition)
  if (value.nodeType === 'TraderBarter') return isRecord(value.acquisition) && hasMatchingOptionalType(value.acquisition, 'TraderBarter') && isTraderBarterFields(value.acquisition)
  if (value.nodeType === 'Craft') return isRecord(value.acquisition) && hasMatchingOptionalType(value.acquisition, 'Craft') && isCraftFields(value.acquisition)
  return false
}
const edgeTypes = new Set(['QuestPrerequisite', 'QuestUnlocksAcquisition', 'AcquisitionProducesItem', 'QuestRewardsItem', 'QuestProvidesStartItem'])
const isAcquisitionPathResponse = (value: unknown): value is AcquisitionPathResponse => isRecord(value) && isItemSummary(value.item) && isAcquisitionMethod(value.acquisitionMethod) && arrayOf(value.nodes, isAcquisitionGraphNode)
  && arrayOf(value.edges, (edge): edge is AcquisitionPathResponse['edges'][number] => isRecord(edge) && isString(edge.id) && isString(edge.fromNodeId) && isString(edge.toNodeId) && isString(edge.type) && edgeTypes.has(edge.type) && arrayOf(edge.requiredStatuses, isString))
  && isRecord(value.metadata) && isBoolean(value.metadata.hasQuestPath) && isBoolean(value.metadata.hasAdditionalGates) && isBoolean(value.metadata.isPartial) && isNumber(value.metadata.skippedCycleEdgeCount)

function normalizeAcquisitionPath(value: unknown): unknown {
  if (!isRecord(value) || !Array.isArray(value.nodes)) return value
  return { ...value, nodes: value.nodes.map((candidate) => {
    if (!isRecord(candidate) || candidate.nodeType !== 'Quest') return candidate
    const objectives = Array.isArray(candidate.objectives) ? candidate.objectives.map((objective) => {
      if (!isRecord(objective)) return objective
      const normalized = !('referencedItems' in objective) ? { ...objective, referencedItems: [] } : objective
      return isRecord(normalized.presentation) && !('instruction' in normalized.presentation)
        ? { ...normalized, presentation: { ...normalized.presentation, instruction: null } }
        : normalized
    }) : candidate.objectives
    return {
      ...candidate,
      objectives,
      completionRewards: 'completionRewards' in candidate ? candidate.completionRewards : [],
      startItems: 'startItems' in candidate ? candidate.startItems : [],
    }
  }) }
}

async function get<T>(path: string, validate: (value: unknown) => value is T, signal?: AbortSignal,
  normalize: (value: unknown) => unknown = (value) => value): Promise<T> {
  let response: Response
  try {
    response = await fetch(`${apiBaseUrl}${path}`, { method: 'GET', headers: { Accept: 'application/json, application/problem+json' }, signal })
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error
    throw new ApiClientError({ type: 'about:blank', title: 'The backend is unavailable', status: 0, code: 'backend_unavailable' })
  }
  if (!response.ok) {
    let problem: Partial<ProblemDetails> = {}
    try { problem = await response.json() as Partial<ProblemDetails> } catch { /* safe fallback */ }
    throw new ApiClientError({ type: typeof problem.type === 'string' ? problem.type : 'about:blank', title: typeof problem.title === 'string' ? problem.title : `Request failed (${response.status})`, status: typeof problem.status === 'number' ? problem.status : response.status, code: typeof problem.code === 'string' ? problem.code : 'request_failed' })
  }
  try {
    const body = normalize(await response.json())
    if (!validate(body)) throw new Error('Unexpected response shape')
    return body
  } catch {
    throw new ApiClientError({ type: 'about:blank', title: 'The backend returned an invalid response', status: response.status, code: 'invalid_response' })
  }
}

export const searchItems = (search: string, signal?: AbortSignal, category?: string | null, gameMode?: GameMode,
  tarkovId?: string): Promise<ItemSearchResponse> => {
  const query = new URLSearchParams({ search, limit: '20' })
  if (category) query.set('category', category)
  if (gameMode) query.set('gameMode', gameMode)
  if (tarkovId) query.set('tarkovId', tarkovId)
  return get(`/api/items?${query}`, isItemSearchResponse, signal)
}
export const getItemBrowser = (request: ItemBrowserRequest, signal?: AbortSignal): Promise<ItemBrowserResponse> => {
  const query = new URLSearchParams({ gameMode: request.gameMode, category: request.category })
  for (const [name, value] of Object.entries(request)) {
    if (name === 'gameMode' || name === 'category' || value === undefined || value === '') continue
    query.set(name, String(value))
  }
  return get(`/api/items/browser?${query}`, isItemBrowserResponse, signal, normalizeItemBrowser)
}
export const resolveItem = async (tarkovId: string, gameMode: GameMode, signal?: AbortSignal): Promise<ItemSearchEntry | null> =>
  (await searchItems('', signal, null, gameMode, tarkovId)).items.find((item) => item.tarkovId === tarkovId) ?? null
export const getModeAvailability = async (gameMode: GameMode, signal?: AbortSignal): Promise<boolean> => {
  try {
    const response = await fetch(`${apiBaseUrl}/health/ready?${new URLSearchParams({ gameMode })}`, {
      method: 'GET', headers: { Accept: 'application/json' }, signal,
    })
    return response.ok
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error
    return false
  }
}
export const getUnlockOptions = (itemId: string, signal?: AbortSignal, gameMode?: GameMode): Promise<UnlockOptionsResponse> => get(`/api/items/${encodeURIComponent(itemId)}/unlock-options${gameMode ? `?${new URLSearchParams({ gameMode })}` : ''}`, isUnlockOptionsResponse, signal)
export const getUnlockPath = (itemId: string, offerId: string, signal?: AbortSignal, gameMode?: GameMode): Promise<UnlockPathResponse> => get(`/api/items/${encodeURIComponent(itemId)}/unlock-path?${new URLSearchParams(gameMode ? { offerId, gameMode } : { offerId })}`, isUnlockPathResponse, signal)
export const getAcquisitionMethods = (itemId: string, signal?: AbortSignal, gameMode?: GameMode): Promise<AcquisitionMethodsResponse> => get(`/api/items/${encodeURIComponent(itemId)}/acquisition-methods${gameMode ? `?${new URLSearchParams({ gameMode })}` : ''}`, isAcquisitionMethodsResponse, signal)
export const getAcquisitionPath = (itemId: string, methodId: string, signal?: AbortSignal, gameMode?: GameMode): Promise<AcquisitionPathResponse> => get(`/api/items/${encodeURIComponent(itemId)}/acquisition-path?${new URLSearchParams(gameMode ? { methodId, gameMode } : { methodId })}`, isAcquisitionPathResponse, signal, normalizeAcquisitionPath)

const isPublicFeatureState = (value: unknown): value is PublicFeatureState => isRecord(value) && isBoolean(value.seasonalQuestline)
const isSeasonalTrader = (value: unknown): value is SeasonalQuestlineTrader => isRecord(value) && isString(value.id) && isString(value.name) && nullable(value.imageUrl, isString)
const isSeasonalReward = (value: unknown): value is SeasonalQuestlineReward => isRecord(value) && isString(value.text) && nullable(value.item, isItemSummary)
const isSeasonalPosition = (value: unknown): value is SeasonalQuestlinePosition => isRecord(value) && isNumber(value.x) && isNumber(value.y)
const isSeasonalQuestlineQuest = (value: unknown): value is SeasonalQuestlineQuest => isRecord(value) && isString(value.id)
  && isString(value.name) && nullable(value.trader, isSeasonalTrader) && arrayOf(value.objectives, isString)
  && arrayOf(value.requirements, isString) && arrayOf(value.rewards, isSeasonalReward) && isString(value.sourceUrl)
  && nullable(value.position, isSeasonalPosition)
const isSeasonalEdge = (value: unknown): value is SeasonalQuestlineEdge => isRecord(value) && isString(value.fromQuestId) && isString(value.toQuestId)
  && (value.type === 'normal' || value.type === 'choice' || value.type === 'success' || value.type === 'failure')
const isSeasonalQuestline = (value: unknown): value is SeasonalQuestlineResponse => isRecord(value)
  && isString(value.questlineId) && isString(value.name) && value.source === 'WikiManual'
  && arrayOf(value.quests, isSeasonalQuestlineQuest)
  && arrayOf(value.edges, isSeasonalEdge)

const isAdminSeasonalQuest = (value: unknown): value is AdminSeasonalQuestlineQuest => {
  if (!isSeasonalQuestlineQuest(value)) return false
  const candidate = value as unknown as Record<string, unknown>
  return nullable(candidate.importedTrader, isString) && nullable(candidate.traderOverrideId, isString)
}
const isAdminSourceEdge = (value: unknown): value is AdminSeasonalQuestlineEdge => {
  if (!isSeasonalEdge(value)) return false
  return (value as unknown as Record<string, unknown>).origin === 'source'
}
const isAdminEffectiveEdge = (value: unknown): value is AdminSeasonalQuestlineEdge => {
  if (!isSeasonalEdge(value)) return false
  const origin = (value as unknown as Record<string, unknown>).origin
  return origin === 'source' || origin === 'manual'
}
const isAdminSeasonalQuestline = (value: unknown): value is AdminSeasonalQuestlineEditor => isRecord(value)
  && isString(value.questlineId) && value.source === 'WikiManual'
  && arrayOf(value.quests, isAdminSeasonalQuest)
  && arrayOf(value.sourceEdges, isAdminSourceEdge)
  && arrayOf(value.effectiveEdges, isAdminEffectiveEdge)
  && arrayOf(value.traders, isSeasonalTrader)

export const getPublicFeatures = (signal?: AbortSignal): Promise<PublicFeatureState> => get('/api/features', isPublicFeatureState, signal)
export const getSeasonalQuestline = (signal?: AbortSignal): Promise<SeasonalQuestlineResponse> => get('/api/seasonal-questline', isSeasonalQuestline, signal)

const gameModes = new Set<GameMode>(['regular', 'pvp-season', 'pve'])
const isGameMode = (value: unknown): value is GameMode => isString(value) && gameModes.has(value as GameMode)
const isAdminLoginResponse = (value: unknown): value is AdminLoginResponse => isRecord(value) && isString(value.username) && isString(value.expiresAt)
const isAdminSessionResponse = (value: unknown): value is AdminSessionResponse => isRecord(value) && isString(value.username)
  && isString(value.expiresAt) && isString(value.csrfToken)
const isAdminSyncRun = (value: unknown): value is AdminSyncRun => isRecord(value) && isString(value.syncRunId) && isGameMode(value.gameMode)
  && isString(value.status) && isString(value.startedAt) && nullable(value.completedAt, isString) && nullable(value.durationSeconds, isNumber)
const isAdminModeStatus = (value: unknown): value is AdminModeSyncStatus => isRecord(value) && isGameMode(value.gameMode)
  && nullable(value.latestSuccessfulSyncAt, isString) && nullable(value.latestStatus, isString) && nullable(value.latestRun, isAdminSyncRun)
const isAdminStatusResponse = (value: unknown): value is AdminStatusResponse => isRecord(value) && isString(value.generatedAt)
  && arrayOf(value.modes, isAdminModeStatus) && arrayOf(value.recentRuns, isAdminSyncRun)
const isAdminSyncResponse = (value: unknown): value is AdminSyncResponse => isRecord(value) && isString(value.syncRunId)
  && isString(value.status) && isGameMode(value.gameMode)
const isWikiQuest = (value: unknown): value is SeasonalWikiQuestPreview => isRecord(value) && isString(value.canonicalKey)
  && isString(value.name) && nullable(value.trader, isString) && arrayOf(value.objectives, isString) && arrayOf(value.requirements, isString)
  && arrayOf(value.rewards, isString) && value.sourceType === 'WikiManual' && isString(value.sourceUrl) && typeof value.pageId === 'number'
const isWikiEdge = (value: unknown): value is SeasonalWikiEdgePreview => isRecord(value) && isString(value.fromCanonicalKey)
  && isString(value.fromName) && (value.outcome === 'Normal' || value.outcome === 'Choice' || value.outcome === 'Success' || value.outcome === 'Failure')
  && isString(value.toCanonicalKey) && isString(value.toName)
const isUnresolved = (value: unknown): value is SeasonalWikiUnresolvedLink => isRecord(value) && isString(value.sourceQuest)
  && isString(value.url) && isString(value.reason)
const isWikiPreview = (value: unknown): value is SeasonalWikiPreviewResponse => isRecord(value) && isString(value.previewId)
  && isString(value.expiresAt) && typeof value.existingImportedQuestline === 'boolean' && isString(value.startUrl)
  && isString(value.questlineKey)
  && arrayOf(value.quests, isWikiQuest) && arrayOf(value.edges, isWikiEdge) && arrayOf(value.warnings, isString)
  && arrayOf(value.unresolvedLinks, isUnresolved) && isRecord(value.crawlStats) && typeof value.crawlStats.pagesFetched === 'number'
  && typeof value.crawlStats.duplicatePagesSkipped === 'number' && typeof value.crawlStats.durationMilliseconds === 'number'
  && isString(value.contentHash)
const isWikiImport = (value: unknown): value is SeasonalWikiImportResponse => isRecord(value) && isString(value.importRunId)
  && isString(value.status) && typeof value.questCount === 'number' && typeof value.edgeCount === 'number' && isString(value.completedAt)
const isFeatureState = (value: unknown): value is SeasonalQuestlineFeatureState => isRecord(value) && typeof value.enabled === 'boolean'
  && typeof value.hasImportedData === 'boolean' && nullable(value.updatedAt, isString)
const isCsrfResponse = (value: unknown): value is { csrfToken: string } => isRecord(value) && isString(value.csrfToken)

async function adminRequest<T>(path: string, init: RequestInit, validate: (value: unknown) => value is T): Promise<T> {
  let response: Response
  try {
    response = await fetch(`${apiBaseUrl}${path}`, { ...init, credentials: 'include' })
  } catch {
    throw new ApiClientError({ type: 'about:blank', title: 'The backend is unavailable', status: 0, code: 'backend_unavailable' })
  }
  if (!response.ok) {
    let problem: Partial<ProblemDetails> = {}
    try { problem = await response.json() as Partial<ProblemDetails> } catch { /* safe fallback */ }
    throw new ApiClientError({ type: typeof problem.type === 'string' ? problem.type : 'about:blank', title: typeof problem.title === 'string' ? problem.title : `Request failed (${response.status})`, status: typeof problem.status === 'number' ? problem.status : response.status, code: typeof problem.code === 'string' ? problem.code : 'request_failed' })
  }
  const body: unknown = await response.json()
  if (!validate(body)) throw new ApiClientError({ type: 'about:blank', title: 'The backend returned an invalid response', status: response.status, code: 'invalid_response' })
  return body
}

export const getAdminCsrf = (): Promise<string> => adminRequest('/api/admin/auth/csrf', {
  method: 'GET', headers: { Accept: 'application/json, application/problem+json' },
}, isCsrfResponse).then((response) => response.csrfToken)
export const loginAdmin = (username: string, password: string, csrfToken: string): Promise<AdminLoginResponse> => adminRequest('/api/admin/auth/login', {
  method: 'POST', headers: { Accept: 'application/json, application/problem+json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrfToken },
  body: JSON.stringify({ username, password }),
}, isAdminLoginResponse)
export const getAdminSession = (): Promise<AdminSessionResponse> => adminRequest('/api/admin/auth/me', {
  method: 'GET', headers: { Accept: 'application/json, application/problem+json' },
}, isAdminSessionResponse)
export const getAdminStatus = (): Promise<AdminStatusResponse> => adminRequest('/api/admin/status', {
  method: 'GET', headers: { Accept: 'application/json, application/problem+json' },
}, isAdminStatusResponse)
export const triggerAdminSync = (gameMode: GameMode, csrfToken: string): Promise<AdminSyncResponse> => adminRequest(`/api/admin/sync?${new URLSearchParams({ gameMode })}`, {
  method: 'POST', headers: { Accept: 'application/json, application/problem+json', 'X-CSRF-TOKEN': csrfToken },
}, isAdminSyncResponse)
export const previewSeasonalWiki = (startUrl: string, csrfToken: string): Promise<SeasonalWikiPreviewResponse> => adminRequest('/api/admin/seasonal-wiki/preview', {
  method: 'POST', headers: { Accept: 'application/json, application/problem+json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrfToken },
  body: JSON.stringify({ startUrl }),
}, isWikiPreview)
export const importSeasonalWiki = (previewId: string, csrfToken: string): Promise<SeasonalWikiImportResponse> => adminRequest('/api/admin/seasonal-wiki/import', {
  method: 'POST', headers: { Accept: 'application/json, application/problem+json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrfToken },
  body: JSON.stringify({ previewId }),
}, isWikiImport)
export const getSeasonalQuestlineSetting = (): Promise<SeasonalQuestlineFeatureState> => adminRequest('/api/admin/settings/seasonal-questline', {
  method: 'GET', headers: { Accept: 'application/json, application/problem+json' },
}, isFeatureState)
export const setSeasonalQuestlineSetting = (enabled: boolean, csrfToken: string): Promise<SeasonalQuestlineFeatureState> => adminRequest('/api/admin/settings/seasonal-questline', {
  method: 'PUT', headers: { Accept: 'application/json, application/problem+json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrfToken },
  body: JSON.stringify({ enabled }),
}, isFeatureState)
export const getSeasonalQuestlineEditor = (): Promise<AdminSeasonalQuestlineEditor> => adminRequest('/api/admin/seasonal-questline/editor', {
  method: 'GET', headers: { Accept: 'application/json, application/problem+json' },
}, isAdminSeasonalQuestline)
export const saveSeasonalQuestlineEdges = (edges: SeasonalQuestlineResponse['edges'], csrfToken: string): Promise<AdminSeasonalQuestlineEditor> => adminRequest('/api/admin/seasonal-questline/editor/edges', {
  method: 'PUT', headers: { Accept: 'application/json, application/problem+json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrfToken },
  body: JSON.stringify({ edges }),
}, isAdminSeasonalQuestline)
export const resetSeasonalQuestlineEdges = (csrfToken: string): Promise<AdminSeasonalQuestlineEditor> => adminRequest('/api/admin/seasonal-questline/editor/edges/reset', {
  method: 'POST', headers: { Accept: 'application/json, application/problem+json', 'X-CSRF-TOKEN': csrfToken },
}, isAdminSeasonalQuestline)
export const saveSeasonalQuestlineLayout = (positions: { questId: string; x: number; y: number }[], csrfToken: string): Promise<AdminSeasonalQuestlineEditor> => adminRequest('/api/admin/seasonal-questline/editor/layout', {
  method: 'PUT', headers: { Accept: 'application/json, application/problem+json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrfToken },
  body: JSON.stringify({ positions }),
}, isAdminSeasonalQuestline)
export const resetSeasonalQuestlineLayout = (csrfToken: string): Promise<AdminSeasonalQuestlineEditor> => adminRequest('/api/admin/seasonal-questline/editor/layout/reset', {
  method: 'POST', headers: { Accept: 'application/json, application/problem+json', 'X-CSRF-TOKEN': csrfToken },
}, isAdminSeasonalQuestline)
export const saveSeasonalQuestlineTrader = (questId: string, traderId: string, csrfToken: string): Promise<AdminSeasonalQuestlineEditor> => adminRequest('/api/admin/seasonal-questline/editor/trader', {
  method: 'PUT', headers: { Accept: 'application/json, application/problem+json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrfToken },
  body: JSON.stringify({ questId, traderId }),
}, isAdminSeasonalQuestline)
export const resetSeasonalQuestlineTrader = (questId: string, csrfToken: string): Promise<AdminSeasonalQuestlineEditor> => adminRequest('/api/admin/seasonal-questline/editor/trader/reset', {
  method: 'POST', headers: { Accept: 'application/json, application/problem+json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrfToken },
  body: JSON.stringify({ questId }),
}, isAdminSeasonalQuestline)
export async function logoutAdmin(csrfToken: string): Promise<void> {
  let response: Response
  try {
    response = await fetch(`${apiBaseUrl}/api/admin/auth/logout`, {
      method: 'POST', credentials: 'include', headers: { Accept: 'application/json, application/problem+json', 'X-CSRF-TOKEN': csrfToken },
    })
  } catch {
    throw new ApiClientError({ type: 'about:blank', title: 'The backend is unavailable', status: 0, code: 'backend_unavailable' })
  }
  if (!response.ok) throw new ApiClientError({ type: 'about:blank', title: `Request failed (${response.status})`, status: response.status, code: response.status === 401 ? 'admin_unauthorized' : 'request_failed' })
}
