using System.Data;
using System.Globalization;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.Queries;

public sealed class AcquisitionQueryService(UnlockDbContext db)
{
    public Task<AcquisitionMethodsResponse?> GetAsync(long itemId, CancellationToken ct) =>
        GetAsync(GameMode.RegularPvp, itemId, ct);

    public async Task<AcquisitionMethodsResponse?> GetAsync(GameMode gameMode, long itemId, CancellationToken ct)
    {
        var mode = gameMode.ToSourceValue();
        // The item, methods, and owned requirements must come from one committed sync snapshot.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var item = await db.Items.AsNoTracking().Where(x => x.GameMode == mode && x.Id == itemId)
            .Select(x => new ItemSummary(x.Id.ToString(), x.TarkovId, x.Name, x.ShortName, x.IconUrl))
            .SingleOrDefaultAsync(ct);
        if (item is null) return null;

        // Resolve preset IDs first so PostgreSQL can use OfferedItemId for the
        // offer and cost joins instead of scanning every offer for a correlated OR.
        var presetItemIds = await db.ItemPresets.AsNoTracking().Where(x => x.BaseItemId == itemId)
            .Select(x => x.PresetItemId).ToArrayAsync(ct);
        var offeredItemIds = presetItemIds.Append(itemId).Distinct().ToArray();
        var offers = await db.TraderOffers.AsNoTracking()
            .Where(x => x.GameMode == mode && offeredItemIds.Contains(x.OfferedItemId))
            .Select(x => new
            {
                x.Id, x.SourceType, x.ExternalOfferId, x.OutputQuantity, x.MinTraderLevel, x.Price,
                x.BuyLimit, x.RestockAmount,
                Trader = new TraderSummary(x.Trader.Id.ToString(), x.Trader.TarkovId, x.Trader.Name, x.Trader.ImageUrl),
                ProducedItem = new ItemSummary(x.OfferedItem.Id.ToString(), x.OfferedItem.TarkovId,
                    x.OfferedItem.Name, x.OfferedItem.ShortName, x.OfferedItem.IconUrl),
                Currency = x.CurrencyItem == null ? null : new ItemSummary(x.CurrencyItem.Id.ToString(),
                    x.CurrencyItem.TarkovId, x.CurrencyItem.Name, x.CurrencyItem.ShortName, x.CurrencyItem.IconUrl),
                QuestRoot = x.TaskUnlock == null ? null : new AcquisitionTaskSummary(
                    x.TaskUnlock.Id.ToString(), x.TaskUnlock.TarkovId, x.TaskUnlock.Name,
                    x.TaskUnlock.Trader == null ? null : new TraderSummary(x.TaskUnlock.Trader.Id.ToString(),
                        x.TaskUnlock.Trader.TarkovId, x.TaskUnlock.Trader.Name, x.TaskUnlock.Trader.ImageUrl),
                    x.TaskUnlock.MinPlayerLevel > 0 ? x.TaskUnlock.MinPlayerLevel : null, x.TaskUnlock.WikiUrl),
                Costs = x.Costs.OrderBy(c => EF.Functions.Collate(c.RequiredItem.Name, "C"))
                    .ThenBy(c => c.RequiredItemId).ThenBy(c => c.Id)
                    .Select(c => new AcquisitionRequirement(new ItemSummary(c.RequiredItem.Id.ToString(),
                        c.RequiredItem.TarkovId, c.RequiredItem.Name, c.RequiredItem.ShortName,
                        c.RequiredItem.IconUrl), c.Quantity)).ToArray()
            }).ToArrayAsync(ct);

        var crafts = await db.Crafts.AsNoTracking()
            .Where(x => x.GameMode == mode && x.OutputItemId == itemId)
            .OrderBy(x => EF.Functions.Collate(x.ExternalCraftId, "C"))
            .Select(x => new
            {
                x.Id, x.ExternalCraftId, x.OutputQuantity, x.StationLevel, x.DurationSeconds, x.GameEditions,
                Station = new HideoutStationSummary(x.HideoutStation.Id.ToString(),
                    x.HideoutStation.TarkovId, x.HideoutStation.Name),
                QuestRoot = x.TaskUnlock == null ? null : new AcquisitionTaskSummary(
                    x.TaskUnlock.Id.ToString(), x.TaskUnlock.TarkovId, x.TaskUnlock.Name,
                    x.TaskUnlock.Trader == null ? null : new TraderSummary(x.TaskUnlock.Trader.Id.ToString(),
                        x.TaskUnlock.Trader.TarkovId, x.TaskUnlock.Trader.Name, x.TaskUnlock.Trader.ImageUrl),
                    x.TaskUnlock.MinPlayerLevel > 0 ? x.TaskUnlock.MinPlayerLevel : null, x.TaskUnlock.WikiUrl),
                Inputs = x.Inputs.OrderBy(i => EF.Functions.Collate(i.RequiredItem.Name, "C"))
                    .ThenBy(i => i.RequiredItemId).ThenBy(i => i.Id)
                    .Select(i => new AcquisitionRequirement(new ItemSummary(i.RequiredItem.Id.ToString(),
                        i.RequiredItem.TarkovId, i.RequiredItem.Name, i.RequiredItem.ShortName,
                        i.RequiredItem.IconUrl), i.Quantity)).ToArray()
            }).ToArrayAsync(ct);

        var rewards = await db.TaskItemRewards.AsNoTracking()
            .Where(x => x.GameMode == mode && x.ItemId == itemId)
            .Select(x => new
            {
                x.Id, x.RewardState, x.Quantity,
                Task = new AcquisitionTaskSummary(x.Task.Id.ToString(), x.Task.TarkovId, x.Task.Name,
                    x.Task.Trader == null ? null : new TraderSummary(x.Task.Trader.Id.ToString(),
                        x.Task.Trader.TarkovId, x.Task.Trader.Name, x.Task.Trader.ImageUrl),
                    x.Task.MinPlayerLevel > 0 ? x.Task.MinPlayerLevel : null, x.Task.WikiUrl)
            }).ToArrayAsync(ct);

        var methods = new List<AcquisitionMethod>(offers.Length + crafts.Length + rewards.Length);
        methods.AddRange(offers.Where(x => x.SourceType == OfferSourceType.MoneySale)
            .OrderBy(x => x.Trader.Name, StringComparer.Ordinal).ThenBy(x => x.Trader.TarkovId, StringComparer.Ordinal)
            .ThenBy(x => x.MinTraderLevel).ThenBy(x => x.QuestRoot?.TarkovId, StringComparer.Ordinal).ThenBy(x => x.Id)
            .Select(x => new TraderSaleAcquisition(SnapshotId("sale", x.Id), item.Id, item.Name, x.ProducedItem,
                Relation(item, x.ProducedItem), x.QuestRoot is not null, x.QuestRoot, x.Trader, x.MinTraderLevel,
                x.Currency ?? throw new InvalidOperationException("Persisted money sale has no currency item."),
                GpCoinQuantity.Normalize(x.Currency!.TarkovId, x.Price), x.OutputQuantity, x.BuyLimit, x.RestockAmount)));
        methods.AddRange(offers.Where(x => x.SourceType == OfferSourceType.Barter)
            .OrderBy(x => x.ExternalOfferId, StringComparer.Ordinal)
            .Select(x => new TraderBarterAcquisition("barter:" + x.ExternalOfferId, item.Id, item.Name, x.ProducedItem,
                Relation(item, x.ProducedItem), x.QuestRoot is not null, x.QuestRoot,
                x.ExternalOfferId ?? throw new InvalidOperationException("Persisted barter has no external ID."),
                x.Trader, x.MinTraderLevel, x.OutputQuantity, x.BuyLimit, x.RestockAmount,
                x.Costs.Select(c => c with { Quantity = GpCoinQuantity.Normalize(c.Item.TarkovId, c.Quantity) }).ToArray())));
        methods.AddRange(crafts.Select(x => new CraftAcquisition("craft:" + x.ExternalCraftId,
            item.Id, item.Name, item, "Direct", x.QuestRoot is not null, x.QuestRoot, x.ExternalCraftId, x.OutputQuantity,
            x.Station, x.StationLevel, x.DurationSeconds, x.GameEditions, x.Inputs)));
        methods.AddRange(rewards.Where(x => x.RewardState == TaskItemRewardState.Finish)
            .OrderBy(x => x.Task.Name, StringComparer.Ordinal).ThenBy(x => x.Task.TarkovId, StringComparer.Ordinal)
            .ThenBy(x => x.Id)
            .Select(x => new QuestCompletionRewardAcquisition(SnapshotId("finish", x.Id), item.Id,
                item.Name, item, "Direct", true, x.Task, "Finish", x.Quantity)));
        methods.AddRange(rewards.Where(x => x.RewardState == TaskItemRewardState.Start)
            .OrderBy(x => x.Task.Name, StringComparer.Ordinal).ThenBy(x => x.Task.TarkovId, StringComparer.Ordinal)
            .ThenBy(x => x.Id)
            .Select(x => new QuestStartItemAcquisition(SnapshotId("start", x.Id), item.Id,
                item.Name, item, "Direct", true, x.Task, "Start", x.Quantity)));

        await transaction.CommitAsync(ct);
        return new(item, new(methods.Count, methods.Count(x => x.HasQuestPath)), methods);
    }

    private static string SnapshotId(string kind, long id) => kind + ":" + id.ToString(CultureInfo.InvariantCulture);
    private static string Relation(ItemSummary selected, ItemSummary produced) =>
        selected.Id == produced.Id ? "Direct" : "AssembledPreset";
}
