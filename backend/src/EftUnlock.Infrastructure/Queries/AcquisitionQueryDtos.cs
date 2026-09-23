using System.Text.Json.Serialization;

namespace EftUnlock.Infrastructure.Queries;

public sealed record AcquisitionSummary(int AcquisitionMethodCount, int QuestPathCount);
public sealed record AcquisitionTaskSummary(string Id, string TarkovId, string Name, TraderSummary? Trader,
    int? MinPlayerLevel, string? WikiUrl);
public sealed record AcquisitionRequirement(ItemSummary Item, decimal Quantity);
public sealed record HideoutStationSummary(string Id, string TarkovId, string Name);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TraderSaleAcquisition), "TraderSale")]
[JsonDerivedType(typeof(TraderBarterAcquisition), "TraderBarter")]
[JsonDerivedType(typeof(CraftAcquisition), "Craft")]
[JsonDerivedType(typeof(QuestCompletionRewardAcquisition), "QuestCompletionReward")]
[JsonDerivedType(typeof(QuestStartItemAcquisition), "QuestStartItem")]
public abstract record AcquisitionMethod(string Id, string ItemId, string ItemName, ItemSummary ProducedItem,
    string SelectedItemRelation, bool HasQuestPath);

public sealed record TraderSaleAcquisition(string Id, string ItemId, string ItemName, ItemSummary ProducedItem,
    string SelectedItemRelation, bool HasQuestPath,
    AcquisitionTaskSummary? TaskUnlock, TraderSummary Trader, int MinTraderLevel, ItemSummary CurrencyItem,
    decimal? Price, decimal OutputQuantity, int? BuyLimit, decimal? RestockAmount)
    : AcquisitionMethod(Id, ItemId, ItemName, ProducedItem, SelectedItemRelation, HasQuestPath);

public sealed record TraderBarterAcquisition(string Id, string ItemId, string ItemName, ItemSummary ProducedItem,
    string SelectedItemRelation, bool HasQuestPath,
    AcquisitionTaskSummary? TaskUnlock, string ExternalBarterId, TraderSummary Trader, int MinTraderLevel,
    decimal OutputQuantity, int? BuyLimit, decimal? RestockAmount, IReadOnlyList<AcquisitionRequirement> Costs)
    : AcquisitionMethod(Id, ItemId, ItemName, ProducedItem, SelectedItemRelation, HasQuestPath);

public sealed record CraftAcquisition(string Id, string ItemId, string ItemName, ItemSummary ProducedItem,
    string SelectedItemRelation, bool HasQuestPath,
    AcquisitionTaskSummary? TaskUnlock, string ExternalCraftId, decimal OutputQuantity,
    HideoutStationSummary Station, int StationLevel, int? DurationSeconds,
    IReadOnlyList<string> GameEditions, IReadOnlyList<AcquisitionRequirement> Inputs)
    : AcquisitionMethod(Id, ItemId, ItemName, ProducedItem, SelectedItemRelation, HasQuestPath);

public sealed record QuestCompletionRewardAcquisition(string Id, string ItemId, string ItemName,
    ItemSummary ProducedItem, string SelectedItemRelation, bool HasQuestPath, AcquisitionTaskSummary SourceTask,
    string RewardState, decimal Quantity)
    : AcquisitionMethod(Id, ItemId, ItemName, ProducedItem, SelectedItemRelation, HasQuestPath);

public sealed record QuestStartItemAcquisition(string Id, string ItemId, string ItemName,
    ItemSummary ProducedItem, string SelectedItemRelation, bool HasQuestPath, AcquisitionTaskSummary SourceTask,
    string RewardState, decimal Quantity)
    : AcquisitionMethod(Id, ItemId, ItemName, ProducedItem, SelectedItemRelation, HasQuestPath);

public sealed record AcquisitionMethodsResponse(ItemSummary Item, AcquisitionSummary Summary,
    IReadOnlyList<AcquisitionMethod> AcquisitionMethods);
