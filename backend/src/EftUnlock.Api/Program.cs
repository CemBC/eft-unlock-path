using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<UnlockDbContext>(options =>
{
    var connection = builder.Configuration.GetConnectionString("Postgres");
    if (string.IsNullOrWhiteSpace(connection))
        throw new InvalidOperationException("Configure ConnectionStrings:Postgres before using persistence.");
    options.UseNpgsql(connection);
});
builder.Services.AddHealthChecks();

var app = builder.Build();

// Process liveness only; database/data readiness belongs to later milestones.
app.MapHealthChecks("/health/live");

app.Run();

public partial class Program { }
