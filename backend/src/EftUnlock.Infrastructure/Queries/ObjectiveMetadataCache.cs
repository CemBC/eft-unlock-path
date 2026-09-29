using System.Collections.Concurrent;
using System.Diagnostics;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace EftUnlock.Infrastructure.Queries;

// Objective source order and English instruction text are immutable for a committed
// pair of task snapshots. Each graph checks those IDs in its repeatable-read transaction.
public sealed class ObjectiveMetadataCache(ILogger<ObjectiveMetadataCache> logger)
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _loadGate = new(1, 1);

    internal async Task<Dictionary<(string TaskSourceId, string ObjectiveId), ObjectiveReferenceCatalog.ObjectiveMetadata>> LoadAsync(
        UnlockDbContext db, string gameMode, string[] taskSourceIds, string[] objectiveIds,
        ObjectiveSnapshotVersions version, CancellationToken ct)
    {
        if (taskSourceIds.Length == 0 || objectiveIds.Length == 0 || version.TaskSourceId is null) return [];
        var watch = Stopwatch.StartNew();
        var hit = _entries.TryGetValue(gameMode, out var entry) && Matches(entry, version);
        if (!hit)
        {
            await _loadGate.WaitAsync(ct);
            try
            {
                if (!_entries.TryGetValue(gameMode, out entry) || !Matches(entry, version))
                {
                    var loadWatch = Stopwatch.StartNew();
                    var all = await ObjectiveReferenceCatalog.LoadAllObjectiveMetadataAsync(db,
                        version.TaskSourceId.Value, version.TaskLocaleId, ct);
                    entry = new Entry(version.TaskSourceId.Value, version.TaskLocaleId, all);
                    _entries[gameMode] = entry;
                    logger.LogInformation("Objective metadata snapshot refreshed for {GameMode}: {ObjectiveCount} objectives in {ElapsedMs} ms",
                        gameMode, all.Count, loadWatch.Elapsed.TotalMilliseconds);
                }
            }
            finally { _loadGate.Release(); }
        }

        var selected = new Dictionary<(string, string), ObjectiveReferenceCatalog.ObjectiveMetadata>();
        foreach (var taskId in taskSourceIds)
        foreach (var objectiveId in objectiveIds)
            if (entry!.Metadata.TryGetValue((taskId, objectiveId), out var metadata))
                selected[(taskId, objectiveId)] = metadata;
        logger.LogDebug("Objective metadata lookup for {GameMode}: {CacheResult}, {SelectedCount} selected in {ElapsedMs} ms",
            gameMode, hit ? "hit" : "miss", selected.Count, watch.Elapsed.TotalMilliseconds);
        return selected;
    }

    private static bool Matches(Entry entry, ObjectiveSnapshotVersions version) =>
        entry.SourceId == version.TaskSourceId && entry.LocaleId == version.TaskLocaleId;

    private sealed record Entry(long SourceId, long? LocaleId,
        Dictionary<(string TaskSourceId, string ObjectiveId), ObjectiveReferenceCatalog.ObjectiveMetadata> Metadata);
}
