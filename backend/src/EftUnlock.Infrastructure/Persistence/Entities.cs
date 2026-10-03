namespace EftUnlock.Infrastructure.Persistence;

public sealed class Item
{
    public long Id { get; set; }
    public required string TarkovId { get; set; }
    public string GameMode { get; set; } = "regular";
    public required string Name { get; set; }
    public string? ShortName { get; set; }
    public string? IconUrl { get; set; }
    public string? Category { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ItemBrowserStats
{
    public long ItemId { get; set; }
    public Item Item { get; set; } = null!;
    public required string BrowserCategory { get; set; }
    public string? ItemType { get; set; }
    public string? Description { get; set; }
    public decimal? Weight { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public decimal? BasePrice { get; set; }
    public string? Caliber { get; set; }
    public decimal? Damage { get; set; }
    public decimal? PenetrationPower { get; set; }
    public decimal? ArmorDamage { get; set; }
    public decimal? InitialSpeed { get; set; }
    public decimal? FragmentationChance { get; set; }
    public decimal? AccuracyModifier { get; set; }
    public decimal? RecoilModifier { get; set; }
    public int? ArmorClass { get; set; }
    public decimal? Durability { get; set; }
    public string? Material { get; set; }
    public decimal? BluntThroughput { get; set; }
    public decimal? SpeedPenalty { get; set; }
    public decimal? TurnPenalty { get; set; }
    public decimal? ErgoPenalty { get; set; }
    public decimal? RicochetX { get; set; }
    public decimal? RicochetY { get; set; }
    public decimal? RicochetZ { get; set; }
    public bool? BlocksHeadset { get; set; }
    public string[] Coverage { get; set; } = [];
    public decimal? AmbientVolume { get; set; }
    public decimal? DistanceModifier { get; set; }
    public decimal? Ergonomics { get; set; }
    public decimal? RecoilVertical { get; set; }
    public decimal? RecoilHorizontal { get; set; }
    public decimal? FireRate { get; set; }
    public decimal? Uses { get; set; }
    public decimal? UseTime { get; set; }
    public string[] Cures { get; set; } = [];
    public decimal? PainkillerDuration { get; set; }
    public decimal? EnergyImpact { get; set; }
    public decimal? HydrationImpact { get; set; }
    public decimal? Hitpoints { get; set; }
    public decimal? MaxHealPerUse { get; set; }
    public decimal? HpCostLightBleeding { get; set; }
    public decimal? HpCostHeavyBleeding { get; set; }
    public decimal? MinLimbHealth { get; set; }
    public decimal? MaxLimbHealth { get; set; }
    public string[] StimEffects { get; set; } = [];
    public decimal? Energy { get; set; }
    public decimal? Hydration { get; set; }
    public decimal? Units { get; set; }
    public decimal? Capacity { get; set; }
    public string? GridDimensions { get; set; }
}

public sealed class ItemPreset
{
    public long PresetItemId { get; set; }
    public Item PresetItem { get; set; } = null!;
    public long BaseItemId { get; set; }
    public Item BaseItem { get; set; } = null!;
}

public sealed class Trader
{
    public long Id { get; set; }
    public required string TarkovId { get; set; }
    public string GameMode { get; set; } = "regular";
    public required string Name { get; set; }
    public string? ImageUrl { get; set; }
}

public sealed class QuestTask
{
    public long Id { get; set; }
    public required string TarkovId { get; set; }
    public string GameMode { get; set; } = "regular";
    public required string Name { get; set; }
    public long? TraderId { get; set; }
    public Trader? Trader { get; set; }
    public int? MinPlayerLevel { get; set; }
    public string? Faction { get; set; }
    public string? WikiUrl { get; set; }
}

public sealed class TaskPrerequisite
{
    public long Id { get; set; }
    public long TaskId { get; set; }
    public QuestTask Task { get; set; } = null!;
    public long RequiredTaskId { get; set; }
    public QuestTask RequiredTask { get; set; } = null!;
    public required string[] RequiredStatuses { get; set; }
}

public sealed class TaskTraderRequirement
{
    public long Id { get; set; }
    public string? SourceRequirementId { get; set; }
    public long TaskId { get; set; }
    public QuestTask Task { get; set; } = null!;
    public long TraderId { get; set; }
    public Trader Trader { get; set; } = null!;
    public required string RequirementType { get; set; }
    public required string CompareMethod { get; set; }
    public decimal Value { get; set; }
}

public enum OfferSourceType { MoneySale, Barter }

public sealed class TraderOffer
{
    public long Id { get; set; }
    public OfferSourceType SourceType { get; set; }
    public string? ExternalOfferId { get; set; }
    public string GameMode { get; set; } = "regular";
    public long OfferedItemId { get; set; }
    public Item OfferedItem { get; set; } = null!;
    public long TraderId { get; set; }
    public Trader Trader { get; set; } = null!;
    public int MinTraderLevel { get; set; }
    public long? TaskUnlockId { get; set; }
    public QuestTask? TaskUnlock { get; set; }
    public long? CurrencyItemId { get; set; }
    public Item? CurrencyItem { get; set; }
    public decimal OutputQuantity { get; set; } = 1;
    public decimal? Price { get; set; }
    public int? BuyLimit { get; set; }
    public decimal? RestockAmount { get; set; }
    public ICollection<TraderOfferCost> Costs { get; set; } = [];
}

public sealed class TraderOfferCost
{
    public long Id { get; set; }
    public long TraderOfferId { get; set; }
    public TraderOffer TraderOffer { get; set; } = null!;
    public long RequiredItemId { get; set; }
    public Item RequiredItem { get; set; } = null!;
    public decimal Quantity { get; set; }
}

public sealed class HideoutStation
{
    public long Id { get; set; }
    public required string TarkovId { get; set; }
    public string GameMode { get; set; } = "regular";
    public required string Name { get; set; }
}

public sealed class Craft
{
    public long Id { get; set; }
    public required string ExternalCraftId { get; set; }
    public string GameMode { get; set; } = "regular";
    public long OutputItemId { get; set; }
    public Item OutputItem { get; set; } = null!;
    public decimal OutputQuantity { get; set; }
    public long? TaskUnlockId { get; set; }
    public QuestTask? TaskUnlock { get; set; }
    public long HideoutStationId { get; set; }
    public HideoutStation HideoutStation { get; set; } = null!;
    public int StationLevel { get; set; }
    public int? DurationSeconds { get; set; }
    public string[] GameEditions { get; set; } = [];
    public ICollection<CraftInput> Inputs { get; set; } = [];
}

public sealed class CraftInput
{
    public long Id { get; set; }
    public long CraftId { get; set; }
    public Craft Craft { get; set; } = null!;
    public long RequiredItemId { get; set; }
    public Item RequiredItem { get; set; } = null!;
    public decimal Quantity { get; set; }
    public bool IsTool { get; set; }
}

public enum TaskItemRewardState { Start, Finish }

public sealed class TaskItemReward
{
    public long Id { get; set; }
    public string GameMode { get; set; } = "regular";
    public long TaskId { get; set; }
    public QuestTask Task { get; set; } = null!;
    public TaskItemRewardState RewardState { get; set; }
    public long ItemId { get; set; }
    public Item Item { get; set; } = null!;
    public decimal Quantity { get; set; }
}

public sealed class TaskObjective
{
    public long Id { get; set; }
    public long TaskId { get; set; }
    public QuestTask Task { get; set; } = null!;
    public required string ObjectiveId { get; set; }
    public required string ObjectiveType { get; set; }
    public required string RawPayload { get; set; }
}

public sealed class TaskGlobalVariableRequirement
{
    public long Id { get; set; }
    public long TaskId { get; set; }
    public QuestTask Task { get; set; } = null!;
    public required string SourceConditionId { get; set; }
    public required string VariableId { get; set; }
    public required string CompareMethod { get; set; }
    public decimal Value { get; set; }
}

public sealed class TaskDialogueRequirement
{
    public long Id { get; set; }
    public long TaskId { get; set; }
    public QuestTask Task { get; set; } = null!;
    public required string SourceConditionId { get; set; }
    public ICollection<TaskDialogueRequirementTrader> Traders { get; set; } = [];
}

public sealed class TaskDialogueRequirementTrader
{
    public long DialogueRequirementId { get; set; }
    public TaskDialogueRequirement DialogueRequirement { get; set; } = null!;
    public long TraderId { get; set; }
    public Trader Trader { get; set; } = null!;
}

public sealed class SyncRun
{
    public long Id { get; set; }
    public string GameMode { get; set; } = GameModes.Regular;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public required string Status { get; set; }
    public string? SourceHash { get; set; }
    public string? Error { get; set; }
}

public sealed class SourceSnapshot
{
    public long Id { get; set; }
    public required string Endpoint { get; set; }
    public string GameMode { get; set; } = "regular";
    public string? Locale { get; set; }
    public required string Payload { get; set; }
    public required string Hash { get; set; }
    public DateTimeOffset FetchedAt { get; set; }
}

public enum SeasonalQuestSourceType { WikiManual }
public enum SeasonalQuestEdgeOutcome { Normal, Choice, Success, Failure }

public sealed class SeasonalQuestImportRun
{
    public long Id { get; set; }
    public required string QuestlineKey { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public required string SeedUrl { get; set; }
    public int QuestCount { get; set; }
    public int EdgeCount { get; set; }
    public int WarningCount { get; set; }
    public required string Status { get; set; }
    public SeasonalQuestSourceType SourceType { get; set; } = SeasonalQuestSourceType.WikiManual;
    public required string ContentHash { get; set; }
}

public sealed class SeasonalQuest
{
    public long Id { get; set; }
    public required string QuestlineKey { get; set; }
    public required string CanonicalKey { get; set; }
    public required string Name { get; set; }
    public string? Trader { get; set; }
    public required string ObjectivesJson { get; set; }
    public required string RequirementsJson { get; set; }
    public required string RewardsJson { get; set; }
    public SeasonalQuestSourceType SourceType { get; set; } = SeasonalQuestSourceType.WikiManual;
    public required string SourceUrl { get; set; }
    public long? SourcePageId { get; set; }
    public DateTimeOffset ImportedAt { get; set; }
    public long ImportRunId { get; set; }
    public SeasonalQuestImportRun ImportRun { get; set; } = null!;
}

public sealed class SeasonalQuestEdge
{
    public long Id { get; set; }
    public long FromQuestId { get; set; }
    public SeasonalQuest FromQuest { get; set; } = null!;
    public long ToQuestId { get; set; }
    public SeasonalQuest ToQuest { get; set; } = null!;
    public SeasonalQuestEdgeOutcome Outcome { get; set; }
    public long ImportRunId { get; set; }
    public SeasonalQuestImportRun ImportRun { get; set; } = null!;
}

public enum SeasonalQuestEdgeOverrideKind { HideSource, AddManual }

public sealed class SeasonalQuestEdgeOverride
{
    public long Id { get; set; }
    public required string QuestlineKey { get; set; }
    public SeasonalQuestEdgeOverrideKind Kind { get; set; }
    public long FromQuestId { get; set; }
    public SeasonalQuest FromQuest { get; set; } = null!;
    public long ToQuestId { get; set; }
    public SeasonalQuest ToQuest { get; set; } = null!;
    public SeasonalQuestEdgeOutcome Outcome { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class SeasonalQuestLayoutOverride
{
    public long Id { get; set; }
    public required string QuestlineKey { get; set; }
    public long QuestId { get; set; }
    public SeasonalQuest Quest { get; set; } = null!;
    public double X { get; set; }
    public double Y { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class SeasonalQuestNodeOverride
{
    public long Id { get; set; }
    public required string QuestlineKey { get; set; }
    public long QuestId { get; set; }
    public SeasonalQuest Quest { get; set; } = null!;
    public required string TraderTarkovId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class SeasonalWikiPreview
{
    public Guid Id { get; set; }
    public required string QuestlineKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public required string SeedUrl { get; set; }
    public required string ContentHash { get; set; }
    public required string PayloadJson { get; set; }
}

public sealed class FeatureFlag
{
    public required string Name { get; set; }
    public bool IsEnabled { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
