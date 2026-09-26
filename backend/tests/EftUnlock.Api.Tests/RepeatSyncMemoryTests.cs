using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Sync;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace EftUnlock.Api.Tests;

public sealed class LocalFullPostgresFactAttribute : FactAttribute
{
    public LocalFullPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("EFT_SYNC_TEST_POSTGRES")) ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("EFT_SYNC_TEST_FULL_FIXTURE_DIR")))
            Skip = "Set local PostgreSQL and a full-size regular source capture to run this stress regression.";
    }
}

public sealed class RepeatSyncMemoryTests(ITestOutputHelper output)
{
    [LocalFullPostgresFact]
    public async Task FullSizeRepeatReconciliation()
    {
        var fixtureDir = Environment.GetEnvironmentVariable("EFT_SYNC_TEST_FULL_FIXTURE_DIR")!;
        var adminConnection = Environment.GetEnvironmentVariable("EFT_SYNC_TEST_POSTGRES")!;

        var admin = new NpgsqlConnectionStringBuilder(adminConnection);
        if (admin.Host is not ("localhost" or "127.0.0.1" or "::1"))
            throw new InvalidOperationException("Only local PostgreSQL is permitted.");
        var databaseName = "eft_sync_memory_" + Guid.NewGuid().ToString("N");
        await using (var connection = new NpgsqlConnection(admin.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE {databaseName}", connection);
            await command.ExecuteNonQueryAsync();
        }
        var local = new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = databaseName };
        try
        {
            await using (var db = Context(local.ConnectionString)) await db.Database.MigrateAsync();
            using var handler = new CapturedSources(fixtureDir);
            using var http = new HttpClient(handler, false);
            var client = new TarkovJsonClient(http, Options.Create(new TarkovJsonOptions()), NullLogger<TarkovJsonClient>.Instance);
            Dictionary<string, long>? originalBarters = null;
            int? offerCount = null, costCount = null, prerequisiteCount = null;
            var sourceHashes = new HashSet<string>(StringComparer.Ordinal);
            for (var pass = 0; pass < 3; pass++)
            {
                if (pass > 0) handler.ChangeSalePrice();
                GC.Collect();
                var probe = new SaveProbe(output, pass);
                var timer = Stopwatch.StartNew();
                await using var db = Context(local.ConnectionString, probe);
                var result = await new SyncService(db, client, Options.Create(new SyncOptions()), NullLogger<SyncService>.Instance)
                    .RunAsync();
                output.WriteLine($"pass={pass} status={result.Status} ms={timer.ElapsedMilliseconds} maxTracked={probe.MaxTracked} " +
                    $"workingSetMiB={Process.GetCurrentProcess().WorkingSet64 / 1048576} " +
                    $"peakWorkingSetMiB={Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} gcMiB={GC.GetTotalMemory(false) / 1048576}");
                Assert.Equal("Succeeded", result.Status);
                if (pass > 0) Assert.Equal(0, probe.MaxDeletedOfferRows);
                await using var verify = Context(local.ConnectionString);
                var barters = await verify.TraderOffers.Where(x => x.SourceType == OfferSourceType.Barter)
                    .ToDictionaryAsync(x => x.ExternalOfferId!, x => x.Id);
                originalBarters ??= barters;
                Assert.Equal(originalBarters.Count, barters.Count);
                foreach (var (externalId, id) in originalBarters) Assert.Equal(id, barters[externalId]);
                offerCount ??= await verify.TraderOffers.CountAsync();
                costCount ??= await verify.TraderOfferCosts.CountAsync();
                prerequisiteCount ??= await verify.TaskPrerequisites.CountAsync();
                Assert.Equal(offerCount, await verify.TraderOffers.CountAsync());
                Assert.Equal(costCount, await verify.TraderOfferCosts.CountAsync());
                Assert.Equal(prerequisiteCount, await verify.TaskPrerequisites.CountAsync());
                Assert.Equal((pass + 1) * 12, await verify.SourceSnapshots.CountAsync());
                var run = await verify.SyncRuns.SingleAsync(x => x.Id == result.SyncRunId);
                Assert.True(sourceHashes.Add(run.SourceHash!));
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var connection = new NpgsqlConnection(admin.ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP DATABASE {databaseName} WITH (FORCE)", connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static UnlockDbContext Context(string connection, SaveProbe? probe = null)
    {
        var options = new DbContextOptionsBuilder<UnlockDbContext>().UseNpgsql(connection);
        if (probe is not null) options.AddInterceptors(probe);
        return new UnlockDbContext(options.Options);
    }

    private sealed class CapturedSources : HttpMessageHandler
    {
        private static readonly string[] Names = ["tasks", "tasks_en", "items", "items_en", "traders", "traders_en",
            "barters", "crafts", "hideout", "hideout_en", "maps", "maps_en"];
        private readonly Dictionary<string, string> payloads;
        private int priceChange;

        public CapturedSources(string directory) => payloads = Names.ToDictionary(x => x,
            x => File.ReadAllText(Path.Combine(directory, x + ".json")));

        public void ChangeSalePrice()
        {
            var root = JsonNode.Parse(payloads["items"])!;
            var item = root["data"]!["items"]!.AsObject().First(x =>
                x.Value?["buyFromTrader"] is JsonArray sales && sales.Count > 0).Value!;
            item["buyFromTrader"]![0]!["price"] = 100000 + ++priceChange;
            payloads["items"] = root.ToJsonString();
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(payloads[request.RequestUri!.Segments.Last()]) });
    }

    private sealed class SaveProbe(ITestOutputHelper output, int pass) : SaveChangesInterceptor
    {
        public int MaxTracked { get; private set; }
        public int MaxDeletedOfferRows { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var entries = eventData.Context!.ChangeTracker.Entries().ToArray();
            MaxTracked = Math.Max(MaxTracked, entries.Length);
            MaxDeletedOfferRows = Math.Max(MaxDeletedOfferRows, entries.Count(x => x.State == EntityState.Deleted &&
                x.Entity is TraderOffer or TraderOfferCost));
            output.WriteLine($"pass={pass} tracked={entries.Length} added={entries.Count(x => x.State == EntityState.Added)} " +
                $"deleted={entries.Count(x => x.State == EntityState.Deleted)} modified={entries.Count(x => x.State == EntityState.Modified)} " +
                $"workingSetMiB={Process.GetCurrentProcess().WorkingSet64 / 1048576} gcMiB={GC.GetTotalMemory(false) / 1048576} " +
                $"heapMiB={GC.GetGCMemoryInfo().HeapSizeBytes / 1048576}");
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
