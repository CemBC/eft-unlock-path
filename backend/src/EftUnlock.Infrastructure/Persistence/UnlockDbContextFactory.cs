using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EftUnlock.Infrastructure.Persistence;

// Schema generation never opens a connection. The fallback has no credentials.
public sealed class UnlockDbContextFactory : IDesignTimeDbContextFactory<UnlockDbContext>
{
    public UnlockDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Postgres");
        if (string.IsNullOrWhiteSpace(connection))
            connection = "Host=localhost;Database=eft_unlock";
        return new UnlockDbContext(new DbContextOptionsBuilder<UnlockDbContext>().UseNpgsql(connection).Options);
    }
}
