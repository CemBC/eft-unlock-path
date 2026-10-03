using System.Globalization;
using EftUnlock.Infrastructure;
using EftUnlock.Infrastructure.Queries;

namespace EftUnlock.Api;

public static class ItemEndpoints
{
    public static void MapItemEndpoints(this WebApplication app)
    {
        Document(app.MapGet("/api/items/browser", async (string? gameMode, string? category, string? search,
            string? sort, string? direction, string? page, string? pageSize, string? caliber, string? material,
            string? minDamage, string? maxDamage, string? minPenetration, string? maxPenetration,
            string? minArmorDamage, string? maxArmorDamage, string? minVelocity, string? maxVelocity,
            string? minArmorClass, string? maxArmorClass, string? minWeight, string? maxWeight,
            string? itemType, string? blocksHeadset, string? minCapacity, string? maxCapacity,
            HttpRequest request, ItemBrowserQueryService browser, CancellationToken ct) =>
        {
            if (!TryGameMode(gameMode, request, out var mode)) return InvalidGameMode();
            if (request.Query["category"].Count > 1 || string.IsNullOrWhiteSpace(category) ||
                !ItemBrowserQueryService.Categories.Contains(category))
                return ApiErrors.Problem(400, "invalid_category", "Supply a supported item browser category");
            if (request.Query["search"].Count > 1 || (search?.Length ?? 0) > ItemBrowserQueryService.MaximumSearchLength)
                return ApiErrors.Problem(400, "invalid_search", "Search must contain no more than 100 characters");
            if (string.IsNullOrEmpty(sort)) sort = "name";
            if (request.Query["sort"].Count > 1 || !ItemBrowserQueryService.Sorts.Contains(sort))
                return ApiErrors.Problem(400, "invalid_sort", "Supply a supported item browser sort");
            if (string.IsNullOrEmpty(direction)) direction = "asc";
            if (request.Query["direction"].Count > 1 || direction is not ("asc" or "desc"))
                return ApiErrors.Problem(400, "invalid_sort_direction", "Sort direction must be asc or desc");
            if (!TryInt(request, "page", 1, ItemBrowserQueryService.MaximumPage, 1, out var pageNumber) ||
                !TryInt(request, "pageSize", 1, ItemBrowserQueryService.MaximumPageSize, ItemBrowserQueryService.DefaultPageSize, out var pageSizeNumber))
                return ApiErrors.Problem(400, "invalid_pagination", "Page and pageSize are outside the supported range");
            if (!TryOptionalDecimal(request, "minDamage", out var parsedMinDamage) || !TryOptionalDecimal(request, "maxDamage", out var parsedMaxDamage) ||
                !TryOptionalDecimal(request, "minPenetration", out var parsedMinPenetration) || !TryOptionalDecimal(request, "maxPenetration", out var parsedMaxPenetration) ||
                !TryOptionalDecimal(request, "minArmorDamage", out var parsedMinArmorDamage) || !TryOptionalDecimal(request, "maxArmorDamage", out var parsedMaxArmorDamage) ||
                !TryOptionalDecimal(request, "minVelocity", out var parsedMinVelocity) || !TryOptionalDecimal(request, "maxVelocity", out var parsedMaxVelocity) ||
                !TryOptionalDecimal(request, "minWeight", out var parsedMinWeight) || !TryOptionalDecimal(request, "maxWeight", out var parsedMaxWeight) ||
                !TryOptionalDecimal(request, "minCapacity", out var parsedMinCapacity) || !TryOptionalDecimal(request, "maxCapacity", out var parsedMaxCapacity) ||
                !TryOptionalInt(request, "minArmorClass", out var parsedMinArmorClass) || !TryOptionalInt(request, "maxArmorClass", out var parsedMaxArmorClass))
                return ApiErrors.Problem(400, "invalid_filter", "Numeric item browser filters must contain one valid number");
            var caliberFilter = SingleOptional(request, "caliber", 80);
            var materialFilter = SingleOptional(request, "material", 80);
            var itemTypeFilter = SingleOptional(request, "itemType", 80);
            if (caliberFilter.Invalid || materialFilter.Invalid || itemTypeFilter.Invalid ||
                !TryOptionalBool(request, "blocksHeadset", out var parsedBlocksHeadset))
                return ApiErrors.Problem(400, "invalid_filter", "Item browser text filters and blocksHeadset must be valid");
            if (!await browser.IsReadyAsync(mode, ct)) return NotReady();
            var result = await browser.BrowseAsync(mode, new(category, search, sort, direction == "desc", pageNumber, pageSizeNumber,
                caliberFilter.Value, materialFilter.Value, parsedMinDamage, parsedMaxDamage, parsedMinPenetration, parsedMaxPenetration,
                parsedMinArmorDamage, parsedMaxArmorDamage, parsedMinVelocity, parsedMaxVelocity, parsedMinArmorClass, parsedMaxArmorClass,
                parsedMinWeight, parsedMaxWeight, itemTypeFilter.Value, parsedBlocksHeadset, parsedMinCapacity, parsedMaxCapacity), ct);
            return Results.Ok(result);
        }).WithName("BrowseItems").WithSummary("Browse and compare persisted item statistics")
            .WithDescription("Comparison categories return all matches; card categories use server-side pagination. Acquisition availability is projected in one batch and all data is mode-isolated.")
            .Produces<ItemBrowserResponse>().RequireRateLimiting(PublicApiConfiguration.PublicRateLimitPolicy), false);

        Document(app.MapGet("/api/items/{itemId}/unlock-path", async (string itemId, string? offerId, string? gameMode, HttpRequest request, ItemQueryService items, GraphQueryService graphs, CancellationToken ct) =>
        {
            if (!TryGameMode(gameMode, request, out var mode)) return InvalidGameMode();
            if (request.Query["offerId"].Count > 1) return ApiErrors.Problem(400, "invalid_offer_id", "Supply one offerId");
            if (!TryId(itemId, out var id)) return InvalidItem();
            long selectedOffer = 0;
            if (offerId is not null && !TryId(offerId, out selectedOffer)) return ApiErrors.Problem(400, "invalid_offer_id", "Invalid offer ID");
            if (!await items.IsReadyAsync(mode, ct)) return NotReady();
            var result = await graphs.GetAsync(mode, id, offerId is null ? null : selectedOffer, ct);
            return result.Status switch
            {
                GraphQueryStatus.Found => Results.Ok(result.Response),
                GraphQueryStatus.ItemNotFound => ApiErrors.Problem(404, "item_not_found", "Item not found"),
                GraphQueryStatus.OfferNotFound => ApiErrors.Problem(404, "unlock_option_not_found", "Unlock option not found for this item"),
                _ => ApiErrors.Problem(400, "offer_selection_required", "Select an unlock option using offerId")
            };
        }).WithName("GetUnlockPath").WithSummary("Get the prerequisite DAG for one quest-gated option")
            .WithDescription("Uses persisted option IDs. Omit offerId only when the item has one option. Additional gates remain metadata; cycles are skipped and counted, never interpreted as requirements.")
            .Produces<UnlockPathResponse>().RequireRateLimiting(PublicApiConfiguration.ExpensiveRateLimitPolicy), true);

        Document(app.MapGet("/api/items", async (string? search, string? category, string? tarkovId, string? gameMode, string? limit,
            string? page, string? pageSize, HttpRequest request, ItemQueryService queries, CancellationToken ct) =>
        {
            if (!TryGameMode(gameMode, request, out var mode)) return InvalidGameMode();
            if (request.Query["search"].Count > 1 || (search?.Trim().Length ?? 0) > ItemQueryService.MaximumSearchLength ||
                ItemQueryService.CountSearchTokens(search) > ItemQueryService.MaximumSearchTokens)
                return ApiErrors.Problem(400, "invalid_search", "Search must contain no more than 100 characters and 12 distinct tokens");
            if (request.Query["category"].Count > 1 || category is { Length: > 50 } || (category is not null && string.IsNullOrWhiteSpace(category)))
                return ApiErrors.Problem(400, "invalid_category", "Category must contain 1-50 characters when supplied");
            if (request.Query["tarkovId"].Count > 1 || tarkovId is { Length: > 100 } || (tarkovId is not null && string.IsNullOrWhiteSpace(tarkovId)))
                return ApiErrors.Problem(400, "invalid_tarkov_id", "Tarkov ID must contain 1-100 characters when supplied");
            var count = ItemQueryService.DefaultLimit;
            if (request.Query["limit"].Count > 1 || request.Query["pageSize"].Count > 1 ||
                (limit is not null && pageSize is not null) ||
                ((limit ?? pageSize) is { } size && !int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out count)) ||
                count is < 1 or > ItemQueryService.MaximumLimit)
                return ApiErrors.Problem(400, limit is not null ? "invalid_limit" : "invalid_page_size",
                    "Page size must be an integer from 1 to 50; supply limit or pageSize");
            var pageNumber = 1;
            if (request.Query["page"].Count > 1 || (page is not null && !int.TryParse(page, NumberStyles.None, CultureInfo.InvariantCulture, out pageNumber)) ||
                pageNumber is < 1 or > ItemQueryService.MaximumPage)
                return ApiErrors.Problem(400, "invalid_page", "Page must be an integer from 1 to 100");
            var result = await queries.SearchPageResultAsync(mode, search, category, tarkovId, pageNumber, count, ct);
            return result.DataReady ? Results.Ok(result.Response) : NotReady();
        }).WithName("SearchItems").WithSummary("Browse or search items in one game mode")
            .WithDescription("Default empty Ammo, Ammo Box, Armor, and Armor Plate previews are acquisition-eligible and curated or stat-ranked; other empty searches browse alphabetically. Typed search is unchanged. Optional category uses the primary structured item type. Results are bounded and stably ordered.")
            .Produces<ItemSearchResponse>().RequireRateLimiting(PublicApiConfiguration.PublicRateLimitPolicy), false);

        Document(app.MapGet("/api/items/{itemId}/unlock-options", async (string itemId, string? gameMode, HttpRequest request, ItemQueryService queries, CancellationToken ct) =>
        {
            if (!TryGameMode(gameMode, request, out var mode)) return InvalidGameMode();
            if (!TryId(itemId, out var id)) return InvalidItem();
            if (!await queries.IsReadyAsync(mode, ct)) return NotReady();
            var result = await queries.GetUnlockOptionsAsync(mode, id, ct);
            return result is null ? ApiErrors.Problem(404, "item_not_found", "Item not found") : Results.Ok(result);
        }).WithName("GetUnlockOptions").WithSummary("List quest-gated trader options for an item")
            .WithDescription("Known items without options return an empty array. MoneySale has no external offer ID; Barter retains it. offerId resolves uniquely through unlock-path.")
            .Produces<UnlockOptionsResponse>().RequireRateLimiting(PublicApiConfiguration.PublicRateLimitPolicy), true);

        Document(app.MapGet("/api/items/{itemId}/acquisition-methods", async (string itemId, string? gameMode, HttpRequest request, ItemQueryService items,
            AcquisitionQueryService acquisitions, CancellationToken ct) =>
        {
            if (!TryGameMode(gameMode, request, out var mode)) return InvalidGameMode();
            if (!TryId(itemId, out var id)) return InvalidItem();
            if (!await items.IsReadyAsync(mode, ct)) return NotReady();
            var result = await acquisitions.GetAsync(mode, id, ct);
            return result is null ? ApiErrors.Problem(404, "item_not_found", "Item not found") : Results.Ok(result);
        }).WithName("GetAcquisitionMethods").WithSummary("List all supported acquisition methods for an item")
            .WithDescription("Returns typed sale, barter, craft, completion-reward, and start-item methods. Quest roots identify methods eligible for future quest-path resolution; no prerequisite graph is computed here.")
            .Produces<AcquisitionMethodsResponse>().RequireRateLimiting(PublicApiConfiguration.PublicRateLimitPolicy), true);

        Document(app.MapGet("/api/items/{itemId}/acquisition-path", async (string itemId, string? methodId, string? gameMode,
            HttpRequest request, ItemQueryService items, AcquisitionGraphQueryService graphs, CancellationToken ct) =>
        {
            if (!TryGameMode(gameMode, request, out var mode)) return InvalidGameMode();
            if (!TryId(itemId, out var id)) return InvalidItem();
            if (request.Query["methodId"].Count != 1 || !ValidMethodId(methodId))
                return ApiErrors.Problem(400, "invalid_method_id", "Supply one valid methodId");
            if (!await items.IsReadyAsync(mode, ct)) return NotReady();
            var result = await graphs.GetAsync(mode, id, methodId!, ct);
            return result.Status switch
            {
                AcquisitionGraphQueryStatus.Found => Results.Ok(result.Response),
                AcquisitionGraphQueryStatus.ItemNotFound => ApiErrors.Problem(404, "item_not_found", "Item not found"),
                _ => ApiErrors.Problem(404, "acquisition_method_not_found", "Acquisition method not found for this item")
            };
        }).WithName("GetAcquisitionPath").WithSummary("Get one generalized acquisition path graph")
            .WithDescription("Resolves one methodId from acquisition-methods. Reuses the prerequisite DAG for quest-linked methods; non-quest methods contain only acquisition and item nodes.")
            .Produces<AcquisitionPathResponse>().RequireRateLimiting(PublicApiConfiguration.ExpensiveRateLimitPolicy), true);
    }

    private static void Document(RouteHandlerBuilder endpoint, bool notFound)
    {
        endpoint.WithTags("Items").Produces<PublicApiProblem>(400, "application/problem+json")
            .Produces<PublicApiProblem>(413, "application/problem+json")
            .Produces<PublicApiProblem>(429, "application/problem+json").Produces<PublicApiProblem>(500, "application/problem+json").Produces<PublicApiProblem>(503, "application/problem+json");
        if (notFound) endpoint.Produces<PublicApiProblem>(404, "application/problem+json");
    }
    private static bool TryId(string value, out long id) => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
    private static bool TryGameMode(string? value, HttpRequest request, out GameMode mode)
    {
        if (request.Query["gameMode"].Count <= 1) return GameModes.TryParse(value, out mode);
        mode = default;
        return false;
    }
    private static bool ValidMethodId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 128) return false;
        foreach (var prefix in new[] { "sale", "finish", "start" })
            if (value.StartsWith(prefix + ":", StringComparison.Ordinal)) return TryId(value[(prefix.Length + 1)..], out _);
        return (value.StartsWith("barter:", StringComparison.Ordinal) && value.Length > 7) ||
            (value.StartsWith("craft:", StringComparison.Ordinal) && value.Length > 6);
    }
    private static bool TryInt(HttpRequest request, string name, int minimum, int maximum, int defaultValue, out int result)
    {
        result = defaultValue;
        var values = request.Query[name];
        return values.Count <= 1 && (values.Count == 0 ||
            (int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out result) && result >= minimum && result <= maximum));
    }
    private static bool TryOptionalInt(HttpRequest request, string name, out int? result)
    {
        result = null;
        var values = request.Query[name];
        if (values.Count == 0) return true;
        if (values.Count != 1 || !int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return false;
        result = parsed;
        return true;
    }
    private static bool TryOptionalDecimal(HttpRequest request, string name, out decimal? result)
    {
        result = null;
        var values = request.Query[name];
        if (values.Count == 0) return true;
        if (values.Count != 1 || !decimal.TryParse(values[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)) return false;
        result = parsed;
        return true;
    }
    private static bool TryOptionalBool(HttpRequest request, string name, out bool? result)
    {
        result = null;
        var values = request.Query[name];
        if (values.Count == 0) return true;
        if (values.Count != 1 || !bool.TryParse(values[0], out var parsed)) return false;
        result = parsed;
        return true;
    }
    private static (string? Value, bool Invalid) SingleOptional(HttpRequest request, string name, int maximumLength)
    {
        var values = request.Query[name];
        if (values.Count == 0) return (null, false);
        var value = values.ToString().Trim();
        return values.Count != 1 || value.Length == 0 || value.Length > maximumLength ? (null, true) : (value, false);
    }
    private static IResult InvalidItem() => ApiErrors.Problem(400, "invalid_item_id", "Invalid item ID");
    private static IResult InvalidGameMode() => ApiErrors.Problem(400, "invalid_game_mode", "Game mode must be regular, pvp-season, or pve");
    private static IResult NotReady() => ApiErrors.Problem(503, "data_not_initialized", "Local data not initialized");
}
