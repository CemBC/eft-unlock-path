using System.Data;
using System.Globalization;
using EftUnlock.Infrastructure.Graph;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EftUnlock.Infrastructure.Queries;

public sealed class GraphQueryService(UnlockDbContext db, ILogger<GraphQueryService> logger)
{
    public Task<GraphQueryResult> GetAsync(long itemId, long? offerId, CancellationToken ct) =>
        GetAsync(GameMode.RegularPvp, itemId, offerId, ct);

    public async Task<GraphQueryResult> GetAsync(GameMode gameMode, long itemId, long? offerId, CancellationToken ct)
    {
        var mode = gameMode.ToSourceValue();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var item = await db.Items.AsNoTracking().Where(x => x.GameMode == mode && x.Id == itemId)
            .Select(x => new ItemSummary(x.Id.ToString(), x.TarkovId, x.Name, x.ShortName, x.IconUrl)).SingleOrDefaultAsync(ct);
        if (item is null) return new(GraphQueryStatus.ItemNotFound);
        var options = await db.TraderOffers.AsNoTracking().Where(x => x.GameMode == mode && x.OfferedItemId == itemId && x.TaskUnlockId != null && (!offerId.HasValue || x.Id == offerId.Value))
            .OrderBy(x => x.Id).Take(2).Select(x => new
            {
                x.Id, x.SourceType, x.ExternalOfferId, x.MinTraderLevel, x.BuyLimit, TaskUnlockId = x.TaskUnlockId!.Value,
                Trader = new TraderSummary(x.Trader.Id.ToString(), x.Trader.TarkovId, x.Trader.Name, x.Trader.ImageUrl),
                Currency = x.CurrencyItem == null ? null : new ItemSummary(x.CurrencyItem.Id.ToString(), x.CurrencyItem.TarkovId, x.CurrencyItem.Name, x.CurrencyItem.ShortName, x.CurrencyItem.IconUrl)
            }).ToArrayAsync(ct);
        if (options.Length == 0) return new(GraphQueryStatus.OfferNotFound);
        if (options.Length > 1) return new(GraphQueryStatus.AmbiguousOffer);
        var offer = options[0];
        // The MVP task catalog is small: load the regular adjacency once, not one DB query per ancestor.
        // Metadata is loaded only for the reachable IDs after traversal; no arbitrary truncation of paths.
        var links = await db.TaskPrerequisites.AsNoTracking().Where(x => x.Task.GameMode == mode && x.RequiredTask.GameMode == mode)
            .Select(x => new PrerequisiteLink(x.TaskId, x.RequiredTaskId, x.RequiredStatuses)).ToArrayAsync(ct);
        var graph = PrerequisiteGraphBuilder.Build(offer.TaskUnlockId, links, ct);
        foreach (var cycle in graph.Cycles)
            logger.LogWarning("Skipped cycle prerequisite {RequiredTaskId} -> {TaskId} for unlock offer {OfferId}", cycle.RequiredTaskId, cycle.TaskId, offer.Id);
        var ids = graph.Depths.Keys.ToArray();
        var tasks = await db.Tasks.AsNoTracking().Where(x => x.GameMode == mode && ids.Contains(x.Id))
            .Select(x => new { x.Id, x.TarkovId, x.Name, x.MinPlayerLevel, x.WikiUrl,
                Trader = x.Trader == null ? null : new TraderSummary(x.Trader.Id.ToString(), x.Trader.TarkovId, x.Trader.Name, x.Trader.ImageUrl) }).ToDictionaryAsync(x => x.Id, ct);
        var traderRequirements = await db.TaskTraderRequirements.AsNoTracking().Where(x => ids.Contains(x.TaskId))
            .OrderBy(x => x.TaskId).ThenBy(x => x.Id)
            .Select(x => new { x.TaskId, Requirement = new GraphTraderRequirement(x.SourceRequirementId, x.RequirementType, x.CompareMethod, x.Value,
                new TraderSummary(x.TraderId.ToString(), x.Trader.TarkovId, x.Trader.Name, x.Trader.ImageUrl)) }).ToArrayAsync(ct);
        var globals = await db.TaskGlobalVariableRequirements.AsNoTracking().Where(x => ids.Contains(x.TaskId))
            .OrderBy(x => EF.Functions.Collate(x.SourceConditionId, "C"))
            .Select(x => new { x.TaskId, Gate = new GlobalVariableGate(x.SourceConditionId, x.VariableId, x.CompareMethod, x.Value) }).ToArrayAsync(ct);
        var dialogues = await db.TaskDialogueRequirements.AsNoTracking().Where(x => ids.Contains(x.TaskId))
            .OrderBy(x => EF.Functions.Collate(x.SourceConditionId, "C"))
            .Select(x => new { x.TaskId, x.SourceConditionId,
                Traders = x.Traders.OrderBy(t => EF.Functions.Collate(t.Trader.Name, "C")).ThenBy(t => t.TraderId)
                    .Select(t => new TraderSummary(t.TraderId.ToString(), t.Trader.TarkovId, t.Trader.Name, t.Trader.ImageUrl)).ToArray() }).ToArrayAsync(ct);
        var tradersByTask = traderRequirements.ToLookup(x => x.TaskId, x => x.Requirement);
        var globalsByTask = globals.ToLookup(x => x.TaskId, x => x.Gate);
        var dialoguesByTask = dialogues.ToLookup(x => x.TaskId, x => new DialogueGate(x.SourceConditionId, x.Traders));
        var nodes = graph.Depths.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Select(pair =>
        {
            var task = tasks[pair.Key];
            return new QuestGraphNode(Id(task.Id), task.TarkovId, task.Name, pair.Value, task.MinPlayerLevel, task.Trader,
                tradersByTask[task.Id].ToArray(), task.WikiUrl, task.Id == offer.TaskUnlockId,
                new(globalsByTask[task.Id].ToArray(), dialoguesByTask[task.Id].ToArray()));
        }).ToArray();
        var target = nodes.Single(x => x.IsUnlockTask);
        var hasGates = nodes.Any(x => x.AdditionalRequirements.HasAdditionalGates);
        var response = new UnlockPathResponse(item,
            new(Id(offer.Id), offer.SourceType.ToString(), offer.ExternalOfferId, offer.Trader, offer.MinTraderLevel, offer.BuyLimit, offer.Currency),
            new(target.Id, target.TarkovId, target.Name, target.MinPlayerLevel, target.WikiUrl, target.AdditionalRequirements),
            new(nodes, graph.Edges.Select(x => new QuestGraphEdge(Id(x.RequiredTaskId), Id(x.TaskId), x.RequiredStatuses)).ToArray(),
                new(hasGates, hasGates || graph.Cycles.Count > 0, graph.Cycles.Count)));
        await transaction.CommitAsync(ct);
        return new(GraphQueryStatus.Found, response);
    }

    private static string Id(long id) => id.ToString(CultureInfo.InvariantCulture);
}
