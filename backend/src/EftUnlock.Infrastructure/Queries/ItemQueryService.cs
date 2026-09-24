using System.Data;
using System.Globalization;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.Queries;

public sealed class ItemQueryService(UnlockDbContext db)
{
    public const int DefaultLimit = 20;
    public const int MaximumLimit = 50;
    public const int MaximumSearchLength = 100;
    public Task<bool> IsReadyAsync(CancellationToken ct) => IsReadyAsync(GameMode.RegularPvp, ct);
    public Task<bool> IsReadyAsync(GameMode gameMode, CancellationToken ct) =>
        db.Items.AsNoTracking().AnyAsync(x => x.GameMode == gameMode.ToSourceValue(), ct);

    public async Task<ItemSearchResponse> SearchAsync(string? search, string? category, int limit, CancellationToken ct)
        => await SearchAsync(GameMode.RegularPvp, search, category, null, limit, ct);

    public async Task<ItemSearchResponse> SearchAsync(GameMode gameMode, string? search, string? category,
        string? tarkovId, int limit, CancellationToken ct)
    {
        var mode = gameMode.ToSourceValue();
        var term = search?.Trim() ?? string.Empty;
        if (term.Length > MaximumSearchLength || limit is < 1 or > MaximumLimit)
            throw new ArgumentException("Invalid search or result limit.");
        var categories = await db.Items.AsNoTracking().Where(x => x.GameMode == mode && x.Category != null)
            .Select(x => x.Category!).Distinct().OrderBy(x => x).ToArrayAsync(ct);
        var query = db.Items.AsNoTracking().Where(x => x.GameMode == mode);
        if (term.Length > 0)
        {
            // Treat LIKE metacharacters as literal user input.
            var pattern = "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(x => EF.Functions.ILike(x.Name, pattern, "\\"));
        }
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.Category == category);
        if (!string.IsNullOrWhiteSpace(tarkovId)) query = query.Where(x => x.TarkovId == tarkovId);
        var items = await query
            .OrderBy(x => EF.Functions.Collate(x.Name.ToLower(), "C"))
            .ThenBy(x => EF.Functions.Collate(x.Name, "C")).ThenBy(x => x.Id)
            .Take(limit)
            .Select(x => new ItemSearchEntry(x.Id.ToString(), x.TarkovId, x.Name, x.ShortName, x.IconUrl, x.Category,
                db.TraderOffers.Count(o => o.GameMode == mode && (o.OfferedItemId == x.Id ||
                    db.ItemPresets.Any(p => p.BaseItemId == x.Id && p.PresetItemId == o.OfferedItemId))) +
                db.Crafts.Count(c => c.GameMode == mode && c.OutputItemId == x.Id) +
                db.TaskItemRewards.Count(r => r.GameMode == mode && r.ItemId == x.Id),
                db.TraderOffers.Count(o => o.GameMode == mode && o.TaskUnlockId != null && (o.OfferedItemId == x.Id ||
                    db.ItemPresets.Any(p => p.BaseItemId == x.Id && p.PresetItemId == o.OfferedItemId))) +
                db.Crafts.Count(c => c.GameMode == mode && c.OutputItemId == x.Id && c.TaskUnlockId != null) +
                db.TaskItemRewards.Count(r => r.GameMode == mode && r.ItemId == x.Id),
                db.TraderOffers.Count(o => o.GameMode == mode && o.OfferedItemId == x.Id && o.TaskUnlockId != null)))
            .ToArrayAsync(ct);
        return new(items, categories);
    }

    public async Task<UnlockOptionsResponse?> GetUnlockOptionsAsync(long itemId, CancellationToken ct)
        => await GetUnlockOptionsAsync(GameMode.RegularPvp, itemId, ct);

    public async Task<UnlockOptionsResponse?> GetUnlockOptionsAsync(GameMode gameMode, long itemId, CancellationToken ct)
    {
        var mode = gameMode.ToSourceValue();
        // All batches see the same committed import even if sync commits mid-request.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var item = await db.Items.AsNoTracking().Where(x => x.GameMode == mode && x.Id == itemId)
            .Select(x => new ItemSummary(x.Id.ToString(), x.TarkovId, x.Name, x.ShortName, x.IconUrl)).SingleOrDefaultAsync(ct);
        if (item is null) return null;
        var offers = await db.TraderOffers.AsNoTracking().Where(x => x.GameMode == mode && x.OfferedItemId == itemId && x.TaskUnlockId != null)
            .OrderBy(x => EF.Functions.Collate(x.Trader.Name, "C")).ThenBy(x => x.TraderId)
            .ThenBy(x => x.MinTraderLevel).ThenBy(x => x.SourceType).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id, x.SourceType, x.ExternalOfferId, x.MinTraderLevel, x.BuyLimit, TaskUnlockId = x.TaskUnlockId!.Value,
                Trader = new TraderSummary(x.Trader.Id.ToString(), x.Trader.TarkovId, x.Trader.Name, x.Trader.ImageUrl),
                TaskName = x.TaskUnlock!.Name, TaskTarkovId = x.TaskUnlock.TarkovId, x.TaskUnlock.MinPlayerLevel, x.TaskUnlock.WikiUrl,
                Currency = x.CurrencyItem == null ? null : new ItemSummary(x.CurrencyItem.Id.ToString(), x.CurrencyItem.TarkovId, x.CurrencyItem.Name, x.CurrencyItem.ShortName, x.CurrencyItem.IconUrl)
            }).ToArrayAsync(ct);
        var taskIds = offers.Select(x => x.TaskUnlockId).Distinct().ToArray();
        if (taskIds.Length == 0) return new(item, []);
        var variables = await db.TaskGlobalVariableRequirements.AsNoTracking().Where(x => taskIds.Contains(x.TaskId))
            .OrderBy(x => EF.Functions.Collate(x.SourceConditionId, "C"))
            .Select(x => new { x.TaskId, Gate = new GlobalVariableGate(x.SourceConditionId, x.VariableId, x.CompareMethod, x.Value) }).ToArrayAsync(ct);
        var dialogues = await db.TaskDialogueRequirements.AsNoTracking().Where(x => taskIds.Contains(x.TaskId))
            .OrderBy(x => EF.Functions.Collate(x.SourceConditionId, "C"))
            .Select(x => new
            {
                x.TaskId, x.SourceConditionId,
                Traders = x.Traders.OrderBy(t => EF.Functions.Collate(t.Trader.Name, "C")).ThenBy(t => t.TraderId)
                    .Select(t => new TraderSummary(t.TraderId.ToString(), t.Trader.TarkovId, t.Trader.Name, t.Trader.ImageUrl)).ToArray()
            }).ToArrayAsync(ct);
        var globalsByTask = variables.ToLookup(x => x.TaskId, x => x.Gate);
        var dialoguesByTask = dialogues.ToLookup(x => x.TaskId, x => new DialogueGate(x.SourceConditionId, x.Traders));
        var result = offers.Select(x => new UnlockOption(x.Id.ToString(CultureInfo.InvariantCulture), x.SourceType.ToString(), x.ExternalOfferId,
            x.Trader, x.MinTraderLevel, x.BuyLimit, x.Currency,
            new(x.TaskUnlockId.ToString(CultureInfo.InvariantCulture), x.TaskTarkovId, x.TaskName, x.MinPlayerLevel, x.WikiUrl,
                new(globalsByTask[x.TaskUnlockId].ToArray(), dialoguesByTask[x.TaskUnlockId].ToArray())))).ToArray();
        await transaction.CommitAsync(ct);
        return new(item, result);
    }
}
