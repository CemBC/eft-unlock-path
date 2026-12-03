using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Queries;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class GraphEndpointTests
{
    [LocalPostgresFact]
    public async Task GraphPreservesStatusesAndAllGateMetadataWithoutAddingGateEdges()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        await database.Import();
        long itemId, moneyId, barterId, targetId, ancestorId;
        await using (var db = database.Context())
        {
            var item = await db.Items.SingleAsync(x => x.TarkovId == "5aafbde786f774389d0cbc0f"); itemId = item.Id;
            var money = await db.TraderOffers.SingleAsync(x => x.OfferedItemId == item.Id && x.SourceType == OfferSourceType.MoneySale && x.TaskUnlockId != null);
            moneyId = money.Id; targetId = money.TaskUnlockId!.Value;
            barterId = (await db.TraderOffers.SingleAsync(x => x.OfferedItemId == item.Id && x.SourceType == OfferSourceType.Barter && x.TaskUnlockId != null)).Id;
            var trader = await db.Traders.SingleAsync(x => x.TarkovId == "5a7c2eca46aef81a7ca2145d");
            var a = new QuestTask { TarkovId = "graph-A", Name = "Localized ancestor", MinPlayerLevel = 17, TraderId = trader.Id, WikiUrl = "https://example.invalid/quest" };
            var b = new QuestTask { TarkovId = "graph-B", Name = "Branch" };
            var unrelated = new QuestTask { TarkovId = "graph-unrelated", Name = "Not a prerequisite" };
            db.AddRange(a, b, unrelated); await db.SaveChangesAsync(); ancestorId = a.Id;
            db.TaskPrerequisites.AddRange(
                new TaskPrerequisite { TaskId = targetId, RequiredTaskId = a.Id, RequiredStatuses = ["complete", "active"] },
                new TaskPrerequisite { TaskId = targetId, RequiredTaskId = b.Id, RequiredStatuses = ["complete"] },
                new TaskPrerequisite { TaskId = b.Id, RequiredTaskId = a.Id, RequiredStatuses = ["failed"] },
                new TaskPrerequisite { TaskId = unrelated.Id, RequiredTaskId = unrelated.Id, RequiredStatuses = ["complete"] });
            db.TaskGlobalVariableRequirements.Add(new() { TaskId = a.Id, SourceConditionId = "ancestor-global", VariableId = unrelated.TarkovId, CompareMethod = "<", Value = 1.25m });
            db.TaskTraderRequirements.Add(new() { TaskId = a.Id, SourceRequirementId = "ancestor-trader", TraderId = trader.Id, RequirementType = "reputation", CompareMethod = "<", Value = -1m });
            db.TaskDialogueRequirements.Add(new() { TaskId = a.Id, SourceConditionId = "ancestor-dialogue", Traders = [new() { TraderId = trader.Id }] });
            await db.SaveChangesAsync();
        }
        using var outage = new ItemEndpointTests.OutageHandler();
        var queries = new ItemEndpointTests.QueryCommands();
        var log = new GraphLog();
        await using var app = database.App(outage, queries).WithWebHostBuilder(builder => builder.ConfigureServices(services => services.AddSingleton<ILogger<GraphQueryService>>(log)));
        using var http = app.CreateClient();
        var path = $"/api/items/{itemId}/unlock-path?offerId={moneyId}";
        var result = (await http.GetFromJsonAsync<UnlockPathResponse>(path))!;
        Assert.Equal(8, queries.Sql.Count);
        Assert.Equal(moneyId.ToString(), result.Offer.Id); Assert.Equal("MoneySale", result.Offer.SourceType); Assert.Null(result.Offer.ExternalOfferId);
        Assert.NotNull(result.Offer.CurrencyItem);
        Assert.Equal(targetId.ToString(), result.UnlockTask.Id);
        Assert.Equal(3, result.Graph.Nodes.Count); Assert.Equal(3, result.Graph.Edges.Count);
        Assert.DoesNotContain(result.Graph.Nodes, x => x.TarkovId == "graph-unrelated");
        Assert.Equal(new[] { 2, 1, 0 }, result.Graph.Nodes.Select(x => x.DependencyDepth));
        var ancestor = Assert.Single(result.Graph.Nodes, x => x.TarkovId == "graph-A");
        Assert.Equal("Localized ancestor", ancestor.Name); Assert.Equal(17, ancestor.MinPlayerLevel);
        Assert.Equal("Synthetic translation 0051", ancestor.Trader!.Name); Assert.Equal("https://example.invalid/quest", ancestor.WikiUrl);
        Assert.False(ancestor.IsUnlockTask); Assert.True(ancestor.HasTraderRequirements);
        var requirement = Assert.Single(ancestor.TraderRequirements);
        Assert.Equal("reputation", requirement.Type); Assert.Equal("<", requirement.CompareMethod); Assert.Equal(-1m, requirement.Value);
        var global = Assert.Single(ancestor.AdditionalRequirements.GlobalVariableRequirements);
        Assert.Equal("graph-unrelated", global.VariableId); Assert.Equal(1.25m, global.Value); Assert.Equal("<", global.CompareMethod);
        Assert.Equal("Synthetic translation 0051", Assert.Single(Assert.Single(ancestor.AdditionalRequirements.DialogueRequirements).Traders).Name);
        Assert.True(result.Graph.Metadata.HasAdditionalGates); Assert.True(result.Graph.Metadata.IsPartial);
        Assert.Equal(0, result.Graph.Metadata.SkippedCycleEdgeCount); Assert.Empty(log.Messages);
        Assert.Equal(new[] { "complete", "active" }, Assert.Single(result.Graph.Edges, x => x.FromTaskId == ancestor.Id && x.ToTaskId == targetId.ToString()).RequiredStatuses);
        Assert.Contains(result.Graph.Edges, x => x.RequiredStatuses.SequenceEqual(new[] { "failed" }));
        Assert.True(Assert.Single(result.Graph.Nodes, x => x.IsUnlockTask).AdditionalRequirements.HasAdditionalGates);
        Assert.Equal(await http.GetStringAsync(path), await http.GetStringAsync(path));
        var json = JsonNode.Parse(await http.GetStringAsync(path))!;
        Assert.Null(json["graph"]!["nodes"]![0]!["position"]);
        Assert.Null(json["graph"]!["nodes"]![0]!["x"]);

        var barter = (await http.GetFromJsonAsync<UnlockPathResponse>($"/api/items/{itemId}/unlock-path?offerId={barterId}"))!;
        Assert.Equal("Barter", barter.Offer.SourceType); Assert.Equal("6aacf114321213603308074b5", barter.Offer.ExternalOfferId); Assert.Null(barter.Offer.CurrencyItem);
        Assert.Empty(barter.Graph.Edges); Assert.Equal(0, Assert.Single(barter.Graph.Nodes).DependencyDepth);
        Assert.True(barter.Graph.Metadata.HasAdditionalGates);

        // Malformed reachable cycle is diagnosed, omitted, and still returns a usable 200 response.
        await using (var db = database.Context())
        {
            db.TaskPrerequisites.Add(new() { TaskId = ancestorId, RequiredTaskId = targetId, RequiredStatuses = ["active"] });
            await db.SaveChangesAsync();
        }
        var cyclic = (await http.GetFromJsonAsync<UnlockPathResponse>(path))!;
        Assert.Equal(1, cyclic.Graph.Metadata.SkippedCycleEdgeCount);
        Assert.Equal(3, cyclic.Graph.Edges.Count); Assert.Single(log.Messages);
        Assert.DoesNotContain(cyclic.Graph.Edges, x => x.FromTaskId == targetId.ToString() && x.ToTaskId == ancestorId.ToString());
        Assert.Equal(0, outage.Calls);
    }

    [LocalPostgresFact]
    public async Task SelectionErrorsAndSingleOptionResolutionFollowContract()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        using var outage = new ItemEndpointTests.OutageHandler();
        await using var app = database.App(outage);
        using var http = app.CreateClient();
        await Problem(http, "/api/items/1/unlock-path?offerId=1", HttpStatusCode.ServiceUnavailable);
        await database.Import();
        long itemId, moneyId, otherItemId, noOfferId;
        await using (var db = database.Context())
        {
            itemId = (await db.Items.SingleAsync(x => x.TarkovId == "5aafbde786f774389d0cbc0f")).Id;
            moneyId = (await db.TraderOffers.SingleAsync(x => x.OfferedItemId == itemId && x.SourceType == OfferSourceType.MoneySale && x.TaskUnlockId != null)).Id;
            otherItemId = (await db.Items.SingleAsync(x => x.TarkovId == "58d2912286f7744e27117493")).Id;
            noOfferId = (await db.Items.SingleAsync(x => x.TarkovId == "5449016a4bdc2d6f028b456f")).Id;
        }
        await Problem(http, "/api/items/9223372036854775807/unlock-path?offerId=1", HttpStatusCode.NotFound);
        await Problem(http, $"/api/items/{itemId}/unlock-path?offerId=9223372036854775807", HttpStatusCode.NotFound);
        await Problem(http, $"/api/items/{otherItemId}/unlock-path?offerId={moneyId}", HttpStatusCode.NotFound);
        await Problem(http, $"/api/items/{noOfferId}/unlock-path", HttpStatusCode.NotFound);
        await Problem(http, $"/api/items/{itemId}/unlock-path", HttpStatusCode.BadRequest);
        foreach (var suffix in new[] { "0", "-1", "bad", "" })
            await Problem(http, $"/api/items/{itemId}/unlock-path?offerId={suffix}", HttpStatusCode.BadRequest);
        await Problem(http, "/api/items/bad/unlock-path", HttpStatusCode.BadRequest);
        await using (var db = database.Context())
        {
            db.RemoveRange(await db.TraderOffers.Where(x => x.OfferedItemId == itemId && x.Id != moneyId).ToListAsync()); await db.SaveChangesAsync();
        }
        var single = (await http.GetFromJsonAsync<UnlockPathResponse>($"/api/items/{itemId}/unlock-path"))!;
        Assert.Equal(moneyId.ToString(), single.Offer.Id);
        Assert.Equal(0, outage.Calls);
    }

    private static async Task Problem(HttpClient http, string path, HttpStatusCode status)
    {
        using var response = await http.GetAsync(path); Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
    }
    private sealed class GraphLog : ILogger<GraphQueryService>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }
}
