using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.Queries;

// Extract only names from the most recent committed reference snapshots, never map geometry/equipment.
// Called inside the graph's repeatable-read transaction; no upstream or process cache is involved.
internal static class ObjectiveReferenceCatalog
{
    public static async Task<Dictionary<string, Dictionary<string, string>>> LoadAsync(UnlockDbContext db, string[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return new(StringComparer.Ordinal);
        var rows = await db.Database.SqlQuery<ReferenceNameRow>($"""
            WITH source AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "GameMode" = 'regular' AND "Endpoint" LIKE '%/regular/maps'
                ORDER BY "Id" DESC LIMIT 1
            ), locale AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "GameMode" = 'regular' AND "Endpoint" LIKE '%/regular/maps_en'
                ORDER BY "Id" DESC LIMIT 1
            )
            SELECT kind AS "Kind", entry.key AS "SourceId",
                   locale."Payload" -> 'data' ->> (entry.value ->> 'name') AS "Name"
            FROM source CROSS JOIN (VALUES ('maps'), ('mobs')) AS kinds(kind)
            CROSS JOIN LATERAL jsonb_each(source."Payload" -> 'data' -> kind) AS entry
            LEFT JOIN locale ON true
            WHERE entry.key = ANY({ids})
            """).ToArrayAsync(ct);
        return rows.Where(x => QuestPresentation.IsDisplayName(x.Name, x.SourceId))
            .GroupBy(x => x.Kind, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.ToDictionary(y => y.SourceId, y => y.Name!, StringComparer.Ordinal), StringComparer.Ordinal);
    }

    public static async Task<Dictionary<(string TaskSourceId, string ObjectiveId), ObjectiveMetadata>> LoadObjectiveMetadataAsync(
        UnlockDbContext db, string[] objectiveIds, CancellationToken ct)
    {
        if (objectiveIds.Length == 0) return [];
        var rows = await db.Database.SqlQuery<ObjectiveMetadataRow>($"""
            WITH source AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "GameMode" = 'regular' AND "Endpoint" LIKE '%/regular/tasks'
                ORDER BY "Id" DESC LIMIT 1
            ), locale AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "GameMode" = 'regular' AND "Endpoint" LIKE '%/regular/tasks_en'
                ORDER BY "Id" DESC LIMIT 1
            )
            SELECT task.key AS "TaskSourceId", objective.value ->> 'id' AS "ObjectiveId",
                   (objective.ordinality - 1)::integer AS "SourceOrder",
                   locale."Payload" -> 'data' ->> (objective.value ->> 'description') AS "Instruction"
            FROM source
            CROSS JOIN LATERAL jsonb_each(source."Payload" -> 'data' -> 'tasks') AS task
            CROSS JOIN LATERAL jsonb_array_elements(task.value -> 'objectives') WITH ORDINALITY AS objective(value, ordinality)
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
