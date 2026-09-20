using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;
using EftUnlock.Api;
using EftUnlock.Infrastructure.Queries;

var builder = WebApplication.CreateBuilder(args);
builder.AddPublicApi();
builder.Services.AddOptions<TarkovJsonOptions>()
    .Bind(builder.Configuration.GetSection("TarkovJson"))
    .Validate(options => options.IsValid(), "Invalid TarkovJson configuration.")
    .ValidateOnStart();
builder.Services.AddHttpClient<TarkovJsonClient>();
builder.Services.AddOptions<EftUnlock.Infrastructure.Sync.SyncOptions>();
builder.Services.AddScoped<EftUnlock.Infrastructure.Sync.SyncService>();
builder.Services.AddDbContext<UnlockDbContext>(options =>
{
    var connection = builder.Configuration.GetConnectionString("Postgres");
    if (string.IsNullOrWhiteSpace(connection))
        throw new InvalidOperationException("Configure ConnectionStrings:Postgres before using persistence.");
    options.UseNpgsql(connection);
});
builder.Services.AddScoped<ItemQueryService>();
builder.Services.AddScoped<GraphQueryService>();

var app = builder.Build();
app.UsePublicErrors();
app.UseCors();
app.MapOpenApi();

// Process liveness only; database/data readiness belongs to later milestones.
app.MapGet("/health/live", () => Results.Text("Healthy", "text/plain"))
    .WithName("Liveness").WithTags("Health").WithSummary("Process liveness; no database or upstream dependency")
    .Produces<string>(200, "text/plain");
app.MapItemEndpoints();

app.Run();

public partial class Program { }
