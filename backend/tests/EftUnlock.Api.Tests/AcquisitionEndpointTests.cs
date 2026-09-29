using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EftUnlock.Infrastructure;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Queries;
using EftUnlock.Infrastructure.Sync;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class AcquisitionEndpointTests
{
    [LocalPostgresFact]
    public async Task GeneralizedMethodsCountsOrderingAndLegacyRoutesRemainCompatible()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        long outputId;
        await using (var db = database.Context())
        {
            var output = new Item { TarkovId = "target", Name = "Target multi acquisition item", ShortName = "Target", UpdatedAt = DateTimeOffset.UtcNow };
            var emptyItem = new Item { TarkovId = "empty", Name = "Target empty item", UpdatedAt = DateTimeOffset.UtcNow };
            var currency = new Item { TarkovId = "currency", Name = "Roubles", ShortName = "RUB", UpdatedAt = DateTimeOffset.UtcNow };
            var ingredient = new Item { TarkovId = "ingredient", Name = "Required part", UpdatedAt = DateTimeOffset.UtcNow };
            var gp = new Item { TarkovId = GpCoinQuantity.ItemId, Name = "GP coin", UpdatedAt = DateTimeOffset.UtcNow };
            var trader = new Trader { TarkovId = "trader", Name = "Mechanic" };
            var sourceTask = new QuestTask { TarkovId = "task", Name = "Source quest", Trader = trader, MinPlayerLevel = 12, WikiUrl = "https://example.test/task" };
            var station = new HideoutStation { TarkovId = "workbench", Name = "Workbench" };
            db.AddRange(output, emptyItem, currency, ingredient, gp, trader, sourceTask, station);
            await db.SaveChangesAsync();
            outputId = output.Id;

            db.TraderOffers.AddRange(
                new() { SourceType = OfferSourceType.MoneySale, OfferedItem = output, Trader = trader, MinTraderLevel = 1, CurrencyItem = currency, Price = 100, OutputQuantity = 1, BuyLimit = 3, RestockAmount = 10 },
                new() { SourceType = OfferSourceType.MoneySale, OfferedItem = output, Trader = trader, MinTraderLevel = 2, CurrencyItem = currency, Price = 200, OutputQuantity = 2, TaskUnlock = sourceTask },
                new() { SourceType = OfferSourceType.Barter, ExternalOfferId = "barter-a", OfferedItem = output, Trader = trader, MinTraderLevel = 1, OutputQuantity = 3,
                    Costs = [new() { RequiredItem = ingredient, Quantity = 2.5m }] },
                new() { SourceType = OfferSourceType.Barter, ExternalOfferId = "barter-b", OfferedItem = output, Trader = trader, MinTraderLevel = 2, OutputQuantity = 4, TaskUnlock = sourceTask,
                    Costs = [new() { RequiredItem = ingredient, Quantity = 5 }, new() { RequiredItem = gp, Quantity = 93.57m }] });
            db.Crafts.AddRange(
                new() { ExternalCraftId = "craft-a", OutputItem = output, OutputQuantity = 5, HideoutStation = station, StationLevel = 2, DurationSeconds = 60,
                    Inputs = [new() { RequiredItem = ingredient, Quantity = 1.5m }] },
                new() { ExternalCraftId = "craft-b", OutputItem = output, OutputQuantity = 6, HideoutStation = station, StationLevel = 3, DurationSeconds = 120, TaskUnlock = sourceTask,
                    GameEditions = ["edge_of_darkness", "eod_tue_edition"],
                    Inputs = [new() { RequiredItem = ingredient, Quantity = 3 }] });
            db.TaskItemRewards.AddRange(
                new() { Task = sourceTask, Item = output, RewardState = TaskItemRewardState.Finish, Quantity = 7 },
                new() { Task = sourceTask, Item = output, RewardState = TaskItemRewardState.Start, Quantity = 8 });
            await db.SaveChangesAsync();
        }

        using var outage = new ItemEndpointTests.OutageHandler();
        var commands = new ItemEndpointTests.QueryCommands();
        await using var app = database.App(outage, commands);
        using var http = app.CreateClient();
        var search = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=Target"))!;
        // Readiness, categories, candidates, page, and three page-bounded aggregates.
        // The command count must not grow with the number of returned items.
        Assert.Equal(7, commands.Sql.Count);
        Assert.Equal(3, commands.Sql.Count(sql => sql.Contains("GROUP BY", StringComparison.OrdinalIgnoreCase)));
        var target = search.Items.Single(x => x.TarkovId == "target");
        Assert.Equal((8, 5, 2), (target.AcquisitionMethodCount, target.QuestPathCount, target.QuestGatedUnlockCount));
        var emptyResult = search.Items.Single(x => x.TarkovId == "empty");
        Assert.Equal((0, 0, 0), (emptyResult.AcquisitionMethodCount, emptyResult.QuestPathCount, emptyResult.QuestGatedUnlockCount));

        commands.Sql.Clear();
        var response = (await http.GetFromJsonAsync<AcquisitionMethodsResponse>($"/api/items/{outputId}/acquisition-methods"))!;
        var offerSql = Assert.Single(commands.Sql, sql => sql.Contains("FROM \"TraderOffers\" AS t", StringComparison.Ordinal));
        Assert.Contains("\"OfferedItemId\" = ANY", offerSql, StringComparison.Ordinal);
        Assert.DoesNotContain("EXISTS (", offerSql, StringComparison.Ordinal);
        Assert.Single(commands.Sql, sql => sql.Contains("FROM \"ItemPresets\"", StringComparison.Ordinal));
        Assert.Equal((8, 5), (response.Summary.AcquisitionMethodCount, response.Summary.QuestPathCount));
        Assert.Equal(new[] { "TraderSale", "TraderSale", "TraderBarter", "TraderBarter", "Craft", "Craft", "QuestCompletionReward", "QuestStartItem" },
            response.AcquisitionMethods.Select(TypeName));

        var sales = response.AcquisitionMethods.OfType<TraderSaleAcquisition>().ToArray();
        Assert.False(sales[0].HasQuestPath); Assert.Null(sales[0].TaskUnlock);
        Assert.Equal(("Mechanic", 1, "Roubles", 100m, 1m, 3, 10m),
            (sales[0].Trader.Name, sales[0].MinTraderLevel, sales[0].CurrencyItem.Name, sales[0].Price,
                sales[0].OutputQuantity, sales[0].BuyLimit, sales[0].RestockAmount));
        Assert.StartsWith("sale:", sales[0].Id); Assert.True(sales[1].HasQuestPath);
        Assert.Equal("Source quest", sales[1].TaskUnlock!.Name);

        var barters = response.AcquisitionMethods.OfType<TraderBarterAcquisition>().ToArray();
        Assert.Equal(new[] { "barter:barter-a", "barter:barter-b" }, barters.Select(x => x.Id));
        var barterCost = Assert.Single(barters[0].Costs);
        Assert.Equal(("Required part", 2.5m), (barterCost.Item.Name, barterCost.Quantity));
        Assert.False(barters[0].HasQuestPath); Assert.True(barters[1].HasQuestPath);
        Assert.Equal(94m, barters[1].Costs.Single(x => x.Item.TarkovId == GpCoinQuantity.ItemId).Quantity);
        Assert.Equal(5m, barters[1].Costs.Single(x => x.Item.TarkovId == "ingredient").Quantity);
        var gpPath = (await http.GetFromJsonAsync<AcquisitionPathResponse>($"/api/items/{outputId}/acquisition-path?methodId=barter%3Abarter-b"))!;
        Assert.Equal(94m, Assert.IsType<TraderBarterAcquisition>(gpPath.AcquisitionMethod).Costs.Single(x => x.Item.TarkovId == GpCoinQuantity.ItemId).Quantity);

        var crafts = response.AcquisitionMethods.OfType<CraftAcquisition>().ToArray();
        Assert.Equal(new[] { "craft:craft-a", "craft:craft-b" }, crafts.Select(x => x.Id));
        Assert.Equal(("Workbench", 2, 60, 1.5m), (crafts[0].Station.Name, crafts[0].StationLevel,
            crafts[0].DurationSeconds, Assert.Single(crafts[0].Inputs).Quantity));
        Assert.False(crafts[0].HasQuestPath); Assert.True(crafts[1].HasQuestPath);
        Assert.Empty(crafts[0].GameEditions);
        Assert.Equal(new[] { "edge_of_darkness", "eod_tue_edition" }, crafts[1].GameEditions);

        var finish = Assert.IsType<QuestCompletionRewardAcquisition>(response.AcquisitionMethods[6]);
        var start = Assert.IsType<QuestStartItemAcquisition>(response.AcquisitionMethods[7]);
        Assert.Equal(("Finish", 7m, "Source quest"), (finish.RewardState, finish.Quantity, finish.SourceTask.Name));
        Assert.Equal(("Start", 8m, "Source quest"), (start.RewardState, start.Quantity, start.SourceTask.Name));
        Assert.StartsWith("finish:", finish.Id); Assert.StartsWith("start:", start.Id);

        var emptyResponse = (await http.GetFromJsonAsync<AcquisitionMethodsResponse>($"/api/items/{emptyResult.Id}/acquisition-methods"))!;
        Assert.Empty(emptyResponse.AcquisitionMethods);
        Assert.Equal(new AcquisitionSummary(0, 0), emptyResponse.Summary);
        using var missing = await http.GetAsync("/api/items/9223372036854775807/acquisition-methods");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var malformed = await http.GetAsync("/api/items/bad/acquisition-methods");
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);

        var legacy = (await http.GetFromJsonAsync<UnlockOptionsResponse>($"/api/items/{outputId}/unlock-options"))!;
        Assert.Equal(2, legacy.UnlockOptions.Count);
        var graph = await http.GetAsync($"/api/items/{outputId}/unlock-path?offerId={legacy.UnlockOptions[0].OfferId}");
        Assert.Equal(HttpStatusCode.OK, graph.StatusCode);
        Assert.Equal(0, outage.Calls);
    }

    [LocalPostgresFact]
    public async Task CapturedLapuaExampleReturnsIndependentSaleBarterCraftAndStartItemMethods()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        using (var source = new AcquisitionFixtureHandler())
        using (var http = new HttpClient(source))
        await using (var db = database.Context())
        {
            var client = new TarkovJsonClient(http, Options.Create(new TarkovJsonOptions()), NullLogger<TarkovJsonClient>.Instance);
            var result = await new SyncService(db, client, Options.Create(new SyncOptions
            {
                MinimumItems = 1, MinimumTasks = 1, MinimumTraders = 1, MinimumCrafts = 1
            }), NullLogger<SyncService>.Instance).RunAsync();
            Assert.Equal("Succeeded", result.Status);
        }

        long itemId;
        await using (var db = database.Context())
            itemId = await db.Items.Where(x => x.TarkovId == "5fc275cf85fd526b824a571a").Select(x => x.Id).SingleAsync();
        using var outage = new ItemEndpointTests.OutageHandler();
        await using var app = database.App(outage);
        using var clientHttp = app.CreateClient();
        var response = (await clientHttp.GetFromJsonAsync<AcquisitionMethodsResponse>($"/api/items/{itemId}/acquisition-methods"))!;
        Assert.Contains(response.AcquisitionMethods, x => x is TraderSaleAcquisition { HasQuestPath: false });
        Assert.Contains(response.AcquisitionMethods, x => x is TraderBarterAcquisition { HasQuestPath: false });
        Assert.Contains(response.AcquisitionMethods, x => x is CraftAcquisition { HasQuestPath: false });
        Assert.Contains(response.AcquisitionMethods, x => x is QuestStartItemAcquisition { RewardState: "Start" });
        Assert.Equal(response.AcquisitionMethods.Count, response.Summary.AcquisitionMethodCount);
        Assert.Equal(response.AcquisitionMethods.Count(x => x.HasQuestPath), response.Summary.QuestPathCount);
        Assert.Equal(0, outage.Calls);
    }

    [LocalPostgresFact]
    public async Task BaseWeaponInheritsDistinctPresetOffersButAttachmentsDoNot()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        long baseId;
        await using (var db = database.Context())
        {
            var weapon = new Item { TarkovId = "weapon", Name = "Base weapon", Category = "gun", UpdatedAt = DateTimeOffset.UtcNow };
            var preset = new Item { TarkovId = "preset", Name = "Assembled weapon", Category = "preset", UpdatedAt = DateTimeOffset.UtcNow };
            var attachment = new Item { TarkovId = "attachment", Name = "Preset attachment", Category = "mods", UpdatedAt = DateTimeOffset.UtcNow };
            var currency = new Item { TarkovId = "currency-preset", Name = "Roubles", ShortName = "RUB", UpdatedAt = DateTimeOffset.UtcNow };
            var cost = new Item { TarkovId = "cost-preset", Name = "Barter cost", UpdatedAt = DateTimeOffset.UtcNow };
            var trader = new Trader { TarkovId = "trader-preset", Name = "Skier" };
            var task = new QuestTask { TarkovId = "task-preset", Name = "Preset unlock quest", Trader = trader };
            db.AddRange(weapon, preset, attachment, currency, cost, trader, task);
            await db.SaveChangesAsync();
            baseId = weapon.Id;
            db.ItemPresets.Add(new() { PresetItem = preset, BaseItem = weapon });
            db.TraderOffers.AddRange(
                new() { SourceType = OfferSourceType.MoneySale, OfferedItem = weapon, Trader = trader, MinTraderLevel = 1, CurrencyItem = currency, Price = 10 },
                new() { SourceType = OfferSourceType.MoneySale, OfferedItem = preset, Trader = trader, MinTraderLevel = 3, CurrencyItem = currency, Price = 20 },
                new() { SourceType = OfferSourceType.Barter, ExternalOfferId = "preset-normal", OfferedItem = preset, Trader = trader, MinTraderLevel = 2,
                    Costs = [new() { RequiredItem = cost, Quantity = 2 }] },
                new() { SourceType = OfferSourceType.Barter, ExternalOfferId = "preset-quest", OfferedItem = preset, Trader = trader, MinTraderLevel = 4, TaskUnlock = task,
                    Costs = [new() { RequiredItem = cost, Quantity = 4 }] });
            await db.SaveChangesAsync();
        }

        using var outage = new ItemEndpointTests.OutageHandler();
        var commands = new ItemEndpointTests.QueryCommands();
        await using var app = database.App(outage, commands);
        using var http = app.CreateClient();
        var search = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=Base weapon"))!;
        var weaponResult = search.Items[0];
        Assert.Equal("weapon", weaponResult.TarkovId);
        Assert.Contains(search.Items, item => item.TarkovId == "preset");
        Assert.Equal((4, 1), (weaponResult.AcquisitionMethodCount, weaponResult.QuestPathCount));
        Assert.Equal(0, weaponResult.QuestGatedUnlockCount); // inherited gated offer is not a direct unlock option
        commands.Sql.Clear();
        var methods = (await http.GetFromJsonAsync<AcquisitionMethodsResponse>($"/api/items/{baseId}/acquisition-methods"))!;
        Assert.Single(commands.Sql, sql => sql.Contains("FROM \"ItemPresets\"", StringComparison.Ordinal));
        Assert.Single(commands.Sql, sql => sql.Contains("FROM \"TraderOffers\" AS t", StringComparison.Ordinal));
        Assert.Equal(4, methods.AcquisitionMethods.Select(x => x.Id).Distinct().Count());
        var direct = Assert.Single(methods.AcquisitionMethods, x => x.SelectedItemRelation == "Direct");
        Assert.Equal("weapon", direct.ProducedItem.TarkovId);
        var assembled = methods.AcquisitionMethods.Where(x => x.SelectedItemRelation == "AssembledPreset").ToArray();
        Assert.Equal(3, assembled.Length);
        Assert.All(assembled, x => { Assert.Equal(methods.Item.Id, x.ItemId); Assert.Equal("Base weapon", x.ItemName); Assert.Equal("preset", x.ProducedItem.TarkovId); });
        var presetBarters = assembled.OfType<TraderBarterAcquisition>().ToArray();
        Assert.Equal(2m, Assert.Single(presetBarters, x => !x.HasQuestPath).Costs.Single().Quantity);
        var gated = Assert.Single(presetBarters, x => x.HasQuestPath);
        Assert.Equal("Preset unlock quest", gated.TaskUnlock!.Name);

        var path = (await http.GetFromJsonAsync<AcquisitionPathResponse>($"/api/items/{baseId}/acquisition-path?methodId={Uri.EscapeDataString(gated.Id)}"))!;
        Assert.Equal("AssembledPreset", path.AcquisitionMethod.SelectedItemRelation);
        Assert.Contains(path.Edges, x => x.Type == "QuestUnlocksAcquisition");
        Assert.Contains(path.Edges, x => x.Type == "AcquisitionProducesItem");
        var attachmentResult = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=Preset attachment"))!.Items[0];
        Assert.Equal(0, attachmentResult.AcquisitionMethodCount);
    }

    private static string TypeName(AcquisitionMethod method) => method switch
    {
        TraderSaleAcquisition => "TraderSale",
        TraderBarterAcquisition => "TraderBarter",
        CraftAcquisition => "Craft",
        QuestCompletionRewardAcquisition => "QuestCompletionReward",
        QuestStartItemAcquisition => "QuestStartItem",
        _ => throw new ArgumentOutOfRangeException(nameof(method))
    };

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
