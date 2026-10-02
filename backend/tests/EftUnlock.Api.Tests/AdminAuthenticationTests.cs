using System.Net;
using System.Net.Http.Json;
using EftUnlock.Api;
using EftUnlock.Infrastructure.Sync;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class AdminAuthenticationTests
{
    private const string Username = "test-owner";
    private const string Password = "test-password-value";
    private const string SessionSecret = "test-session-secret-with-at-least-thirty-two-bytes";
    private const string AdminToken = "test-admin-token-with-at-least-32-characters";
    private static readonly string PasswordHash = new PasswordHasher<AdminOperator>()
        .HashPassword(new AdminOperator(Username), Password);

    [Fact]
    public async Task ValidLoginAuthenticatesMeAndLogoutEndsSession()
    {
        await using var app = App(new FakeCoordinator { Outcome = new SyncOutcome(42, "Succeeded") });
        using var http = app.CreateClient();

        var session = await Login(http, Username, Password);
        Assert.Equal(Username, session.Username);
        Assert.True(session.ExpiresAt > DateTimeOffset.UtcNow.AddHours(7));

        using var me = await http.GetAsync("/api/admin/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.True(me.Headers.CacheControl!.NoStore);
        var refreshed = await me.Content.ReadFromJsonAsync<AdminSessionResponse>();
        Assert.Equal(Username, refreshed!.Username);

        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/api/admin/auth/logout");
        logoutRequest.Headers.Add(AdminAuthentication.AntiforgeryHeader, refreshed.CsrfToken);
        using var logout = await http.SendAsync(logoutRequest);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        using var afterLogout = await http.GetAsync("/api/admin/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task InvalidUsernameAndPasswordReturnTheSameGenericResponse()
    {
        await using var app = App(new FakeCoordinator());
        using var http = app.CreateClient();

        var wrongUser = await FailedLogin(http, "not-the-owner", Password);
        var wrongPassword = await FailedLogin(http, Username, "not-the-password");
        Assert.Equal(HttpStatusCode.Unauthorized, wrongUser.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(await wrongUser.Content.ReadAsStringAsync(), await wrongPassword.Content.ReadAsStringAsync());
        Assert.Contains("Invalid credentials", await wrongUser.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task UnauthenticatedAdminApisAreRejectedAndRegistrationDoesNotExist()
    {
        await using var app = App(new FakeCoordinator());
        using var http = app.CreateClient();

        using var me = await http.GetAsync("/api/admin/auth/me");
        using var sync = await http.PostAsync("/api/admin/sync?gameMode=regular", null);
        using var status = await http.GetAsync("/api/admin/status");
        using var preview = await http.PostAsJsonAsync("/api/admin/seasonal-wiki/preview", new { startUrl = "https://escapefromtarkov.fandom.com/wiki/Test" });
        using var import = await http.PostAsJsonAsync("/api/admin/seasonal-wiki/import", new { previewId = Guid.NewGuid() });
        using var setting = await http.GetAsync("/api/admin/settings/seasonal-questline");
        using var toggle = await http.PutAsJsonAsync("/api/admin/settings/seasonal-questline", new { enabled = true });
        using var register = await http.PostAsJsonAsync("/api/admin/auth/register", new { username = "x", password = "y" });
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, sync.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, status.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, preview.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, import.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, setting.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, toggle.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, register.StatusCode);
    }

    [Fact]
    public async Task SeasonalWikiMutationsRequireCsrfForAuthenticatedSession()
    {
        await using var app = App(new FakeCoordinator());
        using var http = app.CreateClient();
        await Login(http, Username, Password);

        using var preview = await http.PostAsJsonAsync("/api/admin/seasonal-wiki/preview", new
        {
            startUrl = "https://escapefromtarkov.fandom.com/wiki/Test"
        });
        using var import = await http.PostAsJsonAsync("/api/admin/seasonal-wiki/import", new { previewId = Guid.NewGuid() });
        using var toggle = await http.PutAsJsonAsync("/api/admin/settings/seasonal-questline", new { enabled = true });

        Assert.Equal(HttpStatusCode.BadRequest, preview.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, import.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, toggle.StatusCode);
        Assert.All(new[] { preview, import, toggle }, response =>
            Assert.Contains("invalid_csrf", response.Content.ReadAsStringAsync().GetAwaiter().GetResult()));
    }

    [Fact]
    public async Task AuthenticatedSeasonalWikiFlowHasItsOwnLimiterAndClearError()
    {
        await using var app = App(new FakeCoordinator(), seasonalLimit: 2);
        using var http = app.CreateClient();
        await Login(http, Username, Password);

        using var preview = await http.PostAsJsonAsync("/api/admin/seasonal-wiki/preview", new
        {
            startUrl = "https://escapefromtarkov.fandom.com/wiki/Test"
        });
        using var import = await http.PostAsJsonAsync("/api/admin/seasonal-wiki/import", new { previewId = Guid.NewGuid() });
        using var limited = await http.PostAsJsonAsync("/api/admin/seasonal-wiki/preview", new
        {
            startUrl = "https://escapefromtarkov.fandom.com/wiki/Test"
        });
        using var unrelatedAdmin = await http.PostAsync("/api/admin/sync?gameMode=regular", null);

        Assert.Equal(HttpStatusCode.BadRequest, preview.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, import.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Contains("seasonal_admin_rate_limit_exceeded", await limited.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, unrelatedAdmin.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedSessionCanSyncOnlyWithCsrfProtection()
    {
        var coordinator = new FakeCoordinator { Outcome = new SyncOutcome(42, "Succeeded") };
        await using var app = App(coordinator);
        using var http = app.CreateClient();
        var session = await Login(http, Username, Password);

        using var missingCsrf = await http.PostAsync("/api/admin/sync?gameMode=regular", null);
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
        Assert.Null(coordinator.Trigger);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/admin/sync?gameMode=regular");
        request.Headers.Add(AdminAuthentication.AntiforgeryHeader, session.CsrfToken);
        using var response = await http.SendAsync(request);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        Assert.Equal("manual", coordinator.Trigger);
    }

    [Fact]
    public async Task LoginAllowsFiveFailuresThenRateLimitsTheClient()
    {
        await using var app = App(new FakeCoordinator());
        using var http = app.CreateClient();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await FailedLogin(http, Username, "wrong-password");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        using var limited = await FailedLogin(http, Username, Password);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Contains("admin_login_rate_limited", await limited.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task LoginRequiresAntiforgeryToken()
    {
        await using var app = App(new FakeCoordinator());
        using var http = app.CreateClient();
        using var response = await http.PostAsJsonAsync("/api/admin/auth/login", new AdminLoginRequest(Username, Password));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid_csrf", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ProductionSessionCookieIsSecureHttpOnlyStrictAndHostOnly()
    {
        await using var app = ProductionApp(new FakeCoordinator());
        using var http = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://api.example.test") });
        using var response = await SendLogin(http, Username, Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith(AdminAuthentication.CookieName + "=", StringComparison.Ordinal));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProductionCsrfBootstrapWorksBehindTlsTerminationAndUsesASecureHostOnlyCookie()
    {
        await using var app = ProductionApp(new FakeCoordinator());
        using var http = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("http://api.example.test") });
        using var response = await http.GetAsync("/api/admin/auth/csrf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith(AdminAuthentication.CsrfCookieName + "=", StringComparison.Ordinal));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<AdminSessionResponse> Login(HttpClient http, string username, string password)
    {
        using var response = await SendLogin(http, username, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<AdminLoginResponse>();
        Assert.NotNull(login);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), value =>
            value.Contains(AdminAuthentication.CookieName, StringComparison.Ordinal) &&
            value.Contains("httponly", StringComparison.OrdinalIgnoreCase) &&
            value.Contains("samesite=strict", StringComparison.OrdinalIgnoreCase));
        var session = await http.GetFromJsonAsync<AdminSessionResponse>("/api/admin/auth/me");
        Assert.NotNull(session);
        return session;
    }

    private static Task<HttpResponseMessage> FailedLogin(HttpClient http, string username, string password) =>
        SendLogin(http, username, password);

    private static async Task<HttpResponseMessage> SendLogin(HttpClient http, string username, string password)
    {
        var csrf = await http.GetFromJsonAsync<AdminCsrfResponse>("/api/admin/auth/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/admin/auth/login")
        {
            Content = JsonContent.Create(new AdminLoginRequest(username, password))
        };
        request.Headers.Add(AdminAuthentication.AntiforgeryHeader, csrf!.CsrfToken);
        return await http.SendAsync(request);
    }

    private static WebApplicationFactory<Program> App(FakeCoordinator coordinator, int seasonalLimit = 20) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AdminAuth:Enabled"] = "true",
                ["AdminAuth:Username"] = Username,
                ["AdminAuth:PasswordHash"] = PasswordHash,
                ["AdminAuth:SessionSecret"] = SessionSecret,
                ["AdminAuth:LoginMaxFailedAttempts"] = "5",
                ["AdminAuth:LoginWindow"] = "00:15:00",
                ["AdminSync:Enabled"] = "true",
                ["AdminSync:Token"] = AdminToken,
                ["RateLimits:AdminPermitLimit"] = "20",
                ["RateLimits:AdminSeasonalPermitLimit"] = seasonalLimit.ToString(),
                ["ConnectionStrings:Postgres"] = "Host=127.0.0.1;Database=unused;Username=offline"
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISyncExecutionCoordinator>();
                services.AddSingleton<ISyncExecutionCoordinator>(coordinator);
            });
        });

    private static WebApplicationFactory<Program> ProductionApp(FakeCoordinator coordinator) =>
        App(coordinator).WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "Host=127.0.0.1;Database=unused;Username=offline",
                ["AllowedHosts"] = "api.example.test",
                ["SchedulerOidc:Audience"] = "https://api.example.test/api/internal/scheduled-sync",
                ["SchedulerOidc:ServiceAccountEmail"] = "scheduler@test.iam.gserviceaccount.com",
                ["SchedulerOidc:Subject"] = "123456789",
                ["TrustedClientIdentity:Host"] = "api.example.test",
                ["TrustedClientIdentity:ForwardingRuleIp"] = "198.51.100.10",
                ["TarkovJson:BaseUrl"] = "https://json.tarkov.dev/"
            }));
        });

    private sealed class FakeCoordinator : ISyncExecutionCoordinator
    {
        public SyncOutcome? Outcome { get; init; }
        public string? Trigger { get; private set; }
        public Task<SyncOutcome?> TryRunAsync(EftUnlock.Infrastructure.GameMode gameMode, string trigger, CancellationToken cancellationToken)
        {
            Trigger = trigger;
            return Task.FromResult(Outcome);
        }
    }
}
