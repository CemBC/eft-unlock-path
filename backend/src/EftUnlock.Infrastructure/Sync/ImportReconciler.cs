using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.Sync;

// Called only by SyncService after validation, under its transaction and writer lock.
internal static class ImportReconciler
{
    public static async Task ApplyAsync(UnlockDbContext db, ImportData data, CancellationToken ct)
    {
        var mode = data.GameMode;
        var traders = await db.Traders.Where(x => x.GameMode == mode).ToDictionaryAsync(x => x.TarkovId, ct);
        var items = await db.Items.Where(x => x.GameMode == mode).ToDictionaryAsync(x => x.TarkovId, ct);
        var tasks = await db.Tasks.Where(x => x.GameMode == mode).ToDictionaryAsync(x => x.TarkovId, ct);
        var stations = await db.HideoutStations.Where(x => x.GameMode == mode).ToDictionaryAsync(x => x.TarkovId, ct);
        foreach (var x in data.Traders)
        {
            if (!traders.TryGetValue(x.TarkovId, out var row)) { row = new Trader { TarkovId = x.TarkovId, Name = x.Name, GameMode = mode }; db.Add(row); traders.Add(x.TarkovId, row); }
            row.Name = x.Name; row.ImageUrl = x.ImageUrl;
        }
        foreach (var x in data.Items)
        {
            if (!items.TryGetValue(x.TarkovId, out var row)) { row = new Item { TarkovId = x.TarkovId, Name = x.Name, GameMode = mode }; db.Add(row); items.Add(x.TarkovId, row); }
            if (row.UpdatedAt == default || row.Name != x.Name || row.ShortName != x.ShortName || row.IconUrl != x.IconUrl || row.Category != x.Category)
                row.UpdatedAt = DateTimeOffset.UtcNow;
            row.Name = x.Name; row.ShortName = x.ShortName; row.IconUrl = x.IconUrl; row.Category = x.Category;
        }
        await db.SaveChangesAsync(ct);
        await ReplaceBrowserStatsAsync(db, data.ItemBrowserStats, items, mode, ct);
        Reconcile(db, await db.ItemPresets.Where(x => x.PresetItem.GameMode == mode).ToListAsync(ct),
            data.ItemPresets.Select(x => new ItemPreset
            {
                PresetItemId = items[x.PresetItemId].Id,
                BaseItemId = items[x.BaseItemId].Id
            }), x => x.PresetItemId);
        await db.SaveChangesAsync(ct);
        foreach (var x in data.Tasks)
        {
            if (!tasks.TryGetValue(x.TarkovId, out var row)) { row = new QuestTask { TarkovId = x.TarkovId, Name = x.Name, GameMode = mode }; db.Add(row); tasks.Add(x.TarkovId, row); }
            row.Name = x.Name; row.TraderId = x.TraderId is null ? null : traders[x.TraderId].Id;
            row.MinPlayerLevel = x.MinPlayerLevel; row.Faction = x.Faction; row.WikiUrl = x.WikiUrl;
        }
        foreach (var x in data.HideoutStations)
        {
            if (!stations.TryGetValue(x.TarkovId, out var row))
            { row = new HideoutStation { TarkovId = x.TarkovId, Name = x.Name, GameMode = mode }; db.Add(row); stations.Add(x.TarkovId, row); }
            row.Name = x.Name;
        }
        await db.SaveChangesAsync(ct);
        Reconcile(db, await db.TaskPrerequisites.Where(x => x.Task.GameMode == mode).ToListAsync(ct),
            data.TaskPrerequisites.Select(x => new TaskPrerequisite { TaskId = tasks[x.TaskId].Id, RequiredTaskId = tasks[x.RequiredTaskId].Id, RequiredStatuses = x.RequiredStatuses.ToArray() }),
            x => (x.TaskId, x.RequiredTaskId));
        Reconcile(db, await db.TaskTraderRequirements.Where(x => x.Task.GameMode == mode).ToListAsync(ct),
            data.TaskTraderRequirements.Select(x => new TaskTraderRequirement { TaskId = tasks[x.TaskId].Id, SourceRequirementId = x.SourceRequirementId, TraderId = traders[x.TraderId].Id, RequirementType = x.RequirementType, CompareMethod = x.CompareMethod, Value = x.Value }),
            x => x.SourceRequirementId is not null ? (object)(x.TaskId, x.SourceRequirementId) : (x.TaskId, x.TraderId, x.RequirementType, x.CompareMethod, x.Value));
        Reconcile(db, await db.TaskGlobalVariableRequirements.Where(x => x.Task.GameMode == mode).ToListAsync(ct),
            data.TaskGlobalVariableRequirements.Select(x => new TaskGlobalVariableRequirement { TaskId = tasks[x.TaskId].Id, SourceConditionId = x.SourceConditionId, VariableId = x.VariableId, CompareMethod = x.CompareMethod, Value = x.Value }),
            x => (x.TaskId, x.SourceConditionId));
        Reconcile(db, await db.TaskDialogueRequirements.Where(x => x.Task.GameMode == mode).ToListAsync(ct),
            data.TaskDialogueRequirements.Select(x => new TaskDialogueRequirement { TaskId = tasks[x.TaskId].Id, SourceConditionId = x.SourceConditionId }), x => (x.TaskId, x.SourceConditionId));
        await db.SaveChangesAsync(ct);
        var dialogues = await db.TaskDialogueRequirements.Where(x => x.Task.GameMode == mode).ToDictionaryAsync(x => new { x.TaskId, x.SourceConditionId }, ct);
        Reconcile(db, await db.TaskDialogueRequirementTraders.Where(x => x.DialogueRequirement.Task.GameMode == mode).ToListAsync(ct),
            data.TaskDialogueRequirementTraders.Select(x => new TaskDialogueRequirementTrader { DialogueRequirementId = dialogues[new { TaskId = tasks[x.TaskId].Id, x.SourceConditionId }].Id, TraderId = traders[x.TraderId].Id }),
            x => (x.DialogueRequirementId, x.TraderId));
        var oldBarters = await db.TraderOffers.Where(x => x.GameMode == mode && x.SourceType == OfferSourceType.Barter).ToListAsync(ct);
        // These owned sets have no stable child/sale identity. Delete them inside the caller's
        // transaction before adding replacements, avoiding a large mixed EF delete/insert graph.
        await db.TraderOfferCosts.Where(x => x.TraderOffer.GameMode == mode).ExecuteDeleteAsync(ct);
        await db.TraderOffers.Where(x => x.GameMode == mode && x.SourceType == OfferSourceType.MoneySale).ExecuteDeleteAsync(ct);
        var incomingBarters = data.TraderOffers.Where(x => x.SourceType == ImportOfferType.Barter).Select(x => Offer(x, mode, items, traders, tasks));
        Reconcile(db, oldBarters, incomingBarters,
            x => (x.GameMode, x.ExternalOfferId!));
        foreach (var x in data.TraderOffers.Where(x => x.SourceType == ImportOfferType.MoneySale)
            .OrderBy(x => x.OfferedItemId, StringComparer.Ordinal).ThenBy(x => x.TraderId, StringComparer.Ordinal)
            .ThenBy(x => x.MinTraderLevel).ThenBy(x => x.TaskUnlockId, StringComparer.Ordinal)
            .ThenBy(x => x.CurrencyItemId, StringComparer.Ordinal).ThenBy(x => x.Price).ThenBy(x => x.BuyLimit).ThenBy(x => x.RestockAmount))
            db.Add(Offer(x, mode, items, traders, tasks));
        await db.SaveChangesAsync(ct);

        var barterRows = await db.TraderOffers.Where(x => x.GameMode == mode && x.SourceType == OfferSourceType.Barter)
            .ToDictionaryAsync(x => x.ExternalOfferId!, StringComparer.Ordinal, ct);
        foreach (var offer in data.TraderOffers.Where(x => x.SourceType == ImportOfferType.Barter).OrderBy(x => x.ExternalOfferId, StringComparer.Ordinal))
            foreach (var cost in offer.Costs.OrderBy(x => x.RequiredItemId, StringComparer.Ordinal).ThenBy(x => x.Quantity))
                db.TraderOfferCosts.Add(new() { TraderOfferId = barterRows[offer.ExternalOfferId!].Id, RequiredItemId = items[cost.RequiredItemId].Id, Quantity = cost.Quantity });

        db.RemoveRange(await db.CraftInputs.Where(x => x.Craft.GameMode == mode).ToListAsync(ct));
        Reconcile(db, await db.Crafts.Where(x => x.GameMode == mode).ToListAsync(ct),
            data.Crafts.Select(x => new Craft { GameMode = mode, ExternalCraftId = x.ExternalCraftId,
                OutputItemId = items[x.OutputItemId].Id, OutputQuantity = x.OutputQuantity,
                TaskUnlockId = x.TaskUnlockId is null ? null : tasks[x.TaskUnlockId].Id,
                HideoutStationId = stations[x.HideoutStationId].Id, StationLevel = x.StationLevel,
                DurationSeconds = x.DurationSeconds, GameEditions = x.GameEditions.ToArray() }),
            x => (x.GameMode, x.ExternalCraftId));
        await db.SaveChangesAsync(ct);
        var craftRows = await db.Crafts.Where(x => x.GameMode == mode).ToDictionaryAsync(x => x.ExternalCraftId, StringComparer.Ordinal, ct);
        foreach (var craft in data.Crafts.OrderBy(x => x.ExternalCraftId, StringComparer.Ordinal))
            foreach (var input in craft.Inputs.OrderBy(x => x.RequiredItemId, StringComparer.Ordinal).ThenBy(x => x.Quantity).ThenBy(x => x.IsTool))
                db.CraftInputs.Add(new() { CraftId = craftRows[craft.ExternalCraftId].Id, RequiredItemId = items[input.RequiredItemId].Id,
                    Quantity = input.Quantity, IsTool = input.IsTool });

        db.RemoveRange(await db.TaskItemRewards.Where(x => x.GameMode == mode).ToListAsync(ct));
        foreach (var reward in data.TaskItemRewards.OrderBy(x => x.TaskId, StringComparer.Ordinal).ThenBy(x => x.RewardState)
            .ThenBy(x => x.ItemId, StringComparer.Ordinal).ThenBy(x => x.Quantity))
            db.TaskItemRewards.Add(new() { GameMode = mode, TaskId = tasks[reward.TaskId].Id,
                RewardState = reward.RewardState == ImportTaskItemRewardState.Start ? TaskItemRewardState.Start : TaskItemRewardState.Finish,
                ItemId = items[reward.ItemId].Id, Quantity = reward.Quantity });

        Reconcile(db, await db.TaskObjectives.Where(x => x.Task.GameMode == mode).ToListAsync(ct),
            data.TaskObjectives.Select(x => new TaskObjective { TaskId = tasks[x.TaskId].Id, ObjectiveId = x.ObjectiveId,
                ObjectiveType = x.ObjectiveType, RawPayload = x.RawPayload }), x => (x.TaskId, x.ObjectiveId));
        await db.SaveChangesAsync(ct);

        var stationIds = data.HideoutStations.Select(x => x.TarkovId).ToHashSet(StringComparer.Ordinal);
        db.RemoveRange(stations.Values.Where(x => !stationIds.Contains(x.TarkovId)));
        await db.SaveChangesAsync(ct);
        var taskIds = data.Tasks.Select(x => x.TarkovId).ToHashSet();
        db.RemoveRange(tasks.Values.Where(x => !taskIds.Contains(x.TarkovId)));
        await db.SaveChangesAsync(ct);
        var itemIds = data.Items.Select(x => x.TarkovId).ToHashSet();
        var traderIds = data.Traders.Select(x => x.TarkovId).ToHashSet();
        db.RemoveRange(items.Values.Where(x => !itemIds.Contains(x.TarkovId)));
        db.RemoveRange(traders.Values.Where(x => !traderIds.Contains(x.TarkovId)));
        await db.SaveChangesAsync(ct);
    }

    private static TraderOffer Offer(ImportOffer x, string mode, IReadOnlyDictionary<string, Item> items,
        IReadOnlyDictionary<string, Trader> traders, IReadOnlyDictionary<string, QuestTask> tasks) => new()
    {
        GameMode = mode,
        SourceType = x.SourceType == ImportOfferType.MoneySale ? OfferSourceType.MoneySale : OfferSourceType.Barter,
        ExternalOfferId = x.ExternalOfferId,
        OfferedItemId = items[x.OfferedItemId].Id,
        OutputQuantity = x.OutputQuantity,
        TraderId = traders[x.TraderId].Id,
        MinTraderLevel = x.MinTraderLevel,
        TaskUnlockId = x.TaskUnlockId is null ? null : tasks[x.TaskUnlockId].Id,
        CurrencyItemId = x.CurrencyItemId is null ? null : items[x.CurrencyItemId].Id,
        Price = x.Price,
        BuyLimit = x.BuyLimit,
        RestockAmount = x.RestockAmount
    };

    private static ItemBrowserStats BrowserStats(ImportItemBrowserStats x, long itemId) => new()
    {
        ItemId = itemId,
        BrowserCategory = x.BrowserCategory,
        ItemType = x.ItemType,
        Description = x.Description,
        Weight = x.Weight,
        Width = x.Width,
        Height = x.Height,
        BasePrice = x.BasePrice,
        Caliber = x.Caliber,
        Damage = x.Damage,
        PenetrationPower = x.PenetrationPower,
        ArmorDamage = x.ArmorDamage,
        InitialSpeed = x.InitialSpeed,
        FragmentationChance = x.FragmentationChance,
        AccuracyModifier = x.AccuracyModifier,
        RecoilModifier = x.RecoilModifier,
        ArmorClass = x.ArmorClass,
        Durability = x.Durability,
        Material = x.Material,
        BluntThroughput = x.BluntThroughput,
        SpeedPenalty = x.SpeedPenalty,
        TurnPenalty = x.TurnPenalty,
        ErgoPenalty = x.ErgoPenalty,
        RicochetX = x.RicochetX,
        RicochetY = x.RicochetY,
        RicochetZ = x.RicochetZ,
        BlocksHeadset = x.BlocksHeadset,
        Coverage = x.Coverage.ToArray(),
        AmbientVolume = x.AmbientVolume,
        DistanceModifier = x.DistanceModifier,
        Ergonomics = x.Ergonomics,
        RecoilVertical = x.RecoilVertical,
        RecoilHorizontal = x.RecoilHorizontal,
        FireRate = x.FireRate,
        Uses = x.Uses,
        UseTime = x.UseTime,
        Cures = x.Cures.ToArray(),
        PainkillerDuration = x.PainkillerDuration,
        EnergyImpact = x.EnergyImpact,
        HydrationImpact = x.HydrationImpact,
        Hitpoints = x.Hitpoints,
        MaxHealPerUse = x.MaxHealPerUse,
        HpCostLightBleeding = x.HpCostLightBleeding,
        HpCostHeavyBleeding = x.HpCostHeavyBleeding,
        MinLimbHealth = x.MinLimbHealth,
        MaxLimbHealth = x.MaxLimbHealth,
        StimEffects = x.StimEffects.ToArray(),
        Energy = x.Energy,
        Hydration = x.Hydration,
        Units = x.Units,
        Capacity = x.Capacity,
        GridDimensions = x.GridDimensions
    };

    private static async Task ReplaceBrowserStatsAsync(UnlockDbContext db,
        IReadOnlyList<ImportItemBrowserStats> incoming, IReadOnlyDictionary<string, Item> items, string mode,
        CancellationToken ct)
    {
        // Browser stats have no child identity and are rebuilt from one authoritative
        // item envelope. Keep the replacement atomic in the caller's transaction,
        // but bound EF's command/tracker size for the wide 5k+ row projection.
        await db.ItemBrowserStats.Where(x => x.Item.GameMode == mode).ExecuteDeleteAsync(ct);
        foreach (var batch in incoming.Chunk(100))
        {
            var rows = batch.Select(x => BrowserStats(x, items[x.ItemId].Id)).ToArray();
            db.ItemBrowserStats.AddRange(rows);
            await db.SaveChangesAsync(ct);
            foreach (var row in rows) db.Entry(row).State = EntityState.Detached;
        }
    }

    private static void Reconcile<T, TKey>(UnlockDbContext db, List<T> old, IEnumerable<T> incoming, Func<T, TKey> key) where T : class where TKey : notnull
    {
        var remaining = old.GroupBy(key).ToDictionary(x => x.Key, x => new Queue<T>(x));
        foreach (var row in incoming)
        {
            if (remaining.TryGetValue(key(row), out var matches) && matches.TryDequeue(out var existing))
            {
                var entry = db.Entry(existing);
                foreach (var property in entry.Properties.Where(x => !x.Metadata.IsPrimaryKey()))
                    property.CurrentValue = db.Entry(row).Property(property.Metadata.Name).CurrentValue;
            }
            else db.Add(row);
        }
        db.RemoveRange(remaining.Values.SelectMany(x => x));
    }
}
