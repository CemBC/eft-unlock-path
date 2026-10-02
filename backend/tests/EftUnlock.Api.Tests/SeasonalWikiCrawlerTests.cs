using System.Net;
using EftUnlock.Infrastructure.SeasonalWiki;
using Microsoft.Extensions.Options;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class SeasonalWikiCrawlerTests
{
    [Theory]
    [InlineData("https://escapefromtarkov.fandom.com/wiki/Uninvited_Guests_-_Part_1", true)]
    [InlineData("https://example.com/wiki/Quest", false)]
    [InlineData("http://localhost/wiki/Quest", false)]
    [InlineData("http://127.0.0.1/wiki/Quest", false)]
    [InlineData("http://10.0.0.1/wiki/Quest", false)]
    [InlineData("not-a-url", false)]
    [InlineData("javascript:alert(1)", false)]
    public void UrlPolicyAcceptsOnlyTheExpectedWikiHost(string value, bool expected) =>
        Assert.Equal(expected, SeasonalWikiUrlPolicy.TryNormalize(value, out _));

    [Fact]
    public void ParserUsesSemanticInfoboxAndSectionMarkup()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "seasonal-wiki", "uninvited-guests-part-1.html"));
        var url = new Uri("https://escapefromtarkov.fandom.com/wiki/Uninvited_Guests_-_Part_1");
        var parsed = new SeasonalWikiPageParser().Parse(new(url, url, 45602, "Uninvited Guests - Part 1", html));

        Assert.Equal("fandom-page:45602", parsed.CanonicalKey);
        Assert.Equal("Prapor", parsed.Trader);
        Assert.Single(parsed.Objectives);
        Assert.Equal(2, parsed.Rewards.Count);
        Assert.Equal(3, parsed.Relations.Count);
        Assert.Contains(parsed.Relations, x => x.Direction == SeasonalWikiRelationDirection.PreviousToCurrent && x.TargetUrl.AbsolutePath == "/wiki/Tour");
    }

    [Fact]
    public async Task CrawlHandlesLinearBranchMergeDuplicateCycleAndOutcomeRelations()
    {
        var pages = new Dictionary<string, (long Id, string Html)>
        {
            ["A"] = (1, Html(("Leads to", "B"), ("Leads to", "C"), ("Leads to", "B"))),
            ["B"] = (2, Html(("Success", "D"))),
            ["C"] = (3, Html(("Failure", "D"))),
            ["D"] = (4, Html(("Leads to", "A")))
        };
        var source = new FakeSource(pages);
        var crawler = Crawler(source);
        var result = await crawler.CrawlAsync(Url("A").AbsoluteUri, CancellationToken.None);

        Assert.Equal(4, result.Quests.Count);
        Assert.Equal(5, result.Edges.Count);
        Assert.Equal("wiki-manual:fandom-page:1", result.QuestlineKey);
        Assert.True(result.CrawlStats.DurationMilliseconds >= 0);
        Assert.Equal(4, source.Fetches.Count);
        Assert.All(source.Fetches.Values, count => Assert.Equal(1, count));
        Assert.Contains(result.Edges, x => x.FromName == "B" && x.Outcome == "Success" && x.ToName == "D");
        Assert.Contains(result.Edges, x => x.FromName == "C" && x.Outcome == "Failure" && x.ToName == "D");
        Assert.True(result.CrawlStats.DuplicatePagesSkipped >= 2);
    }

    [Fact]
    public async Task PreviousRelationshipPointsTowardCurrentAndDeadEndTerminates()
    {
        var source = new FakeSource(new()
        {
            ["B"] = (2, Html(("Previous", "A"))),
            ["A"] = (1, Html())
        });
        var result = await Crawler(source).CrawlAsync(Url("B").AbsoluteUri, CancellationToken.None);
        Assert.Single(result.Edges);
        Assert.Equal("wiki-manual:fandom-page:2", result.QuestlineKey);
        Assert.Equal("A", result.Edges[0].FromName);
        Assert.Equal("B", result.Edges[0].ToName);
    }

    [Fact]
    public async Task MalformedLinkedQuestIsReportedWithoutHidingTheValidSeed()
    {
        var source = new FakeSource(new() { ["A"] = (1, Html(("Leads to", "Broken"))), ["Broken"] = (2, "<p>not a quest</p>") });
        var result = await Crawler(source).CrawlAsync(Url("A").AbsoluteUri, CancellationToken.None);
        Assert.Single(result.Quests);
        Assert.Single(result.UnresolvedLinks);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task MaxNodeLimitStopsTheCrawl()
    {
        var source = new FakeSource(new() { ["A"] = (1, Html(("Leads to", "B"))), ["B"] = (2, Html(("Leads to", "C"))), ["C"] = (3, Html()) });
        var settings = Options.Create(new SeasonalWikiOptions { MaxQuests = 2, RequestDelay = TimeSpan.Zero });
        var crawler = new SeasonalWikiCrawler(source, new SeasonalWikiPageParser(), settings);
        var error = await Assert.ThrowsAsync<SeasonalWikiException>(() => crawler.CrawlAsync(Url("A").AbsoluteUri, CancellationToken.None));
        Assert.Equal("wiki_crawl_limit_reached", error.Code);
    }

    [Fact]
    public async Task ClientRejectsRedirectToUnauthorizedHost()
    {
        var handler = new RedirectHandler();
        var client = new SeasonalWikiClient(new HttpClient(handler), Options.Create(new SeasonalWikiOptions()));
        var error = await Assert.ThrowsAsync<SeasonalWikiException>(() => client.FetchAsync(Url("A"), CancellationToken.None));
        Assert.Equal("wiki_redirect_rejected", error.Code);
    }

    [Fact]
    public async Task ClientSanitizesNetworkAndMalformedApiFailures()
    {
        var networkClient = new SeasonalWikiClient(new HttpClient(new ThrowingHandler()), Options.Create(new SeasonalWikiOptions()));
        var network = await Assert.ThrowsAsync<SeasonalWikiException>(() => networkClient.FetchAsync(Url("A"), CancellationToken.None));
        Assert.Equal("wiki_fetch_failed", network.Code);

        var malformedClient = new SeasonalWikiClient(new HttpClient(new JsonHandler("{\"parse\":{\"title\":1}}")),
            Options.Create(new SeasonalWikiOptions()));
        var malformed = await Assert.ThrowsAsync<SeasonalWikiException>(() => malformedClient.FetchAsync(Url("A"), CancellationToken.None));
        Assert.Equal("wiki_page_unrecognized", malformed.Code);
    }

    private static SeasonalWikiCrawler Crawler(ISeasonalWikiPageSource source) => new(source, new SeasonalWikiPageParser(),
        Options.Create(new SeasonalWikiOptions { RequestDelay = TimeSpan.Zero }));
    private static Uri Url(string title) => new($"https://escapefromtarkov.fandom.com/wiki/{title}");
    private static string Html(params (string Label, string Target)[] relations) => $"""
        <div id="va-infobox0-content"><div class="va-infobox-cont"><table><tr><td class="va-infobox-label">Given by</td><td class="va-infobox-content">Trader</td></tr></table>
        <table><tr>{string.Join("", relations.Select(x => $"<td class=\"va-infobox-content\">{x.Label}:<a href=\"/wiki/{x.Target}\">{x.Target}</a></td>"))}</tr></table></div></div>
        <h2><span id="Objectives">Objectives</span></h2><ul><li>Do the quest</li></ul><h2><span id="Rewards">Rewards</span></h2><ul><li>Reward</li></ul>
        """;

    private sealed class FakeSource(Dictionary<string, (long Id, string Html)> pages) : ISeasonalWikiPageSource
    {
        public Dictionary<string, int> Fetches { get; } = [];
        public Task<SeasonalWikiSourcePage> FetchAsync(Uri pageUrl, CancellationToken cancellationToken)
        {
            var title = SeasonalWikiUrlPolicy.PageTitle(pageUrl);
            Fetches[title] = Fetches.GetValueOrDefault(title) + 1;
            var page = pages[title];
            return Task.FromResult(new SeasonalWikiSourcePage(pageUrl, pageUrl, page.Id, title, page.Html));
        }
    }

    private sealed class RedirectHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("http://127.0.0.1/private") } });
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Test-only upstream failure");
    }

    private sealed class JsonHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
            });
    }
}
