using System.Data;
using System.Globalization;
using System.Text.Json;
using EftUnlock.Infrastructure.Graph;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EftUnlock.Infrastructure.Queries;

public sealed class AcquisitionGraphQueryService(UnlockDbContext db, ILogger<AcquisitionGraphQueryService> logger,
    ObjectiveReferenceCache referenceCache, ObjectiveMetadataCache metadataCache)
{
    public Task<AcquisitionGraphQueryResult> GetAsync(long itemId, string methodId, CancellationToken ct) =>
        GetAsync(GameMode.RegularPvp, itemId, methodId, ct);

    public async Task<AcquisitionGraphQueryResult> GetAsync(GameMode gameMode, long itemId, string methodId, CancellationToken ct)
    {
        var mode = gameMode.ToSourceValue();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var item = await db.Items.AsNoTracking().Where(x => x.GameMode == mode && x.Id == itemId)
            .Select(x => new ItemSummary(x.Id.ToString(), x.TarkovId, x.Name, x.ShortName, x.IconUrl))
            .SingleOrDefaultAsync(ct);
        if (item is null) return new(AcquisitionGraphQueryStatus.ItemNotFound);

        var resolved = await ResolveMethodAsync(mode, itemId, item, methodId, ct);
        if (resolved is null) return new(AcquisitionGraphQueryStatus.MethodNotFound);

        var nodes = new List<AcquisitionGraphNode>();
        var edges = new List<AcquisitionGraphEdge>();
        var hasGates = false;
        var cycles = 0;
        if (resolved.QuestRootId is long questRootId)
        {
            var quest = await BuildQuestGraphAsync(mode, questRootId, methodId, ct);
            nodes.AddRange(quest.Nodes);
            edges.AddRange(quest.Edges);
            hasGates = quest.Metadata.HasAdditionalGates;
            cycles = quest.Metadata.SkippedCycleEdgeCount;
        }

        var itemNodeId = NodeId("item", item.Id);
        switch (resolved.Method)
        {
            case TraderSaleAcquisition sale:
                AttachAcquisition(new TraderSaleGraphNode(NodeId("acquisition", sale.Id),
                    sale.HasQuestPath ? 1 : 0, sale), sale.TaskUnlock?.Id);
                break;
            case TraderBarterAcquisition barter:
                AttachAcquisition(new TraderBarterGraphNode(NodeId("acquisition", barter.Id),
                    barter.HasQuestPath ? 1 : 0, barter), barter.TaskUnlock?.Id);
                break;
            case CraftAcquisition craft:
                AttachAcquisition(new CraftGraphNode(NodeId("acquisition", craft.Id),
                    craft.HasQuestPath ? 1 : 0, craft), craft.TaskUnlock?.Id);
                break;
            case QuestCompletionRewardAcquisition finish:
                edges.Add(new(EdgeId("quest-rewards-item", finish.SourceTask.Id, item.Id),
                    NodeId("quest", finish.SourceTask.Id), itemNodeId, "QuestRewardsItem", []));
                break;
            case QuestStartItemAcquisition start:
                edges.Add(new(EdgeId("quest-provides-start-item", start.SourceTask.Id, item.Id),
                    NodeId("quest", start.SourceTask.Id), itemNodeId, "QuestProvidesStartItem", []));
                break;
        }

        var itemDepth = resolved.Method switch
        {
            TraderSaleAcquisition or TraderBarterAcquisition or CraftAcquisition => resolved.Method.HasQuestPath ? 2 : 1,
            _ => 1
        };
        nodes.Add(new AcquisitionItemGraphNode(itemNodeId, itemDepth, item));

        await transaction.CommitAsync(ct);
        return new(AcquisitionGraphQueryStatus.Found, new(item, resolved.Method, nodes, edges,
            new(resolved.Method.HasQuestPath, hasGates, hasGates || cycles > 0, cycles)));

        void AttachAcquisition(AcquisitionGraphNode acquisitionNode, string? taskId)
        {
            nodes.Add(acquisitionNode);
            if (taskId is not null)
                edges.Add(new(EdgeId("quest-unlocks-acquisition", taskId, resolved.Method.Id),
                    NodeId("quest", taskId), acquisitionNode.Id, "QuestUnlocksAcquisition", []));
            edges.Add(new(EdgeId("acquisition-produces-item", resolved.Method.Id, item.Id),
                acquisitionNode.Id, itemNodeId, "AcquisitionProducesItem", []));
        }
    }

    private async Task<ResolvedMethod?> ResolveMethodAsync(string mode, long itemId, ItemSummary item, string methodId, CancellationToken ct)
    {
        if (TryRowId(methodId, "sale", out var saleId))
        {
            var row = await db.TraderOffers.AsNoTracking().Where(x => x.GameMode == mode && x.Id == saleId &&
                    (x.OfferedItemId == itemId || db.ItemPresets.Any(p => p.BaseItemId == itemId && p.PresetItemId == x.OfferedItemId)) &&
                    x.SourceType == OfferSourceType.MoneySale)
                .Select(x => new
                {
                    x.Id, x.OutputQuantity, x.MinTraderLevel, x.Price, x.BuyLimit, x.RestockAmount, x.TaskUnlockId,
                    Trader = new TraderSummary(x.Trader.Id.ToString(), x.Trader.TarkovId, x.Trader.Name, x.Trader.ImageUrl),
                    ProducedItem = new ItemSummary(x.OfferedItem.Id.ToString(), x.OfferedItem.TarkovId,
                        x.OfferedItem.Name, x.OfferedItem.ShortName, x.OfferedItem.IconUrl),
                    Currency = new ItemSummary(x.CurrencyItem!.Id.ToString(), x.CurrencyItem.TarkovId,
                        x.CurrencyItem.Name, x.CurrencyItem.ShortName, x.CurrencyItem.IconUrl),
                    Task = x.TaskUnlock == null ? null : new AcquisitionTaskSummary(x.TaskUnlock.Id.ToString(),
                        x.TaskUnlock.TarkovId, x.TaskUnlock.Name,
                        x.TaskUnlock.Trader == null ? null : new TraderSummary(x.TaskUnlock.Trader.Id.ToString(),
                            x.TaskUnlock.Trader.TarkovId, x.TaskUnlock.Trader.Name, x.TaskUnlock.Trader.ImageUrl),
                        x.TaskUnlock.MinPlayerLevel > 0 ? x.TaskUnlock.MinPlayerLevel : null, x.TaskUnlock.WikiUrl)
                }).SingleOrDefaultAsync(ct);
            return row is null ? null : new(new TraderSaleAcquisition(methodId, item.Id, item.Name, row.ProducedItem,
                Relation(item, row.ProducedItem), row.Task is not null, row.Task, row.Trader, row.MinTraderLevel, row.Currency,
                GpCoinQuantity.Normalize(row.Currency.TarkovId, row.Price),
                row.OutputQuantity, row.BuyLimit, row.RestockAmount), row.TaskUnlockId);
        }
        if (methodId.StartsWith("barter:", StringComparison.Ordinal) && methodId.Length > 7)
        {
            var externalId = methodId[7..];
            var row = await db.TraderOffers.AsNoTracking().Where(x => x.GameMode == mode &&
                    (x.OfferedItemId == itemId || db.ItemPresets.Any(p => p.BaseItemId == itemId && p.PresetItemId == x.OfferedItemId)) &&
                    x.SourceType == OfferSourceType.Barter &&
                    x.ExternalOfferId == externalId)
                .Select(x => new
                {
                    x.ExternalOfferId, x.OutputQuantity, x.MinTraderLevel, x.BuyLimit, x.RestockAmount, x.TaskUnlockId,
                    Trader = new TraderSummary(x.Trader.Id.ToString(), x.Trader.TarkovId, x.Trader.Name, x.Trader.ImageUrl),
                    ProducedItem = new ItemSummary(x.OfferedItem.Id.ToString(), x.OfferedItem.TarkovId,
                        x.OfferedItem.Name, x.OfferedItem.ShortName, x.OfferedItem.IconUrl),
                    Task = x.TaskUnlock == null ? null : new AcquisitionTaskSummary(x.TaskUnlock.Id.ToString(),
                        x.TaskUnlock.TarkovId, x.TaskUnlock.Name,
                        x.TaskUnlock.Trader == null ? null : new TraderSummary(x.TaskUnlock.Trader.Id.ToString(),
                            x.TaskUnlock.Trader.TarkovId, x.TaskUnlock.Trader.Name, x.TaskUnlock.Trader.ImageUrl),
                        x.TaskUnlock.MinPlayerLevel > 0 ? x.TaskUnlock.MinPlayerLevel : null, x.TaskUnlock.WikiUrl),
                    Costs = x.Costs.OrderBy(c => EF.Functions.Collate(c.RequiredItem.Name, "C"))
                        .ThenBy(c => c.RequiredItemId).ThenBy(c => c.Id)
                        .Select(c => new AcquisitionRequirement(new ItemSummary(c.RequiredItem.Id.ToString(),
                            c.RequiredItem.TarkovId, c.RequiredItem.Name, c.RequiredItem.ShortName,
                            c.RequiredItem.IconUrl), c.Quantity)).ToArray()
                }).SingleOrDefaultAsync(ct);
            return row is null ? null : new(new TraderBarterAcquisition(methodId, item.Id, item.Name, row.ProducedItem,
                Relation(item, row.ProducedItem), row.Task is not null, row.Task, row.ExternalOfferId!, row.Trader, row.MinTraderLevel,
                row.OutputQuantity, row.BuyLimit, row.RestockAmount,
                row.Costs.Select(c => c with { Quantity = GpCoinQuantity.Normalize(c.Item.TarkovId, c.Quantity) }).ToArray()), row.TaskUnlockId);
        }
        if (methodId.StartsWith("craft:", StringComparison.Ordinal) && methodId.Length > 6)
        {
            var externalId = methodId[6..];
            var row = await db.Crafts.AsNoTracking().Where(x => x.GameMode == mode &&
                    x.OutputItemId == itemId && x.ExternalCraftId == externalId)
                .Select(x => new
                {
                    x.ExternalCraftId, x.OutputQuantity, x.StationLevel, x.DurationSeconds, x.GameEditions, x.TaskUnlockId,
                    Station = new HideoutStationSummary(x.HideoutStation.Id.ToString(),
                        x.HideoutStation.TarkovId, x.HideoutStation.Name),
                    Task = x.TaskUnlock == null ? null : new AcquisitionTaskSummary(x.TaskUnlock.Id.ToString(),
                        x.TaskUnlock.TarkovId, x.TaskUnlock.Name,
                        x.TaskUnlock.Trader == null ? null : new TraderSummary(x.TaskUnlock.Trader.Id.ToString(),
                            x.TaskUnlock.Trader.TarkovId, x.TaskUnlock.Trader.Name, x.TaskUnlock.Trader.ImageUrl),
                        x.TaskUnlock.MinPlayerLevel > 0 ? x.TaskUnlock.MinPlayerLevel : null, x.TaskUnlock.WikiUrl),
                    Inputs = x.Inputs.OrderBy(i => EF.Functions.Collate(i.RequiredItem.Name, "C"))
                        .ThenBy(i => i.RequiredItemId).ThenBy(i => i.Id)
                        .Select(i => new AcquisitionRequirement(new ItemSummary(i.RequiredItem.Id.ToString(),
                            i.RequiredItem.TarkovId, i.RequiredItem.Name, i.RequiredItem.ShortName,
                            i.RequiredItem.IconUrl), i.Quantity)).ToArray()
                }).SingleOrDefaultAsync(ct);
            return row is null ? null : new(new CraftAcquisition(methodId, item.Id, item.Name, item, "Direct",
                row.Task is not null, row.Task, row.ExternalCraftId, row.OutputQuantity, row.Station,
                row.StationLevel, row.DurationSeconds, row.GameEditions, row.Inputs), row.TaskUnlockId);
        }

        var finishId = 0L;
        var startId = 0L;
        var finish = TryRowId(methodId, "finish", out finishId);
        var start = !finish && TryRowId(methodId, "start", out startId);
        if (!finish && !start) return null;
        var rewardId = finish ? finishId : startId;
        var state = finish ? TaskItemRewardState.Finish : TaskItemRewardState.Start;
        var reward = await db.TaskItemRewards.AsNoTracking().Where(x => x.GameMode == mode && x.Id == rewardId &&
                x.ItemId == itemId && x.RewardState == state)
            .Select(x => new
            {
                x.TaskId, x.Quantity,
                Task = new AcquisitionTaskSummary(x.Task.Id.ToString(), x.Task.TarkovId, x.Task.Name,
                    x.Task.Trader == null ? null : new TraderSummary(x.Task.Trader.Id.ToString(),
                        x.Task.Trader.TarkovId, x.Task.Trader.Name, x.Task.Trader.ImageUrl), x.Task.MinPlayerLevel > 0 ? x.Task.MinPlayerLevel : null, x.Task.WikiUrl)
            }).SingleOrDefaultAsync(ct);
        if (reward is null) return null;
        AcquisitionMethod method = finish
            ? new QuestCompletionRewardAcquisition(methodId, item.Id, item.Name, item, "Direct", true, reward.Task, "Finish", reward.Quantity)
            : new QuestStartItemAcquisition(methodId, item.Id, item.Name, item, "Direct", true, reward.Task, "Start", reward.Quantity);
        return new(method, reward.TaskId);
    }

    private static string Relation(ItemSummary selected, ItemSummary produced) =>
        selected.Id == produced.Id ? "Direct" : "AssembledPreset";

    private async Task<QuestPart> BuildQuestGraphAsync(string mode, long rootId, string methodId, CancellationToken ct)
    {
        var links = await db.TaskPrerequisites.AsNoTracking()
            .Where(x => x.Task.GameMode == mode && x.RequiredTask.GameMode == mode)
            .Select(x => new PrerequisiteLink(x.TaskId, x.RequiredTaskId, x.RequiredStatuses)).ToArrayAsync(ct);
        var graph = PrerequisiteGraphBuilder.Build(rootId, links, ct);
        foreach (var cycle in graph.Cycles)
            logger.LogWarning("Skipped cycle prerequisite {RequiredTaskId} -> {TaskId} for acquisition method {MethodId}",
                cycle.RequiredTaskId, cycle.TaskId, methodId);
        var ids = graph.Depths.Keys.ToArray();
        var tasks = await db.Tasks.AsNoTracking().Where(x => x.GameMode == mode && ids.Contains(x.Id))
            .Select(x => new
            {
                x.Id, x.TarkovId, x.Name, x.MinPlayerLevel, x.WikiUrl,
                Trader = x.Trader == null ? null : new TraderSummary(x.Trader.Id.ToString(), x.Trader.TarkovId, x.Trader.Name, x.Trader.ImageUrl)
            }).ToDictionaryAsync(x => x.Id, ct);
        var requirements = await db.TaskTraderRequirements.AsNoTracking().Where(x => ids.Contains(x.TaskId))
            .OrderBy(x => x.TaskId).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.TaskId, Requirement = new GraphTraderRequirement(x.SourceRequirementId, x.RequirementType,
                    x.CompareMethod, x.Value, new TraderSummary(x.TraderId.ToString(), x.Trader.TarkovId, x.Trader.Name, x.Trader.ImageUrl))
            }).ToArrayAsync(ct);
        var globals = await db.TaskGlobalVariableRequirements.AsNoTracking().Where(x => ids.Contains(x.TaskId))
            .OrderBy(x => EF.Functions.Collate(x.SourceConditionId, "C"))
            .Select(x => new { x.TaskId, Gate = new GlobalVariableGate(x.SourceConditionId, x.VariableId, x.CompareMethod, x.Value) })
            .ToArrayAsync(ct);
        var dialogues = await db.TaskDialogueRequirements.AsNoTracking().Where(x => ids.Contains(x.TaskId))
            .OrderBy(x => EF.Functions.Collate(x.SourceConditionId, "C"))
            .Select(x => new
            {
                x.TaskId, x.SourceConditionId,
                Traders = x.Traders.OrderBy(t => EF.Functions.Collate(t.Trader.Name, "C")).ThenBy(t => t.TraderId)
                    .Select(t => new TraderSummary(t.TraderId.ToString(), t.Trader.TarkovId, t.Trader.Name, t.Trader.ImageUrl)).ToArray()
            }).ToArrayAsync(ct);
        var objectiveRows = await db.TaskObjectives.AsNoTracking().Where(x => ids.Contains(x.TaskId))
            .OrderBy(x => x.TaskId).ThenBy(x => EF.Functions.Collate(x.ObjectiveId, "C"))
            .Select(x => new { x.TaskId, x.ObjectiveId, Type = x.ObjectiveType, x.RawPayload }).ToArrayAsync(ct);
        var rewardRows = await db.TaskItemRewards.AsNoTracking().Where(x => ids.Contains(x.TaskId))
            .OrderBy(x => x.TaskId).ThenBy(x => x.RewardState)
            .ThenBy(x => EF.Functions.Collate(x.Item.Name, "C")).ThenBy(x => x.ItemId).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.TaskId, x.RewardState,
                Grant = new QuestItemGrantSummary(
                    new ItemSummary(x.Item.Id.ToString(), x.Item.TarkovId, x.Item.Name, x.Item.ShortName, x.Item.IconUrl),
                    x.Quantity)
            }).ToArrayAsync(ct);
        var parsedObjectives = objectiveRows.Select(x => new
        {
            x.TaskId, x.ObjectiveId, x.Type, RawPayload = ParseJson(x.RawPayload)
        }).ToArray();
        var objectiveItemIds = parsedObjectives.SelectMany(x => QuestPresentation.ItemIds(x.RawPayload))
            .Distinct(StringComparer.Ordinal).ToArray();
        var objectiveItems = await db.Items.AsNoTracking()
            .Where(x => x.GameMode == mode && objectiveItemIds.Contains(x.TarkovId))
            .OrderBy(x => EF.Functions.Collate(x.Name, "C")).ThenBy(x => x.Id)
            .Select(x => new ItemSummary(x.Id.ToString(), x.TarkovId, x.Name, x.ShortName, x.IconUrl))
            .ToDictionaryAsync(x => x.TarkovId, StringComparer.Ordinal, ct);
        var objectiveIds = parsedObjectives.Select(x => x.ObjectiveId).Distinct(StringComparer.Ordinal).ToArray();
        var versions = parsedObjectives.Length == 0 ? null : await ObjectiveSnapshotVersions.LoadAsync(db, mode, ct);
        var referenceNames = versions is null ? new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal) :
            await referenceCache.LoadAsync(db, mode,
                parsedObjectives.SelectMany(x => QuestPresentation.ReferenceIds(x.RawPayload)).Distinct(StringComparer.Ordinal).ToArray(),
                versions, ct);
        var objectiveMetadata = versions is null ? new Dictionary<(string, string), ObjectiveReferenceCatalog.ObjectiveMetadata>() :
            await metadataCache.LoadAsync(db, mode,
                parsedObjectives.Select(x => tasks[x.TaskId].TarkovId).Distinct(StringComparer.Ordinal).ToArray(),
                objectiveIds, versions, ct);
        referenceNames.TryGetValue("maps", out var mapNames);
        referenceNames.TryGetValue("mobs", out var targetNames);
        var requirementsByTask = requirements.ToLookup(x => x.TaskId, x => x.Requirement);
        var globalsByTask = globals.ToLookup(x => x.TaskId, x => x.Gate);
        var dialoguesByTask = dialogues.ToLookup(x => x.TaskId, x => new DialogueGate(x.SourceConditionId, x.Traders));
        var objectivesByTask = parsedObjectives
            .OrderBy(x => x.TaskId)
            .ThenBy(x => objectiveMetadata.TryGetValue((tasks[x.TaskId].TarkovId, x.ObjectiveId), out var metadata) ? metadata.SourceOrder : int.MaxValue)
            .ThenBy(x => x.ObjectiveId, StringComparer.Ordinal)
            .ToLookup(x => x.TaskId, x =>
            {
                objectiveMetadata.TryGetValue((tasks[x.TaskId].TarkovId, x.ObjectiveId), out var metadata);
                return new TaskObjectiveSummary(x.ObjectiveId, x.Type, x.RawPayload, QuestPresentation.ItemIds(x.RawPayload)
                    .Where(objectiveItems.ContainsKey).Select(id => objectiveItems[id]).ToArray())
                { Presentation = QuestPresentation.Objective(x.Type, x.RawPayload, objectiveItems, mapNames, targetNames) with { Instruction = metadata?.Instruction } };
            });
        var completionRewardsByTask = rewardRows.Where(x => x.RewardState == TaskItemRewardState.Finish)
            .ToLookup(x => x.TaskId, x => x.Grant);
        var startItemsByTask = rewardRows.Where(x => x.RewardState == TaskItemRewardState.Start)
            .ToLookup(x => x.TaskId, x => x.Grant);
        var nodes = graph.Depths.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Select(pair =>
        {
            var task = tasks[pair.Key];
            var quest = new QuestGraphNode(task.Id.ToString(CultureInfo.InvariantCulture), task.TarkovId, task.Name,
                pair.Value, QuestPresentation.MeaningfulLevel(task.MinPlayerLevel), task.Trader, requirementsByTask[task.Id].ToArray(), task.WikiUrl,
                task.Id == rootId, new(globalsByTask[task.Id].ToArray(), dialoguesByTask[task.Id].ToArray()));
            return new AcquisitionQuestGraphNode(NodeId("quest", quest.Id), pair.Value, quest,
                objectivesByTask[task.Id].ToArray(), completionRewardsByTask[task.Id].ToArray(),
                startItemsByTask[task.Id].ToArray())
            {
                Requirements = QuestPresentation.Requirements(quest, graph.Edges.Where(x => x.TaskId == task.Id)
                    .Select(x => new PresentedPrerequisite(x.RequiredTaskId.ToString(CultureInfo.InvariantCulture),
                        tasks[x.RequiredTaskId].TarkovId, tasks[x.RequiredTaskId].Name, x.RequiredStatuses)).ToArray())
            };
        }).ToArray();
        var edges = graph.Edges.Select(x => new AcquisitionGraphEdge(
            EdgeId("quest-prerequisite", x.RequiredTaskId.ToString(CultureInfo.InvariantCulture), x.TaskId.ToString(CultureInfo.InvariantCulture)),
            NodeId("quest", x.RequiredTaskId.ToString(CultureInfo.InvariantCulture)),
            NodeId("quest", x.TaskId.ToString(CultureInfo.InvariantCulture)), "QuestPrerequisite", x.RequiredStatuses)).ToArray();
        var hasGates = nodes.Any(x => x.Quest.AdditionalRequirements.HasAdditionalGates);
        return new(nodes, edges, new(true, hasGates, hasGates || graph.Cycles.Count > 0, graph.Cycles.Count));
    }

    private static bool TryRowId(string value, string prefix, out long id)
    {
        id = 0;
        return value.StartsWith(prefix + ":", StringComparison.Ordinal) &&
            long.TryParse(value[(prefix.Length + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
    }
    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
    private static string NodeId(string kind, string id) => kind + ":" + id;
    private static string EdgeId(string kind, string from, string to) => kind + ":" + from + ":" + to;
    private sealed record ResolvedMethod(AcquisitionMethod Method, long? QuestRootId);
    private sealed record QuestPart(IReadOnlyList<AcquisitionQuestGraphNode> Nodes,
        IReadOnlyList<AcquisitionGraphEdge> Edges, AcquisitionGraphMetadata Metadata);
}
