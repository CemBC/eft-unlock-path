using EftUnlock.Infrastructure.SeasonalWiki;

namespace EftUnlock.Api;

public sealed record SeasonalWikiPreviewRequest(string StartUrl);
public sealed record SeasonalWikiImportRequest(Guid PreviewId);
public sealed record SeasonalQuestlineToggleRequest(bool Enabled);
public sealed record SeasonalEditorEdgesRequest(IReadOnlyList<SeasonalEdgeEdit> Edges);
public sealed record SeasonalEditorLayoutRequest(IReadOnlyList<SeasonalLayoutEdit> Positions);
public sealed record SeasonalEditorTraderRequest(string QuestId, string TraderId);
public sealed record SeasonalEditorQuestRequest(string QuestId);
public sealed record PublicFeatureResponse(bool SeasonalQuestline);
public sealed record SeasonalWikiPreviewResponse(Guid PreviewId, DateTimeOffset ExpiresAt, bool ExistingImportedQuestline,
    string StartUrl, string QuestlineKey, IReadOnlyList<SeasonalWikiQuestPreview> Quests, IReadOnlyList<SeasonalWikiEdgePreview> Edges,
    IReadOnlyList<string> Warnings, IReadOnlyList<SeasonalWikiUnresolvedLink> UnresolvedLinks,
    SeasonalWikiCrawlStats CrawlStats, string ContentHash);

public static class SeasonalWikiEndpoints
{
    public static void MapSeasonalWikiEndpoints(this WebApplication app)
    {
        app.MapPost("/api/admin/seasonal-wiki/preview", async (SeasonalWikiPreviewRequest request, HttpContext context,
            SeasonalWikiImportService service, ILogger<SeasonalWikiImportService> logger, CancellationToken ct) =>
        {
            if (AdminAuthentication.ValidateAntiforgery(context) is { } csrfFailure) return csrfFailure;
            try
            {
                var stored = await service.PreviewAsync(request.StartUrl ?? "", ct);
                logger.LogInformation("Seasonal Wiki preview completed for {SeedUrl}; {QuestCount} quests, {EdgeCount} edges, {WarningCount} warnings",
                    SafeLogPath(request.StartUrl), stored.Preview.Quests.Count, stored.Preview.Edges.Count, stored.Preview.Warnings.Count);
                var preview = stored.Preview;
                return Results.Ok(new SeasonalWikiPreviewResponse(stored.PreviewId, stored.ExpiresAt, stored.ExistingImportedQuestline,
                    preview.StartUrl, preview.QuestlineKey, preview.Quests, preview.Edges, preview.Warnings, preview.UnresolvedLinks, preview.CrawlStats, preview.ContentHash));
            }
            catch (SeasonalWikiException error) { return WikiProblem(error); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            { return ApiErrors.Problem(504, "wiki_crawl_timeout", "Wiki crawl timed out"); }
        }).RequireAuthorization(AdminAuthentication.Policy).RequireRateLimiting(PublicApiConfiguration.AdminSeasonalRateLimitPolicy)
            .WithTags("Admin").ExcludeFromDescription().WithName("PreviewSeasonalWiki").Produces<SeasonalWikiPreviewResponse>()
            .Produces<PublicApiProblem>(400, "application/problem+json").Produces<PublicApiProblem>(401, "application/problem+json")
            .Produces<PublicApiProblem>(429, "application/problem+json").Produces<PublicApiProblem>(502, "application/problem+json")
            .Produces<PublicApiProblem>(504, "application/problem+json");

        app.MapPost("/api/admin/seasonal-wiki/import", async (SeasonalWikiImportRequest request, HttpContext context,
            SeasonalWikiImportService service, ILogger<SeasonalWikiImportService> logger, CancellationToken ct) =>
        {
            if (AdminAuthentication.ValidateAntiforgery(context) is { } csrfFailure) return csrfFailure;
            try
            {
                var result = await service.ImportAsync(request.PreviewId, ct);
                logger.LogInformation("Seasonal Wiki import {ImportRunId} completed; {QuestCount} quests and {EdgeCount} edges",
                    result.ImportRunId, result.QuestCount, result.EdgeCount);
                return Results.Ok(result);
            }
            catch (SeasonalWikiException error) { return WikiProblem(error); }
        }).RequireAuthorization(AdminAuthentication.Policy).RequireRateLimiting(PublicApiConfiguration.AdminSeasonalRateLimitPolicy)
            .WithTags("Admin").ExcludeFromDescription().WithName("ImportSeasonalWiki").Produces<SeasonalWikiImportResult>()
            .Produces<PublicApiProblem>(400, "application/problem+json").Produces<PublicApiProblem>(401, "application/problem+json")
            .Produces<PublicApiProblem>(429, "application/problem+json");

        app.MapGet("/api/admin/settings/seasonal-questline", async (SeasonalQuestlineFeatureService service, CancellationToken ct) =>
            Results.Ok(await service.GetAsync(ct)))
            .RequireAuthorization(AdminAuthentication.Policy).WithTags("Admin").ExcludeFromDescription().WithName("GetSeasonalQuestlineSetting")
            .Produces<SeasonalQuestlineFeatureState>().Produces<PublicApiProblem>(401, "application/problem+json");

        app.MapPut("/api/admin/settings/seasonal-questline", async (SeasonalQuestlineToggleRequest request, HttpContext context,
            SeasonalQuestlineFeatureService service, CancellationToken ct) =>
        {
            if (AdminAuthentication.ValidateAntiforgery(context) is { } csrfFailure) return csrfFailure;
            try { return Results.Ok(await service.SetAsync(request.Enabled, ct)); }
            catch (SeasonalWikiException error) { return WikiProblem(error); }
        }).RequireAuthorization(AdminAuthentication.Policy).RequireRateLimiting(PublicApiConfiguration.AdminRateLimitPolicy)
            .WithTags("Admin").ExcludeFromDescription().WithName("SetSeasonalQuestlineSetting").Produces<SeasonalQuestlineFeatureState>()
            .Produces<PublicApiProblem>(400, "application/problem+json").Produces<PublicApiProblem>(401, "application/problem+json")
            .Produces<PublicApiProblem>(429, "application/problem+json");

        app.MapGet("/api/features", async (SeasonalQuestlineFeatureService service, CancellationToken ct) =>
        {
            var state = await service.GetAsync(ct);
            return Results.Ok(new PublicFeatureResponse(state.Enabled));
        }).RequireRateLimiting(PublicApiConfiguration.PublicRateLimitPolicy).WithTags("Features").WithName("GetPublicFeatures")
            .Produces<PublicFeatureResponse>();

        app.MapGet("/api/admin/seasonal-questline/editor", async (SeasonalQuestlineQueryService service, CancellationToken ct) =>
        {
            var editor = await service.GetEditorAsync(ct);
            return editor is null ? EditorUnavailable() : Results.Ok(editor);
        }).RequireAuthorization(AdminAuthentication.Policy).WithTags("Admin").ExcludeFromDescription().WithName("GetSeasonalQuestlineEditor")
            .Produces<AdminSeasonalQuestlineEditor>().Produces<PublicApiProblem>(401, "application/problem+json")
            .Produces<PublicApiProblem>(404, "application/problem+json");

        app.MapPut("/api/admin/seasonal-questline/editor/edges", async (SeasonalEditorEdgesRequest request, HttpContext context,
            SeasonalQuestlineQueryService service, CancellationToken ct) =>
            await EditorMutation(context, () => service.SaveEdgesAsync(request.Edges ?? [], ct)))
            .RequireAuthorization(AdminAuthentication.Policy).RequireRateLimiting(PublicApiConfiguration.AdminRateLimitPolicy)
            .WithTags("Admin").ExcludeFromDescription().WithName("SaveSeasonalQuestlineEdges").Produces<AdminSeasonalQuestlineEditor>()
            .Produces<PublicApiProblem>(400, "application/problem+json").Produces<PublicApiProblem>(401, "application/problem+json");

        app.MapPost("/api/admin/seasonal-questline/editor/edges/reset", async (HttpContext context,
            SeasonalQuestlineQueryService service, CancellationToken ct) =>
            await EditorMutation(context, () => service.ResetEdgesAsync(ct)))
            .RequireAuthorization(AdminAuthentication.Policy).RequireRateLimiting(PublicApiConfiguration.AdminRateLimitPolicy)
            .WithTags("Admin").ExcludeFromDescription().WithName("ResetSeasonalQuestlineEdges").Produces<AdminSeasonalQuestlineEditor>()
            .Produces<PublicApiProblem>(400, "application/problem+json").Produces<PublicApiProblem>(401, "application/problem+json");

        app.MapPut("/api/admin/seasonal-questline/editor/layout", async (SeasonalEditorLayoutRequest request, HttpContext context,
            SeasonalQuestlineQueryService service, CancellationToken ct) =>
            await EditorMutation(context, () => service.SaveLayoutAsync(request.Positions ?? [], ct)))
            .RequireAuthorization(AdminAuthentication.Policy).RequireRateLimiting(PublicApiConfiguration.AdminRateLimitPolicy)
            .WithTags("Admin").ExcludeFromDescription().WithName("SaveSeasonalQuestlineLayout").Produces<AdminSeasonalQuestlineEditor>()
            .Produces<PublicApiProblem>(400, "application/problem+json").Produces<PublicApiProblem>(401, "application/problem+json");

        app.MapPost("/api/admin/seasonal-questline/editor/layout/reset", async (HttpContext context,
            SeasonalQuestlineQueryService service, CancellationToken ct) =>
            await EditorMutation(context, () => service.ResetLayoutAsync(ct)))
            .RequireAuthorization(AdminAuthentication.Policy).RequireRateLimiting(PublicApiConfiguration.AdminRateLimitPolicy)
            .WithTags("Admin").ExcludeFromDescription().WithName("ResetSeasonalQuestlineLayout").Produces<AdminSeasonalQuestlineEditor>()
            .Produces<PublicApiProblem>(400, "application/problem+json").Produces<PublicApiProblem>(401, "application/problem+json");

        app.MapPut("/api/admin/seasonal-questline/editor/trader", async (SeasonalEditorTraderRequest request, HttpContext context,
            SeasonalQuestlineQueryService service, CancellationToken ct) =>
            await EditorMutation(context, () => service.SaveTraderAsync(request.QuestId ?? "", request.TraderId ?? "", ct)))
            .RequireAuthorization(AdminAuthentication.Policy).RequireRateLimiting(PublicApiConfiguration.AdminRateLimitPolicy)
            .WithTags("Admin").ExcludeFromDescription().WithName("SaveSeasonalQuestlineTrader").Produces<AdminSeasonalQuestlineEditor>()
            .Produces<PublicApiProblem>(400, "application/problem+json").Produces<PublicApiProblem>(401, "application/problem+json");

        app.MapPost("/api/admin/seasonal-questline/editor/trader/reset", async (SeasonalEditorQuestRequest request, HttpContext context,
            SeasonalQuestlineQueryService service, CancellationToken ct) =>
            await EditorMutation(context, () => service.ResetTraderAsync(request.QuestId ?? "", ct)))
            .RequireAuthorization(AdminAuthentication.Policy).RequireRateLimiting(PublicApiConfiguration.AdminRateLimitPolicy)
            .WithTags("Admin").ExcludeFromDescription().WithName("ResetSeasonalQuestlineTrader").Produces<AdminSeasonalQuestlineEditor>()
            .Produces<PublicApiProblem>(400, "application/problem+json").Produces<PublicApiProblem>(401, "application/problem+json");

        app.MapGet("/api/seasonal-questline", async (SeasonalQuestlineQueryService service, CancellationToken ct) =>
        {
            var questline = await service.GetActiveAsync(ct);
            return questline is null
                ? ApiErrors.Problem(404, "seasonal_questline_unavailable", "Seasonal questline is unavailable")
                : Results.Ok(questline);
        }).RequireRateLimiting(PublicApiConfiguration.PublicRateLimitPolicy)
            .WithTags("Seasonal Questline").WithName("GetSeasonalQuestline")
            .Produces<PublicSeasonalQuestline>()
            .Produces<PublicApiProblem>(404, "application/problem+json")
            .Produces<PublicApiProblem>(500, "application/problem+json");
    }

    private static IResult WikiProblem(SeasonalWikiException error) => error.Code switch
    {
        "wiki_access_blocked" or "wiki_fetch_failed" or "wiki_content_type_invalid" or "wiki_redirect_rejected" =>
            ApiErrors.Problem(502, error.Code, error.Message),
        "wiki_crawl_timeout" => ApiErrors.Problem(504, error.Code, error.Message),
        _ => ApiErrors.Problem(400, error.Code, error.Message)
    };

    private static async Task<IResult> EditorMutation(HttpContext context, Func<Task<AdminSeasonalQuestlineEditor>> action)
    {
        if (AdminAuthentication.ValidateAntiforgery(context) is { } csrfFailure) return csrfFailure;
        try { return Results.Ok(await action()); }
        catch (SeasonalWikiException error) { return WikiProblem(error); }
    }

    private static IResult EditorUnavailable() =>
        ApiErrors.Problem(404, "seasonal_editor_unavailable", "No imported seasonal questline is available");

    private static string SafeLogPath(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri)
        ? uri.Host + uri.AbsolutePath : "invalid-url";
}
