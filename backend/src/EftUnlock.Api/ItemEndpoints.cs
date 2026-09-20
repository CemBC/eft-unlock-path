using System.Globalization;
using EftUnlock.Infrastructure.Queries;

namespace EftUnlock.Api;

public static class ItemEndpoints
{
    public static void MapItemEndpoints(this WebApplication app)
    {
        app.MapGet("/api/items", async (string? search, string? limit, ItemQueryService queries, CancellationToken ct) =>
        {
            var count = ItemQueryService.DefaultLimit;
            if (string.IsNullOrWhiteSpace(search) || search.Trim().Length > ItemQueryService.MaximumSearchLength ||
                (limit is not null && !int.TryParse(limit, NumberStyles.None, CultureInfo.InvariantCulture, out count)) ||
                count is < 1 or > ItemQueryService.MaximumLimit)
                return Results.Problem(statusCode: 400, title: "Invalid search", detail: "Provide search (1–100 characters after trimming) and an optional limit from 1 to 50.");
            if (!await queries.IsReadyAsync(ct)) return NotReady();
            return Results.Ok(await queries.SearchAsync(search, count, ct));
        });
        app.MapGet("/api/items/{itemId}/unlock-options", async (string itemId, ItemQueryService queries, CancellationToken ct) =>
        {
            if (!long.TryParse(itemId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                return Results.Problem(statusCode: 400, title: "Invalid item ID", detail: "Use the positive decimal item ID returned by search.");
            if (!await queries.IsReadyAsync(ct)) return NotReady();
            var result = await queries.GetUnlockOptionsAsync(id, ct);
            return result is null ? Results.Problem(statusCode: 404, title: "Item not found") : Results.Ok(result);
        });
    }

    private static IResult NotReady() => Results.Problem(statusCode: 503, title: "Local data not initialized");
}
