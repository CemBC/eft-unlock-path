using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace EftUnlock.Api;

public sealed class DatabaseOptions
{
    public int CommandTimeoutSeconds { get; set; } = 30;
    public bool ApplyMigrations { get; set; }
    public bool IsValid() => CommandTimeoutSeconds is >= 5 and <= 120;
}

public sealed class SyncScheduleOptions
{
    public bool Enabled { get; set; }
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(24);
    public TimeSpan InitialDelay { get; set; } = TimeSpan.FromSeconds(30);
    public bool IsValid() => Interval >= TimeSpan.FromMinutes(1) && Interval <= TimeSpan.FromDays(7)
        && InitialDelay >= TimeSpan.Zero && InitialDelay <= TimeSpan.FromHours(1);
}

public sealed class AdminSyncOptions
{
    public bool Enabled { get; set; }
    public string Token { get; set; } = "";
}

public sealed class SchedulerOidcOptions
{
    public string Audience { get; set; } = "";
    public string ServiceAccountEmail { get; set; } = "";
    public string Subject { get; set; } = "";
    public bool IsValid() => Uri.TryCreate(Audience, UriKind.Absolute, out var audience)
        && audience.Scheme == Uri.UriSchemeHttps && audience.UserInfo.Length == 0
        && audience.Query.Length == 0 && audience.Fragment.Length == 0
        && audience.AbsolutePath == "/api/internal/scheduled-sync"
        && ServiceAccountEmail.EndsWith(".iam.gserviceaccount.com", StringComparison.Ordinal)
        && Subject.Length > 0 && Subject.All(char.IsAsciiDigit);
}

public sealed class ApiRateLimitOptions
{
    public int PublicPermitLimit { get; set; } = 120;
    public TimeSpan PublicWindow { get; set; } = TimeSpan.FromMinutes(1);
    public int ExpensivePermitLimit { get; set; } = 30;
    public TimeSpan ExpensiveWindow { get; set; } = TimeSpan.FromMinutes(1);
    public int AdminPermitLimit { get; set; } = 2;
    public TimeSpan AdminWindow { get; set; } = TimeSpan.FromMinutes(5);
    public int AdminSeasonalPermitLimit { get; set; } = 20;
    public TimeSpan AdminSeasonalWindow { get; set; } = TimeSpan.FromMinutes(1);
    public bool IsValid() => PublicPermitLimit is >= 10 and <= 10_000 && PublicWindow >= TimeSpan.FromSeconds(10) && PublicWindow <= TimeSpan.FromHours(1)
        && ExpensivePermitLimit is >= 1 and <= 1_000
        && ExpensiveWindow >= TimeSpan.FromSeconds(10) && ExpensiveWindow <= TimeSpan.FromHours(1)
        && AdminPermitLimit is >= 1 and <= 100 && AdminWindow >= TimeSpan.FromSeconds(10) && AdminWindow <= TimeSpan.FromHours(24)
        && AdminSeasonalPermitLimit is >= 1 and <= 100 && AdminSeasonalWindow >= TimeSpan.FromSeconds(10) && AdminSeasonalWindow <= TimeSpan.FromHours(24);
}

public sealed class ProxyOptions
{
    public bool Enabled { get; set; }
    public bool RedirectHttps { get; set; }
    public string[] KnownProxies { get; set; } = [];
}

public static class ProductionConfiguration
{
    public static void Validate(WebApplication app)
    {
        if (!app.Environment.IsProduction()) return;
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Postgres"))) missing.Add("ConnectionStrings:Postgres");
        if (string.IsNullOrWhiteSpace(app.Configuration["AllowedHosts"])) missing.Add("AllowedHosts");
        var admin = app.Configuration.GetSection("AdminSync").Get<AdminSyncOptions>() ?? new();
        if (!admin.Enabled) missing.Add("AdminSync:Enabled");
        if (admin.Token.Length < 32) missing.Add("AdminSync:Token (minimum 32 characters)");
        var adminAuth = app.Configuration.GetSection("AdminAuth").Get<AdminAuthOptions>() ?? new();
        if (!adminAuth.Enabled || !adminAuth.IsConfigured())
            missing.Add("AdminAuth:Enabled, Username, PasswordHash, SessionSecret");
        var scheduler = app.Configuration.GetSection("SchedulerOidc").Get<SchedulerOidcOptions>() ?? new();
        if (!scheduler.IsValid()) missing.Add("SchedulerOidc:Audience, ServiceAccountEmail, Subject");
        if (app.Configuration["TarkovJson:BaseUrl"]?.TrimEnd('/') != "https://json.tarkov.dev")
            missing.Add("TarkovJson:BaseUrl (must be https://json.tarkov.dev)");
        if (!(app.Configuration.GetSection("TrustedClientIdentity").Get<TrustedClientIdentityOptions>() ?? new()).IsValid())
            missing.Add("TrustedClientIdentity:Host, ForwardingRuleIp");
        if (missing.Count > 0)
            throw new InvalidOperationException("Production configuration is incomplete: " + string.Join(", ", missing) + ".");
    }

    public static void ConfigureForwarding(WebApplicationBuilder builder)
    {
        var proxy = builder.Configuration.GetSection("Proxy").Get<ProxyOptions>() ?? new();
        if (!proxy.Enabled) return;
        if (proxy.KnownProxies.Length == 0) throw new InvalidOperationException("Proxy:KnownProxies is required when forwarded headers are enabled.");
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var value in proxy.KnownProxies)
                if (IPAddress.TryParse(value, out var address)) options.KnownProxies.Add(address);
                else throw new OptionsValidationException(nameof(ProxyOptions), typeof(ProxyOptions), [$"Invalid known proxy IP: {value}"]);
        });
    }
}
