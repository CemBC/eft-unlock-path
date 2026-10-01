using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using EftUnlock.Infrastructure;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EftUnlock.Api;

public sealed record AdminSyncResponse(string SyncRunId, string Status, string GameMode);
public sealed record ReadinessResponse(string Status, bool DatabaseAvailable, bool DataReady, string GameMode, DateTimeOffset? LastSuccessfulSyncAt);

public static class OperationalEndpoints
{
    public static void MapOperationalEndpoints(this WebApplication app)
    {
        app.MapGet("/health/live", () => Results.Text("Healthy", "text/plain"))
            .WithName("Liveness").WithTags("Health").WithSummary("Process liveness; no database or upstream dependency")
            .Produces<string>(200, "text/plain");

        app.MapGet("/health/ready", async (string? gameMode, HttpRequest request, UnlockDbContext db, CancellationToken ct) =>
        {
            if (request.Query["gameMode"].Count > 1 || !GameModes.TryParse(gameMode, out var parsedMode))
                return ApiErrors.Problem(400, "invalid_game_mode", "Game mode must be regular, pvp-season, or pve");
            var mode = parsedMode.ToSourceValue();
            try
            {
                var database = await db.Database.CanConnectAsync(ct);
                if (!database) return Results.Json(new ReadinessResponse("Unhealthy", false, false, mode, null), statusCode: 503);
                var last = await db.SyncRuns.AsNoTracking().Where(x => x.GameMode == mode && (x.Status == "Succeeded" || x.Status == "Unchanged"))
                    .OrderByDescending(x => x.Id).Select(x => x.FinishedAt).FirstOrDefaultAsync(ct);
                var ready = last is not null && await db.Items.AsNoTracking().AnyAsync(x => x.GameMode == mode, ct);
                return Results.Json(new ReadinessResponse(ready ? "Healthy" : "Unhealthy", true, ready, mode, last), statusCode: ready ? 200 : 503);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                app.Logger.LogWarning("Readiness check failed with {ErrorType}", error.GetType().Name);
                return Results.Json(new ReadinessResponse("Unhealthy", false, false, mode, null), statusCode: 503);
            }
        }).WithName("Readiness").WithTags("Health").WithSummary("PostgreSQL and last-successful-data readiness; never checks upstream")
            .Produces<ReadinessResponse>(200).Produces<ReadinessResponse>(503);

        app.MapPost("/api/admin/sync", async ([FromHeader(Name = "X-Admin-Token")] string? token, string? gameMode,
            HttpContext context, IAntiforgery antiforgery, IOptions<AdminSyncOptions> options,
            ISyncExecutionCoordinator coordinator, CancellationToken ct) =>
        {
            var settings = options.Value;
            if (!settings.Enabled) return ApiErrors.Problem(404, "admin_sync_disabled", "Admin sync is disabled");
            var tokenAuthorized = context.Request.Headers["X-Admin-Token"].Count == 1 && TokenMatches(token, settings.Token);
            var sessionAuthorized = context.User.Identity?.IsAuthenticated == true && context.User.IsInRole("admin");
            if (!tokenAuthorized && !sessionAuthorized)
                return ApiErrors.Problem(401, "admin_unauthorized", "Admin authorization failed");
            if (sessionAuthorized && !tokenAuthorized &&
                await AdminAuthentication.ValidateAntiforgeryAsync(context, antiforgery) is { } csrfFailure)
                return csrfFailure;
            if (context.Request.Query["gameMode"].Count > 1 || !GameModes.TryParse(gameMode, out var parsedMode))
                return ApiErrors.Problem(400, "invalid_game_mode", "Game mode must be regular, pvp-season, or pve");
            var outcome = await coordinator.TryRunAsync(parsedMode, "manual", ct);
            if (outcome is null) return ApiErrors.Problem(409, "sync_already_running", "A synchronization is already running");
            if (outcome.Status == "Failed") return ApiErrors.Problem(503, "sync_failed", "Synchronization failed");
            return Results.Ok(new AdminSyncResponse(outcome.SyncRunId.ToString(CultureInfo.InvariantCulture), outcome.Status, parsedMode.ToSourceValue()));
        }).WithName("TriggerSync").WithTags("Admin").WithSummary("Run one protected synchronization")
            .WithDescription("Requires an authenticated admin session with CSRF protection or the operational X-Admin-Token fallback. The token is configuration-only and is never logged or returned.")
            .RequireRateLimiting(PublicApiConfiguration.AdminRateLimitPolicy)
            .Produces<AdminSyncResponse>().Produces<PublicApiProblem>(401, "application/problem+json")
            .Produces<PublicApiProblem>(404, "application/problem+json").Produces<PublicApiProblem>(409, "application/problem+json")
            .Produces<PublicApiProblem>(413, "application/problem+json")
            .Produces<PublicApiProblem>(429, "application/problem+json").Produces<PublicApiProblem>(500, "application/problem+json")
            .Produces<PublicApiProblem>(503, "application/problem+json");

        app.MapPost("/api/internal/scheduled-sync", async (string? gameMode, HttpRequest request,
            SchedulerOidcAuthenticator authenticator, SchedulerSyncRateLimiter limiter,
            ISyncExecutionCoordinator coordinator, CancellationToken ct) =>
        {
            if (!await authenticator.IsAuthorizedAsync(request.Headers.Authorization.ToString()))
                return ApiErrors.Problem(401, "scheduler_unauthorized", "Scheduler authorization failed");
            if (request.Query["gameMode"].Count != 1 || !GameModes.TryParse(gameMode, out var parsedMode))
                return ApiErrors.Problem(400, "invalid_game_mode", "Game mode must be regular, pvp-season, or pve");
            using var permit = limiter.TryAcquire();
            if (!permit.IsAcquired) return ApiErrors.Problem(429, "rate_limit_exceeded", "Too many scheduled requests");
            var outcome = await coordinator.TryRunAsync(parsedMode, "scheduled", ct);
            if (outcome is null) return ApiErrors.Problem(409, "sync_already_running", "A synchronization is already running");
            if (outcome.Status == "Failed") return ApiErrors.Problem(503, "sync_failed", "Synchronization failed");
            return Results.Ok(new AdminSyncResponse(outcome.SyncRunId.ToString(CultureInfo.InvariantCulture), outcome.Status, parsedMode.ToSourceValue()));
        }).WithName("TriggerScheduledSync").WithTags("Internal").ExcludeFromDescription()
            .WithSummary("Run one synchronization with a verified Scheduler identity")
            .Produces<AdminSyncResponse>().Produces<PublicApiProblem>(400, "application/problem+json")
            .Produces<PublicApiProblem>(401, "application/problem+json")
            .Produces<PublicApiProblem>(409, "application/problem+json")
            .Produces<PublicApiProblem>(429, "application/problem+json")
            .Produces<PublicApiProblem>(503, "application/problem+json");
    }

    private static bool TokenMatches(string? supplied, string expected)
    {
        if (string.IsNullOrEmpty(supplied) || string.IsNullOrEmpty(expected)) return false;
        var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(supplied));
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        return CryptographicOperations.FixedTimeEquals(suppliedHash, expectedHash);
    }
}
