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

    public sealed class ReferenceNameRow
    {
        public required string Kind { get; set; }
        public required string SourceId { get; set; }
        public string? Name { get; set; }
    }
}
