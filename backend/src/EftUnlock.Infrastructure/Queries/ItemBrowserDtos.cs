using System.Text.Json.Serialization;

namespace EftUnlock.Infrastructure.Queries;

public sealed record ItemBrowserFilters(
    IReadOnlyList<string> Calibers,
    IReadOnlyList<string> Materials,
    IReadOnlyList<int> ArmorClasses,
    IReadOnlyList<string> ItemTypes);

public sealed record ItemBrowserEffectDto(
    string Name,
    decimal? Value,
    bool Percent,
    decimal? DurationSeconds,
    decimal? DelaySeconds,
    decimal? Chance,
    string Classification);

public sealed record ItemBrowserStatsDto
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ItemType { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Weight { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Width { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Height { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? BasePrice { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Caliber { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Damage { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? PenetrationPower { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? ArmorDamage { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? InitialSpeed { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? FragmentationChance { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? AccuracyModifier { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? RecoilModifier { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? ArmorClass { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Durability { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Material { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? BluntThroughput { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? SpeedPenalty { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? TurnPenalty { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? ErgoPenalty { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? RicochetX { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? RicochetY { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? RicochetZ { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? BlocksHeadset { get; init; }
    public IReadOnlyList<string> Coverage { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? AmbientVolume { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? DistanceModifier { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Ergonomics { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? RecoilVertical { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? RecoilHorizontal { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? FireRate { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Uses { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? UseTime { get; init; }
    public IReadOnlyList<string> Cures { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? PainkillerDuration { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? EnergyImpact { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? HydrationImpact { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Hitpoints { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? MaxHealPerUse { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? HpCostLightBleeding { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? HpCostHeavyBleeding { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? MinLimbHealth { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? MaxLimbHealth { get; init; }
    public IReadOnlyList<string> StimEffects { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Energy { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Hydration { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Units { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Capacity { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? ExternalSize { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? GridDimensions { get; init; }
    public IReadOnlyList<ItemBrowserEffectDto> Effects { get; init; } = [];
}

public sealed record ItemBrowserEntry(string Id, string TarkovId, string Name, string? ShortName, string? IconUrl,
    string Category, string? Description, bool HasAcquisitionData, int AcquisitionMethodCount,
    int QuestPathCount, ItemBrowserStatsDto Stats);

public sealed record ItemBrowserResponse(string Category, string Presentation, IReadOnlyList<ItemBrowserEntry> Items,
    int Page, int PageSize, int TotalItems, int TotalPages, ItemBrowserFilters Filters);

public sealed record ItemBrowserQuery(
    string Category,
    string? Search,
    string Sort,
    bool Descending,
    int Page,
    int PageSize,
    string? Caliber,
    string? Material,
    decimal? MinDamage,
    decimal? MaxDamage,
    decimal? MinPenetration,
    decimal? MaxPenetration,
    decimal? MinArmorDamage,
    decimal? MaxArmorDamage,
    decimal? MinVelocity,
    decimal? MaxVelocity,
    int? MinArmorClass,
    int? MaxArmorClass,
    decimal? MinWeight,
    decimal? MaxWeight,
    string? ItemType,
    bool? BlocksHeadset,
    decimal? MinCapacity,
    decimal? MaxCapacity);
