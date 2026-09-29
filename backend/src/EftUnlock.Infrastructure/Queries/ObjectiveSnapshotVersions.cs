using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.Queries;

// Read once in the graph's repeatable-read transaction so both presentation caches
// use the same committed set of source and English-locale snapshots.
public sealed class ObjectiveSnapshotVersions
{
    public long? MapSourceId { get; set; }
    public long? MapLocaleId { get; set; }
    public long? TaskSourceId { get; set; }
    public long? TaskLocaleId { get; set; }

    public static Task<ObjectiveSnapshotVersions> LoadAsync(UnlockDbContext db, string gameMode, CancellationToken ct)
    {
        var maps = $"%/{gameMode}/maps";
        var mapsEnglish = $"%/{gameMode}/maps_en";
        var tasks = $"%/{gameMode}/tasks";
        var tasksEnglish = $"%/{gameMode}/tasks_en";
        return db.Database.SqlQuery<ObjectiveSnapshotVersions>($"""
            SELECT max("Id") FILTER (WHERE "Endpoint" LIKE {maps}) AS "MapSourceId",
                   max("Id") FILTER (WHERE "Endpoint" LIKE {mapsEnglish}) AS "MapLocaleId",
                   max("Id") FILTER (WHERE "Endpoint" LIKE {tasks}) AS "TaskSourceId",
                   max("Id") FILTER (WHERE "Endpoint" LIKE {tasksEnglish}) AS "TaskLocaleId"
            FROM "SourceSnapshots"
            WHERE "GameMode" = {gameMode}
            """).SingleAsync(ct);
    }
}
