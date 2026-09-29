using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.Queries;

// Extract only names from the selected reference snapshots, never map geometry/equipment.
// Called inside the graph's repeatable-read transaction to fill the versioned process cache.
internal static class ObjectiveReferenceCatalog
{
    public static async Task<Dictionary<string, Dictionary<string, string>>> LoadAllAsync(
        UnlockDbContext db, long sourceSnapshotId, long localeSnapshotId, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<ReferenceNameRow>($"""
            WITH source AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "Id" = {sourceSnapshotId}
            ), locale AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "Id" = {localeSnapshotId}
            )
            SELECT kind AS "Kind", entry.key AS "SourceId",
                   locale."Payload" -> 'data' ->> (entry.value ->> 'name') AS "Name"
            FROM source CROSS JOIN (VALUES ('maps'), ('mobs')) AS kinds(kind)
            CROSS JOIN LATERAL jsonb_each(source."Payload" -> 'data' -> kind) AS entry(key, value)
            CROSS JOIN locale
            """).ToArrayAsync(ct);
        return rows.Where(x => QuestPresentation.IsDisplayName(x.Name, x.SourceId))
            .GroupBy(x => x.Kind, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.ToDictionary(y => y.SourceId, y => y.Name!, StringComparer.Ordinal), StringComparer.Ordinal);
    }

    public static async Task<Dictionary<(string TaskSourceId, string ObjectiveId), ObjectiveMetadata>> LoadAllObjectiveMetadataAsync(
        UnlockDbContext db, long sourceSnapshotId, long? localeSnapshotId, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<ObjectiveMetadataRow>($"""
            WITH source AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "Id" = {sourceSnapshotId}
            ), locale AS (
                SELECT "Payload" FROM "SourceSnapshots"
                WHERE "Id" = {localeSnapshotId}
            )
            SELECT task.key AS "TaskSourceId", objective.value ->> 'id' AS "ObjectiveId",
                   (objective.ordinality - 1)::integer AS "SourceOrder",
                   locale."Payload" -> 'data' ->> (objective.value ->> 'description') AS "Instruction"
            FROM source
            CROSS JOIN LATERAL jsonb_each(source."Payload" -> 'data' -> 'tasks') AS task(key, value)
            CROSS JOIN LATERAL jsonb_array_elements(CASE
                WHEN jsonb_typeof(task.value -> 'objectives') = 'array' THEN task.value -> 'objectives'
                ELSE '[]'::jsonb END)
                WITH ORDINALITY AS objective(value, ordinality)
            LEFT JOIN locale ON true
            WHERE objective.value ->> 'id' IS NOT NULL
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
