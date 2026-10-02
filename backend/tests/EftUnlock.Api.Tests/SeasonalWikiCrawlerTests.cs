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
    public void ParserRecognizesOtherChoicesAndEveryPreviousOrTarget()
    {
        var final = new SeasonalWikiPageParser().Parse(new(Url("Branch"), Url("Branch"), 1, "Branch",
            Html(("Leads to", "Merge"), ("Other choices", "Alternative"))));

        Assert.Contains(final.Relations, relation => relation.TargetUrl == Url("Merge") &&
            relation.Direction == SeasonalWikiRelationDirection.CurrentToNext && relation.Outcome == SeasonalWikiRelationOutcome.Normal);
        Assert.Contains(final.Relations, relation => relation.TargetUrl == Url("Alternative") &&
            relation.Direction == SeasonalWikiRelationDirection.CurrentToNext && relation.Outcome == SeasonalWikiRelationOutcome.Choice);
        Assert.DoesNotContain(final.Relations, relation => relation.Outcome == SeasonalWikiRelationOutcome.Failure);

        var merge = new SeasonalWikiPageParser().Parse(new(Url("Merge"), Url("Merge"), 3, "Merge",
            PageHtml("Trader", """
                <td class="va-infobox-content">Previous:<br><a href="/wiki/Branch">Branch</a><br>or<br><a href="/wiki/Alternative">Alternative</a></td>
                """)));
        var previous = merge.Relations.Where(relation => relation.Direction == SeasonalWikiRelationDirection.PreviousToCurrent).ToArray();
        Assert.Equal(2, previous.Length);
        Assert.Contains(previous, relation => relation.TargetUrl == Url("Branch"));
        Assert.Contains(previous, relation => relation.TargetUrl == Url("Alternative"));
    }

    [Fact]
    public async Task CrawlReconcilesReciprocalChoiceAnnotationsWithDirectionalPreviousAndKeepsOneMergeNode()
    {
        var source = new FakeSource(new()
        {
            ["Branch"] = (1, Html(("Leads to", "Merge"), ("Other choices", "Alternative"))),
            ["Alternative"] = (2, Html(("Previous", "Branch"), ("Leads to", "Merge"), ("Other choices", "Branch"))),
            ["Merge"] = (3, PageHtml("Trader", """
                <td class="va-infobox-content">Previous:<br><a href="/wiki/Branch">Branch</a><br>or<br><a href="/wiki/Alternative">Alternative</a></td>
                """))
        });

        var result = await Crawler(source).CrawlAsync(Url("Branch").AbsoluteUri, CancellationToken.None);

        Assert.Equal(3, result.Quests.Count);
        Assert.Single(result.Quests, quest => quest.Name == "Merge");
        Assert.Equal(3, result.Edges.Count);
        Assert.Contains(result.Edges, edge => edge.FromName == "Branch" && edge.Outcome == "Normal" && edge.ToName == "Merge");
        Assert.Contains(result.Edges, edge => edge.FromName == "Branch" && edge.Outcome == "Choice" && edge.ToName == "Alternative");
        Assert.Contains(result.Edges, edge => edge.FromName == "Alternative" && edge.Outcome == "Normal" && edge.ToName == "Merge");
        Assert.DoesNotContain(result.Edges, edge => edge.Outcome == "Failure");
    }

    [Fact]
    public async Task CrawlRetainsLargeTraderlessPageAndWarnsWithoutRejectingIt()
    {
        var objectives = Enumerable.Range(1, 37).Select(index => $"Objective {index}");
        var source = new FakeSource(new()
        {
            ["Chapter"] = (1, PageHtml(null,
                "<td class=\"va-infobox-content\">Leads to:<a href=\"/wiki/Quest\">Quest</a></td>", objectives)),
            ["Quest"] = (2, Html(("Previous", "Chapter")))
        });

        var result = await Crawler(source).CrawlAsync(Url("Chapter").AbsoluteUri, CancellationToken.None);

        var chapter = Assert.Single(result.Quests, quest => quest.Name == "Chapter");
        Assert.Null(chapter.Trader);
        Assert.Equal(37, chapter.Objectives.Count);
        Assert.Contains(result.Warnings, warning => warning == "Trader unresolved for Chapter.");
        Assert.Contains(result.Edges, edge => edge.FromName == "Chapter" && edge.ToName == "Quest");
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
    private static string Html(params (string Label, string Target)[] relations) => PageHtml("Trader",
        string.Join("", relations.Select(x => $"<td class=\"va-infobox-content\">{x.Label}:<a href=\"/wiki/{x.Target}\">{x.Target}</a></td>")));

    private static string PageHtml(string? trader, string relatedCells, IEnumerable<string>? objectives = null) => $"""
        <div id="va-infobox0-content"><div class="va-infobox-cont">
        <table class="va-infobox-group"><tr><th class="va-infobox-header">Quest data</th></tr>
        {(trader is null ? "" : $"<tr><td class=\"va-infobox-label\">Given by</td><td class=\"va-infobox-content\">{trader}</td></tr>")}</table>
        <table class="va-infobox-group"><tr><th class="va-infobox-header">Related quests</th></tr><tr>{relatedCells}</tr></table>
        </div></div>
        <h2><span id="Objectives">Objectives</span></h2><ul>{string.Join("", (objectives ?? ["Do the quest"]).Select(value => $"<li>{value}</li>"))}</ul>
        <h2><span id="Rewards">Rewards</span></h2><ul><li>Reward</li></ul>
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
