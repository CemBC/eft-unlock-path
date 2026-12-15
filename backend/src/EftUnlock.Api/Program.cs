using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;
using EftUnlock.Api;
using EftUnlock.Infrastructure.Queries;
using EftUnlock.Infrastructure.SeasonalWiki;
using Microsoft.AspNetCore.HttpOverrides;
using System.Globalization;

if (AdminPasswordHashCommand.TryRun(args)) return;

var builder = WebApplication.CreateBuilder(args);
AdminAuthentication.ApplyEnvironmentConfiguration(builder.Configuration);
var platformPort = builder.Configuration["PORT"];
if (!string.IsNullOrWhiteSpace(platformPort))
{
    if (!int.TryParse(platformPort, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
        throw new InvalidOperationException("PORT must be a valid TCP port number.");
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 16 * 1024);
ProductionConfiguration.ConfigureForwarding(builder);
builder.AddPublicApi();
builder.AddAdminAuthentication();
builder.Services.AddOptions<TarkovJsonOptions>()
    .Bind(builder.Configuration.GetSection("TarkovJson"))
    .Validate(options => options.IsValid(), "Invalid TarkovJson configuration.")
    .ValidateOnStart();
builder.Services.AddHttpClient<TarkovJsonClient>();
builder.Services.AddOptions<SeasonalWikiOptions>().Bind(builder.Configuration.GetSection("SeasonalWiki"))
    .Validate(x => x.IsValid(), "Invalid SeasonalWiki configuration.").ValidateOnStart();
builder.Services.AddHttpClient<ISeasonalWikiPageSource, SeasonalWikiClient>()
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = System.Net.DecompressionMethods.All
    });
builder.Services.AddSingleton<SeasonalWikiPageParser>();
builder.Services.AddScoped<SeasonalWikiCrawler>();
builder.Services.AddScoped<SeasonalWikiImportService>();
builder.Services.AddScoped<SeasonalQuestlineFeatureService>();
builder.Services.AddScoped<SeasonalQuestlineQueryService>();
builder.Services.AddOptions<EftUnlock.Infrastructure.Sync.SyncOptions>();
builder.Services.AddOptions<DatabaseOptions>().Bind(builder.Configuration.GetSection("Database"))
    .Validate(x => x.IsValid(), "Invalid Database configuration.").ValidateOnStart();
builder.Services.AddOptions<SyncScheduleOptions>().Bind(builder.Configuration.GetSection("SyncSchedule"))
    .Validate(x => x.IsValid(), "Invalid SyncSchedule configuration.").ValidateOnStart();
builder.Services.AddOptions<AdminSyncOptions>().Bind(builder.Configuration.GetSection("AdminSync"));
builder.Services.AddOptions<SchedulerOidcOptions>().Bind(builder.Configuration.GetSection("SchedulerOidc"))
    .Validate(x => !builder.Environment.IsProduction() || x.IsValid(), "Invalid SchedulerOidc configuration.").ValidateOnStart();
builder.Services.AddSingleton<IGoogleSchedulerTokenVerifier, GoogleSchedulerTokenVerifier>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<SchedulerOidcAuthenticator>();
builder.Services.AddSingleton<SchedulerSyncRateLimiter>();
builder.Services.AddScoped<EftUnlock.Infrastructure.Sync.SyncService>();
builder.Services.AddSingleton<ISyncExecutionCoordinator, SyncExecutionCoordinator>();
builder.Services.AddHostedService<ScheduledSyncService>();
builder.Services.AddDbContext<UnlockDbContext>(options =>
{
    var connection = builder.Configuration.GetConnectionString("Postgres");
    if (string.IsNullOrWhiteSpace(connection))
        throw new InvalidOperationException("Configure ConnectionStrings:Postgres before using persistence.");
    var database = builder.Configuration.GetSection("Database").Get<DatabaseOptions>() ?? new();
    options.UseNpgsql(connection, postgres => postgres.CommandTimeout(database.CommandTimeoutSeconds));
});
builder.Services.AddScoped<ItemQueryService>();
builder.Services.AddScoped<ItemBrowserQueryService>();
builder.Services.AddScoped<AcquisitionQueryService>();
builder.Services.AddSingleton<ObjectiveReferenceCache>();
builder.Services.AddSingleton<ObjectiveMetadataCache>();
builder.Services.AddScoped<AcquisitionGraphQueryService>();
builder.Services.AddScoped<GraphQueryService>();

var app = builder.Build();
if (builder.Configuration.GetValue<bool>("Database:ApplyMigrations"))
{
    if (app.Environment.IsProduction())
        throw new InvalidOperationException("Database:ApplyMigrations is only allowed outside Production.");
    await using var migrationScope = app.Services.CreateAsyncScope();
    await migrationScope.ServiceProvider.GetRequiredService<UnlockDbContext>().Database.MigrateAsync();
}
ProductionConfiguration.Validate(app);
app.Logger.LogInformation("Starting EFT Unlock Path in {Environment}; scheduled sync {ScheduledSyncEnabled}", app.Environment.EnvironmentName,
    app.Configuration.GetValue<bool>("SyncSchedule:Enabled"));
if (app.Configuration.GetValue<bool>("Proxy:Enabled")) app.UseForwardedHeaders();
app.UsePublicErrors();
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers.XFrameOptions = "DENY";
        // Cloud Run receives HTTP after edge TLS termination, so Request.IsHttps is false.
        if (app.Environment.IsProduction())
            context.Response.Headers["Strict-Transport-Security"] = "max-age=31536000";
        return Task.CompletedTask;
    });
    await next();
});
if (app.Configuration.GetValue<bool>("Proxy:RedirectHttps")) app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (context, next) =>
{
    var canHaveBody = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true;
    if (context.Request.ContentLength > 16 * 1024)
    {
        await ApiErrors.Problem(413, "request_body_too_large", "Request body is too large").ExecuteAsync(context);
        return;
    }
    if (HttpMethods.IsGet(context.Request.Method) && canHaveBody)
    {
        await ApiErrors.Problem(413, "request_body_not_allowed", "This endpoint does not accept a request body").ExecuteAsync(context);
        return;
    }
    if (HttpMethods.IsPost(context.Request.Method) &&
        (context.Request.Path.Equals("/api/admin/sync", StringComparison.OrdinalIgnoreCase) ||
         context.Request.Path.Equals("/api/internal/scheduled-sync", StringComparison.OrdinalIgnoreCase)))
    {
        var bodyLimit = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (bodyLimit is { IsReadOnly: false }) bodyLimit.MaxRequestBodySize = 0;
        if (context.Request.ContentLength.GetValueOrDefault() > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding") || canHaveBody)
        {
            await ApiErrors.Problem(413, "request_body_not_allowed", "This endpoint does not accept a request body").ExecuteAsync(context);
            return;
        }
    }
    await next();
});
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/admin"))
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.Pragma = "no-cache";
            return Task.CompletedTask;
        });
    }
    await next();
});
var configuredOpenApiServer = app.Configuration["PublicOpenApi:ServerUrl"] is { Length: > 0 } serverUrl
    ? new Uri(serverUrl.Trim().TrimEnd('/'), UriKind.Absolute)
    : null;
app.Use(async (context, next) =>
{
    if (configuredOpenApiServer is not null && context.Request.Path.StartsWithSegments("/openapi"))
    {
        context.Request.Scheme = configuredOpenApiServer.Scheme;
        context.Request.Host = new HostString(configuredOpenApiServer.Authority);
    }
    await next();
});
app.MapOpenApi().RequireRateLimiting(PublicApiConfiguration.PublicRateLimitPolicy);
app.MapAdminEndpoints();
app.MapSeasonalWikiEndpoints();
app.MapOperationalEndpoints();
app.MapItemEndpoints();

app.Run();

public partial class Program { }
