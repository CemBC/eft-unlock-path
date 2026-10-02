using System.Data;
using System.Text.Json;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.SeasonalWiki;

public sealed record PublicSeasonalQuest(
    string Id,
    string Name,
    string? Trader,
    IReadOnlyList<string> Objectives,
    IReadOnlyList<string> Requirements,
    IReadOnlyList<string> Rewards,
    string SourceUrl);

public sealed record PublicSeasonalQuestEdge(string FromQuestId, string ToQuestId, string Type);

public sealed record PublicSeasonalQuestline(
    string QuestlineId,
    string Name,
    string Source,
    IReadOnlyList<PublicSeasonalQuest> Quests,
    IReadOnlyList<PublicSeasonalQuestEdge> Edges);

public sealed class SeasonalQuestlineQueryService(UnlockDbContext db)
{
    public async Task<PublicSeasonalQuestline?> GetActiveAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var enabled = await db.FeatureFlags.AsNoTracking()
            .Where(x => x.Name == SeasonalQuestlineFeatureService.FlagName)
            .Select(x => x.IsEnabled)
            .SingleOrDefaultAsync(cancellationToken);
        if (!enabled)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var activeQuestlineKey = await db.SeasonalQuestImportRuns.AsNoTracking()
            .Where(x => x.SourceType == SeasonalQuestSourceType.WikiManual && x.Status == "Succeeded" && x.CompletedAt != null)
            .OrderByDescending(x => x.CompletedAt)
            .ThenByDescending(x => x.Id)
            .Select(x => x.QuestlineKey)
            .FirstOrDefaultAsync(cancellationToken);
        if (activeQuestlineKey is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var storedQuests = await db.SeasonalQuests.AsNoTracking()
            .Where(x => x.QuestlineKey == activeQuestlineKey && x.SourceType == SeasonalQuestSourceType.WikiManual)
            .OrderBy(x => x.Name)
            .ThenBy(x => x.CanonicalKey)
            .Select(x => new
            {
                x.Id,
                x.CanonicalKey,
                x.Name,
                x.Trader,
                x.ObjectivesJson,
                x.RequirementsJson,
                x.RewardsJson,
                x.SourceUrl
            })
            .ToListAsync(cancellationToken);
        if (storedQuests.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var ids = storedQuests.Select(x => x.Id).ToArray();
        var canonicalById = storedQuests.ToDictionary(x => x.Id, x => x.CanonicalKey);
        var storedEdges = await db.SeasonalQuestEdges.AsNoTracking()
            .Where(x => ids.Contains(x.FromQuestId) && ids.Contains(x.ToQuestId))
            .OrderBy(x => x.FromQuestId)
            .ThenBy(x => x.ToQuestId)
            .ThenBy(x => x.Outcome)
            .Select(x => new { x.FromQuestId, x.ToQuestId, x.Outcome })
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return new PublicSeasonalQuestline(
            activeQuestlineKey,
            "Seasonal Questline",
            nameof(SeasonalQuestSourceType.WikiManual),
            storedQuests.Select(x => new PublicSeasonalQuest(
                x.CanonicalKey,
                x.Name,
                x.Trader,
                ReadStrings(x.ObjectivesJson),
                ReadStrings(x.RequirementsJson),
                ReadStrings(x.RewardsJson),
                x.SourceUrl)).ToArray(),
            storedEdges.Select(x => new PublicSeasonalQuestEdge(
                canonicalById[x.FromQuestId],
                canonicalById[x.ToQuestId],
                x.Outcome.ToString().ToLowerInvariant())).ToArray());
    }

    private static IReadOnlyList<string> ReadStrings(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
