using System.Text.Json;
using EftUnlock.Api;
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
