using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Queries;
using EftUnlock.Infrastructure.Sync;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class AcquisitionGraphEndpointTests
{
    [LocalPostgresFact]
    public async Task EveryMethodBuildsItsSemanticPathAndQuestDagRemainsAuthoritative()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        long itemId, otherItemId, legacyOfferId;
        await using (var db = database.Context())
        {
            var item = new Item { TarkovId = "target", Name = "Graph target", ShortName = "Target", IconUrl = "https://example.test/item.png", UpdatedAt = DateTimeOffset.UtcNow };
            var other = new Item { TarkovId = "other", Name = "Other item", UpdatedAt = DateTimeOffset.UtcNow };
            var currency = new Item { TarkovId = "currency", Name = "Roubles", UpdatedAt = DateTimeOffset.UtcNow };
            var ingredient = new Item { TarkovId = "ingredient", Name = "Part", UpdatedAt = DateTimeOffset.UtcNow };
            var trader = new Trader { TarkovId = "trader", Name = "Mechanic" };
            var root = new QuestTask { TarkovId = "root", Name = "Root quest", Trader = trader, MinPlayerLevel = 20 };
            var left = new QuestTask { TarkovId = "left", Name = "Left branch", Trader = trader };
            var right = new QuestTask { TarkovId = "right", Name = "Right branch" };
            var shared = new QuestTask { TarkovId = "shared", Name = "Shared ancestor", WikiUrl = "https://example.test/shared" };
            var station = new HideoutStation { TarkovId = "workbench", Name = "Workbench" };
            db.AddRange(item, other, currency, ingredient, trader, root, left, right, shared, station);
            await db.SaveChangesAsync();
            itemId = item.Id; otherItemId = other.Id;
            db.TaskPrerequisites.AddRange(
                new() { Task = root, RequiredTask = left, RequiredStatuses = ["complete", "active"] },
                new() { Task = root, RequiredTask = right, RequiredStatuses = ["failed"] },
                new() { Task = left, RequiredTask = shared, RequiredStatuses = ["complete"] },
                new() { Task = right, RequiredTask = shared, RequiredStatuses = ["active"] },
                new() { Task = shared, RequiredTask = root, RequiredStatuses = ["complete"] });
            db.TaskTraderRequirements.Add(new() { Task = shared, Trader = trader, RequirementType = "reputation", CompareMethod = ">=", Value = 0.5m });
            db.TaskGlobalVariableRequirements.Add(new() { Task = shared, SourceConditionId = "global", VariableId = "opaque", CompareMethod = ">=", Value = 2 });
            db.TaskDialogueRequirements.Add(new() { Task = shared, SourceConditionId = "dialogue", Traders = [new() { Trader = trader }] });
            db.TaskObjectives.Add(new() { Task = shared, ObjectiveId = "objective", ObjectiveType = "shoot", RawPayload = "{\"count\":2,\"items\":[\"ingredient\"],\"type\":\"shoot\",\"variant\":{\"headshots\":true}}" });

            var normalSale = new TraderOffer { SourceType = OfferSourceType.MoneySale, OfferedItem = item, Trader = trader, MinTraderLevel = 1, CurrencyItem = currency, Price = 100 };
            var gatedSale = new TraderOffer { SourceType = OfferSourceType.MoneySale, OfferedItem = item, Trader = trader, MinTraderLevel = 2, CurrencyItem = currency, Price = 200, TaskUnlock = root };
            var normalBarter = new TraderOffer { SourceType = OfferSourceType.Barter, ExternalOfferId = "barter-normal", OfferedItem = item, Trader = trader, MinTraderLevel = 1, Costs = [new() { RequiredItem = ingredient, Quantity = 2 }] };
            var gatedBarter = new TraderOffer { SourceType = OfferSourceType.Barter, ExternalOfferId = "barter-gated", OfferedItem = item, Trader = trader, MinTraderLevel = 2, TaskUnlock = root, Costs = [new() { RequiredItem = ingredient, Quantity = 3 }] };
            db.TraderOffers.AddRange(normalSale, gatedSale, normalBarter, gatedBarter);
            db.Crafts.AddRange(
                new() { ExternalCraftId = "craft-normal", OutputItem = item, OutputQuantity = 2, HideoutStation = station, StationLevel = 1, Inputs = [new() { RequiredItem = ingredient, Quantity = 1 }] },
                new() { ExternalCraftId = "craft-gated", OutputItem = item, OutputQuantity = 3, HideoutStation = station, StationLevel = 2, TaskUnlock = root, Inputs = [new() { RequiredItem = ingredient, Quantity = 4 }] });
            db.TaskItemRewards.AddRange(
                new() { Task = root, Item = item, RewardState = TaskItemRewardState.Finish, Quantity = 5 },
                new() { Task = root, Item = item, RewardState = TaskItemRewardState.Start, Quantity = 6 });
            await db.SaveChangesAsync();
            legacyOfferId = gatedSale.Id;
        }

        using var outage = new ItemEndpointTests.OutageHandler();
        await using var app = database.App(outage);
        using var http = app.CreateClient();
        var methods = (await http.GetFromJsonAsync<AcquisitionMethodsResponse>($"/api/items/{itemId}/acquisition-methods"))!.AcquisitionMethods;
        Assert.Equal(8, methods.Count);

        foreach (var method in methods)
        {
            var path = $"/api/items/{itemId}/acquisition-path?methodId={Uri.EscapeDataString(method.Id)}";
            var graph = (await http.GetFromJsonAsync<AcquisitionPathResponse>(path))!;
            Assert.Equal(method.Id, graph.AcquisitionMethod.Id);
            Assert.Single(graph.Nodes.OfType<AcquisitionItemGraphNode>());
            Assert.Equal("item:" + itemId, graph.Nodes.OfType<AcquisitionItemGraphNode>().Single().Id);
            Assert.Equal(graph.Nodes.Select(x => x.Id).Distinct().Count(), graph.Nodes.Count);
            if (method == methods[0])
                Assert.Equal(await http.GetStringAsync(path), await http.GetStringAsync(path));

            if (!method.HasQuestPath)
            {
                Assert.Empty(graph.Nodes.OfType<AcquisitionQuestGraphNode>());
                Assert.Equal(2, graph.Nodes.Count);
                Assert.Single(graph.Edges, x => x.Type == "AcquisitionProducesItem");
                Assert.DoesNotContain(graph.Edges, x => x.Type.StartsWith("Quest", StringComparison.Ordinal));
                Assert.Equal(new[] { 0, 1 }, graph.Nodes.Select(x => x.DependencyDepth));
                continue;
            }

            var quests = graph.Nodes.OfType<AcquisitionQuestGraphNode>().ToArray();
            Assert.Equal(4, quests.Length);
            Assert.Single(quests, x => x.Quest.TarkovId == "shared");
            Assert.Equal(new[] { 2, 1, 1, 0 }, quests.Select(x => x.Quest.DependencyDepth));
            Assert.Equal(4, graph.Edges.Count(x => x.Type == "QuestPrerequisite"));
            Assert.Equal(1, graph.Metadata.SkippedCycleEdgeCount);
            Assert.True(graph.Metadata.IsPartial); Assert.True(graph.Metadata.HasAdditionalGates);
            var shared = quests.Single(x => x.Quest.TarkovId == "shared");
            Assert.True(shared.Quest.HasTraderRequirements);
            Assert.True(shared.Quest.AdditionalRequirements.HasAdditionalGates);
            var objective = Assert.Single(shared.Objectives);
            Assert.Equal("shoot", objective.Type);
            Assert.True(objective.RawPayload.GetProperty("variant").GetProperty("headshots").GetBoolean());
            Assert.Equal("Part", Assert.Single(objective.ReferencedItems).Name);
            var rootQuest = quests.Single(x => x.Quest.TarkovId == "root");
            Assert.Equal(5m, Assert.Single(rootQuest.CompletionRewards).Quantity);
            Assert.Equal(6m, Assert.Single(rootQuest.StartItems).Quantity);
            Assert.Equal("Graph target", Assert.Single(rootQuest.CompletionRewards).Item.Name);
            Assert.Equal(new[] { "complete", "active" }, Assert.Single(graph.Edges,
                x => x.Type == "QuestPrerequisite" && x.ToNodeId == "quest:" + quests.Single(q => q.Quest.TarkovId == "root").Quest.Id &&
                    x.FromNodeId == "quest:" + quests.Single(q => q.Quest.TarkovId == "left").Quest.Id).RequiredStatuses);

            if (method is QuestCompletionRewardAcquisition)
            {
                Assert.DoesNotContain(graph.Nodes, x => x.Id.StartsWith("acquisition:", StringComparison.Ordinal));
                Assert.Single(graph.Edges, x => x.Type == "QuestRewardsItem");
            }
            else if (method is QuestStartItemAcquisition)
            {
                Assert.DoesNotContain(graph.Nodes, x => x.Id.StartsWith("acquisition:", StringComparison.Ordinal));
                Assert.Single(graph.Edges, x => x.Type == "QuestProvidesStartItem");
            }
            else
            {
                Assert.Single(graph.Nodes, x => x.Id == "acquisition:" + method.Id);
                Assert.Single(graph.Edges, x => x.Type == "QuestUnlocksAcquisition");
                Assert.Single(graph.Edges, x => x.Type == "AcquisitionProducesItem");
            }
        }

        var sale = methods.OfType<TraderSaleAcquisition>().First(x => !x.HasQuestPath);
        await Problem(http, $"/api/items/{otherItemId}/acquisition-path?methodId={Uri.EscapeDataString(sale.Id)}", HttpStatusCode.NotFound, "acquisition_method_not_found");
        await Problem(http, $"/api/items/{itemId}/acquisition-path?methodId=sale:9223372036854775807", HttpStatusCode.NotFound, "acquisition_method_not_found");
        await Problem(http, $"/api/items/9223372036854775807/acquisition-path?methodId={Uri.EscapeDataString(sale.Id)}", HttpStatusCode.NotFound, "item_not_found");
        foreach (var suffix in new[] { "", "bad", "sale:0", "unknown:value" })
            await Problem(http, $"/api/items/{itemId}/acquisition-path?methodId={Uri.EscapeDataString(suffix)}", HttpStatusCode.BadRequest, "invalid_method_id");

        // Compatibility graph keeps its original DTO and offer-ID semantics.
        var legacy = (await http.GetFromJsonAsync<UnlockPathResponse>($"/api/items/{itemId}/unlock-path?offerId={legacyOfferId}"))!;
        Assert.Equal(legacyOfferId.ToString(), legacy.Offer.Id);
        Assert.DoesNotContain("nodeType", JsonSerializer.Serialize(legacy));
        Assert.Equal(0, outage.Calls);
    }

    [LocalPostgresFact]
    public async Task CapturedQuestGatedCraftAndStartItemResolveWithoutLiveUpstream()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        using (var source = new AcquisitionFixtureHandler())
        using (var http = new HttpClient(source))
        await using (var db = database.Context())
        {
            var client = new TarkovJsonClient(http, Options.Create(new TarkovJsonOptions()), NullLogger<TarkovJsonClient>.Instance);
            Assert.Equal("Succeeded", (await new SyncService(db, client, Options.Create(new SyncOptions
            {
                MinimumItems = 1, MinimumTasks = 1, MinimumTraders = 1, MinimumCrafts = 1
            }), NullLogger<SyncService>.Instance).RunAsync()).Status);
        }
        long craftItemId, startItemId;
        await using (var db = database.Context())
        {
            craftItemId = await db.Items.Where(x => x.TarkovId == "5fd20ff893a8961fc660a954").Select(x => x.Id).SingleAsync();
            startItemId = await db.Items.Where(x => x.TarkovId == "5fc275cf85fd526b824a571a").Select(x => x.Id).SingleAsync();
        }
        using var outage = new ItemEndpointTests.OutageHandler();
        await using var app = database.App(outage);
        using var clientHttp = app.CreateClient();
        var craft = (await clientHttp.GetFromJsonAsync<AcquisitionPathResponse>(
            $"/api/items/{craftItemId}/acquisition-path?methodId=craft:655b4669b71eeb7c4168c625"))!;
        Assert.IsType<CraftAcquisition>(craft.AcquisitionMethod);
        Assert.Single(craft.Edges, x => x.Type == "QuestUnlocksAcquisition");
        Assert.Single(craft.Edges, x => x.Type == "AcquisitionProducesItem");

        var methods = (await clientHttp.GetFromJsonAsync<AcquisitionMethodsResponse>($"/api/items/{startItemId}/acquisition-methods"))!;
        var start = methods.AcquisitionMethods.OfType<QuestStartItemAcquisition>().First();
        var startGraph = (await clientHttp.GetFromJsonAsync<AcquisitionPathResponse>(
            $"/api/items/{startItemId}/acquisition-path?methodId={Uri.EscapeDataString(start.Id)}"))!;
        Assert.Single(startGraph.Edges, x => x.Type == "QuestProvidesStartItem");
        Assert.DoesNotContain(startGraph.Nodes, x => x.Id.StartsWith("acquisition:", StringComparison.Ordinal));
        Assert.Equal(0, outage.Calls);
    }

    private static async Task Problem(HttpClient http, string path, HttpStatusCode status, string code)
    {
        using var response = await http.GetAsync(path);
        Assert.Equal(status, response.StatusCode);
        var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal(code, problem["code"]!.GetValue<string>());
    }

    private sealed class AcquisitionFixtureHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, JsonNode> payloads = AcquisitionFixtures.Payloads();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payloads[request.RequestUri!.Segments.Last()].ToJsonString())
            });
    }
}
