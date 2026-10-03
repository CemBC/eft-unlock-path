using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.Queries;

public sealed class ItemQueryService(UnlockDbContext db)
{
    public const int DefaultLimit = 20;
    public const int MaximumLimit = 50;
    public const int MaximumPage = 100;
    public const int MaximumSearchLength = 100;
    public const int MaximumSearchTokens = 12;
    public Task<bool> IsReadyAsync(CancellationToken ct) => IsReadyAsync(GameMode.RegularPvp, ct);
    public Task<bool> IsReadyAsync(GameMode gameMode, CancellationToken ct) =>
        db.Items.AsNoTracking().AnyAsync(x => x.GameMode == gameMode.ToSourceValue(), ct);

    public async Task<ItemSearchResponse> SearchAsync(string? search, string? category, int limit, CancellationToken ct)
        => await SearchAsync(GameMode.RegularPvp, search, category, null, limit, ct);

    public async Task<ItemSearchResponse> SearchAsync(GameMode gameMode, string? search, string? category,
        string? tarkovId, int limit, CancellationToken ct)
        => await SearchPageAsync(gameMode, search, category, tarkovId, 1, limit, ct);

    public async Task<ItemSearchResponse> SearchPageAsync(GameMode gameMode, string? search, string? category,
        string? tarkovId, int page, int limit, CancellationToken ct)
        => (await SearchPageResultAsync(gameMode, search, category, tarkovId, page, limit, ct)).Response;

    public async Task<ItemSearchQueryResult> SearchPageResultAsync(GameMode gameMode, string? search, string? category,
        string? tarkovId, int page, int limit, CancellationToken ct)
    {
        var mode = gameMode.ToSourceValue();
        var term = search?.Trim() ?? string.Empty;
        if (term.Length > MaximumSearchLength || CountSearchTokens(term) > MaximumSearchTokens ||
            limit is < 1 or > MaximumLimit || page is < 1 or > MaximumPage)
            throw new ArgumentException("Invalid search or page bounds.");
        var offset = (page - 1) * limit;
        var query = db.Items.AsNoTracking().Where(x => x.GameMode == mode);
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.Category == category);
        if (!string.IsNullOrWhiteSpace(tarkovId)) query = query.Where(x => x.TarkovId == tarkovId);
        string[] categories;
        SearchCandidate[] candidates = [];
        // These short independent reads do not require a shared snapshot, but keeping
        // their common scoped-context connection open avoids separate pool acquisitions.
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            if (!await db.Items.AsNoTracking().AnyAsync(x => x.GameMode == mode, ct))
                return new(false, new([], []));
            categories = await db.Items.AsNoTracking().Where(x => x.GameMode == mode && x.Category != null)
                .Select(x => x.Category!).Distinct().OrderBy(x => x).ToArrayAsync(ct);
            if (term.Length > 0)
                candidates = await query.Select(x => new SearchCandidate(x.Id, x.Name)).ToArrayAsync(ct);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
        long[]? rankedIds = null;
        if (term.Length > 0)
        {
            var normalized = NormalizeSearch(term);
            var tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToArray();
            // Ranking tiers: exact name, contained phrase, all separated name tokens,
            // then partial matches by token count. Existing C-collated name/ID order breaks ties.
            rankedIds = candidates.Select(x => new { x.Id, x.Name, Normalized = NormalizeSearch(x.Name) })
                .Select(x => new { x.Id, x.Name,
                    Matches = tokens.Count(t => x.Normalized.Contains(t, StringComparison.Ordinal)),
                    Tier = x.Normalized == normalized ? 0 : x.Normalized.Contains(normalized, StringComparison.Ordinal) ? 1 :
                        tokens.All(t => x.Normalized.Contains(t, StringComparison.Ordinal)) ? 2 : 3,
                    Prefix = x.Normalized.StartsWith(tokens.FirstOrDefault() ?? normalized, StringComparison.Ordinal) })
                .Where(x => tokens.Length == 0 ? x.Name.Contains(term, StringComparison.OrdinalIgnoreCase) : x.Matches > 0)
                .OrderBy(x => x.Tier).ThenByDescending(x => x.Matches).ThenByDescending(x => x.Prefix)
                .ThenBy(x => x.Name.ToLowerInvariant(), StringComparer.Ordinal).ThenBy(x => x.Name, StringComparer.Ordinal)
                .ThenBy(x => x.Id).Skip(offset).Take(limit).Select(x => x.Id).ToArray();
            query = query.Where(x => rankedIds.Contains(x.Id));
        }
        var useCuratedPreview = term.Length == 0 && page == 1 && limit == DefaultLimit &&
            string.IsNullOrWhiteSpace(tarkovId) && CuratedSearchPreview.IsTargetCategory(category);
        SearchPageItem[] pageItems;
        Dictionary<long, SearchMethodCount> methodCounts;
        // The page and the consolidated acquisition counts must observe the same
        // committed import if a sync replaces rows between the two commands.
        await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct))
        {
            pageItems = useCuratedPreview
                ? await CuratedPreviewAsync(mode, category!, limit, ct)
                : await query.OrderBy(x => EF.Functions.Collate(x.Name.ToLower(), "C"))
                    .ThenBy(x => EF.Functions.Collate(x.Name, "C")).ThenBy(x => x.Id)
                    .Skip(rankedIds is null ? offset : 0).Take(limit)
                    .Select(x => new SearchPageItem(x.Id, x.TarkovId, x.Name, x.ShortName, x.IconUrl, x.Category))
                    .ToArrayAsync(ct);
            var pageIds = pageItems.Select(x => x.Id).ToArray();
            if (pageIds.Length == 0)
            {
                await transaction.CommitAsync(ct);
                return new(true, new([], categories));
            }

            // A preset's offer contributes once to its base item. Direct offers also
            // contribute to the offered item; exclude a self-link from the inherited
            // half so the old OR predicate's single-row semantics are preserved.
            var directOffers = db.TraderOffers.AsNoTracking()
                .Where(o => o.GameMode == mode && pageIds.Contains(o.OfferedItemId))
                .Select(o => new { ItemId = o.OfferedItemId, HasQuestPath = o.TaskUnlockId != null,
                    IsDirectQuestGated = o.TaskUnlockId != null });
            var presetOffers = from p in db.ItemPresets.AsNoTracking()
                where pageIds.Contains(p.BaseItemId) && p.BaseItemId != p.PresetItemId
                join o in db.TraderOffers.AsNoTracking().Where(o => o.GameMode == mode)
                    on p.PresetItemId equals o.OfferedItemId
                select new { ItemId = p.BaseItemId, HasQuestPath = o.TaskUnlockId != null,
                    IsDirectQuestGated = false };
            var crafts = db.Crafts.AsNoTracking()
                .Where(c => c.GameMode == mode && pageIds.Contains(c.OutputItemId))
                .Select(c => new { ItemId = c.OutputItemId, HasQuestPath = c.TaskUnlockId != null,
                    IsDirectQuestGated = false });
            var rewards = db.TaskItemRewards.AsNoTracking()
                .Where(r => r.GameMode == mode && pageIds.Contains(r.ItemId))
                .Select(r => new { r.ItemId, HasQuestPath = true, IsDirectQuestGated = false });
            methodCounts = await directOffers.Concat(presetOffers).Concat(crafts).Concat(rewards)
                .GroupBy(x => x.ItemId)
                .Select(g => new SearchMethodCount(g.Key, g.Count(), g.Count(x => x.HasQuestPath),
                    g.Count(x => x.IsDirectQuestGated)))
                .ToDictionaryAsync(x => x.ItemId, ct);
            await transaction.CommitAsync(ct);
        }
        var items = pageItems.Select(x =>
        {
            methodCounts.TryGetValue(x.Id, out var counts);
            return new ItemSearchEntry(x.Id.ToString(CultureInfo.InvariantCulture), x.TarkovId, x.Name,
                x.ShortName, x.IconUrl, x.Category,
                counts?.Total ?? 0, counts?.QuestPath ?? 0, counts?.DirectQuestGated ?? 0);
        }).ToArray();
        if (rankedIds is not null)
        {
            var order = rankedIds.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
            items = items.OrderBy(x => order[long.Parse(x.Id, CultureInfo.InvariantCulture)]).ToArray();
        }
        return new(true, new(items, categories));
    }

    private sealed record SearchCandidate(long Id, string Name);
    private sealed record SearchPageItem(long Id, string TarkovId, string Name, string? ShortName, string? IconUrl, string? Category);
    private sealed record SearchMethodCount(long ItemId, int Total, int QuestPath, int DirectQuestGated);

    private async Task<SearchPageItem[]> CuratedPreviewAsync(string mode, string category, int limit, CancellationToken ct)
    {
        var candidates = db.Items.AsNoTracking()
            .Where(item => item.GameMode == mode && item.Category == category &&
                (db.TraderOffers.Any(offer => offer.GameMode == mode && offer.OfferedItemId == item.Id) ||
                 (from preset in db.ItemPresets
                     join offer in db.TraderOffers.Where(x => x.GameMode == mode)
                         on preset.PresetItemId equals offer.OfferedItemId
                     where preset.BaseItemId == item.Id && preset.BaseItemId != preset.PresetItemId
                     select preset).Any() ||
                 db.Crafts.Any(craft => craft.GameMode == mode && craft.OutputItemId == item.Id) ||
                 db.TaskItemRewards.Any(reward => reward.GameMode == mode && reward.ItemId == item.Id)));

        IOrderedQueryable<Item> ordered;
        if (category == "armorPlate")
        {
            ordered = candidates
                .OrderBy(x => db.ItemBrowserStats.Where(s => s.ItemId == x.Id).Select(s => s.ArmorClass).FirstOrDefault() == null)
                .ThenByDescending(x => db.ItemBrowserStats.Where(s => s.ItemId == x.Id).Select(s => s.ArmorClass).FirstOrDefault())
                .ThenBy(x => db.ItemBrowserStats.Where(s => s.ItemId == x.Id).Select(s => s.Durability).FirstOrDefault() == null)
                .ThenByDescending(x => db.ItemBrowserStats.Where(s => s.ItemId == x.Id).Select(s => s.Durability).FirstOrDefault())
                .ThenBy(x => EF.Functions.Collate(x.Name.ToLower(), "C"))
                .ThenBy(x => EF.Functions.Collate(x.Name, "C")).ThenBy(x => x.Id);
        }
        else
        {
            ordered = OrderByCuratedPriority(candidates, CuratedSearchPreview.PriorityFor(category));
            if (category == "armor")
                ordered = ordered
                    .ThenBy(x => db.ItemBrowserStats.Where(s => s.ItemId == x.Id).Select(s => s.ArmorClass).FirstOrDefault() == null)
                    .ThenByDescending(x => db.ItemBrowserStats.Where(s => s.ItemId == x.Id).Select(s => s.ArmorClass).FirstOrDefault())
                    .ThenBy(x => EF.Functions.Collate(x.Name.ToLower(), "C"))
                    .ThenBy(x => EF.Functions.Collate(x.Name, "C")).ThenBy(x => x.Id);
            else
                ordered = ordered.ThenBy(x => EF.Functions.Collate(x.Name.ToLower(), "C"))
                    .ThenBy(x => EF.Functions.Collate(x.Name, "C")).ThenBy(x => x.Id);
        }

        return await ordered.Take(Math.Min(limit, DefaultLimit))
            .Select(x => new SearchPageItem(x.Id, x.TarkovId, x.Name, x.ShortName, x.IconUrl, x.Category))
            .ToArrayAsync(ct);
    }

    private static IOrderedQueryable<Item> OrderByCuratedPriority(
        IQueryable<Item> candidates, IReadOnlyList<CuratedSearchItem> priority)
    {
        var parameter = Expression.Parameter(typeof(Item), "item");
        var tarkovId = Expression.Property(parameter, nameof(Item.TarkovId));
        Expression rank = Expression.Constant(priority.Count);
        for (var index = priority.Count - 1; index >= 0; index--)
            rank = Expression.Condition(Expression.Equal(tarkovId, Expression.Constant(priority[index].TarkovId)),
                Expression.Constant(index), rank);
        var selector = Expression.Lambda<Func<Item, int>>(rank, parameter);
        return candidates.OrderBy(selector);
    }

    private static string NormalizeSearch(string value) =>
        Regex.Replace(value.ToLowerInvariant(), @"[\p{P}\p{S}\s]+", " ").Trim();

    public static int CountSearchTokens(string? value) =>
        NormalizeSearch(value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal).Take(MaximumSearchTokens + 1).Count();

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
