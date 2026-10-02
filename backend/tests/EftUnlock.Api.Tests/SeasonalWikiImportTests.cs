using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using EftUnlock.Api;
using EftUnlock.Infrastructure;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.SeasonalWiki;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class SeasonalWikiImportTests
{
    [Fact]
    public void PublicFeatureContractExposesOnlyTheSafeBoolean()
    {
        Assert.Equal(["SeasonalQuestline"], typeof(PublicFeatureResponse).GetProperties().Select(x => x.Name).ToArray());
    }

    [LocalPostgresFact]
    public async Task PublicQuestlineIsFlagGatedDbBackedDeterministicAndSafe()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        var importedAt = new DateTimeOffset(2026, 10, 2, 11, 10, 14, TimeSpan.Zero);
        await using (var db = database.Context())
        {
            var olderRun = new SeasonalQuestImportRun
            {
                QuestlineKey = "wiki-manual:older", StartedAt = importedAt.AddDays(-1), CompletedAt = importedAt.AddDays(-1),
                SeedUrl = Url("Older"), QuestCount = 1, EdgeCount = 0, WarningCount = 0, Status = "Succeeded",
                SourceType = SeasonalQuestSourceType.WikiManual, ContentHash = new string('a', 64)
            };
            var currentRun = new SeasonalQuestImportRun
            {
                QuestlineKey = "wiki-manual:fandom-page:45602", StartedAt = importedAt.AddSeconds(-1), CompletedAt = importedAt,
                SeedUrl = Url("Tour"), QuestCount = 4, EdgeCount = 5, WarningCount = 1, Status = "Succeeded",
                SourceType = SeasonalQuestSourceType.WikiManual, ContentHash = new string('b', 64)
            };
            db.AddRange(olderRun, currentRun);
            await db.SaveChangesAsync();
            db.Traders.AddRange(
                new Trader { TarkovId = "fence", GameMode = GameModes.Regular, Name = "Fence", ImageUrl = "https://assets.example/fence.webp" },
                new Trader { TarkovId = "mechanic", GameMode = GameModes.Regular, Name = "Mechanic", ImageUrl = "https://assets.example/mechanic.webp" });
            db.Items.Add(new Item { TarkovId = "thicc-weapon-case", GameMode = GameModes.Regular, Name = "THICC Weapon case", ShortName = "THICC WC", IconUrl = "https://assets.example/case.webp", UpdatedAt = importedAt });
            db.SeasonalQuests.Add(new SeasonalQuest
            {
                QuestlineKey = olderRun.QuestlineKey, CanonicalKey = "older:1", Name = "Older seasonal quest", Trader = "Prapor",
                ObjectivesJson = "[]", RequirementsJson = "[]", RewardsJson = "[]", SourceUrl = Url("Older"),
                ImportedAt = importedAt.AddDays(-1), ImportRunId = olderRun.Id
            });
            var tour = SeasonalQuest("fandom-page:1", "Tour", null, ["Objective"], [], [], currentRun, importedAt);
            var final = SeasonalQuest("fandom-page:2", "Final Stretch", "Fence", ["Objective"], ["Requirement"], ["1× T H I C C Weapon case", "Experience"], currentRun, importedAt);
            var consequences = SeasonalQuest("fandom-page:3", "Consequences of Our Decisions", "Mechanic", [], [], [], currentRun, importedAt);
            var desperate = SeasonalQuest("fandom-page:4", "Desperate Assault", "Mechanic", [], [], [], currentRun, importedAt);
            db.AddRange(tour, final, consequences, desperate);
            await db.SaveChangesAsync();
            db.SeasonalQuestEdges.AddRange(
                new() { FromQuestId = tour.Id, ToQuestId = final.Id, Outcome = SeasonalQuestEdgeOutcome.Normal, ImportRunId = currentRun.Id },
                new() { FromQuestId = final.Id, ToQuestId = consequences.Id, Outcome = SeasonalQuestEdgeOutcome.Choice, ImportRunId = currentRun.Id },
                new() { FromQuestId = final.Id, ToQuestId = desperate.Id, Outcome = SeasonalQuestEdgeOutcome.Normal, ImportRunId = currentRun.Id },
                new() { FromQuestId = consequences.Id, ToQuestId = desperate.Id, Outcome = SeasonalQuestEdgeOutcome.Normal, ImportRunId = currentRun.Id },
                new() { FromQuestId = desperate.Id, ToQuestId = tour.Id, Outcome = SeasonalQuestEdgeOutcome.Success, ImportRunId = currentRun.Id });
            await db.SaveChangesAsync();
        }

        using var outage = new ItemEndpointTests.OutageHandler();
        await using var app = database.App(outage);
        using var http = app.CreateClient();
        using (var disabled = await http.GetAsync("/api/seasonal-questline"))
        {
            Assert.Equal(HttpStatusCode.NotFound, disabled.StatusCode);
            Assert.Equal("seasonal_questline_unavailable", (await disabled.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>());
        }

        await using (var db = database.Context())
            Assert.True((await new SeasonalQuestlineFeatureService(db, TimeProvider.System).SetAsync(true, CancellationToken.None)).Enabled);

        var response = (await http.GetFromJsonAsync<PublicSeasonalQuestline>("/api/seasonal-questline"))!;
        Assert.Equal("wiki-manual:fandom-page:45602", response.QuestlineId);
        Assert.Equal("Kord Breach", response.Name);
        Assert.Equal("WikiManual", response.Source);
        Assert.Equal(4, response.Quests.Count);
        Assert.Equal(5, response.Edges.Count);
        Assert.DoesNotContain(response.Quests, x => x.Name == "Older seasonal quest");
        Assert.Single(response.Quests, x => x.Name == "Desperate Assault");
        Assert.Null(Assert.Single(response.Quests, x => x.Name == "Tour").Trader);
        var finalQuest = Assert.Single(response.Quests, x => x.Name == "Final Stretch");
        Assert.Equal("Fence", finalQuest.Trader!.Name);
        Assert.Equal("https://assets.example/fence.webp", finalQuest.Trader.ImageUrl);
        var matchedReward = Assert.Single(finalQuest.Rewards, x => x.Item is not null).Item!;
        Assert.Equal("THICC WC", matchedReward.ShortName);
        Assert.Equal("https://assets.example/case.webp", matchedReward.IconUrl);
        Assert.Null(Assert.Single(finalQuest.Rewards, x => x.Text == "Experience").Item);
        Assert.Equal("choice", Assert.Single(response.Edges, x => x.FromQuestId == "fandom-page:2" && x.ToQuestId == "fandom-page:3").Type);
        Assert.Equal("success", Assert.Single(response.Edges, x => x.FromQuestId == "fandom-page:4" && x.ToQuestId == "fandom-page:1").Type);
        Assert.Equal(3, response.Edges.Count(x => x.Type == "normal"));
        var json = JsonNode.Parse(await http.GetStringAsync("/api/seasonal-questline"))!;
        Assert.Null(json["importRunId"]);
        Assert.Null(json["contentHash"]);
        Assert.Null(json["warningCount"]);
        Assert.Null(json["quests"]![0]!["importedAt"]);
        Assert.Equal(0, outage.Calls);

        await using (var db = database.Context())
        {
            Assert.False((await new SeasonalQuestlineFeatureService(db, TimeProvider.System).SetAsync(false, CancellationToken.None)).Enabled);
            Assert.Equal(5, await db.SeasonalQuests.CountAsync());
            Assert.Equal(5, await db.SeasonalQuestEdges.CountAsync());
        }
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/seasonal-questline")).StatusCode);
    }

    [LocalPostgresFact]
    public async Task EffectiveGraphOverridesAreEditableResettableAndPreserveImportedSource()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        var now = new DateTimeOffset(2026, 10, 2, 14, 30, 0, TimeSpan.Zero);
        long tourId;
        long finalId;
        await using (var db = database.Context())
        {
            var run = new SeasonalQuestImportRun
            {
                QuestlineKey = "wiki-manual:editor", StartedAt = now, CompletedAt = now, SeedUrl = Url("Tour"),
                QuestCount = 3, EdgeCount = 2, WarningCount = 0, Status = "Succeeded",
                SourceType = SeasonalQuestSourceType.WikiManual, ContentHash = new string('c', 64)
            };
            db.SeasonalQuestImportRuns.Add(run);
            db.Traders.Add(new Trader { TarkovId = "fence", GameMode = GameModes.Regular, Name = "Fence", ImageUrl = "fence.webp" });
            await db.SaveChangesAsync();
            var tour = SeasonalQuest("tour", "Tour", null, [], [], [], run, now);
            var final = SeasonalQuest("final", "Final Stretch", "Fence", [], [], [], run, now);
            var desperate = SeasonalQuest("desperate", "Desperate Assault", "Fence", [], [], [], run, now);
            db.AddRange(tour, final, desperate);
            await db.SaveChangesAsync();
            tourId = tour.Id; finalId = final.Id;
            db.SeasonalQuestEdges.AddRange(
                new() { FromQuestId = tour.Id, ToQuestId = final.Id, Outcome = SeasonalQuestEdgeOutcome.Normal, ImportRunId = run.Id },
                new() { FromQuestId = final.Id, ToQuestId = desperate.Id, Outcome = SeasonalQuestEdgeOutcome.Normal, ImportRunId = run.Id });
            await db.SaveChangesAsync();
        }

        await using (var db = database.Context())
        {
            var service = new SeasonalQuestlineQueryService(db, TimeProvider.System);
            var editor = (await service.GetEditorAsync(CancellationToken.None))!;
            Assert.All(editor.SourceEdges, edge => Assert.Equal("source", edge.Origin));
            editor = await service.SaveEdgesAsync([
                new("tour", "tour", "failure"),
                new("tour", "desperate", "choice"),
                new("final", "desperate", "success")
            ], CancellationToken.None);
            Assert.Contains(editor.EffectiveEdges, x => x.FromQuestId == "tour" && x.ToQuestId == "tour" && x.Type == "failure" && x.Origin == "manual");
            Assert.Contains(editor.EffectiveEdges, x => x.FromQuestId == "tour" && x.ToQuestId == "desperate" && x.Type == "choice");
            Assert.Contains(editor.EffectiveEdges, x => x.FromQuestId == "final" && x.ToQuestId == "desperate" && x.Type == "success");
            Assert.DoesNotContain(editor.EffectiveEdges, x => x.FromQuestId == "tour" && x.ToQuestId == "final");
            Assert.Equal(2, await db.SeasonalQuestEdges.CountAsync());
            Assert.Equal(5, await db.SeasonalQuestEdgeOverrides.CountAsync());

            editor = await service.SaveLayoutAsync([new("final", 123, -456)], CancellationToken.None);
            Assert.Equal(new PublicSeasonalPosition(123, -456), Assert.Single(editor.Quests, x => x.Id == "final").Position);
            editor = await service.SaveTraderAsync("tour", "fence", CancellationToken.None);
            Assert.Equal("Fence", Assert.Single(editor.Quests, x => x.Id == "tour").Trader!.Name);
            Assert.Null(Assert.Single(editor.Quests, x => x.Id == "tour").ImportedTrader);
            Assert.Equal("fence", Assert.Single(editor.Quests, x => x.Id == "tour").TraderOverrideId);

            await service.ResetTraderAsync("tour", CancellationToken.None);
            await service.ResetLayoutAsync(CancellationToken.None);
            editor = await service.ResetEdgesAsync(CancellationToken.None);
            Assert.Equal(2, editor.EffectiveEdges.Count);
            Assert.All(editor.EffectiveEdges, edge => Assert.Equal("source", edge.Origin));
            Assert.Empty(await db.SeasonalQuestEdgeOverrides.ToListAsync());
            Assert.Empty(await db.SeasonalQuestLayoutOverrides.ToListAsync());
            Assert.Empty(await db.SeasonalQuestNodeOverrides.ToListAsync());
            Assert.Equal(2, await db.SeasonalQuestEdges.CountAsync());
            Assert.Equal(tourId, (await db.SeasonalQuestEdges.SingleAsync(x => x.ToQuestId == finalId)).FromQuestId);
        }
    }

    [LocalPostgresFact]
    public async Task PreviewImportReplacementRollbackExpirationAndFeatureToggleAreSafe()
    {
        await using var database = await TestDatabase.CreateAsync();
        var clock = new TestTimeProvider(new DateTimeOffset(2026, 10, 2, 0, 0, 0, TimeSpan.Zero));
        var source = new FakeSource(new Dictionary<string, (long PageId, string Title, string Html)>
        {
            ["A"] = (1, "Quest A", Page("Quest A", "<a href='/wiki/B'>Quest B</a>", "Other choices")),
            ["B"] = (2, "Quest B", Page("Quest B"))
        });

        await using (var db = database.Context())
        {
            var services = Services(db, source, clock);
            var initial = await services.Feature.GetAsync(CancellationToken.None);
            Assert.False(initial.Enabled);
            Assert.False(initial.HasImportedData);
            var noData = await Assert.ThrowsAsync<SeasonalWikiException>(() =>
                services.Feature.SetAsync(true, CancellationToken.None));
            Assert.Equal("seasonal_questline_data_required", noData.Code);

            var preview = await services.Import.PreviewAsync(Url("A"), CancellationToken.None);
            Assert.Equal(2, preview.Preview.Quests.Count);
            Assert.Single(preview.Preview.Edges);
            Assert.Equal(0, await db.SeasonalQuests.CountAsync());
            Assert.Equal(0, await db.SeasonalQuestEdges.CountAsync());
            Assert.Equal(0, await db.SeasonalQuestImportRuns.CountAsync());
            Assert.Equal(1, await db.SeasonalWikiPreviews.CountAsync());

            var imported = await services.Import.ImportAsync(preview.PreviewId, CancellationToken.None);
            Assert.Equal("Succeeded", imported.Status);
            Assert.Equal(2, imported.QuestCount);
            Assert.Equal(1, imported.EdgeCount);
            Assert.Equal(2, await db.SeasonalQuests.CountAsync());
            Assert.Equal(SeasonalQuestEdgeOutcome.Choice, (await db.SeasonalQuestEdges.SingleAsync()).Outcome);
            Assert.Equal(0, await db.SeasonalWikiPreviews.CountAsync());
            Assert.All(await db.SeasonalQuests.ToListAsync(), quest => Assert.Equal(SeasonalQuestSourceType.WikiManual, quest.SourceType));

            Assert.True((await services.Feature.SetAsync(true, CancellationToken.None)).Enabled);
            Assert.False((await services.Feature.SetAsync(false, CancellationToken.None)).Enabled);
            Assert.Equal(2, await db.SeasonalQuests.CountAsync());
        }

        source.Pages["A"] = (1, "Quest A updated", Page("Quest A updated", "<a href='/wiki/B'>Quest B</a>", "Other choices"));
        await using (var db = database.Context())
        {
            var services = Services(db, source, clock);
            var replacement = await services.Import.PreviewAsync(Url("A"), CancellationToken.None);
            Assert.True(replacement.ExistingImportedQuestline);
            await services.Import.ImportAsync(replacement.PreviewId, CancellationToken.None);
            Assert.Equal(2, await db.SeasonalQuests.CountAsync());
            Assert.Equal("Quest A updated", (await db.SeasonalQuests.SingleAsync(x => x.CanonicalKey == "fandom-page:1")).Name);
            Assert.Equal(2, await db.SeasonalQuestImportRuns.CountAsync(x => x.Status == "Succeeded"));
        }

        source.Pages["C"] = (3, "Independent Quest C", Page("Independent Quest C"));
        await using (var db = database.Context())
        {
            var services = Services(db, source, clock);
            var independent = await services.Import.PreviewAsync(Url("C"), CancellationToken.None);
            Assert.False(independent.ExistingImportedQuestline);
            await services.Import.ImportAsync(independent.PreviewId, CancellationToken.None);
            Assert.Equal(3, await db.SeasonalQuests.CountAsync());
            Assert.Equal(2, await db.SeasonalQuests.Select(x => x.QuestlineKey).Distinct().CountAsync());
            Assert.Equal("Quest A updated", (await db.SeasonalQuests.SingleAsync(x => x.CanonicalKey == "fandom-page:1")).Name);
        }

        await using (var db = database.Context())
        {
            var services = Services(db, source, clock);
            var expiring = await services.Import.PreviewAsync(Url("A"), CancellationToken.None);
            clock.Advance(TimeSpan.FromMinutes(46));
            var expired = await Assert.ThrowsAsync<SeasonalWikiException>(() =>
                services.Import.ImportAsync(expiring.PreviewId, CancellationToken.None));
            Assert.Equal("wiki_preview_expired", expired.Code);
        }

        Guid invalidId;
        await using (var db = database.Context())
        {
            invalidId = Guid.NewGuid();
            SeasonalWikiQuestPreview[] invalidQuests =
                [new("fandom-page:1", "Changed in failed import", null, [], [], [], "WikiManual", Url("A"), 1)];
            SeasonalWikiEdgePreview[] invalidEdges =
                [new("fandom-page:1", "Changed in failed import", "Normal", "fandom-page:999", "Missing")];
            const string questlineKey = "wiki-manual:fandom-page:1";
            var invalid = new SeasonalWikiCrawlResult(Url("A"), questlineKey, invalidQuests, invalidEdges,
                [], [], new(1, 0, 0), SeasonalWikiCrawler.ComputeContentHash(Url("A"), questlineKey, invalidQuests, invalidEdges));
            db.SeasonalWikiPreviews.Add(new SeasonalWikiPreview
            {
                Id = invalidId,
                QuestlineKey = questlineKey,
                CreatedAt = clock.GetUtcNow(),
                ExpiresAt = clock.GetUtcNow().AddMinutes(45),
                SeedUrl = invalid.StartUrl,
                ContentHash = invalid.ContentHash,
                PayloadJson = JsonSerializer.Serialize(invalid, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            });
            await db.SaveChangesAsync();
        }

        await using (var db = database.Context())
        {
            var failed = await Assert.ThrowsAsync<SeasonalWikiException>(() =>
                Services(db, source, clock).Import.ImportAsync(invalidId, CancellationToken.None));
            Assert.Equal("wiki_preview_invalid", failed.Code);
        }
        await using (var db = database.Context())
        {
            Assert.Equal(3, await db.SeasonalQuests.CountAsync());
            Assert.Single(await db.SeasonalQuestEdges.ToListAsync());
            Assert.Equal("Quest A updated", (await db.SeasonalQuests.SingleAsync(x => x.CanonicalKey == "fandom-page:1")).Name);
            Assert.Equal(3, await db.SeasonalQuestImportRuns.CountAsync(x => x.Status == "Succeeded"));
            Assert.Single(await db.SeasonalQuestImportRuns.Where(x => x.Status == "Failed" && x.CompletedAt != null).ToListAsync());
            Assert.True(await db.SeasonalWikiPreviews.AnyAsync(x => x.Id == invalidId));
        }
    }

    private static (SeasonalWikiImportService Import, SeasonalQuestlineFeatureService Feature) Services(
        UnlockDbContext db, ISeasonalWikiPageSource source, TimeProvider clock)
    {
        var options = Options.Create(new SeasonalWikiOptions { RequestDelay = TimeSpan.Zero });
        var crawler = new SeasonalWikiCrawler(source, new SeasonalWikiPageParser(), options);
        return (new(db, crawler, options, clock), new(db, clock));
    }

    private static string Url(string slug) => $"https://{SeasonalWikiOptions.Host}/wiki/{slug}";

    private static SeasonalQuest SeasonalQuest(string key, string name, string? trader, string[] objectives,
        string[] requirements, string[] rewards, SeasonalQuestImportRun run, DateTimeOffset importedAt) => new()
    {
        QuestlineKey = run.QuestlineKey,
        CanonicalKey = key,
        Name = name,
        Trader = trader,
        ObjectivesJson = JsonSerializer.Serialize(objectives),
        RequirementsJson = JsonSerializer.Serialize(requirements),
        RewardsJson = JsonSerializer.Serialize(rewards),
        SourceUrl = Url(name.Replace(' ', '_')),
        ImportedAt = importedAt,
        ImportRunId = run.Id
    };

    private static string Page(string name, string relatedLinks = "", string relationLabel = "Leads to") => $"""
        <div id="va-infobox0-content"><table class="va-infobox-group">
          <tr><th class="va-infobox-header">Quest data</th></tr>
          <tr><td class="va-infobox-label">Given by</td><td class="va-infobox-content">Prapor</td></tr>
        </table><table class="va-infobox-group">
          <tr><th class="va-infobox-header">Related quests</th></tr>
          <tr><td class="va-infobox-content">{relationLabel}: {relatedLinks}</td></tr>
        </table></div>
        <h2><span id="Objectives">Objectives</span></h2><ul><li>Complete {name}</li></ul>
        <h2><span id="Rewards">Rewards</span></h2><ul><li>Reward {name}</li></ul>
        """;

    private sealed class FakeSource(Dictionary<string, (long PageId, string Title, string Html)> pages) : ISeasonalWikiPageSource
    {
        public Dictionary<string, (long PageId, string Title, string Html)> Pages { get; } = pages;

        public Task<SeasonalWikiSourcePage> FetchAsync(Uri pageUrl, CancellationToken cancellationToken)
        {
            var slug = pageUrl.AbsolutePath[6..];
            var page = Pages[slug];
            return Task.FromResult(new SeasonalWikiSourcePage(pageUrl, pageUrl, page.PageId, page.Title, page.Html));
        }
    }

    private sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset current = now;
        public override DateTimeOffset GetUtcNow() => current;
        public void Advance(TimeSpan value) => current += value;
    }

    private sealed class TestDatabase(string admin, string name, string connection) : IAsyncDisposable
    {
        public static async Task<TestDatabase> CreateAsync()
        {
            var config = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("EFT_SYNC_TEST_POSTGRES"));
            if (config.Host is not ("localhost" or "127.0.0.1" or "::1"))
                throw new InvalidOperationException("Only local disposable PostgreSQL tests are permitted.");
            var admin = config.ConnectionString;
            var name = "eft_wiki_test_" + Guid.NewGuid().ToString("N");
            await using var db = new NpgsqlConnection(admin);
            await db.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE {name}", db);
            await command.ExecuteNonQueryAsync();
            config.Database = name;
            var result = new TestDatabase(admin, name, config.ConnectionString);
            try
            {
                await using var context = result.Context();
                await context.Database.MigrateAsync();
                return result;
            }
            catch
            {
                await result.DisposeAsync();
                throw;
            }
        }

        public UnlockDbContext Context() => new(new DbContextOptionsBuilder<UnlockDbContext>().UseNpgsql(connection).Options);

        public async ValueTask DisposeAsync()
        {
            NpgsqlConnection.ClearAllPools();
            await using var db = new NpgsqlConnection(admin);
            await db.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP DATABASE {name} WITH (FORCE)", db);
            await command.ExecuteNonQueryAsync();
        }
    }
}
