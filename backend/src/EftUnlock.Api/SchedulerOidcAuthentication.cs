using System.Threading.RateLimiting;
using Google.Apis.Auth;
using Microsoft.Extensions.Options;

namespace EftUnlock.Api;

public interface IGoogleSchedulerTokenVerifier
{
    Task<GoogleJsonWebSignature.Payload> VerifyAsync(string token, string audience);
}

public sealed class GoogleSchedulerTokenVerifier : IGoogleSchedulerTokenVerifier
{
    public Task<GoogleJsonWebSignature.Payload> VerifyAsync(string token, string audience) =>
        GoogleJsonWebSignature.ValidateAsync(token, new GoogleJsonWebSignature.ValidationSettings
        {
            Audience = [audience], ExpirationTimeClockTolerance = TimeSpan.Zero
        });
}

public sealed class SchedulerOidcAuthenticator(IGoogleSchedulerTokenVerifier verifier, IOptions<SchedulerOidcOptions> options,
    TimeProvider clock)
{
    public async Task<bool> IsAuthorizedAsync(string authorization)
    {
        if (!authorization.StartsWith("Bearer ", StringComparison.Ordinal) || authorization.Length <= 7 ||
            authorization.Length > 8192 || authorization.AsSpan(7).Contains(' ')) return false;
        var settings = options.Value;
        if (!settings.IsValid()) return false;
        GoogleJsonWebSignature.Payload payload;
        try { payload = await verifier.VerifyAsync(authorization[7..], settings.Audience); }
        catch (InvalidJwtException) { return false; }
        catch (ArgumentException) { return false; }
        return payload.Issuer == "https://accounts.google.com"
            && payload.Audience is string audience && string.Equals(audience, settings.Audience, StringComparison.Ordinal)
            && payload.EmailVerified
            && string.Equals(payload.Email, settings.ServiceAccountEmail, StringComparison.Ordinal)
            && string.Equals(payload.Subject, settings.Subject, StringComparison.Ordinal)
            && payload.ExpirationTimeSeconds is long expiry
            && expiry > clock.GetUtcNow().ToUnixTimeSeconds();
    }
}

public sealed class SchedulerSyncRateLimiter : IDisposable
{
    // Three daily jobs fit within one 15-minute window; three extra permits allow
    // controlled operations without sharing the manual endpoint's client-IP quota.
    private readonly FixedWindowRateLimiter limiter = new(new FixedWindowRateLimiterOptions
    {
        PermitLimit = 6, Window = TimeSpan.FromMinutes(15), QueueLimit = 0, AutoReplenishment = true
    });

    public RateLimitLease TryAcquire() => limiter.AttemptAcquire();
    public void Dispose() => limiter.Dispose();
}
