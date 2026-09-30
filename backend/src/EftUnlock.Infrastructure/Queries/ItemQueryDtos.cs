namespace EftUnlock.Infrastructure.Queries;

public sealed record ItemSummary(string Id, string TarkovId, string Name, string? ShortName, string? IconUrl);
public sealed record ItemSearchEntry(string Id, string TarkovId, string Name, string? ShortName, string? IconUrl,
    string? Category, int AcquisitionMethodCount, int QuestPathCount, int QuestGatedUnlockCount);
public sealed record ItemSearchResponse(IReadOnlyList<ItemSearchEntry> Items, IReadOnlyList<string> Categories);
public sealed record ItemSearchQueryResult(bool DataReady, ItemSearchResponse Response);
public sealed record TraderSummary(string Id, string TarkovId, string Name, string? ImageUrl = null);
public sealed record GlobalVariableGate(string SourceConditionId, string VariableId, string CompareMethod, decimal Value);
public sealed record DialogueGate(string SourceConditionId, IReadOnlyList<TraderSummary> Traders);
public sealed record AdditionalRequirements(IReadOnlyList<GlobalVariableGate> GlobalVariableRequirements, IReadOnlyList<DialogueGate> DialogueRequirements)
{
    public bool HasAdditionalGates => GlobalVariableRequirements.Count != 0 || DialogueRequirements.Count != 0;
}
public sealed record UnlockTaskSummary(string Id, string TarkovId, string Name, int? MinPlayerLevel, string? WikiUrl, AdditionalRequirements AdditionalRequirements);
public sealed record UnlockOption(string OfferId, string SourceType, string? ExternalOfferId, TraderSummary Trader,
    int LoyaltyLevel, int? BuyLimit, ItemSummary? CurrencyItem, UnlockTaskSummary UnlockTask);
public sealed record UnlockOptionsResponse(ItemSummary Item, IReadOnlyList<UnlockOption> UnlockOptions);
