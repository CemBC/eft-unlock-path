using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.SeasonalWiki;

public sealed record PublicSeasonalTrader(string Id, string Name, string? ImageUrl);
public sealed record PublicSeasonalItem(string Id, string TarkovId, string Name, string? ShortName, string? IconUrl);
public sealed record PublicSeasonalReward(string Text, PublicSeasonalItem? Item);
public sealed record PublicSeasonalPosition(double X, double Y);
public sealed record PublicSeasonalQuest(string Id, string Name, PublicSeasonalTrader? Trader,
    IReadOnlyList<string> Objectives, IReadOnlyList<string> Requirements, IReadOnlyList<PublicSeasonalReward> Rewards,
    string SourceUrl, PublicSeasonalPosition? Position);
public sealed record PublicSeasonalQuestEdge(string FromQuestId, string ToQuestId, string Type);
public sealed record PublicSeasonalQuestline(string QuestlineId, string Name, string Source,
    IReadOnlyList<PublicSeasonalQuest> Quests, IReadOnlyList<PublicSeasonalQuestEdge> Edges);

public sealed record AdminSeasonalQuest(string Id, string Name, string? ImportedTrader, PublicSeasonalTrader? Trader,
    string? TraderOverrideId, IReadOnlyList<string> Objectives, IReadOnlyList<string> Requirements,
    IReadOnlyList<PublicSeasonalReward> Rewards, string SourceUrl, PublicSeasonalPosition? Position);
public sealed record AdminSeasonalQuestEdge(string FromQuestId, string ToQuestId, string Type, string Origin);
public sealed record AdminSeasonalQuestlineEditor(string QuestlineId, string Source,
    IReadOnlyList<AdminSeasonalQuest> Quests, IReadOnlyList<AdminSeasonalQuestEdge> SourceEdges,
    IReadOnlyList<AdminSeasonalQuestEdge> EffectiveEdges, IReadOnlyList<PublicSeasonalTrader> Traders);
public sealed record SeasonalEdgeEdit(string FromQuestId, string ToQuestId, string Type);
public sealed record SeasonalLayoutEdit(string QuestId, double X, double Y);

public sealed class SeasonalQuestlineQueryService(UnlockDbContext db, TimeProvider timeProvider)
{
    private static readonly Regex RewardQuantity = new(
        @"^\s*\d[\d.,]*\s*[x×]\s*", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly SeasonalQuestEdgeOutcome[] EditableOutcomes =
        [SeasonalQuestEdgeOutcome.Normal, SeasonalQuestEdgeOutcome.Choice, SeasonalQuestEdgeOutcome.Success, SeasonalQuestEdgeOutcome.Failure];

    public async Task<PublicSeasonalQuestline?> GetActiveAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var enabled = await db.FeatureFlags.AsNoTracking()
            .Where(x => x.Name == SeasonalQuestlineFeatureService.FlagName)
            .Select(x => x.IsEnabled).SingleOrDefaultAsync(cancellationToken);
        if (!enabled)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        var graph = await ReadEffectiveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return graph?.Public;
    }

    public async Task<AdminSeasonalQuestlineEditor?> GetEditorAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var graph = await ReadEffectiveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return graph?.Admin;
    }

    public async Task<AdminSeasonalQuestlineEditor> SaveEdgesAsync(IReadOnlyList<SeasonalEdgeEdit> edits, CancellationToken cancellationToken)
    {
        if (edits.Count > 500)
            throw Invalid("seasonal_editor_edge_limit", "The seasonal graph cannot contain more than 500 relationships");
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            var (questlineKey, quests) = await CurrentQuestsAsync(cancellationToken);
            var byCanonical = quests.ToDictionary(x => x.CanonicalKey, StringComparer.Ordinal);
            var desired = new HashSet<EdgeKey>();
            foreach (var edit in edits)
            {
                if (!byCanonical.TryGetValue(edit.FromQuestId, out var from) || !byCanonical.TryGetValue(edit.ToQuestId, out var to))
                    throw Invalid("seasonal_editor_quest_invalid", "A relationship references a quest outside the current seasonal questline");
                if (!Enum.TryParse<SeasonalQuestEdgeOutcome>(edit.Type, true, out var outcome) || !EditableOutcomes.Contains(outcome))
                    throw Invalid("seasonal_editor_edge_type_invalid", "Relationship type must be Normal, Choice, Success, or Failure");
                desired.Add(new EdgeKey(from.Id, to.Id, outcome));
            }
            var questIds = quests.Select(x => x.Id).ToArray();
            var source = (await db.SeasonalQuestEdges.AsNoTracking()
                .Where(x => questIds.Contains(x.FromQuestId) && questIds.Contains(x.ToQuestId))
                .Select(x => new { x.FromQuestId, x.ToQuestId, x.Outcome }).ToListAsync(cancellationToken))
                .Select(x => new EdgeKey(x.FromQuestId, x.ToQuestId, x.Outcome)).ToHashSet();
            await db.SeasonalQuestEdgeOverrides.Where(x => x.QuestlineKey == questlineKey).ExecuteDeleteAsync(cancellationToken);
            var now = timeProvider.GetUtcNow();
            foreach (var edge in source.Except(desired))
                db.SeasonalQuestEdgeOverrides.Add(Override(questlineKey, edge, SeasonalQuestEdgeOverrideKind.HideSource, now));
            foreach (var edge in desired.Except(source))
                db.SeasonalQuestEdgeOverrides.Add(Override(questlineKey, edge, SeasonalQuestEdgeOverrideKind.AddManual, now));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        return await RequiredEditorAsync(cancellationToken);
    }

    public async Task<AdminSeasonalQuestlineEditor> ResetEdgesAsync(CancellationToken cancellationToken)
    {
        var key = await RequiredQuestlineKeyAsync(cancellationToken);
        await db.SeasonalQuestEdgeOverrides.Where(x => x.QuestlineKey == key).ExecuteDeleteAsync(cancellationToken);
        return await RequiredEditorAsync(cancellationToken);
    }

    public async Task<AdminSeasonalQuestlineEditor> SaveLayoutAsync(IReadOnlyList<SeasonalLayoutEdit> edits, CancellationToken cancellationToken)
    {
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            var (key, quests) = await CurrentQuestsAsync(cancellationToken);
            var byCanonical = quests.ToDictionary(x => x.CanonicalKey, StringComparer.Ordinal);
            if (edits.Count > quests.Count || edits.Select(x => x.QuestId).Distinct(StringComparer.Ordinal).Count() != edits.Count)
                throw Invalid("seasonal_editor_layout_invalid", "Layout positions must reference each quest at most once");
            await db.SeasonalQuestLayoutOverrides.Where(x => x.QuestlineKey == key).ExecuteDeleteAsync(cancellationToken);
            var now = timeProvider.GetUtcNow();
            foreach (var edit in edits)
            {
                if (!byCanonical.TryGetValue(edit.QuestId, out var quest) || !double.IsFinite(edit.X) || !double.IsFinite(edit.Y) ||
                    Math.Abs(edit.X) > 100_000 || Math.Abs(edit.Y) > 100_000)
                    throw Invalid("seasonal_editor_layout_invalid", "A layout position is invalid");
                db.SeasonalQuestLayoutOverrides.Add(new SeasonalQuestLayoutOverride
                    { QuestlineKey = key, QuestId = quest.Id, X = edit.X, Y = edit.Y, UpdatedAt = now });
            }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        return await RequiredEditorAsync(cancellationToken);
    }

    public async Task<AdminSeasonalQuestlineEditor> ResetLayoutAsync(CancellationToken cancellationToken)
    {
        var key = await RequiredQuestlineKeyAsync(cancellationToken);
        await db.SeasonalQuestLayoutOverrides.Where(x => x.QuestlineKey == key).ExecuteDeleteAsync(cancellationToken);
        return await RequiredEditorAsync(cancellationToken);
    }

    public async Task<AdminSeasonalQuestlineEditor> SaveTraderAsync(string questId, string traderId, CancellationToken cancellationToken)
    {
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            var (key, quests) = await CurrentQuestsAsync(cancellationToken);
            var quest = quests.SingleOrDefault(x => x.CanonicalKey == questId) ??
                throw Invalid("seasonal_editor_quest_invalid", "The selected quest is not in the current seasonal questline");
            if (!await db.Traders.AsNoTracking().AnyAsync(x => x.GameMode == GameModes.Regular && x.TarkovId == traderId, cancellationToken))
                throw Invalid("seasonal_editor_trader_invalid", "The selected trader is unavailable");
            var now = timeProvider.GetUtcNow();
            var existing = await db.SeasonalQuestNodeOverrides.SingleOrDefaultAsync(x => x.QuestlineKey == key && x.QuestId == quest.Id, cancellationToken);
            if (existing is null)
                db.SeasonalQuestNodeOverrides.Add(new SeasonalQuestNodeOverride
                    { QuestlineKey = key, QuestId = quest.Id, TraderTarkovId = traderId, CreatedAt = now, UpdatedAt = now });
            else { existing.TraderTarkovId = traderId; existing.UpdatedAt = now; }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        return await RequiredEditorAsync(cancellationToken);
    }

    public async Task<AdminSeasonalQuestlineEditor> ResetTraderAsync(string questId, CancellationToken cancellationToken)
    {
        var (key, quests) = await CurrentQuestsAsync(cancellationToken);
        var quest = quests.SingleOrDefault(x => x.CanonicalKey == questId) ??
            throw Invalid("seasonal_editor_quest_invalid", "The selected quest is not in the current seasonal questline");
        await db.SeasonalQuestNodeOverrides.Where(x => x.QuestlineKey == key && x.QuestId == quest.Id).ExecuteDeleteAsync(cancellationToken);
        return await RequiredEditorAsync(cancellationToken);
    }

    private async Task<EffectiveGraph?> ReadEffectiveAsync(CancellationToken cancellationToken)
    {
        var key = await CurrentQuestlineKeyAsync(cancellationToken);
        if (key is null) return null;
        var quests = await db.SeasonalQuests.AsNoTracking()
            .Where(x => x.QuestlineKey == key && x.SourceType == SeasonalQuestSourceType.WikiManual)
            .OrderBy(x => x.Name).ThenBy(x => x.CanonicalKey)
            .Select(x => new StoredQuest(x.Id, x.CanonicalKey, x.Name, x.Trader, x.ObjectivesJson, x.RequirementsJson, x.RewardsJson, x.SourceUrl))
            .ToListAsync(cancellationToken);
        if (quests.Count == 0) return null;
        var ids = quests.Select(x => x.Id).ToArray();
        var canonicalById = quests.ToDictionary(x => x.Id, x => x.CanonicalKey);
        var sourceEdges = await db.SeasonalQuestEdges.AsNoTracking()
            .Where(x => ids.Contains(x.FromQuestId) && ids.Contains(x.ToQuestId))
            .OrderBy(x => x.FromQuestId).ThenBy(x => x.ToQuestId).ThenBy(x => x.Outcome)
            .Select(x => new EdgeKey(x.FromQuestId, x.ToQuestId, x.Outcome)).ToListAsync(cancellationToken);
        var overrides = await db.SeasonalQuestEdgeOverrides.AsNoTracking().Where(x => x.QuestlineKey == key)
            .Select(x => new { x.Kind, Edge = new EdgeKey(x.FromQuestId, x.ToQuestId, x.Outcome) }).ToListAsync(cancellationToken);
        var hidden = overrides.Where(x => x.Kind == SeasonalQuestEdgeOverrideKind.HideSource).Select(x => x.Edge).ToHashSet();
        var effectiveEdges = sourceEdges.Where(x => !hidden.Contains(x)).Select(x => new EffectiveEdge(x, "source"))
            .Concat(overrides.Where(x => x.Kind == SeasonalQuestEdgeOverrideKind.AddManual).Select(x => new EffectiveEdge(x.Edge, "manual")))
            .DistinctBy(x => x.Edge).OrderBy(x => canonicalById[x.Edge.FromQuestId], StringComparer.Ordinal)
            .ThenBy(x => canonicalById[x.Edge.ToQuestId], StringComparer.Ordinal).ThenBy(x => x.Edge.Outcome).ToArray();
        var layouts = await db.SeasonalQuestLayoutOverrides.AsNoTracking().Where(x => x.QuestlineKey == key)
            .ToDictionaryAsync(x => x.QuestId, x => new PublicSeasonalPosition(x.X, x.Y), cancellationToken);
        var nodeOverrides = await db.SeasonalQuestNodeOverrides.AsNoTracking().Where(x => x.QuestlineKey == key)
            .ToDictionaryAsync(x => x.QuestId, x => x.TraderTarkovId, cancellationToken);
        var traders = await db.Traders.AsNoTracking().Where(x => x.GameMode == GameModes.Regular)
            .OrderBy(x => x.Name).ThenBy(x => x.TarkovId)
            .Select(x => new PublicSeasonalTrader(x.TarkovId, x.Name, x.ImageUrl)).ToListAsync(cancellationToken);
        var tradersById = traders.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var tradersByName = traders.GroupBy(x => NormalizeName(x.Name), StringComparer.Ordinal)
            .Where(x => x.Key.Length > 0 && x.Count() == 1).ToDictionary(x => x.Key, x => x.Single(), StringComparer.Ordinal);
        var rewardTexts = quests.SelectMany(x => ReadStrings(x.RewardsJson)).Distinct(StringComparer.Ordinal).ToArray();
        var candidates = rewardTexts.Select(RewardItemCandidate).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var lower = candidates.Select(x => x.ToLowerInvariant()).Distinct().ToArray();
        var compact = candidates.Select(CompactName).Distinct().ToArray();
        List<PublicSeasonalItem> matchedItems = [];
        if (candidates.Length > 0)
            matchedItems = await db.Items.AsNoTracking().Where(x => x.GameMode == GameModes.Regular &&
                    (lower.Contains(x.Name.ToLower()) || compact.Contains(x.Name.ToLower().Replace(" ", ""))))
                .OrderBy(x => x.Name).ThenBy(x => x.TarkovId)
                .Select(x => new PublicSeasonalItem(x.Id.ToString(), x.TarkovId, x.Name, x.ShortName, x.IconUrl)).ToListAsync(cancellationToken);
        var itemsByName = matchedItems.GroupBy(x => NormalizeName(x.Name), StringComparer.Ordinal)
            .Where(x => x.Count() == 1).ToDictionary(x => x.Key, x => x.Single(), StringComparer.Ordinal);
        PublicSeasonalTrader? Trader(StoredQuest quest)
        {
            if (nodeOverrides.TryGetValue(quest.Id, out var traderId) && tradersById.TryGetValue(traderId, out var overridden)) return overridden;
            return quest.Trader is not null && tradersByName.TryGetValue(NormalizeName(quest.Trader), out var resolved) ? resolved : null;
        }
        PublicSeasonalReward Reward(string text) => new(text,
            itemsByName.TryGetValue(NormalizeName(RewardItemCandidate(text)), out var item) ? item : null);
        var publicQuests = quests.Select(x => new PublicSeasonalQuest(x.CanonicalKey, x.Name, Trader(x),
            ReadStrings(x.ObjectivesJson), ReadStrings(x.RequirementsJson), ReadStrings(x.RewardsJson).Select(Reward).ToArray(),
            x.SourceUrl, layouts.GetValueOrDefault(x.Id))).ToArray();
        var publicEdges = effectiveEdges.Select(x => new PublicSeasonalQuestEdge(canonicalById[x.Edge.FromQuestId],
            canonicalById[x.Edge.ToQuestId], Type(x.Edge.Outcome))).ToArray();
        var adminQuests = quests.Select(x => new AdminSeasonalQuest(x.CanonicalKey, x.Name, x.Trader, Trader(x),
            nodeOverrides.GetValueOrDefault(x.Id), ReadStrings(x.ObjectivesJson), ReadStrings(x.RequirementsJson),
            ReadStrings(x.RewardsJson).Select(Reward).ToArray(), x.SourceUrl, layouts.GetValueOrDefault(x.Id))).ToArray();
        return new EffectiveGraph(
            new PublicSeasonalQuestline(key, "Kord Breach", nameof(SeasonalQuestSourceType.WikiManual), publicQuests, publicEdges),
            new AdminSeasonalQuestlineEditor(key, nameof(SeasonalQuestSourceType.WikiManual), adminQuests,
                sourceEdges.Select(x => AdminEdge(x, "source", canonicalById)).ToArray(),
                effectiveEdges.Select(x => AdminEdge(x.Edge, x.Origin, canonicalById)).ToArray(), traders));
    }

    private async Task<(string Key, List<SeasonalQuest> Quests)> CurrentQuestsAsync(CancellationToken cancellationToken)
    {
        var key = await RequiredQuestlineKeyAsync(cancellationToken);
        var quests = await db.SeasonalQuests.Where(x => x.QuestlineKey == key).ToListAsync(cancellationToken);
        if (quests.Count == 0) throw Invalid("seasonal_editor_unavailable", "No imported seasonal questline is available");
        return (key, quests);
    }
    private async Task<string> RequiredQuestlineKeyAsync(CancellationToken cancellationToken) =>
        await CurrentQuestlineKeyAsync(cancellationToken) ?? throw Invalid("seasonal_editor_unavailable", "No imported seasonal questline is available");
    private async Task<AdminSeasonalQuestlineEditor> RequiredEditorAsync(CancellationToken cancellationToken) =>
        await GetEditorAsync(cancellationToken) ?? throw Invalid("seasonal_editor_unavailable", "No imported seasonal questline is available");
    private Task<string?> CurrentQuestlineKeyAsync(CancellationToken cancellationToken) => db.SeasonalQuestImportRuns.AsNoTracking()
        .Where(x => x.SourceType == SeasonalQuestSourceType.WikiManual && x.Status == "Succeeded" && x.CompletedAt != null)
        .OrderByDescending(x => x.CompletedAt).ThenByDescending(x => x.Id).Select(x => x.QuestlineKey).FirstOrDefaultAsync(cancellationToken);
    private static SeasonalQuestEdgeOverride Override(string key, EdgeKey edge, SeasonalQuestEdgeOverrideKind kind, DateTimeOffset now) => new()
        { QuestlineKey = key, Kind = kind, FromQuestId = edge.FromQuestId, ToQuestId = edge.ToQuestId, Outcome = edge.Outcome, CreatedAt = now, UpdatedAt = now };
    private static AdminSeasonalQuestEdge AdminEdge(EdgeKey edge, string origin, IReadOnlyDictionary<long, string> ids) =>
        new(ids[edge.FromQuestId], ids[edge.ToQuestId], Type(edge.Outcome), origin);
    private static string Type(SeasonalQuestEdgeOutcome outcome) => outcome.ToString().ToLowerInvariant();
    private static string RewardItemCandidate(string value) => RewardQuantity.Replace(value.Replace('\u00a0', ' '), "").Trim();
    private static string CompactName(string value) => value.ToLowerInvariant().Replace(" ", "");
    private static string NormalizeName(string value) => string.Concat(value.Where(char.IsLetterOrDigit)).ToLowerInvariant();
    private static SeasonalWikiException Invalid(string code, string message) => new(code, message);
    private static IReadOnlyList<string> ReadStrings(string json)
    {
        try { return JsonSerializer.Deserialize<string[]>(json) ?? []; }
        catch (JsonException) { return []; }
    }
    private sealed record StoredQuest(long Id, string CanonicalKey, string Name, string? Trader,
        string ObjectivesJson, string RequirementsJson, string RewardsJson, string SourceUrl);
    private sealed record EdgeKey(long FromQuestId, long ToQuestId, SeasonalQuestEdgeOutcome Outcome);
    private sealed record EffectiveEdge(EdgeKey Edge, string Origin);
    private sealed record EffectiveGraph(PublicSeasonalQuestline Public, AdminSeasonalQuestlineEditor Admin);
}
