export type GameMode = 'regular' | 'pvp-season' | 'pve'

export type AdminLoginResponse = { username: string; expiresAt: string }
export type AdminSessionResponse = AdminLoginResponse & { csrfToken: string }
export type AdminSyncRun = {
  syncRunId: string
  gameMode: GameMode
  status: string
  startedAt: string
  completedAt: string | null
  durationSeconds: number | null
}
export type AdminModeSyncStatus = {
  gameMode: GameMode
  latestSuccessfulSyncAt: string | null
  latestStatus: string | null
  latestRun: AdminSyncRun | null
}
export type AdminStatusResponse = { generatedAt: string; modes: AdminModeSyncStatus[]; recentRuns: AdminSyncRun[] }
export type AdminSyncResponse = { syncRunId: string; status: string; gameMode: GameMode }
export type SeasonalWikiQuestPreview = { canonicalKey: string; name: string; trader: string | null; objectives: string[]; requirements: string[]; rewards: string[]; sourceType: 'WikiManual'; sourceUrl: string; pageId: number }
export type SeasonalWikiEdgePreview = { fromCanonicalKey: string; fromName: string; outcome: 'Normal' | 'Choice' | 'Success' | 'Failure'; toCanonicalKey: string; toName: string }
export type SeasonalWikiUnresolvedLink = { sourceQuest: string; url: string; reason: string }
export type SeasonalWikiPreviewResponse = {
  previewId: string; expiresAt: string; existingImportedQuestline: boolean; startUrl: string; questlineKey: string;
  quests: SeasonalWikiQuestPreview[]; edges: SeasonalWikiEdgePreview[]; warnings: string[];
  unresolvedLinks: SeasonalWikiUnresolvedLink[]; crawlStats: { pagesFetched: number; duplicatePagesSkipped: number; durationMilliseconds: number }; contentHash: string
}
export type SeasonalWikiImportResponse = { importRunId: string; status: string; questCount: number; edgeCount: number; completedAt: string }
export type SeasonalQuestlineFeatureState = { enabled: boolean; hasImportedData: boolean; updatedAt: string | null }
export type PublicFeatureState = { seasonalQuestline: boolean }
export type SeasonalQuestlineTrader = { id: string; name: string; imageUrl: string | null }
export type SeasonalQuestlineReward = { text: string; item: ItemSummary | null }
export type SeasonalQuestlinePosition = { x: number; y: number }
export type SeasonalQuestlineQuest = {
  id: string
  name: string
  trader: SeasonalQuestlineTrader | null
  objectives: string[]
  requirements: string[]
  rewards: SeasonalQuestlineReward[]
  sourceUrl: string
  position: SeasonalQuestlinePosition | null
}
export type SeasonalQuestlineEdge = { fromQuestId: string; toQuestId: string; type: 'normal' | 'choice' | 'success' | 'failure' }
export type SeasonalQuestlineResponse = {
  questlineId: string
  name: string
  source: 'WikiManual'
  quests: SeasonalQuestlineQuest[]
  edges: SeasonalQuestlineEdge[]
}
export type AdminSeasonalQuestlineQuest = Omit<SeasonalQuestlineQuest, 'trader'> & {
  importedTrader: string | null
  trader: SeasonalQuestlineTrader | null
  traderOverrideId: string | null
}
export type AdminSeasonalQuestlineEdge = SeasonalQuestlineEdge & { origin: 'source' | 'manual' }
export type AdminSeasonalQuestlineEditor = {
  questlineId: string
  source: 'WikiManual'
  quests: AdminSeasonalQuestlineQuest[]
  sourceEdges: AdminSeasonalQuestlineEdge[]
  effectiveEdges: AdminSeasonalQuestlineEdge[]
  traders: SeasonalQuestlineTrader[]
}

export type ItemSearchEntry = {
  id: string
  tarkovId: string
  name: string
  shortName: string | null
  iconUrl: string | null
  category?: string | null
  acquisitionMethodCount: number
  questPathCount: number
  questGatedUnlockCount: number
}

export type ItemSearchResponse = { items: ItemSearchEntry[]; categories?: string[] }
export type ItemBrowserCategory = 'all' | 'ammo' | 'armor-plates' | 'wearable-armor' | 'helmets' | 'headphones' | 'weapons' | 'weapon-mods' | 'medical' | 'food-drink' | 'keys' | 'backpacks' | 'containers' | 'barter-items' | 'other'
export type ItemBrowserEffect = {
  name: string; value: number | null; percent: boolean; durationSeconds: number | null; delaySeconds: number | null;
  chance: number | null; classification: 'positive' | 'negative' | 'other'
}
export type ItemBrowserStats = {
  itemType?: string; weight?: number; width?: number; height?: number; basePrice?: number; caliber?: string;
  damage?: number; penetrationPower?: number; armorDamage?: number; initialSpeed?: number; fragmentationChance?: number;
  accuracyModifier?: number; recoilModifier?: number; armorClass?: number; durability?: number; material?: string;
  bluntThroughput?: number; speedPenalty?: number; turnPenalty?: number; ergoPenalty?: number;
  ricochetX?: number; ricochetY?: number; ricochetZ?: number; blocksHeadset?: boolean; coverage: string[];
  ambientVolume?: number; distanceModifier?: number; ergonomics?: number; recoilVertical?: number; recoilHorizontal?: number;
  fireRate?: number; uses?: number; useTime?: number; cures: string[]; painkillerDuration?: number; energyImpact?: number;
  hydrationImpact?: number; hitpoints?: number; maxHealPerUse?: number; hpCostLightBleeding?: number; hpCostHeavyBleeding?: number;
  minLimbHealth?: number; maxLimbHealth?: number; stimEffects: string[]; effects: ItemBrowserEffect[]; energy?: number; hydration?: number; units?: number;
  capacity?: number; externalSize?: number; gridDimensions?: string;
}
export type ItemBrowserEntry = Pick<ItemSearchEntry, 'id' | 'tarkovId' | 'name' | 'shortName' | 'iconUrl' | 'acquisitionMethodCount' | 'questPathCount'> & {
  category: string; description: string | null; hasAcquisitionData: boolean; stats: ItemBrowserStats
}
export type ItemBrowserFilters = { calibers: string[]; materials: string[]; armorClasses: number[]; itemTypes: string[] }
export type ItemBrowserResponse = {
  category: ItemBrowserCategory; presentation: 'comparison' | 'cards'; items: ItemBrowserEntry[];
  page: number; pageSize: number; totalItems: number; totalPages: number; filters: ItemBrowserFilters
}
export type ItemBrowserRequest = {
  gameMode: GameMode; category: ItemBrowserCategory; search?: string; sort?: string; direction?: 'asc' | 'desc'; page?: number; pageSize?: number;
  caliber?: string; material?: string; minDamage?: number; maxDamage?: number; minPenetration?: number; maxPenetration?: number;
  minArmorDamage?: number; maxArmorDamage?: number; minVelocity?: number; maxVelocity?: number; minArmorClass?: number;
  maxArmorClass?: number; minWeight?: number; maxWeight?: number; itemType?: string; blocksHeadset?: boolean;
  minCapacity?: number; maxCapacity?: number
}
export type ItemSummary = Pick<ItemSearchEntry, 'id' | 'tarkovId' | 'name' | 'shortName' | 'iconUrl'>
export type TraderSummary = { id: string; tarkovId: string; name: string; imageUrl?: string | null }
export type GlobalVariableRequirement = { sourceConditionId: string; variableId: string; compareMethod: string; value: number }
export type DialogueRequirement = { sourceConditionId: string; traders: TraderSummary[] }
export type AdditionalRequirements = { hasAdditionalGates: boolean; globalVariableRequirements: GlobalVariableRequirement[]; dialogueRequirements: DialogueRequirement[] }
export type UnlockTaskSummary = { id: string; tarkovId: string; name: string; minPlayerLevel: number | null; wikiUrl: string | null; additionalRequirements: AdditionalRequirements }
export type UnlockOption = { offerId: string; sourceType: 'MoneySale' | 'Barter'; externalOfferId: string | null; trader: TraderSummary; loyaltyLevel: number; buyLimit: number | null; currencyItem: ItemSummary | null; unlockTask: UnlockTaskSummary }
export type UnlockOptionsResponse = { item: ItemSummary; unlockOptions: UnlockOption[] }
export type GraphTraderRequirement = { sourceRequirementId: string | null; type: string; compareMethod: string; value: number; trader: TraderSummary }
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
export type GraphOfferContext = { id: string; sourceType: 'MoneySale' | 'Barter'; externalOfferId: string | null; trader: TraderSummary; loyaltyLevel: number; buyLimit: number | null; currencyItem: ItemSummary | null }
export type UnlockPathResponse = { item: ItemSummary; offer: GraphOfferContext; unlockTask: UnlockTaskSummary; graph: QuestGraph }
export type ProblemDetails = { type: string; title: string; status: number; code: string }

export type AcquisitionSummary = { acquisitionMethodCount: number; questPathCount: number }
export type AcquisitionTaskSummary = { id: string; tarkovId: string; name: string; trader: TraderSummary | null; minPlayerLevel: number | null; wikiUrl: string | null }
export type AcquisitionRequirement = { item: ItemSummary; quantity: number }
export type HideoutStationSummary = { id: string; tarkovId: string; name: string }
type AcquisitionMethodBase = { id: string; itemId: string; itemName: string; producedItem: ItemSummary; selectedItemRelation: 'Direct' | 'AssembledPreset'; hasQuestPath: boolean }
export type TraderSaleAcquisition = AcquisitionMethodBase & { type: 'TraderSale'; taskUnlock: AcquisitionTaskSummary | null; trader: TraderSummary; minTraderLevel: number; currencyItem: ItemSummary; price: number | null; outputQuantity: number; buyLimit: number | null; restockAmount: number | null }
export type TraderBarterAcquisition = AcquisitionMethodBase & { type: 'TraderBarter'; taskUnlock: AcquisitionTaskSummary | null; externalBarterId: string; trader: TraderSummary; minTraderLevel: number; outputQuantity: number; buyLimit: number | null; restockAmount: number | null; costs: AcquisitionRequirement[] }
export type CraftAcquisition = AcquisitionMethodBase & { type: 'Craft'; taskUnlock: AcquisitionTaskSummary | null; externalCraftId: string; outputQuantity: number; station: HideoutStationSummary; stationLevel: number; durationSeconds: number | null; inputs: AcquisitionRequirement[] }
export type QuestCompletionRewardAcquisition = AcquisitionMethodBase & { type: 'QuestCompletionReward'; sourceTask: AcquisitionTaskSummary; rewardState: 'Finish'; quantity: number }
export type QuestStartItemAcquisition = AcquisitionMethodBase & { type: 'QuestStartItem'; sourceTask: AcquisitionTaskSummary; rewardState: 'Start'; quantity: number }
export type AcquisitionMethod = TraderSaleAcquisition | TraderBarterAcquisition | CraftAcquisition | QuestCompletionRewardAcquisition | QuestStartItemAcquisition
export type AcquisitionMethodsResponse = { item: ItemSummary; summary: AcquisitionSummary; acquisitionMethods: AcquisitionMethod[] }

export type ObjectiveReference = { sourceId: string; name: string | null; resolved: boolean; item: ItemSummary | null }
export type ObjectivePresentation = {
  label: string | null; instruction: string | null; isPartial: boolean; count: number | null; optional: boolean | null; foundInRaid: boolean | null
  shotType: string | null; distance: { compareMethod: string; value: number } | null; bodyParts: string[] | null
  items: ObjectiveReference[] | null; maps: ObjectiveReference[] | null; targets: ObjectiveReference[] | null; weapons: ObjectiveReference[] | null
  weaponModGroups: ObjectiveReference[][] | null; wearingGroups: ObjectiveReference[][] | null; notWearing: ObjectiveReference[] | null
  zoneIds: string[] | null; constraints: { field: string; value: unknown }[]; sourceFields: string[]; unhandledFields: string[]
}
export type QuestRequirementSummary = {
  minimumPlayerLevel: number | null
  traderRequirements: { kind: string; resolved: boolean; label: string | null; source: QuestGraphNode['traderRequirements'][number] }[]
  prerequisiteQuests: { taskId: string; tarkovId: string; name: string; requiredStatuses: string[] }[]
  additionalGates: { kind: string; resolved: boolean; label: string | null; sourceConditionId: string; variableId: string | null; compareMethod: string | null; value: number | null; traders: TraderSummary[] }[]
}
export type TaskObjectiveSummary = { objectiveId: string; type: string; rawPayload: unknown; referencedItems: ItemSummary[]; presentation?: ObjectivePresentation | null }
export type QuestItemGrantSummary = { item: ItemSummary; quantity: number }
export type ItemAcquisitionGraphNode = { nodeType: 'Item'; id: string; dependencyDepth: number; item: ItemSummary }
export type QuestAcquisitionGraphNode = { nodeType: 'Quest'; id: string; dependencyDepth: number; quest: QuestGraphNode; objectives: TaskObjectiveSummary[]; completionRewards: QuestItemGrantSummary[]; startItems: QuestItemGrantSummary[]; requirements?: QuestRequirementSummary | null }
export type TraderSaleGraphAcquisition = Omit<TraderSaleAcquisition, 'type'>
export type TraderBarterGraphAcquisition = Omit<TraderBarterAcquisition, 'type'>
export type CraftGraphAcquisition = Omit<CraftAcquisition, 'type'>
export type TraderSaleAcquisitionGraphNode = { nodeType: 'TraderSale'; id: string; dependencyDepth: number; acquisition: TraderSaleGraphAcquisition }
export type TraderBarterAcquisitionGraphNode = { nodeType: 'TraderBarter'; id: string; dependencyDepth: number; acquisition: TraderBarterGraphAcquisition }
export type CraftAcquisitionGraphNode = { nodeType: 'Craft'; id: string; dependencyDepth: number; acquisition: CraftGraphAcquisition }
export type AcquisitionGraphNode = ItemAcquisitionGraphNode | QuestAcquisitionGraphNode | TraderSaleAcquisitionGraphNode | TraderBarterAcquisitionGraphNode | CraftAcquisitionGraphNode
export type AcquisitionGraphEdgeType = 'QuestPrerequisite' | 'QuestUnlocksAcquisition' | 'AcquisitionProducesItem' | 'QuestRewardsItem' | 'QuestProvidesStartItem'
export type AcquisitionGraphEdge = { id: string; fromNodeId: string; toNodeId: string; type: AcquisitionGraphEdgeType; requiredStatuses: string[] }
export type AcquisitionGraphMetadata = { hasQuestPath: boolean; hasAdditionalGates: boolean; isPartial: boolean; skippedCycleEdgeCount: number }
export type AcquisitionPathResponse = { item: ItemSummary; acquisitionMethod: AcquisitionMethod; nodes: AcquisitionGraphNode[]; edges: AcquisitionGraphEdge[]; metadata: AcquisitionGraphMetadata }
