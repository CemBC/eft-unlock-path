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
    public long TaskUnlockId { get; set; }
    public QuestTask TaskUnlock { get; set; } = null!;
    public long? CurrencyItemId { get; set; }
    public Item? CurrencyItem { get; set; }
    public int? BuyLimit { get; set; }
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
