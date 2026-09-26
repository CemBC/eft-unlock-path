using System.Net;
using System.Net.Http.Json;
using EftUnlock.Api;
using EftUnlock.Infrastructure;
using EftUnlock.Infrastructure.Sync;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class SchedulerOidcTests
{
    private const string Audience = "https://api.eftunlockpath.com/api/internal/scheduled-sync";
    private const string Email = "eft-unlock-scheduler@eft-unlock-path.iam.gserviceaccount.com";
    private const string Subject = "123456789012345678901";
    private const string ManualToken = "test-token-with-at-least-32-characters";

    [Fact]
    public async Task RejectsMissingAndMalformedTokensWithoutRunningSync()
    {
        var coordinator = new FakeCoordinator();
        await using var app = App(new FakeVerifier(), coordinator);
        using var http = app.CreateClient();
        using var missing = await http.PostAsync("/api/internal/scheduled-sync?gameMode=regular", null);
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        using var malformedRequest = Request("malformed", "regular");
        using var malformed = await http.SendAsync(malformedRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, malformed.StatusCode);
        using var manualTokenRequest = Request(null, "regular");
        manualTokenRequest.Headers.Add("X-Admin-Token", ManualToken);
        using var manualToken = await http.SendAsync(manualTokenRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, manualToken.StatusCode);
        Assert.Null(coordinator.Trigger);
    }

    [Theory]
    [InlineData("wrong-audience")]
    [InlineData("wrong-issuer")]
    [InlineData("wrong-email")]
    [InlineData("wrong-subject")]
    [InlineData("unverified-email")]
    [InlineData("expired")]
    public async Task RejectsUntrustedVerifiedClaims(string token)
    {
        var verifier = new FakeVerifier();
        var payload = ValidPayload();
        switch (token)
        {
            case "wrong-audience": payload.Audience = "https://other.example/api/internal/scheduled-sync"; break;
            case "wrong-issuer": payload.Issuer = "https://untrusted.example"; break;
            case "wrong-email": payload.Email = "other@eft-unlock-path.iam.gserviceaccount.com"; break;
            case "wrong-subject": payload.Subject = "999999999999999999999"; break;
            case "unverified-email": payload.EmailVerified = false; break;
            case "expired": payload.ExpirationTimeSeconds = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds(); break;
        }
        verifier.Payloads[token] = payload;
        var coordinator = new FakeCoordinator();
        await using var app = App(verifier, coordinator);
        using var http = app.CreateClient();
        using var request = Request(token, "regular");
        using var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(coordinator.Trigger);
    }

    [Fact]
    public async Task AuthorizedIdentityUsesExistingCoordinatorAndKeepsManualRoute()
    {
        var verifier = new FakeVerifier();
        verifier.Payloads["valid"] = ValidPayload();
        var coordinator = new FakeCoordinator();
        await using var app = App(verifier, coordinator);
        using var http = app.CreateClient();
        using var invalidModeRequest = Request("valid", "unknown");
        using var invalidMode = await http.SendAsync(invalidModeRequest);
        Assert.Equal(HttpStatusCode.BadRequest, invalidMode.StatusCode);
        Assert.Null(coordinator.Trigger);
        foreach (var mode in new[] { "regular", "pvp-season", "pve" })
        {
            using var request = Request("valid", mode);
            using var response = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("scheduled", coordinator.Trigger);
            Assert.Equal(mode, coordinator.Mode);
            Assert.Equal(mode, (await response.Content.ReadFromJsonAsync<AdminSyncResponse>())!.GameMode);
        }
        Assert.Equal(Audience, verifier.LastAudience);
        using var manualRequest = new HttpRequestMessage(HttpMethod.Post, "/api/admin/sync?gameMode=regular");
        manualRequest.Headers.Add("X-Admin-Token", ManualToken);
        using var manual = await http.SendAsync(manualRequest);
        Assert.Equal(HttpStatusCode.OK, manual.StatusCode);
        Assert.Equal("manual", coordinator.Trigger);
        using var live = await http.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        using var wrongMethod = await http.GetAsync("/api/internal/scheduled-sync?gameMode=regular");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);
    }

    [Fact]
    public async Task ScheduledLimitIsSeparateFromManualLimitAndRejectsBodies()
    {
        var verifier = new FakeVerifier();
        verifier.Payloads["valid"] = ValidPayload();
        var coordinator = new FakeCoordinator();
        await using var app = App(verifier, coordinator);
        using var http = app.CreateClient();
        using var rejectedBody = Request("valid", "regular");
        rejectedBody.Content = new StringContent("{}");
        using var bodyResponse = await http.SendAsync(rejectedBody);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, bodyResponse.StatusCode);
        for (var attempt = 0; attempt < 6; attempt++)
        {
            using var request = Request("valid", "regular");
            using var response = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        using var limitedRequest = Request("valid", "regular");
        using var limited = await http.SendAsync(limitedRequest);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        using var manualRequest = new HttpRequestMessage(HttpMethod.Post, "/api/admin/sync");
        manualRequest.Headers.Add("X-Admin-Token", ManualToken);
        using var manual = await http.SendAsync(manualRequest);
        Assert.Equal(HttpStatusCode.OK, manual.StatusCode);
    }

    private static HttpRequestMessage Request(string? token, string mode)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/internal/scheduled-sync?gameMode={mode}");
        if (token is not null) request.Headers.Authorization = new("Bearer", token);
        return request;
    }

    private static GoogleJsonWebSignature.Payload ValidPayload() => new()
    {
        Issuer = "https://accounts.google.com", Audience = Audience, Email = Email,
        EmailVerified = true, Subject = Subject,
        ExpirationTimeSeconds = DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds()
    };

    private static WebApplicationFactory<Program> App(FakeVerifier verifier, FakeCoordinator coordinator) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SchedulerOidc:Audience"] = Audience, ["SchedulerOidc:ServiceAccountEmail"] = Email,
                ["SchedulerOidc:Subject"] = Subject,
                ["AdminSync:Enabled"] = "true", ["AdminSync:Token"] = ManualToken
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IGoogleSchedulerTokenVerifier>();
                services.AddSingleton<IGoogleSchedulerTokenVerifier>(verifier);
                services.RemoveAll<ISyncExecutionCoordinator>();
                services.AddSingleton<ISyncExecutionCoordinator>(coordinator);
            });
        });

    private sealed class FakeVerifier : IGoogleSchedulerTokenVerifier
    {
        public Dictionary<string, GoogleJsonWebSignature.Payload> Payloads { get; } = [];
        public string? LastAudience { get; private set; }
        public Task<GoogleJsonWebSignature.Payload> VerifyAsync(string token, string audience)
        {
            LastAudience = audience;
            if (!Payloads.TryGetValue(token, out var payload)) throw new InvalidJwtException("Invalid test token");
            return Task.FromResult(payload);
        }
    }

    private sealed class FakeCoordinator : ISyncExecutionCoordinator
    {
        public string? Trigger { get; private set; }
        public string? Mode { get; private set; }
        public Task<SyncOutcome?> TryRunAsync(GameMode gameMode, string trigger, CancellationToken cancellationToken)
        {
            Trigger = trigger; Mode = gameMode.ToSourceValue();
            return Task.FromResult<SyncOutcome?>(new SyncOutcome(42, "Unchanged"));
        }
    }
}
