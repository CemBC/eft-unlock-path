var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHealthChecks();

var app = builder.Build();

// Process liveness only; database/data readiness belongs to later milestones.
app.MapHealthChecks("/health/live");

app.Run();

public partial class Program { }
