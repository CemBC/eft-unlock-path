using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.Queries;

// Extract only names from the most recent committed reference snapshots, never map geometry/equipment.
// Called inside the graph's repeatable-read transaction; no upstream or process cache is involved.
internal static class ObjectiveReferenceCatalog
{
    public static async Task<Dictionary<string, Dictionary<string, string>>> LoadAsync(UnlockDbContext db, string gameMode, string[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return new(StringComparer.Ordinal);
        var mapsEndpoint = $"%/{gameMode}/maps";
        var mapsLocaleEndpoint = $"%/{gameMode}/maps_en";
        var rows = await db.Database.SqlQuery<ReferenceNameRow>($"""
            WITH source AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "GameMode" = {gameMode} AND "Endpoint" LIKE {mapsEndpoint}
                ORDER BY "Id" DESC LIMIT 1
            ), locale AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "GameMode" = {gameMode} AND "Endpoint" LIKE {mapsLocaleEndpoint}
                ORDER BY "Id" DESC LIMIT 1
            )
            SELECT kind AS "Kind", entry."SourceId" AS "SourceId",
                   locale."Payload" -> 'data' ->>
                       (source."Payload" -> 'data' -> kind -> entry."SourceId" ->> 'name') AS "Name"
            FROM source CROSS JOIN (VALUES ('maps'), ('mobs')) AS kinds(kind)
            CROSS JOIN unnest({ids}) AS entry("SourceId")
            LEFT JOIN locale ON true
            WHERE source."Payload" -> 'data' -> kind -> entry."SourceId" IS NOT NULL
            """).ToArrayAsync(ct);
        return rows.Where(x => QuestPresentation.IsDisplayName(x.Name, x.SourceId))
            .GroupBy(x => x.Kind, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.ToDictionary(y => y.SourceId, y => y.Name!, StringComparer.Ordinal), StringComparer.Ordinal);
    }

    public static async Task<Dictionary<(string TaskSourceId, string ObjectiveId), ObjectiveMetadata>> LoadObjectiveMetadataAsync(
        UnlockDbContext db, string gameMode, string[] taskSourceIds, string[] objectiveIds, CancellationToken ct)
    {
        if (taskSourceIds.Length == 0 || objectiveIds.Length == 0) return [];
        var tasksEndpoint = $"%/{gameMode}/tasks";
        var tasksLocaleEndpoint = $"%/{gameMode}/tasks_en";
        var rows = await db.Database.SqlQuery<ObjectiveMetadataRow>($"""
            WITH source AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "GameMode" = {gameMode} AND "Endpoint" LIKE {tasksEndpoint}
                ORDER BY "Id" DESC LIMIT 1
            ), locale AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "GameMode" = {gameMode} AND "Endpoint" LIKE {tasksLocaleEndpoint}
                ORDER BY "Id" DESC LIMIT 1
            )
            SELECT task."SourceId" AS "TaskSourceId", objective.value ->> 'id' AS "ObjectiveId",
                   (objective.ordinality - 1)::integer AS "SourceOrder",
                   locale."Payload" -> 'data' ->> (objective.value ->> 'description') AS "Instruction"
            FROM source
            CROSS JOIN unnest({taskSourceIds}) AS task("SourceId")
            CROSS JOIN LATERAL jsonb_array_elements(source."Payload" -> 'data' -> 'tasks' -> task."SourceId" -> 'objectives')
                WITH ORDINALITY AS objective(value, ordinality)
            LEFT JOIN locale ON true
            WHERE objective.value ->> 'id' = ANY({objectiveIds})
            """).ToArrayAsync(ct);
        return rows.ToDictionary(x => (x.TaskSourceId, x.ObjectiveId), x => new ObjectiveMetadata(
            x.SourceOrder, QuestPresentation.IsDisplayName(x.Instruction, x.ObjectiveId) ? x.Instruction : null));
    }

    public sealed class ReferenceNameRow
    {
        public required string Kind { get; set; }
        public required string SourceId { get; set; }
        public string? Name { get; set; }
    }

    public sealed class ObjectiveMetadataRow
    {
        public required string TaskSourceId { get; set; }
        public required string ObjectiveId { get; set; }
        public int SourceOrder { get; set; }
        public string? Instruction { get; set; }
    }

    public sealed record ObjectiveMetadata(int SourceOrder, string? Instruction);
}
