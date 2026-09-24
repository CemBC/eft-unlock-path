using System.Text.Json;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EftUnlock.Infrastructure.Sync;

public sealed class SyncOptions
{
    // Safety floors, not assertions about exact upstream counts. Reduced fixtures are below these floors.
    public int MinimumItems { get; set; } = 100;
    public int MinimumTasks { get; set; } = 100;
    public int MinimumTraders { get; set; } = 5;
    public int MinimumBarters { get; set; } = 1;
    public int MinimumCrafts { get; set; } = 1;
}

public sealed record SyncOutcome(long SyncRunId, string Status);

public sealed class SyncService(UnlockDbContext db, TarkovJsonClient client, IOptions<SyncOptions> options, ILogger<SyncService> logger)
{
    public Task<SyncOutcome> RunAsync(CancellationToken cancellationToken = default) =>
        RunAsync(GameMode.RegularPvp, cancellationToken);

    public async Task<SyncOutcome> RunAsync(GameMode gameMode, CancellationToken cancellationToken = default)
    {
        var mode = gameMode.ToSourceValue();
        var run = new SyncRun { GameMode = mode, StartedAt = DateTimeOffset.UtcNow, Status = "Running" };
        // Dedicated scoped context: never share this instance with concurrent requests.
        await db.Database.OpenConnectionAsync(cancellationToken);
        var locked = false;
        try
        {
            // Session lock covers fetch through commit, including multiple application processes.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_lock(741904031)", cancellationToken);
            locked = true;
            db.Add(run);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Sync {SyncRunId} for {GameMode} started", run.Id, mode);
            var sources = new ImportSources(await client.GetTasksAsync(gameMode, cancellationToken), await client.GetTasksEnglishAsync(gameMode, cancellationToken),
                await client.GetItemsAsync(gameMode, cancellationToken), await client.GetItemsEnglishAsync(gameMode, cancellationToken),
                await client.GetTradersAsync(gameMode, cancellationToken), await client.GetTradersEnglishAsync(gameMode, cancellationToken), await client.GetBartersAsync(gameMode, cancellationToken),
                await client.GetCraftsAsync(gameMode, cancellationToken), await client.GetHideoutAsync(gameMode, cancellationToken), await client.GetHideoutEnglishAsync(gameMode, cancellationToken));
            var maps = await client.GetMapsAsync(gameMode, cancellationToken);
            var mapsEnglish = await client.GetMapsEnglishAsync(gameMode, cancellationToken);
            ValidateMaps(maps, mapsEnglish);
            var result = ImportMapper.Map(sources);
            var data = SyncCandidate.Prepare(result);
            if (options.Value.MinimumItems < 1 || options.Value.MinimumTasks < 1 || options.Value.MinimumTraders < 1 ||
                options.Value.MinimumBarters < 0 || options.Value.MinimumCrafts < 0 ||
                data.Items.Count < options.Value.MinimumItems || data.Tasks.Count < options.Value.MinimumTasks || data.Traders.Count < options.Value.MinimumTraders ||
                data.TraderOffers.Count(x => x.SourceType == ImportOfferType.Barter) < options.Value.MinimumBarters ||
                data.Crafts.Count < options.Value.MinimumCrafts || (data.Crafts.Count > 0 && data.HideoutStations.Count == 0) ||
                sources.TasksEnglish.Envelope.Data.Count == 0 || sources.ItemsEnglish.Envelope.Data.Count == 0 ||
                sources.TradersEnglish.Envelope.Data.Count == 0 || (data.Crafts.Count > 0 && sources.HideoutEnglish.Envelope.Data.Count == 0))
                throw new InvalidDataException("Incomplete dataset: replacement safety floors were not met.");
            SourceCapture[] captures = [sources.Tasks.Capture!, sources.TasksEnglish.Capture!, sources.Items.Capture!, sources.ItemsEnglish.Capture!,
                sources.Traders.Capture!, sources.TradersEnglish.Capture!, sources.Barters.Capture!, sources.Crafts.Capture!, sources.Hideout.Capture!, sources.HideoutEnglish.Capture!, maps.Capture!, mapsEnglish.Capture!];
            if (captures.Any(x => x is null)) throw new InvalidDataException("Missing source capture provenance.");
            var snapshots = captures.Select(x => new SourceSnapshot { GameMode = mode, Endpoint = x.Endpoint, Payload = x.Payload,
                Hash = SyncCandidate.CanonicalHash(x.Payload), FetchedAt = x.FetchedAt,
                Locale = new Uri(x.Endpoint).AbsolutePath.EndsWith("_en", StringComparison.Ordinal) ? "en" : null }).ToArray();
            // Version prefix ensures a future mapping-policy change can force re-import.
            run.SourceHash = SyncCandidate.CanonicalHash(JsonSerializer.Serialize(new { Version = 6, GameMode = mode, Sources = snapshots.OrderBy(x => x.Endpoint, StringComparer.Ordinal).Select(x => new { x.Endpoint, x.Hash }) }));
            foreach (var group in result.Data!.TraderOffers.Where(x => x.MoneyKey is not null).GroupBy(x => x.MoneyKey).Where(x => x.Count() > 1))
                logger.LogWarning("Retaining ambiguous money-sale group {Key} with {Count} rows for ownership-set replacement", group.Key, group.Count());
            // Persist only diagnostic codes/counts; arbitrary upstream values and exception messages may contain secrets.
            var diagnostics = string.Join(",", result.Diagnostics.GroupBy(x => x.Code).Select(x => $"{x.Key}:{x.Count()}"));
            await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
            {
                var previousHash = await db.SyncRuns.Where(x => x.GameMode == mode && (x.Status == "Succeeded" || x.Status == "Unchanged"))
                    .OrderByDescending(x => x.Id).Select(x => x.SourceHash).FirstOrDefaultAsync(cancellationToken);
                var unchanged = previousHash == run.SourceHash;
                if (!unchanged) await ImportReconciler.ApplyAsync(db, data, cancellationToken);
                db.SourceSnapshots.AddRange(snapshots);
                run.Status = unchanged ? "Unchanged" : "Succeeded";
                run.Error = diagnostics.Length == 0 ? null : diagnostics;
                run.FinishedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            logger.LogInformation("Sync {SyncRunId} for {GameMode} finished {Status}: {Items} items, {Tasks} tasks, {Sales} sales, {Barters} barters, {Crafts} crafts, {Rewards} rewards, {Objectives} objectives",
                run.Id, mode, run.Status, data.Items.Count, data.Tasks.Count,
                data.TraderOffers.Count(x => x.SourceType == ImportOfferType.MoneySale), data.TraderOffers.Count(x => x.SourceType == ImportOfferType.Barter),
                data.Crafts.Count, data.TaskItemRewards.Count, data.TaskObjectives.Count);
            return new(run.Id, run.Status);
        }
        catch (Exception exception)
        {
            db.ChangeTracker.Clear(); // A rolled-back SaveChanges may have accepted tracked values.
            run.Status = "Failed"; run.FinishedAt = DateTimeOffset.UtcNow;
            run.Error = exception is InvalidDataException ? exception.Message : exception is UpstreamRequestException upstream
                ? $"Upstream:{upstream.Failure}" : exception is OperationCanceledException ? "Cancelled" : exception.GetType().Name;
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                if (run.Id == 0) db.Add(run); else db.Update(run);
                await db.SaveChangesAsync(cleanup.Token);
            }
            catch (Exception metadataError) { logger.LogError("Unable to record sync failure: {ErrorType}", metadataError.GetType().Name); }
            logger.LogWarning("Sync {SyncRunId} failed: {Error}", run.Id, run.Error);
            if (exception is OperationCanceledException) throw;
            return new(run.Id, run.Status);
        }
        finally
        {
            if (locked)
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try { await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(741904031)", cleanup.Token); }
                finally { await db.Database.CloseConnectionAsync(); }
            }
            else await db.Database.CloseConnectionAsync();
        }
    }

    private static void ValidateMaps(SourceDocument<MapsSource> maps, SourceDocument<Dictionary<string, string?>> english)
    {
        if (!GameModes.TryParse(maps.GameMode, out var parsedMode) || parsedMode.ToSourceValue() != maps.GameMode ||
            english.GameMode != maps.GameMode ||
            maps.Envelope.Data.Maps is null || maps.Envelope.Data.Mobs is null || english.Envelope.Data is null ||
            maps.Envelope.Translations is null ||
            !maps.Envelope.Translations.Contains("$.data.maps.*.name", StringComparer.Ordinal) ||
            !maps.Envelope.Translations.Contains("$.data.mobs.*.name", StringComparer.Ordinal) ||
            maps.Envelope.Data.Maps.Concat(maps.Envelope.Data.Mobs).Any(x =>
                x.Value is null || x.Key != x.Value.Id || string.IsNullOrWhiteSpace(x.Value.Name)))
            throw new InvalidDataException("Invalid objective reference dictionaries.");
    }
}
