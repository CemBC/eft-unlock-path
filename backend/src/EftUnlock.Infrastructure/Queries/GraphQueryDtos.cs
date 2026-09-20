namespace EftUnlock.Infrastructure.Queries;

public sealed record GraphTraderRequirement(string? SourceRequirementId, string Type, string CompareMethod, decimal Value, TraderSummary Trader);
public sealed record QuestGraphNode(string Id, string TarkovId, string Name, int DependencyDepth, int? MinPlayerLevel,
    TraderSummary? Trader, IReadOnlyList<GraphTraderRequirement> TraderRequirements, string? WikiUrl, bool IsUnlockTask, AdditionalRequirements AdditionalRequirements)
{
    public bool HasTraderRequirements => TraderRequirements.Count != 0;
}
public sealed record QuestGraphEdge(string FromTaskId, string ToTaskId, IReadOnlyList<string> RequiredStatuses);
public sealed record QuestGraphMetadata(bool HasAdditionalGates, bool IsPartial, int SkippedCycleEdgeCount);
public sealed record QuestGraphResponse(IReadOnlyList<QuestGraphNode> Nodes, IReadOnlyList<QuestGraphEdge> Edges, QuestGraphMetadata Metadata);
public sealed record GraphOfferContext(string Id, string SourceType, string? ExternalOfferId, TraderSummary Trader, int LoyaltyLevel, int? BuyLimit, ItemSummary? CurrencyItem);
public sealed record UnlockPathResponse(ItemSummary Item, GraphOfferContext Offer, UnlockTaskSummary UnlockTask, QuestGraphResponse Graph);
public enum GraphQueryStatus { Found, ItemNotFound, OfferNotFound, AmbiguousOffer }
public sealed record GraphQueryResult(GraphQueryStatus Status, UnlockPathResponse? Response = null);
