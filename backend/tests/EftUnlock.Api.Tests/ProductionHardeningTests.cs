using System.Net;
using System.Net.Http.Json;
using EftUnlock.Api;
using EftUnlock.Infrastructure.Sync;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class ProductionHardeningTests
{
    private const string Token = "test-token-with-at-least-32-characters";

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
    public async Task AdminSyncRequiresTokenAndReportsSafeOutcomes()
    {
        var coordinator = new FakeCoordinator { Outcome = new SyncOutcome(42, "Succeeded") };
        await using var app = App(coordinator);
        using var http = app.CreateClient();

        using var missing = await http.PostAsync("/api/admin/sync", null);
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.DoesNotContain(Token, await missing.Content.ReadAsStringAsync());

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
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimits:PublicPermitLimit"] = "10" })));
        using var http = app.CreateClient();
        using var live = await http.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("nosniff", Assert.Single(live.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", Assert.Single(live.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("DENY", Assert.Single(live.Headers.GetValues("X-Frame-Options")));
        for (var i = 0; i < 10; i++) using (await http.GetAsync("/api/items?search=test")) { }
        using var limited = await http.GetAsync("/api/items?search=test");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Contains("rate_limit_exceeded", await limited.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", await http.GetStringAsync("/health/live"));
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

    private static WebApplicationFactory<Program> App(FakeCoordinator coordinator) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AdminSync:Enabled"] = "true", ["AdminSync:Token"] = Token, ["RateLimits:AdminPermitLimit"] = "100"
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISyncExecutionCoordinator>();
                services.AddSingleton<ISyncExecutionCoordinator>(coordinator);
            });
        });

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
