namespace EftUnlock.Infrastructure.Upstream;

public enum DiagnosticSeverity { Warning, Error }
public sealed record ImportDiagnostic(DiagnosticSeverity Severity, string Code, string Path, string Message);
public sealed record ImportResult(ImportData? Data, IReadOnlyList<ImportDiagnostic> Diagnostics)
{
    public bool IsValid => Data is not null;
}

// All IDs below are external IDs. Phase 4 resolves internal relational keys.
public sealed record ImportItem(string TarkovId, string Name, string? ShortName, string? IconUrl, string? Category = null);
public sealed record ImportItemBrowserStats(string ItemId, string BrowserCategory, string? ItemType, string? Description,
    decimal? Weight, int? Width, int? Height, decimal? BasePrice, string? Caliber, decimal? Damage,
    decimal? PenetrationPower, decimal? ArmorDamage, decimal? InitialSpeed, decimal? FragmentationChance,
    decimal? AccuracyModifier, decimal? RecoilModifier, int? ArmorClass, decimal? Durability, string? Material,
    decimal? BluntThroughput, decimal? SpeedPenalty, decimal? TurnPenalty, decimal? ErgoPenalty,
    decimal? RicochetX, decimal? RicochetY, decimal? RicochetZ, bool? BlocksHeadset,
    IReadOnlyList<string> Coverage, decimal? AmbientVolume, decimal? DistanceModifier,
    decimal? Ergonomics, decimal? RecoilVertical, decimal? RecoilHorizontal, decimal? FireRate,
    decimal? Uses, decimal? UseTime, IReadOnlyList<string> Cures, decimal? PainkillerDuration,
    decimal? EnergyImpact, decimal? HydrationImpact, decimal? Hitpoints, decimal? MaxHealPerUse,
    decimal? HpCostLightBleeding, decimal? HpCostHeavyBleeding, decimal? MinLimbHealth,
    decimal? MaxLimbHealth, IReadOnlyList<string> StimEffects, decimal? Energy, decimal? Hydration,
    decimal? Units, decimal? Capacity, string? GridDimensions);
public sealed record ImportItemPreset(string PresetItemId, string BaseItemId);
public sealed record ImportTrader(string TarkovId, string Name, string? ImageUrl);
public sealed record ImportTask(string TarkovId, string Name, string? TraderId, int? MinPlayerLevel, string? Faction, string? WikiUrl);
public sealed record ImportPrerequisite(string TaskId, string RequiredTaskId, IReadOnlyList<string> RequiredStatuses);
public sealed record ImportTraderRequirement(string TaskId, string? SourceRequirementId, string TraderId, string RequirementType, string CompareMethod, decimal Value);
public sealed record ImportGlobalVariableRequirement(string TaskId, string SourceConditionId, string VariableId, string CompareMethod, decimal Value);
public sealed record ImportDialogueRequirement(string TaskId, string SourceConditionId);
public sealed record ImportDialogueTrader(string TaskId, string SourceConditionId, string TraderId);
public enum ImportOfferType { MoneySale, Barter }
public sealed record MoneySaleKey(string GameMode, string OfferedItemId, string TraderId, int MinTraderLevel, string? TaskUnlockId, string CurrencyItemId);
public sealed record ImportOfferCost(string RequiredItemId, decimal Quantity);
public sealed record ImportOffer(string GameMode, ImportOfferType SourceType, string? ExternalOfferId,
    string OfferedItemId, decimal OutputQuantity, string TraderId, int MinTraderLevel, string? TaskUnlockId,
    string? CurrencyItemId, decimal? Price, int? BuyLimit, decimal? RestockAmount, IReadOnlyList<ImportOfferCost> Costs)
{
    public MoneySaleKey? MoneyKey => SourceType == ImportOfferType.MoneySale && CurrencyItemId is not null
        ? new(GameMode, OfferedItemId, TraderId, MinTraderLevel, TaskUnlockId, CurrencyItemId) : null;
}

public sealed record ImportHideoutStation(string TarkovId, string Name);
public sealed record ImportCraftInput(string RequiredItemId, decimal Quantity, bool IsTool);
public sealed record ImportCraft(string GameMode, string ExternalCraftId, string OutputItemId, decimal OutputQuantity,
    string? TaskUnlockId, string HideoutStationId, int StationLevel, int? DurationSeconds,
    IReadOnlyList<string> GameEditions, IReadOnlyList<ImportCraftInput> Inputs);
public enum ImportTaskItemRewardState { Start, Finish }
public sealed record ImportTaskItemReward(string GameMode, string TaskId, ImportTaskItemRewardState RewardState, string ItemId, decimal Quantity);
public sealed record ImportTaskObjective(string TaskId, string ObjectiveId, string ObjectiveType, string RawPayload);

public sealed record ImportData(string GameMode,
    IReadOnlyList<ImportItem> Items,
    IReadOnlyList<ImportItemBrowserStats> ItemBrowserStats,
    IReadOnlyList<ImportItemPreset> ItemPresets,
    IReadOnlyList<ImportTrader> Traders,
    IReadOnlyList<ImportTask> Tasks,
    IReadOnlyList<ImportPrerequisite> TaskPrerequisites,
    IReadOnlyList<ImportTraderRequirement> TaskTraderRequirements,
    IReadOnlyList<ImportGlobalVariableRequirement> TaskGlobalVariableRequirements,
    IReadOnlyList<ImportDialogueRequirement> TaskDialogueRequirements,
    IReadOnlyList<ImportDialogueTrader> TaskDialogueRequirementTraders,
    IReadOnlyList<ImportOffer> TraderOffers,
    IReadOnlyList<ImportHideoutStation> HideoutStations,
    IReadOnlyList<ImportCraft> Crafts,
    IReadOnlyList<ImportTaskItemReward> TaskItemRewards,
    IReadOnlyList<ImportTaskObjective> TaskObjectives);
