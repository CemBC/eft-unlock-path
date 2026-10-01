using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using EftUnlock.Api;
using EftUnlock.Infrastructure.Sync;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Identity;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class ProductionHardeningTests
{
    private const string Token = "test-token-with-at-least-32-characters";
    private const string AdminUsername = "test-owner";
    private const string AdminSessionSecret = "test-session-secret-with-at-least-thirty-two-bytes";
    private static readonly string AdminPasswordHash = new PasswordHasher<AdminOperator>()
        .HashPassword(new AdminOperator(AdminUsername), "test-password-value");

    [Fact]
    public void ProductionRejectsMissingRequiredConfiguration()
    {
        using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "", ["AllowedHosts"] = "", ["AdminSync:Token"] = ""
            }));
        });
        var error = Assert.ThrowsAny<Exception>(() => app.CreateClient());
        Assert.Contains("Production configuration is incomplete", error.ToString());
        Assert.DoesNotContain("Password=", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProductionRejectsUntrustedUpstreamBase()
    {
        using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "Host=127.0.0.1;Database=unused;Username=offline",
                ["AllowedHosts"] = "localhost", ["AdminSync:Enabled"] = "true", ["AdminSync:Token"] = Token,
                ["TarkovJson:BaseUrl"] = "https://untrusted.example/"
            }));
        });
        var error = Assert.ThrowsAny<Exception>(() => app.CreateClient());
        Assert.Contains("TarkovJson:BaseUrl", error.ToString());
        Assert.DoesNotContain(Token, error.ToString());
    }

    [Fact]
    public async Task AdminSyncRequiresTokenAndReportsSafeOutcomes()
    {
        var coordinator = new FakeCoordinator { Outcome = new SyncOutcome(42, "Succeeded") };
        await using var app = App(coordinator);
        using var http = app.CreateClient();

        using var missing = await http.PostAsync("/api/admin/sync", null);
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.DoesNotContain(Token, await missing.Content.ReadAsStringAsync());

        using var wrongRequest = new HttpRequestMessage(HttpMethod.Post, "/api/admin/sync");
        wrongRequest.Headers.Add("X-Admin-Token", "wrong-token");
        using var wrong = await http.SendAsync(wrongRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.DoesNotContain(Token, await wrong.Content.ReadAsStringAsync());

        using var invalidModeRequest = new HttpRequestMessage(HttpMethod.Post, "/api/admin/sync?gameMode=unknown");
        invalidModeRequest.Headers.Add("X-Admin-Token", Token);
        using var invalidMode = await http.SendAsync(invalidModeRequest);
        Assert.Equal(HttpStatusCode.BadRequest, invalidMode.StatusCode);
        Assert.Null(coordinator.Trigger);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/admin/sync");
        request.Headers.Add("X-Admin-Token", Token);
        using var success = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        var body = await success.Content.ReadFromJsonAsync<AdminSyncResponse>();
        Assert.Equal("42", body!.SyncRunId); Assert.Equal("Succeeded", body.Status); Assert.Equal("manual", coordinator.Trigger);
    }

    [Fact]
    public async Task AdminSyncRejectsConcurrentAndSanitizesFailure()
    {
        foreach (var (outcome, status, code) in new[]
        {
            ((SyncOutcome?)null, HttpStatusCode.Conflict, "sync_already_running"),
            (new SyncOutcome(9, "Failed"), HttpStatusCode.ServiceUnavailable, "sync_failed")
        })
        {
            await using var app = App(new FakeCoordinator { Outcome = outcome });
            using var http = app.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/admin/sync");
            request.Headers.Add("X-Admin-Token", Token);
            using var response = await http.SendAsync(request);
            Assert.Equal(status, response.StatusCode);
            Assert.Contains($"\"code\":\"{code}\"", await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task SecurityHeadersAndRateLimitAreAppliedWithoutAffectingLiveness()
    {
        await using var app = OfflineApp(new Dictionary<string, string?> { ["RateLimits:PublicPermitLimit"] = "10" });
        using var http = app.CreateClient();
        using var live = await http.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("nosniff", Assert.Single(live.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", Assert.Single(live.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("DENY", Assert.Single(live.Headers.GetValues("X-Frame-Options")));
        Assert.False(live.Headers.Contains("Strict-Transport-Security"));
        for (var i = 0; i < 10; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/items?gameMode=invalid");
            request.Headers.Add("X-Forwarded-For", $"192.0.2.{i + 1}");
            using var response = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        using var limited = await http.GetAsync("/api/items?gameMode=invalid");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Contains("rate_limit_exceeded", await limited.Content.ReadAsStringAsync());
        Assert.True(int.Parse(Assert.Single(limited.Headers.GetValues("Retry-After"))) >= 1);
        Assert.Equal("Healthy", await http.GetStringAsync("/health/live"));
    }

    [Fact]
    public async Task ProductionEmitsHstsBehindEdgeTlsOnAnInternalHttpRequest()
    {
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "Host=127.0.0.1;Database=unused;Username=offline",
                ["AllowedHosts"] = "localhost",
                ["AdminSync:Enabled"] = "true",
                ["AdminSync:Token"] = Token,
                ["AdminAuth:Enabled"] = "true", ["AdminAuth:Username"] = AdminUsername,
                ["AdminAuth:PasswordHash"] = AdminPasswordHash, ["AdminAuth:SessionSecret"] = AdminSessionSecret,
                ["SchedulerOidc:Audience"] = "https://api.eftunlockpath.com/api/internal/scheduled-sync",
                ["SchedulerOidc:ServiceAccountEmail"] = "scheduler@test.iam.gserviceaccount.com",
                ["SchedulerOidc:Subject"] = "123456789",
                ["TarkovJson:BaseUrl"] = "https://json.tarkov.dev/"
            }));
        });
        using var http = app.CreateClient();
        using var response = await http.GetAsync("http://localhost/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("max-age=31536000", Assert.Single(response.Headers.GetValues("Strict-Transport-Security")));
    }

    [Fact]
    public async Task ExpensiveGraphPolicyIsStricterThanPublicReadPolicy()
    {
        await using var app = OfflineApp(new Dictionary<string, string?>
        {
            ["RateLimits:PublicPermitLimit"] = "10", ["RateLimits:ExpensivePermitLimit"] = "2"
        });
        using var http = app.CreateClient();
        for (var i = 0; i < 2; i++)
        {
            using var graph = await http.GetAsync("/api/items/1/acquisition-path?methodId=invalid");
            Assert.Equal(HttpStatusCode.BadRequest, graph.StatusCode);
        }
        using var limited = await http.GetAsync("/api/items/1/acquisition-path?methodId=invalid");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        using var otherGraph = await http.GetAsync("/api/items/1/unlock-path?gameMode=invalid");
        Assert.Equal(HttpStatusCode.TooManyRequests, otherGraph.StatusCode);
        using var publicRead = await http.GetAsync("/api/items?gameMode=invalid");
        Assert.Equal(HttpStatusCode.BadRequest, publicRead.StatusCode);
    }

    [Fact]
    public async Task DirectClientIpPartitionsAreIndependent()
    {
        await using var app = OfflineApp(new Dictionary<string, string?> { ["RateLimits:PublicPermitLimit"] = "10" }, partitionByTestIp: true);
        using var http = app.CreateClient();
        async Task<HttpStatusCode> Send(string ip)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/items?gameMode=invalid");
            request.Headers.Add("X-Test-Remote-IP", ip);
            using var response = await http.SendAsync(request);
            return response.StatusCode;
        }
        for (var i = 0; i < 10; i++) Assert.Equal(HttpStatusCode.BadRequest, await Send("192.0.2.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Send("192.0.2.1"));
        Assert.Equal(HttpStatusCode.BadRequest, await Send("192.0.2.2"));
    }

    [Fact]
    public async Task TrustedLoadBalancerSuffixPartitionsClientsAndIgnoresSpoofedPrefixes()
    {
        await using var app = TrustedProductionApp();
        using var http = app.CreateClient();
        async Task<HttpStatusCode> Send(string host, string chain)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://{host}/api/items?gameMode=invalid");
            request.Headers.Add("X-Forwarded-For", chain);
            using var response = await http.SendAsync(request);
            return response.StatusCode;
        }

        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.BadRequest, await Send("api.example.test", $"192.0.2.{i + 1}, 203.0.113.1, 198.51.100.10"));
        Assert.Equal(HttpStatusCode.TooManyRequests,
            await Send("api.example.test", "192.0.2.200, 203.0.113.1, 198.51.100.10"));
        Assert.Equal(HttpStatusCode.BadRequest, await Send("api.example.test", "203.0.113.2, 198.51.100.10"));

        // A forged forwarding-rule address outside the verified rightmost pair cannot
        // choose a client partition. A direct run.app host cannot use the pair either.
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.BadRequest,
                await Send("api.example.test", $"192.0.2.{i + 1}, 198.51.100.10, 203.0.113.3"));
        Assert.Equal(HttpStatusCode.TooManyRequests,
            await Send("api.example.test", "192.0.2.250, 198.51.100.10, 203.0.113.3"));
        Assert.Equal(HttpStatusCode.TooManyRequests,
            await Send("api-direct.run.app", "203.0.113.4, 198.51.100.10"));
    }

    [Fact]
    public async Task TrustedIdentityPreservesProductionSecurityBehavior()
    {
        await using var app = TrustedProductionApp();
        using var http = app.CreateClient();
        using var live = await http.GetAsync("http://api.example.test/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("max-age=31536000", Assert.Single(live.Headers.GetValues("Strict-Transport-Security")));

        using var allowed = new HttpRequestMessage(HttpMethod.Get, "http://api.example.test/health/live");
        allowed.Headers.Add("Origin", "https://frontend.example.test");
        using var allowedResponse = await http.SendAsync(allowed);
        Assert.Equal("https://frontend.example.test", Assert.Single(allowedResponse.Headers.GetValues("Access-Control-Allow-Origin")));
        using var disallowed = new HttpRequestMessage(HttpMethod.Get, "http://api.example.test/health/live");
        disallowed.Headers.Add("Origin", "https://unknown.example.test");
        using var disallowedResponse = await http.SendAsync(disallowed);
        Assert.False(disallowedResponse.Headers.Contains("Access-Control-Allow-Origin"));

        using var wrongHost = await http.GetAsync("http://unknown.example.test/health/live");
        Assert.Equal(HttpStatusCode.BadRequest, wrongHost.StatusCode);
        using var admin = await http.PostAsync("http://api.example.test/api/admin/sync", null);
        Assert.Equal(HttpStatusCode.Unauthorized, admin.StatusCode);
        using var scheduled = await http.PostAsync("http://api.example.test/api/internal/scheduled-sync", null);
        Assert.Equal(HttpStatusCode.Unauthorized, scheduled.StatusCode);
    }

    [Fact]
    public async Task AdminSyncHasDedicatedLimitAndRejectsBodies()
    {
        var coordinator = new FakeCoordinator { Outcome = new SyncOutcome(7, "Succeeded") };
        await using var app = App(coordinator, adminLimit: 2);
        using var http = app.CreateClient();
        using var bodyRequest = new HttpRequestMessage(HttpMethod.Post, "/api/admin/sync") { Content = new StringContent("{}") };
        bodyRequest.Headers.Add("X-Admin-Token", Token);
        using var bodyResponse = await http.SendAsync(bodyRequest);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, bodyResponse.StatusCode);
        Assert.Null(coordinator.Trigger);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/admin/sync");
        request.Headers.Add("X-Admin-Token", Token);
        using var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var limitedRequest = new HttpRequestMessage(HttpMethod.Post, "/api/admin/sync");
        limitedRequest.Headers.Add("X-Admin-Token", Token);
        using var limited = await http.SendAsync(limitedRequest);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task SearchAndPaginationBoundsRejectBadInputBeforeDatabaseAccess()
    {
        await using var app = OfflineApp();
        using var http = app.CreateClient();
        foreach (var url in new[]
        {
            "/api/items?search=" + new string('x', 101),
            "/api/items?search=a+b+c+d+e+f+g+h+i+j+k+l+m",
            "/api/items?page=0", "/api/items?page=-1", "/api/items?page=101",
            "/api/items?pageSize=0", "/api/items?pageSize=-1", "/api/items?pageSize=1000000",
            "/api/items?limit=20&pageSize=20", "/api/items?gameMode=unknown",
            "/health/ready?gameMode=unknown"
        })
        {
            using var response = await http.GetAsync(url);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        using var oversized = new HttpRequestMessage(HttpMethod.Get, "/api/items")
        { Content = new StringContent(new string('x', 16 * 1024 + 1)) };
        using var tooLarge = await http.SendAsync(oversized);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
    }

    [Fact]
    public async Task UnexpectedErrorsRemainGenericAndDoNotReflectSecretHeaders()
    {
        await using var app = new WebApplicationFactory<Program>();
        using var http = app.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/items");
        request.Headers.Add("X-Admin-Token", Token);
        using var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("internal_error", body);
        Assert.DoesNotContain(Token, body);
        Assert.DoesNotContain("ConnectionStrings", body);
        Assert.DoesNotContain("System.", body);
    }

    [Fact]
    public async Task DevelopmentCorsAllowsLocalFrontendButNotUnknownOrigins()
    {
        await using var app = new WebApplicationFactory<Program>();
        using var http = app.CreateClient();
        using var allowed = new HttpRequestMessage(HttpMethod.Options, "/api/items");
        allowed.Headers.Add("Origin", "http://localhost:5173");
        allowed.Headers.Add("Access-Control-Request-Method", "GET");
        allowed.Headers.Add("Access-Control-Request-Headers", "Accept");
        using var accepted = await http.SendAsync(allowed);
        Assert.Equal("http://localhost:5173", Assert.Single(accepted.Headers.GetValues("Access-Control-Allow-Origin")));
        using var rejected = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        rejected.Headers.Add("Origin", "https://unlisted.example");
        using var response = await http.SendAsync(rejected);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task SchedulerRunsWithoutBlockingStartupAndStopsCleanly()
    {
        var coordinator = new FakeCoordinator { Outcome = new SyncOutcome(1, "Unchanged") };
        var service = new ScheduledSyncService(coordinator, Options.Create(new SyncScheduleOptions
        {
            Enabled = true, InitialDelay = TimeSpan.Zero, Interval = TimeSpan.FromMinutes(1)
        }), NullLogger<ScheduledSyncService>.Instance);
        await service.StartAsync(CancellationToken.None);
        await coordinator.Called.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await service.StopAsync(CancellationToken.None);
        Assert.Equal("scheduled", coordinator.Trigger);
    }

    private static WebApplicationFactory<Program> App(FakeCoordinator coordinator, int adminLimit = 100) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AdminSync:Enabled"] = "true", ["AdminSync:Token"] = Token, ["RateLimits:AdminPermitLimit"] = adminLimit.ToString()
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISyncExecutionCoordinator>();
                services.AddSingleton<ISyncExecutionCoordinator>(coordinator);
            });
        });

    private static WebApplicationFactory<Program> OfflineApp(Dictionary<string, string?>? settings = null, bool partitionByTestIp = false) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var values = settings ?? [];
                values["ConnectionStrings:Postgres"] = "Host=127.0.0.1;Database=unused;Username=offline";
                config.AddInMemoryCollection(values);
            });
            if (partitionByTestIp) builder.ConfigureServices(services => services.AddTransient<IStartupFilter, TestClientIpFilter>());
        });

    private static WebApplicationFactory<Program> TrustedProductionApp() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "Host=127.0.0.1;Database=unused;Username=offline",
                ["AllowedHosts"] = "api.example.test;api-direct.run.app",
                ["AdminSync:Enabled"] = "true", ["AdminSync:Token"] = Token,
                ["AdminAuth:Enabled"] = "true", ["AdminAuth:Username"] = AdminUsername,
                ["AdminAuth:PasswordHash"] = AdminPasswordHash, ["AdminAuth:SessionSecret"] = AdminSessionSecret,
                ["SchedulerOidc:Audience"] = "https://api.example.test/api/internal/scheduled-sync",
                ["SchedulerOidc:ServiceAccountEmail"] = "scheduler@test.iam.gserviceaccount.com",
                ["SchedulerOidc:Subject"] = "123456789",
                ["Cors:AllowedOrigins:0"] = "https://frontend.example.test",
                ["TrustedClientIdentity:Host"] = "api.example.test",
                ["TrustedClientIdentity:ForwardingRuleIp"] = "198.51.100.10",
                ["RateLimits:PublicPermitLimit"] = "10",
                ["TarkovJson:BaseUrl"] = "https://json.tarkov.dev/"
            }));
        });

    // Test-host only: set the actual connection IP before production middleware runs.
    private sealed class TestClientIpFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, continuation) =>
            {
                if (IPAddress.TryParse(context.Request.Headers["X-Test-Remote-IP"], out var address))
                    context.Connection.RemoteIpAddress = address;
                return continuation(context);
            });
            next(app);
        };
    }

    private sealed class FakeCoordinator : ISyncExecutionCoordinator
    {
        public SyncOutcome? Outcome { get; init; }
        public string? Trigger { get; private set; }
        public TaskCompletionSource Called { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<SyncOutcome?> TryRunAsync(EftUnlock.Infrastructure.GameMode gameMode, string trigger, CancellationToken cancellationToken)
        {
            Trigger = trigger; Called.TrySetResult(); return Task.FromResult(Outcome);
        }
    }
}
