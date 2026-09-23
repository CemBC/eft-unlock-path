using System.Text.Json;

namespace EftUnlock.Infrastructure.Upstream;

// Only fields used by the import are projected. Unknown upstream fields are ignored.
public sealed record SourceEnvelope<T>
{
    public required T Data { get; init; }
    public string[]? Translations { get; init; }
}

public sealed record TasksSource
{
    public required Dictionary<string, TaskSource?> Tasks { get; init; }
}

public sealed record ItemsSource
{
    public required Dictionary<string, ItemSource?> Items { get; init; }
}

public sealed record TaskSource
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string? Trader { get; init; }
    public int? MinPlayerLevel { get; init; }
    public string? FactionName { get; init; }
    public string? WikiLink { get; init; }
    public required PrerequisiteSource?[] TaskRequirements { get; init; }
    public required TraderRequirementSource?[] TraderRequirements { get; init; }
    // Current regular/tasks payloads omit this member for tasks with no additional gates.
    // Explicit JSON null remains invalid through RespectNullableAnnotations.
    public OtherRequirementSource?[] OtherRequirements { get; init; } = [];
    public required TaskRewardsSource StartRewards { get; init; }
    public required TaskRewardsSource FinishRewards { get; init; }
    public required JsonElement[] Objectives { get; init; }
}

public sealed record TaskRewardsSource
{
    public required RewardItemSource?[] Items { get; init; }
}

public sealed record RewardItemSource
{
    public required string Item { get; init; }
    public required decimal Count { get; init; }
    public required Dictionary<string, JsonElement> Attributes { get; init; }
}

public sealed record PrerequisiteSource
{
    public required string Task { get; init; }
    public required string[] Status { get; init; }
}

public sealed record TraderRequirementSource
{
    public string? Id { get; init; }
    public required string Trader { get; init; }
    public required string RequirementType { get; init; }
    public required string CompareMethod { get; init; }
    public required decimal Value { get; init; }
}

// The discriminator is validated by the mapper, including unknown types.
public sealed record OtherRequirementSource
{
    public required string Id { get; init; }
    public required string Type { get; init; }
    public string? VariableId { get; init; }
    public string? CompareMethod { get; init; }
    public decimal? Value { get; init; }
    public string[]? Traders { get; init; }
}

public sealed record ItemSource
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? ShortName { get; init; }
    public string? IconLink { get; init; }
    // Current item payloads expose an ordered set of semantic type tags. Older
    // reduced fixtures predate this field, so omission remains compatible.
    public string[] Types { get; init; } = [];
    // Preset composition is embedded in the items endpoint. Older reduced
    // fixtures predate these fields, so omission remains compatible.
    public ContainedItemSource?[] ContainsItems { get; init; } = [];
    public ItemPropertiesSource? Properties { get; init; }
    public required MoneySaleSource?[] BuyFromTrader { get; init; }
}

public sealed record ContainedItemSource
{
    public required string Item { get; init; }
    public required decimal Count { get; init; }
}

public sealed record ItemPropertiesSource
{
    public required string PropertiesType { get; init; }
    public string? BaseItem { get; init; }
}

public sealed record MoneySaleSource
{
    public required string Trader { get; init; }
    public required int MinTraderLevel { get; init; }
    public required string? TaskUnlock { get; init; }
    public required string Currency { get; init; }
    public required string CurrencyItem { get; init; }
    public required decimal Price { get; init; }
    public int? BuyLimit { get; init; }
    public required decimal RestockAmount { get; init; }
}

public sealed record TraderSource
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? ImageLink { get; init; }
}

public sealed record BarterSource
{
    public required string Id { get; init; }
    public required OfferedItemSource OfferedItem { get; init; }
    public required string Trader { get; init; }
    public required int MinTraderLevel { get; init; }
    public required string? TaskUnlock { get; init; }
    public required RequiredItemSource?[] RequiredItems { get; init; }
    public int? BuyLimit { get; init; }
    public required decimal RestockAmount { get; init; }
}

public sealed record OfferedItemSource
{
    public required string Item { get; init; }
    public required decimal Count { get; init; }
}

public sealed record RequiredItemSource
{
    public required string Item { get; init; }
    public required decimal Count { get; init; }
    public Dictionary<string, JsonElement>? Attributes { get; init; }
}

public sealed record CraftSource
{
    public required string Id { get; init; }
    public required RequiredItemSource?[] RequiredItems { get; init; }
    public required string Station { get; init; }
    public required int Level { get; init; }
    public required int Duration { get; init; }
    public required string[] GameEditions { get; init; }
    // Current non-quest crafts omit taskUnlock; an explicit string links the craft to a task.
    public string? TaskUnlock { get; init; }
    public required OfferedItemSource ProductItem { get; init; }
}

public sealed record HideoutStationSource
{
    public required string Id { get; init; }
    public required string Name { get; init; }
}

// Display dictionaries only; map gameplay and boss equipment remain outside the domain model.
public sealed record MapsSource
{
    public required Dictionary<string, NamedReferenceSource> Maps { get; init; }
    public required Dictionary<string, NamedReferenceSource> Mobs { get; init; }
}

public sealed record NamedReferenceSource
{
    public required string Id { get; init; }
    public required string Name { get; init; }
}

// Mode is endpoint provenance supplied by the client, never an invented JSON field.
public sealed record SourceCapture(string Endpoint, string Payload, DateTimeOffset FetchedAt);
public sealed record SourceDocument<T>(string GameMode, SourceEnvelope<T> Envelope)
{
    public SourceCapture? Capture { get; init; }
}

public sealed record ImportSources(
    SourceDocument<TasksSource> Tasks,
    SourceDocument<Dictionary<string, string?>> TasksEnglish,
    SourceDocument<ItemsSource> Items,
    SourceDocument<Dictionary<string, string?>> ItemsEnglish,
    SourceDocument<Dictionary<string, TraderSource?>> Traders,
    SourceDocument<Dictionary<string, string?>> TradersEnglish,
    SourceDocument<BarterSource?[]> Barters,
    SourceDocument<CraftSource?[]> Crafts,
    SourceDocument<Dictionary<string, HideoutStationSource?>> Hideout,
    SourceDocument<Dictionary<string, string?>> HideoutEnglish);
