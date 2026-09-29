using System.Collections.Concurrent;
using EftUnlock.Infrastructure.Persistence;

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
        var version = await ObjectiveSnapshotVersions.LoadAsync(db, gameMode, ct);
        return await LoadAsync(db, gameMode, ids, version, ct);
    }

    public async Task<Dictionary<string, Dictionary<string, string>>> LoadAsync(
        UnlockDbContext db, string gameMode, string[] ids, ObjectiveSnapshotVersions version, CancellationToken ct)
    {
        if (ids.Length == 0 || version.MapSourceId is null || version.MapLocaleId is null)
            return new(StringComparer.Ordinal);

        if (!_entries.TryGetValue(gameMode, out var entry) ||
            entry.SourceId != version.MapSourceId || entry.LocaleId != version.MapLocaleId)
        {
            await _loadGate.WaitAsync(ct);
            try
            {
                if (!_entries.TryGetValue(gameMode, out entry) ||
                    entry.SourceId != version.MapSourceId || entry.LocaleId != version.MapLocaleId)
                {
                    var names = await ObjectiveReferenceCatalog.LoadAllAsync(db, version.MapSourceId.Value,
                        version.MapLocaleId.Value, ct);
                    entry = new Entry(version.MapSourceId.Value, version.MapLocaleId.Value, names);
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

}
