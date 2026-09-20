export type ItemSearchEntry = {
  id: string
  tarkovId: string
  name: string
  shortName: string | null
  iconUrl: string | null
  questGatedUnlockCount: number
}

export type ItemSearchResponse = { items: ItemSearchEntry[] }
export type ItemSummary = Pick<ItemSearchEntry, 'id' | 'tarkovId' | 'name' | 'shortName' | 'iconUrl'>
export type TraderSummary = { id: string; tarkovId: string; name: string }
export type GlobalVariableRequirement = {
  sourceConditionId: string
  variableId: string
  compareMethod: string
  value: number
}
export type DialogueRequirement = { sourceConditionId: string; traders: TraderSummary[] }
export type AdditionalRequirements = {
  hasAdditionalGates: boolean
  globalVariableRequirements: GlobalVariableRequirement[]
  dialogueRequirements: DialogueRequirement[]
}
export type UnlockTaskSummary = {
  id: string
  tarkovId: string
  name: string
  minPlayerLevel: number | null
  wikiUrl: string | null
  additionalRequirements: AdditionalRequirements
}
export type UnlockOption = {
  offerId: string
  sourceType: 'MoneySale' | 'Barter'
  externalOfferId: string | null
  trader: TraderSummary
  loyaltyLevel: number
  buyLimit: number | null
  currencyItem: ItemSummary | null
  unlockTask: UnlockTaskSummary
}
export type UnlockOptionsResponse = { item: ItemSummary; unlockOptions: UnlockOption[] }
export type GraphTraderRequirement = {
  sourceRequirementId: string | null
  type: string
  compareMethod: string
  value: number
  trader: TraderSummary
}
export type QuestGraphNode = {
  id: string
  tarkovId: string
  name: string
  dependencyDepth: number
  minPlayerLevel: number | null
  trader: TraderSummary | null
  traderRequirements: GraphTraderRequirement[]
  wikiUrl: string | null
  isUnlockTask: boolean
  additionalRequirements: AdditionalRequirements
  hasTraderRequirements: boolean
}
export type QuestGraphEdge = { fromTaskId: string; toTaskId: string; requiredStatuses: string[] }
export type QuestGraphMetadata = { hasAdditionalGates: boolean; isPartial: boolean; skippedCycleEdgeCount: number }
export type QuestGraph = { nodes: QuestGraphNode[]; edges: QuestGraphEdge[]; metadata: QuestGraphMetadata }
export type GraphOfferContext = {
  id: string
  sourceType: 'MoneySale' | 'Barter'
  externalOfferId: string | null
  trader: TraderSummary
  loyaltyLevel: number
  buyLimit: number | null
  currencyItem: ItemSummary | null
}
export type UnlockPathResponse = {
  item: ItemSummary
  offer: GraphOfferContext
  unlockTask: UnlockTaskSummary
  graph: QuestGraph
}
export type ProblemDetails = { type: string; title: string; status: number; code: string }
