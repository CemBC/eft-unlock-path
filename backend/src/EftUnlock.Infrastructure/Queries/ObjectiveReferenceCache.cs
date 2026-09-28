using System.Collections.Concurrent;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.Queries;

// Reference snapshots change only after sync. Each request checks the committed snapshot IDs,
// so an instance immediately moves to new names after a successful sync in any instance.
public sealed class ObjectiveReferenceCache
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _loadGate = new(1, 1);

    public async Task<Dictionary<string, Dictionary<string, string>>> LoadAsync(
        UnlockDbContext db, string gameMode, string[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return new(StringComparer.Ordinal);

        var mapsEndpoint = $"%/{gameMode}/maps";
        var localeEndpoint = $"%/{gameMode}/maps_en";
        var version = await db.Database.SqlQuery<SnapshotVersion>($"""
            SELECT max("Id") FILTER (WHERE "Endpoint" LIKE {mapsEndpoint}) AS "SourceId",
                   max("Id") FILTER (WHERE "Endpoint" LIKE {localeEndpoint}) AS "LocaleId"
            FROM "SourceSnapshots"
            WHERE "GameMode" = {gameMode}
            """).SingleAsync(ct);
        if (version.SourceId is null || version.LocaleId is null) return new(StringComparer.Ordinal);

        if (!_entries.TryGetValue(gameMode, out var entry) ||
            entry.SourceId != version.SourceId || entry.LocaleId != version.LocaleId)
        {
            await _loadGate.WaitAsync(ct);
            try
            {
                if (!_entries.TryGetValue(gameMode, out entry) ||
                    entry.SourceId != version.SourceId || entry.LocaleId != version.LocaleId)
                {
                    var names = await ObjectiveReferenceCatalog.LoadAllAsync(db, version.SourceId.Value,
                        version.LocaleId.Value, ct);
                    entry = new Entry(version.SourceId.Value, version.LocaleId.Value, names);
                    _entries[gameMode] = entry;
                }
            }
            finally { _loadGate.Release(); }
        }

        var requested = ids.ToHashSet(StringComparer.Ordinal);
        return entry.Names.ToDictionary(pair => pair.Key,
            pair => pair.Value.Where(name => requested.Contains(name.Key))
                .ToDictionary(name => name.Key, name => name.Value, StringComparer.Ordinal),
            StringComparer.Ordinal);
    }

    private sealed record Entry(long SourceId, long LocaleId,
        Dictionary<string, Dictionary<string, string>> Names);

    public sealed class SnapshotVersion
    {
        public long? SourceId { get; set; }
        public long? LocaleId { get; set; }
    }
}
