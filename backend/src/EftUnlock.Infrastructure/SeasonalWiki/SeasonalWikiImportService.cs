using System.Text.Json;
using System.Security.Cryptography;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EftUnlock.Infrastructure.SeasonalWiki;

public sealed record SeasonalWikiStoredPreview(Guid PreviewId, DateTimeOffset ExpiresAt, bool ExistingImportedQuestline,
    SeasonalWikiCrawlResult Preview);
public sealed record SeasonalWikiImportResult(string ImportRunId, string Status, int QuestCount, int EdgeCount,
    DateTimeOffset CompletedAt);
public sealed record SeasonalQuestlineFeatureState(bool Enabled, bool HasImportedData, DateTimeOffset? UpdatedAt);

public sealed class SeasonalWikiImportService(UnlockDbContext db, SeasonalWikiCrawler crawler, IOptions<SeasonalWikiOptions> options,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SeasonalWikiOptions settings = options.Value;

    public async Task<SeasonalWikiStoredPreview> PreviewAsync(string startUrl, CancellationToken cancellationToken)
    {
        var crawl = await crawler.CrawlAsync(startUrl, cancellationToken);
        var now = timeProvider.GetUtcNow();
        await db.SeasonalWikiPreviews.Where(x => x.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
        var preview = new SeasonalWikiPreview
        {
            Id = Guid.NewGuid(), QuestlineKey = crawl.QuestlineKey, CreatedAt = now, ExpiresAt = now.Add(settings.PreviewLifetime), SeedUrl = crawl.StartUrl,
            ContentHash = crawl.ContentHash, PayloadJson = JsonSerializer.Serialize(crawl, Json)
        };
        db.SeasonalWikiPreviews.Add(preview);
        await db.SaveChangesAsync(cancellationToken);
        return new(preview.Id, preview.ExpiresAt,
            await db.SeasonalQuests.AnyAsync(x => x.QuestlineKey == crawl.QuestlineKey, cancellationToken), crawl);
    }

    public async Task<SeasonalWikiImportResult> ImportAsync(Guid previewId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var previewRow = await db.SeasonalWikiPreviews
            .FromSqlInterpolated($"SELECT * FROM \"SeasonalWikiPreviews\" WHERE \"Id\" = {previewId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        if (previewRow is null || previewRow.ExpiresAt <= timeProvider.GetUtcNow())
            throw new SeasonalWikiException("wiki_preview_expired", "Preview expired. Run preview again");
        var preview = JsonSerializer.Deserialize<SeasonalWikiCrawlResult>(previewRow.PayloadJson, Json) ??
            throw new SeasonalWikiException("wiki_preview_invalid", "Stored preview is invalid");
        if (!StringComparer.Ordinal.Equals(preview.QuestlineKey, previewRow.QuestlineKey))
            throw new SeasonalWikiException("wiki_preview_invalid", "Stored preview is invalid");
        var computedHash = SeasonalWikiCrawler.ComputeContentHash(preview.StartUrl, preview.QuestlineKey, preview.Quests, preview.Edges);
        if (!HashEquals(computedHash, preview.ContentHash) || !HashEquals(computedHash, previewRow.ContentHash))
            throw new SeasonalWikiException("wiki_preview_invalid", "Stored preview is invalid");
        if (preview.Quests.Count == 0)
            throw new SeasonalWikiException("wiki_preview_invalid", "Preview contains no quests");

        var now = timeProvider.GetUtcNow();
        var run = new SeasonalQuestImportRun
        {
            QuestlineKey = preview.QuestlineKey, StartedAt = now, SeedUrl = preview.StartUrl, QuestCount = preview.Quests.Count, EdgeCount = preview.Edges.Count,
            WarningCount = preview.Warnings.Count, Status = "Running", SourceType = SeasonalQuestSourceType.WikiManual,
            ContentHash = preview.ContentHash
        };
        try
        {
            db.SeasonalQuestImportRuns.Add(run);
            await db.SaveChangesAsync(cancellationToken);

            await db.SeasonalQuestEdges.Where(x => x.FromQuest.QuestlineKey == preview.QuestlineKey).ExecuteDeleteAsync(cancellationToken);
            var keys = preview.Quests.Select(x => x.CanonicalKey).ToArray();
            await db.SeasonalQuests.Where(x => x.QuestlineKey == preview.QuestlineKey && !keys.Contains(x.CanonicalKey)).ExecuteDeleteAsync(cancellationToken);
            var existing = await db.SeasonalQuests.Where(x => x.QuestlineKey == preview.QuestlineKey)
                .ToDictionaryAsync(x => x.CanonicalKey, StringComparer.Ordinal, cancellationToken);
            foreach (var item in preview.Quests)
            {
                if (!existing.TryGetValue(item.CanonicalKey, out var quest))
                {
                    quest = new SeasonalQuest { QuestlineKey = preview.QuestlineKey, CanonicalKey = item.CanonicalKey, Name = item.Name, ObjectivesJson = "[]", RequirementsJson = "[]", RewardsJson = "[]", SourceUrl = item.SourceUrl };
                    db.SeasonalQuests.Add(quest);
                    existing[item.CanonicalKey] = quest;
                }
                quest.Name = item.Name;
                quest.Trader = item.Trader;
                quest.ObjectivesJson = JsonSerializer.Serialize(item.Objectives, Json);
                quest.RequirementsJson = JsonSerializer.Serialize(item.Requirements, Json);
                quest.RewardsJson = JsonSerializer.Serialize(item.Rewards, Json);
                quest.SourceType = SeasonalQuestSourceType.WikiManual;
                quest.SourceUrl = item.SourceUrl;
                quest.SourcePageId = item.PageId;
                quest.ImportedAt = now;
                quest.ImportRunId = run.Id;
            }
            await db.SaveChangesAsync(cancellationToken);

            foreach (var edge in preview.Edges)
            {
                if (!existing.TryGetValue(edge.FromCanonicalKey, out var from) || !existing.TryGetValue(edge.ToCanonicalKey, out var to))
                    throw new SeasonalWikiException("wiki_preview_invalid", "Preview relationship target is missing");
                db.SeasonalQuestEdges.Add(new SeasonalQuestEdge
                {
                    FromQuestId = from.Id, ToQuestId = to.Id,
                    Outcome = Enum.Parse<SeasonalQuestEdgeOutcome>(edge.Outcome, ignoreCase: false), ImportRunId = run.Id
                });
            }
            run.Status = "Succeeded";
            run.CompletedAt = timeProvider.GetUtcNow();
            db.SeasonalWikiPreviews.Remove(previewRow);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(run.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), run.Status, run.QuestCount, run.EdgeCount, run.CompletedAt.Value);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            try
            {
                db.SeasonalQuestImportRuns.Add(new SeasonalQuestImportRun
                {
                    QuestlineKey = run.QuestlineKey, StartedAt = run.StartedAt, CompletedAt = timeProvider.GetUtcNow(), SeedUrl = run.SeedUrl,
                    QuestCount = run.QuestCount, EdgeCount = run.EdgeCount, WarningCount = run.WarningCount,
                    Status = "Failed", SourceType = run.SourceType, ContentHash = run.ContentHash
                });
                await db.SaveChangesAsync(CancellationToken.None);
            }
            catch
            {
                // Preserve the original failure; operational metadata is best effort if the database itself failed.
            }
            throw;
        }
    }

    private static bool HashEquals(string left, string right)
    {
        if (left.Length != 64 || right.Length != 64) return false;
        try
        {
            return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left), Convert.FromHexString(right));
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

public sealed class SeasonalQuestlineFeatureService(UnlockDbContext db, TimeProvider timeProvider)
{
    public const string FlagName = "seasonalQuestline";

    public async Task<SeasonalQuestlineFeatureState> GetAsync(CancellationToken cancellationToken)
    {
        var flag = await db.FeatureFlags.AsNoTracking().SingleOrDefaultAsync(x => x.Name == FlagName, cancellationToken);
        var hasData = await db.SeasonalQuests.AsNoTracking().AnyAsync(cancellationToken) &&
            await db.SeasonalQuestImportRuns.AsNoTracking().AnyAsync(x => x.Status == "Succeeded", cancellationToken);
        return new(flag?.IsEnabled == true, hasData, flag?.UpdatedAt);
    }

    public async Task<SeasonalQuestlineFeatureState> SetAsync(bool enabled, CancellationToken cancellationToken)
    {
        var hasData = await db.SeasonalQuests.AnyAsync(cancellationToken) &&
            await db.SeasonalQuestImportRuns.AnyAsync(x => x.Status == "Succeeded", cancellationToken);
        if (enabled && !hasData)
            throw new SeasonalWikiException("seasonal_questline_data_required", "Cannot enable Seasonal Questline: no imported seasonal quest data exists");
        var flag = await db.FeatureFlags.SingleOrDefaultAsync(x => x.Name == FlagName, cancellationToken);
        if (flag is null)
        {
            flag = new FeatureFlag { Name = FlagName };
            db.FeatureFlags.Add(flag);
        }
        flag.IsEnabled = enabled;
        flag.UpdatedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return new(flag.IsEnabled, hasData, flag.UpdatedAt);
    }
}
