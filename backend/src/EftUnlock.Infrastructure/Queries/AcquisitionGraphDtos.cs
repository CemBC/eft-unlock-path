using System.Text.Json;
using System.Text.Json.Serialization;

namespace EftUnlock.Infrastructure.Queries;

public sealed record TaskObjectiveSummary(string ObjectiveId, string Type, JsonElement RawPayload,
    IReadOnlyList<ItemSummary> ReferencedItems)
{
    public ObjectivePresentation? Presentation { get; init; }
}
public sealed record QuestItemGrantSummary(ItemSummary Item, decimal Quantity);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "nodeType")]
[JsonDerivedType(typeof(AcquisitionItemGraphNode), "Item")]
[JsonDerivedType(typeof(AcquisitionQuestGraphNode), "Quest")]
[JsonDerivedType(typeof(TraderSaleGraphNode), "TraderSale")]
[JsonDerivedType(typeof(TraderBarterGraphNode), "TraderBarter")]
[JsonDerivedType(typeof(CraftGraphNode), "Craft")]
public abstract record AcquisitionGraphNode(string Id, int DependencyDepth);

public sealed record AcquisitionItemGraphNode(string Id, int DependencyDepth, ItemSummary Item)
    : AcquisitionGraphNode(Id, DependencyDepth);
public sealed record AcquisitionQuestGraphNode(string Id, int DependencyDepth, QuestGraphNode Quest,
    IReadOnlyList<TaskObjectiveSummary> Objectives, IReadOnlyList<QuestItemGrantSummary> CompletionRewards,
    IReadOnlyList<QuestItemGrantSummary> StartItems) : AcquisitionGraphNode(Id, DependencyDepth)
{
    public QuestRequirementSummary? Requirements { get; init; }
}
public sealed record TraderSaleGraphNode(string Id, int DependencyDepth, TraderSaleAcquisition Acquisition)
    : AcquisitionGraphNode(Id, DependencyDepth);
public sealed record TraderBarterGraphNode(string Id, int DependencyDepth, TraderBarterAcquisition Acquisition)
    : AcquisitionGraphNode(Id, DependencyDepth);
public sealed record CraftGraphNode(string Id, int DependencyDepth, CraftAcquisition Acquisition)
    : AcquisitionGraphNode(Id, DependencyDepth);

public sealed record AcquisitionGraphEdge(string Id, string FromNodeId, string ToNodeId, string Type,
    IReadOnlyList<string> RequiredStatuses);
public sealed record AcquisitionGraphMetadata(bool HasQuestPath, bool HasAdditionalGates, bool IsPartial,
    int SkippedCycleEdgeCount);
public sealed record AcquisitionPathResponse(ItemSummary Item, AcquisitionMethod AcquisitionMethod,
    IReadOnlyList<AcquisitionGraphNode> Nodes, IReadOnlyList<AcquisitionGraphEdge> Edges,
    AcquisitionGraphMetadata Metadata);

public enum AcquisitionGraphQueryStatus { Found, ItemNotFound, MethodNotFound }
public sealed record AcquisitionGraphQueryResult(AcquisitionGraphQueryStatus Status,
    AcquisitionPathResponse? Response = null);
