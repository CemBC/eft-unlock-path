using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;
using EftUnlock.Api;
using EftUnlock.Infrastructure.Queries;
using Microsoft.AspNetCore.HttpOverrides;
using System.Globalization;

var builder = WebApplication.CreateBuilder(args);
var platformPort = builder.Configuration["PORT"];
if (!string.IsNullOrWhiteSpace(platformPort))
{
    if (!int.TryParse(platformPort, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
        throw new InvalidOperationException("PORT must be a valid TCP port number.");
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
ProductionConfiguration.ConfigureForwarding(builder);
builder.AddPublicApi();
builder.Services.AddOptions<TarkovJsonOptions>()
    .Bind(builder.Configuration.GetSection("TarkovJson"))
    .Validate(options => options.IsValid(), "Invalid TarkovJson configuration.")
    .ValidateOnStart();
builder.Services.AddHttpClient<TarkovJsonClient>();
builder.Services.AddOptions<EftUnlock.Infrastructure.Sync.SyncOptions>();
builder.Services.AddOptions<DatabaseOptions>().Bind(builder.Configuration.GetSection("Database"))
    .Validate(x => x.IsValid(), "Invalid Database configuration.").ValidateOnStart();
builder.Services.AddOptions<SyncScheduleOptions>().Bind(builder.Configuration.GetSection("SyncSchedule"))
    .Validate(x => x.IsValid(), "Invalid SyncSchedule configuration.").ValidateOnStart();
builder.Services.AddOptions<AdminSyncOptions>().Bind(builder.Configuration.GetSection("AdminSync"));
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
builder.Services.AddScoped<AcquisitionQueryService>();
builder.Services.AddScoped<AcquisitionGraphQueryService>();
builder.Services.AddScoped<GraphQueryService>();

var app = builder.Build();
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
        return Task.CompletedTask;
    });
    await next();
});
if (app.Environment.IsProduction()) app.UseHsts();
if (app.Configuration.GetValue<bool>("Proxy:RedirectHttps")) app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseCors();
app.MapOpenApi();
app.MapOperationalEndpoints();
app.MapItemEndpoints();

app.Run();

public partial class Program { }
