using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Sync;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class LocalPostgresFactAttribute : FactAttribute
{
    public LocalPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("EFT_SYNC_TEST_POSTGRES")))
            Skip = "Set EFT_SYNC_TEST_POSTGRES to a local PostgreSQL test role with CREATE DATABASE permission.";
    }
}

public sealed class SyncPersistenceTests
{
    [LocalPostgresFact]
    public async Task ReplacementLifecyclePreservesIdentitiesFactsAndLastGoodData()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var source = new FixtureHandler();
        Assert.Equal("Succeeded", (await database.Run(source)).Status);
        var original = await database.State();
        await using (var db = database.Context())
        {
            Assert.Equal(7, await db.Items.CountAsync());
            Assert.Equal(20, await db.Tasks.CountAsync());
            Assert.Equal(6, await db.TraderOffers.CountAsync());
            Assert.Equal(12, await db.SourceSnapshots.CountAsync());
            Assert.All(await db.SourceSnapshots.ToListAsync(), x => { Assert.StartsWith("https://json.tarkov.dev/regular/", x.Endpoint); Assert.Equal(64, x.Hash.Length); Assert.NotEqual(default, x.FetchedAt); });
            var expected = SyncCandidate.Prepare(ImportMapper.Map(UpstreamFixtures.Sources()));
            var taskIds = await db.Tasks.ToDictionaryAsync(x => x.TarkovId, x => x.Id);
            foreach (var prerequisite in expected.TaskPrerequisites)
                Assert.Equal(prerequisite.RequiredStatuses, (await db.TaskPrerequisites.SingleAsync(x => x.TaskId == taskIds[prerequisite.TaskId] && x.RequiredTaskId == taskIds[prerequisite.RequiredTaskId])).RequiredStatuses);
            foreach (var variable in expected.TaskGlobalVariableRequirements)
            {
                var saved = await db.TaskGlobalVariableRequirements.SingleAsync(x => x.TaskId == taskIds[variable.TaskId] && x.SourceConditionId == variable.SourceConditionId);
                Assert.Equal((variable.VariableId, variable.CompareMethod, variable.Value), (saved.VariableId, saved.CompareMethod, saved.Value));
            }
        }
        Assert.Equal("Unchanged", (await database.Run(source)).Status);
        Assert.Equal(original, await database.State());

        // A mutable commerce change is persisted but does not become identity.
        var sale = source.Json["items"]["data"]!["items"]!.AsObject().First(x => x.Value!["buyFromTrader"]!.AsArray().Any(y => y!["taskUnlock"] is not null)).Value!["buyFromTrader"]!.AsArray().First(x => x!["taskUnlock"] is not null)!;
        sale["price"] = 123;
        Assert.Equal("Succeeded", (await database.Run(source)).Status);
        Assert.NotEqual(original, await database.State());
        await using (var db = database.Context()) Assert.Contains(await db.TraderOffers.ToListAsync(), x => x.SourceType == OfferSourceType.MoneySale && x.Price == 123m);

        // Same money facts remain two source rows; no fabricated identity coalesces them.
        var sales = source.Json["items"]["data"]!["items"]!.AsObject().First(x => x.Value!["buyFromTrader"]!.AsArray().Contains(sale)).Value!["buyFromTrader"]!.AsArray();
        var duplicate = sale.DeepClone(); duplicate["buyLimit"] = 999; sales.Add(duplicate);
        Assert.Equal("Succeeded", (await database.Run(source)).Status);
        long oldBarterId;
        await using (var db = database.Context())
        {
            Assert.Equal(2, await db.TraderOffers.CountAsync(x => x.SourceType == OfferSourceType.MoneySale && x.Price == 123m));
            Assert.Equal(new int?[] { 3, 999 }, await db.TraderOffers.Where(x => x.SourceType == OfferSourceType.MoneySale && x.Price == 123m).OrderBy(x => x.BuyLimit).Select(x => x.BuyLimit).ToArrayAsync());
            oldBarterId = (await db.TraderOffers.SingleAsync(x => x.SourceType == OfferSourceType.Barter && x.TaskUnlockId != null)).Id;
        }

        // Mutable display and barter fields update in place; dialogue joins reconcile independently.
        var locale = source.Json["items_en"]["data"]!.AsObject();
        foreach (var key in locale.Select(x => x.Key).ToArray()) locale[key] = "Updated " + locale[key]!.GetValue<string>();
        var barter = source.Json["barters"]["data"]!.AsArray().First(x => x!["taskUnlock"] is not null)!;
        barter["buyLimit"] = 17;
        var tasks = source.Json["tasks"]["data"]!["tasks"]!.AsObject();
        var dialogue = tasks.SelectMany(x => x.Value!["otherRequirements"]!.AsArray()).First(x => x!["type"]!.GetValue<string>() == "dialogue")!;
        dialogue["traders"] = new JsonArray("5a7c2eca46aef81a7ca2145d");
        Assert.Equal("Succeeded", (await database.Run(source)).Status);
        await using (var db = database.Context())
        {
            Assert.All(await db.Items.ToListAsync(), x => Assert.StartsWith("Updated ", x.Name));
            Assert.Equal(17, (await db.TraderOffers.SingleAsync(x => x.SourceType == OfferSourceType.Barter && x.TaskUnlockId != null)).BuyLimit);
            Assert.Equal("5a7c2eca46aef81a7ca2145d", (await db.TaskDialogueRequirementTraders.Include(x => x.Trader).SingleAsync()).Trader.TarkovId);
        }
        // A changed barter source ID is a new identity; an empty dialogue keeps its condition.
        barter["id"] = "replacement-barter-test-id";
        dialogue["traders"] = new JsonArray();
        Assert.Equal("Succeeded", (await database.Run(source)).Status);
        await using (var db = database.Context())
        {
            var replacement = await db.TraderOffers.SingleAsync(x => x.SourceType == OfferSourceType.Barter && x.TaskUnlockId != null);
            Assert.NotEqual(oldBarterId, replacement.Id);
            Assert.Equal("replacement-barter-test-id", replacement.ExternalOfferId);
            Assert.Single(await db.TaskDialogueRequirements.ToListAsync());
            Assert.Empty(await db.TaskDialogueRequirementTraders.ToListAsync());
        }
        var lastGood = await database.State();
        var goodTasks = source.Json["tasks"].DeepClone();
        dialogue["type"] = "unknown";
        Assert.Equal("Failed", (await database.Run(source)).Status);
        Assert.Equal(lastGood, await database.State());
        source.Json["tasks"] = goodTasks;
        Assert.Equal("Failed", (await database.Run(source, new SyncOptions())).Status); // production floors reject fixtures
        Assert.Equal(lastGood, await database.State());

        // Remove all dependent sets; fail at snapshot INSERT, after domain deletes have executed.
        foreach (var task in source.Json["tasks"]["data"]!["tasks"]!.AsObject().Select(x => x.Value!))
        { task["taskRequirements"] = new JsonArray(); task["traderRequirements"] = new JsonArray(); task["otherRequirements"] = new JsonArray(); }
        foreach (var item in source.Json["items"]["data"]!["items"]!.AsObject().Select(x => x.Value!)) item["buyFromTrader"] = new JsonArray();
        source.Json["barters"]["data"] = new JsonArray();
        await using (var db = database.Context())
            await db.Database.ExecuteSqlRawAsync("CREATE FUNCTION reject_snapshot() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'test failure'; END $$; CREATE TRIGGER reject_snapshot BEFORE INSERT ON \"SourceSnapshots\" FOR EACH ROW EXECUTE FUNCTION reject_snapshot();");
        Assert.Equal("Failed", (await database.Run(source)).Status);
        Assert.Equal(lastGood, await database.State());
        await using (var db = database.Context())
        {
            Assert.Equal("Failed", (await db.SyncRuns.OrderByDescending(x => x.Id).FirstAsync()).Status);
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_snapshot ON \"SourceSnapshots\"; DROP FUNCTION reject_snapshot();");
        }
        Assert.Equal("Succeeded", (await database.Run(source)).Status);
        await using (var db = database.Context())
        {
            Assert.Empty(await db.TraderOffers.ToListAsync()); Assert.Empty(await db.TaskPrerequisites.ToListAsync());
            Assert.Empty(await db.TaskTraderRequirements.ToListAsync()); Assert.Empty(await db.TaskGlobalVariableRequirements.ToListAsync());
            Assert.Empty(await db.TaskDialogueRequirements.ToListAsync()); Assert.Empty(await db.TaskDialogueRequirementTraders.ToListAsync());
            Assert.All(await db.SyncRuns.ToListAsync(), x => { Assert.NotNull(x.FinishedAt); Assert.True(x.FinishedAt >= x.StartedAt); });
        }
        // With dependents removed, absent parent entities can safely be deleted too.
        var taskRows = source.Json["tasks"]["data"]!["tasks"]!.AsObject();
        taskRows.Remove(taskRows.First().Key);
        var itemRows = source.Json["items"]["data"]!["items"]!.AsObject();
        itemRows.Remove(itemRows.First().Key);
        foreach (var task in taskRows.Select(x => x.Value!)) task["trader"] = null;
        var traderRows = source.Json["traders"]["data"]!.AsObject();
        traderRows.Remove(traderRows.First().Key);
        Assert.Equal("Succeeded", (await database.Run(source)).Status);
        await using (var db = database.Context())
        {
            Assert.Equal(19, await db.Tasks.CountAsync());
            Assert.Equal(6, await db.Items.CountAsync());
            Assert.Equal(6, await db.Traders.CountAsync());
        }
    }

    private sealed class FixtureHandler : HttpMessageHandler
    {
        public Dictionary<string, JsonNode> Json { get; } = new[] { ("tasks", "tasks-base.json"), ("tasks_en", "tasks-en.json"), ("items", "items-base.json"), ("items_en", "items-en.json"), ("traders", "traders-base.json"), ("traders_en", "traders-en.json"), ("barters", "barters-base.json") }
            .ToDictionary(x => x.Item1, x => JsonNode.Parse(UpstreamFixtures.ReadForCurrentDtos(x.Item2))!);
        public FixtureHandler()
        {
            Json["crafts"] = new JsonObject { ["data"] = new JsonArray(), ["translations"] = new JsonArray() };
            Json["hideout"] = new JsonObject { ["data"] = new JsonObject(), ["translations"] = new JsonArray("$.data.*.name") };
            Json["hideout_en"] = new JsonObject { ["data"] = new JsonObject() };
            Json["maps"] = JsonNode.Parse(UpstreamFixtures.Read("quest-semantics/maps.json"))!;
            Json["maps_en"] = JsonNode.Parse(UpstreamFixtures.Read("quest-semantics/maps-en.json"))!;
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Json[request.RequestUri!.Segments.Last()].ToJsonString()) });
    }

    private sealed class TestDatabase(string admin, string name, string connection) : IAsyncDisposable
    {
        public static async Task<TestDatabase> CreateAsync()
        {
            var config = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("EFT_SYNC_TEST_POSTGRES"));
            if (config.Host is not ("localhost" or "127.0.0.1" or "::1")) throw new InvalidOperationException("Only local disposable PostgreSQL tests are permitted.");
            var admin = config.ConnectionString;
            var name = "eft_sync_test_" + Guid.NewGuid().ToString("N");
            await using var db = new NpgsqlConnection(admin); await db.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE {name}", db); await command.ExecuteNonQueryAsync();
            config.Database = name;
            var result = new TestDatabase(admin, name, config.ConnectionString);
            try { await using var context = result.Context(); await context.Database.MigrateAsync(); return result; }
            catch { await result.DisposeAsync(); throw; }
        }
        public UnlockDbContext Context() => new(new DbContextOptionsBuilder<UnlockDbContext>().UseNpgsql(connection).Options);
        public async Task<SyncOutcome> Run(FixtureHandler handler, SyncOptions? options = null)
        {
            await using var db = Context(); using var http = new HttpClient(handler, false);
            var client = new TarkovJsonClient(http, Options.Create(new TarkovJsonOptions()), NullLogger<TarkovJsonClient>.Instance);
            return await new SyncService(db, client, Options.Create(options ?? new SyncOptions { MinimumItems = 1, MinimumTasks = 1, MinimumTraders = 1, MinimumBarters = 0, MinimumCrafts = 0 }), NullLogger<SyncService>.Instance).RunAsync();
        }
        public async Task<long[]> OfferIds() { await using var db = Context(); return await db.TraderOffers.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync(); }
        public async Task<string> State()
        {
            await using var db = Context();
            var state = new List<object>();
            foreach (var entity in db.Model.GetEntityTypes().Where(x => x.ClrType != typeof(SyncRun) && x.ClrType != typeof(SourceSnapshot)).OrderBy(x => x.Name))
            {
                await using var command = db.Database.GetDbConnection().CreateCommand();
                command.CommandText = $"SELECT row_to_json(t)::text FROM \"{entity.GetTableName()}\" t ORDER BY row_to_json(t)::text";
                if (command.Connection!.State != System.Data.ConnectionState.Open) await command.Connection.OpenAsync();
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync()) state.Add(reader.GetString(0));
            }
            return JsonSerializer.Serialize(state);
        }
        public async ValueTask DisposeAsync()
        {
            NpgsqlConnection.ClearAllPools();
            await using var db = new NpgsqlConnection(admin); await db.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP DATABASE {name} WITH (FORCE)", db); await command.ExecuteNonQueryAsync();
        }
    }
}
