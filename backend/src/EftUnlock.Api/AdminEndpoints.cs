using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using EftUnlock.Infrastructure;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EftUnlock.Api;

public sealed record AdminLoginRequest(string Username, string Password);
public sealed record AdminCsrfResponse(string CsrfToken);
public sealed record AdminLoginResponse(string Username, DateTimeOffset ExpiresAt);
public sealed record AdminSessionResponse(string Username, DateTimeOffset ExpiresAt, string CsrfToken);
public sealed record AdminSyncRunResponse(string SyncRunId, string GameMode, string Status, DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt, double? DurationSeconds);
public sealed record AdminModeSyncStatus(string GameMode, DateTimeOffset? LatestSuccessfulSyncAt, string? LatestStatus,
    AdminSyncRunResponse? LatestRun);
public sealed record AdminStatusResponse(DateTimeOffset GeneratedAt, IReadOnlyList<AdminModeSyncStatus> Modes,
    IReadOnlyList<AdminSyncRunResponse> RecentRuns);

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this WebApplication app)
    {
        app.MapGet("/api/admin/auth/csrf", (HttpContext context, IOptions<AdminAuthOptions> options) =>
        {
            var token = AdminAuthentication.IssueCsrfToken(app, context,
                DateTimeOffset.UtcNow.Add(options.Value.SessionLifetime));
            return Results.Ok(new AdminCsrfResponse(token));
        }).WithName("AdminCsrf").WithTags("Admin").ExcludeFromDescription().WithSummary("Issue a CSRF token for admin login")
            .RequireRateLimiting(PublicApiConfiguration.PublicRateLimitPolicy)
            .Produces<AdminCsrfResponse>().Produces<PublicApiProblem>(429, "application/problem+json");

        app.MapPost("/api/admin/auth/login", (AdminLoginRequest request, HttpContext context,
            IOptions<AdminAuthOptions> options, PasswordHasher<AdminOperator> hasher,
            AdminSessionTokenService tokens, AdminLoginRateLimiter limiter) =>
        {
            var settings = options.Value;
            if (!settings.Enabled) return ApiErrors.Problem(404, "admin_auth_disabled", "Admin authentication is disabled");
            if (AdminAuthentication.ValidateAntiforgery(context) is { } csrfFailure) return csrfFailure;
            if (limiter.IsBlocked(context))
                return ApiErrors.Problem(429, "admin_login_rate_limited", "Too many login attempts");

            var admin = new AdminOperator(settings.Username);
            var usernameMatches = FixedTimeEquals(request.Username ?? "", settings.Username);
            var passwordMatches = hasher.VerifyHashedPassword(admin, settings.PasswordHash, request.Password ?? "") != PasswordVerificationResult.Failed;
            if (!usernameMatches || !passwordMatches)
            {
                limiter.RecordFailure(context);
                return ApiErrors.Problem(401, "invalid_credentials", "Invalid credentials");
            }

            limiter.Reset(context);
            var session = tokens.Create(settings.Username);
            context.Response.Cookies.Append(AdminAuthentication.CookieName, session.Token,
                AdminAuthentication.SessionCookie(app, session.ExpiresAt));
            return Results.Ok(new AdminLoginResponse(settings.Username, session.ExpiresAt));
        }).WithName("AdminLogin").WithTags("Admin").ExcludeFromDescription().WithSummary("Authenticate the configured single administrator")
            .Accepts<AdminLoginRequest>("application/json").Produces<AdminLoginResponse>()
            .Produces<PublicApiProblem>(400, "application/problem+json").Produces<PublicApiProblem>(401, "application/problem+json")
            .Produces<PublicApiProblem>(404, "application/problem+json").Produces<PublicApiProblem>(429, "application/problem+json");

        app.MapGet("/api/admin/auth/me", (ClaimsPrincipal principal, HttpContext context,
            IOptions<AdminAuthOptions> options) =>
        {
            var username = principal.FindFirstValue(JwtRegisteredClaimNames.UniqueName) ?? options.Value.Username;
            var expiresAt = DateTimeOffset.FromUnixTimeSeconds(long.Parse(principal.FindFirstValue(JwtRegisteredClaimNames.Exp)!));
            var csrfToken = AdminAuthentication.IssueCsrfToken(app, context, expiresAt);
            return Results.Ok(new AdminSessionResponse(username, expiresAt, csrfToken));
        }).WithName("AdminMe").WithTags("Admin").ExcludeFromDescription().WithSummary("Return the current administrator session")
            .RequireAuthorization(AdminAuthentication.Policy).Produces<AdminSessionResponse>()
            .Produces<PublicApiProblem>(401, "application/problem+json");

        app.MapPost("/api/admin/auth/logout", (HttpContext context) =>
        {
            if (AdminAuthentication.ValidateAntiforgery(context) is { } csrfFailure) return csrfFailure;
            context.Response.Cookies.Delete(AdminAuthentication.CookieName, AdminAuthentication.SessionCookie(app));
            AdminAuthentication.DeleteCsrfCookie(app, context);
            return Results.NoContent();
        }).WithName("AdminLogout").WithTags("Admin").ExcludeFromDescription().WithSummary("End the current administrator session")
            .RequireAuthorization(AdminAuthentication.Policy).Produces(204)
            .Produces<PublicApiProblem>(400, "application/problem+json").Produces<PublicApiProblem>(401, "application/problem+json");

        app.MapGet("/api/admin/status", async (UnlockDbContext db, TimeProvider timeProvider, CancellationToken ct) =>
        {
            var recentRows = await db.SyncRuns.AsNoTracking().OrderByDescending(run => run.Id).Take(12).ToListAsync(ct);
            var recent = recentRows.Select(ToResponse).ToArray();
            var modes = new List<AdminModeSyncStatus>(GameModes.All.Count());
            foreach (var gameMode in GameModes.All)
            {
                var mode = gameMode.ToSourceValue();
                var latestRow = await db.SyncRuns.AsNoTracking().Where(run => run.GameMode == mode).OrderByDescending(run => run.Id)
                    .FirstOrDefaultAsync(ct);
                var latest = latestRow is null ? null : ToResponse(latestRow);
                var latestSuccess = await db.SyncRuns.AsNoTracking()
                    .Where(run => run.GameMode == mode && (run.Status == "Succeeded" || run.Status == "Unchanged"))
                    .OrderByDescending(run => run.Id).Select(run => run.FinishedAt).FirstOrDefaultAsync(ct);
                modes.Add(new(mode, latestSuccess, latest?.Status, latest));
            }
            return Results.Ok(new AdminStatusResponse(timeProvider.GetUtcNow(), modes, recent));
        }).WithName("AdminStatus").WithTags("Admin").ExcludeFromDescription().WithSummary("Return recent synchronization status")
            .RequireAuthorization(AdminAuthentication.Policy).Produces<AdminStatusResponse>()
            .Produces<PublicApiProblem>(401, "application/problem+json").Produces<PublicApiProblem>(500, "application/problem+json");
    }

    private static bool FixedTimeEquals(string supplied, string expected)
    {
        var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(supplied));
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        return CryptographicOperations.FixedTimeEquals(suppliedHash, expectedHash);
    }

    private static AdminSyncRunResponse ToResponse(SyncRun run) => new(run.Id.ToString(), run.GameMode, run.Status,
        run.StartedAt, run.FinishedAt, run.FinishedAt is null ? null : (run.FinishedAt.Value - run.StartedAt).TotalSeconds);
}
