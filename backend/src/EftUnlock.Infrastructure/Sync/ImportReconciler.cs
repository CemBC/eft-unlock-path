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
        foreach (var x in data.Traders)
        {
            if (!traders.TryGetValue(x.TarkovId, out var row)) { row = new Trader { TarkovId = x.TarkovId, Name = x.Name, GameMode = mode }; db.Add(row); traders.Add(x.TarkovId, row); }
            row.Name = x.Name; row.ImageUrl = x.ImageUrl;
        }
        foreach (var x in data.Items)
        {
            if (!items.TryGetValue(x.TarkovId, out var row)) { row = new Item { TarkovId = x.TarkovId, Name = x.Name, GameMode = mode }; db.Add(row); items.Add(x.TarkovId, row); }
            if (row.UpdatedAt == default || row.Name != x.Name || row.ShortName != x.ShortName || row.IconUrl != x.IconUrl)
                row.UpdatedAt = DateTimeOffset.UtcNow;
            row.Name = x.Name; row.ShortName = x.ShortName; row.IconUrl = x.IconUrl;
        }
        await db.SaveChangesAsync(ct);
        foreach (var x in data.Tasks)
        {
            if (!tasks.TryGetValue(x.TarkovId, out var row)) { row = new QuestTask { TarkovId = x.TarkovId, Name = x.Name, GameMode = mode }; db.Add(row); tasks.Add(x.TarkovId, row); }
            row.Name = x.Name; row.TraderId = x.TraderId is null ? null : traders[x.TraderId].Id;
            row.MinPlayerLevel = x.MinPlayerLevel; row.Faction = x.Faction; row.WikiUrl = x.WikiUrl;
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
        Reconcile(db, await db.TraderOffers.Where(x => x.GameMode == mode).ToListAsync(ct),
            data.TraderOffers.Select(x => new TraderOffer { GameMode = mode, SourceType = x.SourceType == ImportOfferType.MoneySale ? OfferSourceType.MoneySale : OfferSourceType.Barter,
                ExternalOfferId = x.ExternalOfferId, OfferedItemId = items[x.OfferedItemId].Id, TraderId = traders[x.TraderId].Id, MinTraderLevel = x.MinTraderLevel,
                TaskUnlockId = tasks[x.TaskUnlockId].Id, CurrencyItemId = x.CurrencyItemId is null ? null : items[x.CurrencyItemId].Id, BuyLimit = x.BuyLimit }),
            x => x.SourceType == OfferSourceType.Barter ? (object)(x.GameMode, x.ExternalOfferId) : (x.GameMode, x.OfferedItemId, x.TraderId, x.MinTraderLevel, x.TaskUnlockId, x.CurrencyItemId));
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
