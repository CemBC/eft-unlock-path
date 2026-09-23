using System.Net;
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

public sealed class GeneralizedSyncPersistenceTests
{
    [LocalPostgresFact]
    public async Task CompleteSnapshotIsIdempotentAndModifiedSnapshotRemovesOwnedRows()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        using var source = new GeneralizedHandler();
        source.Json["crafts"]["data"]![0]!["gameEditions"] = new JsonArray("edge_of_darkness", "eod_tue_edition");
        Assert.Equal("Succeeded", (await Run(database, source)).Status);
        int initialOffers, initialCosts, initialCraftInputs, initialRewards, initialObjectives, initialPresets;
        await using (var db = database.Context())
        {
            var lapua = await db.Items.SingleAsync(x => x.TarkovId == "5fc275cf85fd526b824a571a");
            Assert.Contains(await db.TraderOffers.Where(x => x.OfferedItemId == lapua.Id).ToArrayAsync(), x => x.SourceType == OfferSourceType.MoneySale && x.TaskUnlockId == null);
            Assert.Contains(await db.TraderOffers.Where(x => x.OfferedItemId == lapua.Id).ToArrayAsync(), x => x.SourceType == OfferSourceType.Barter && x.TaskUnlockId == null);
            Assert.Contains(await db.Crafts.Where(x => x.OutputItemId == lapua.Id).ToArrayAsync(), x =>
                x.TaskUnlockId == null && x.GameEditions.SequenceEqual(new[] { "edge_of_darkness", "eod_tue_edition" }));
            Assert.Contains(await db.TaskItemRewards.Where(x => x.ItemId == lapua.Id).ToArrayAsync(), x => x.RewardState == TaskItemRewardState.Start);
            Assert.Equal(2, await db.TraderOffers.CountAsync(x => x.SourceType == OfferSourceType.MoneySale && x.OfferedItem.TarkovId == "67d3ed3271c17ff82e0a5b0b"));
            Assert.Contains(await db.TraderOffers.ToArrayAsync(), x => x.SourceType == OfferSourceType.MoneySale && x.TaskUnlockId != null);
            Assert.Contains(await db.TraderOffers.ToArrayAsync(), x => x.SourceType == OfferSourceType.Barter && x.TaskUnlockId != null);
            Assert.Contains(await db.Crafts.ToArrayAsync(), x => x.TaskUnlockId != null);
            Assert.True(await db.TaskItemRewards.AnyAsync(x => x.RewardState == TaskItemRewardState.Finish));
            Assert.True(await db.TaskItemRewards.AnyAsync(x => x.RewardState == TaskItemRewardState.Start));
            Assert.Contains("\"shotType\"", (await db.TaskObjectives.SingleAsync(x => x.ObjectiveType == "shoot")).RawPayload);
            Assert.True(await db.TaskPrerequisites.AnyAsync());
            Assert.True(await db.TaskTraderRequirements.AnyAsync());
            Assert.True(await db.TaskGlobalVariableRequirements.AnyAsync());
            Assert.True(await db.TaskDialogueRequirements.AnyAsync());
            initialOffers = await db.TraderOffers.CountAsync();
            initialCosts = await db.TraderOfferCosts.CountAsync();
            initialCraftInputs = await db.CraftInputs.CountAsync();
            initialRewards = await db.TaskItemRewards.CountAsync();
            initialObjectives = await db.TaskObjectives.CountAsync();
            initialPresets = await db.ItemPresets.CountAsync();
            Assert.Equal(2, initialPresets);
            var nl545 = await db.Items.SingleAsync(x => x.TarkovId == "68c16b9ab6b75a8a480520a6");
            var nlMethods = (await new AcquisitionQueryService(db).GetAsync(nl545.Id, CancellationToken.None))!;
            var assembledSale = Assert.Single(nlMethods.AcquisitionMethods.OfType<TraderSaleAcquisition>());
            Assert.Equal(("68d66850cc802b243f0627a9", "AssembledPreset", "Skier", 3, 182739m, false),
                (assembledSale.ProducedItem.TarkovId, assembledSale.SelectedItemRelation, assembledSale.Trader.Name,
                    assembledSale.MinTraderLevel, assembledSale.Price, assembledSale.HasQuestPath));
            var nlSearch = Assert.Single((await new ItemQueryService(db).SearchAsync("Custom Guns NL545 (DI)", null, 20,
                CancellationToken.None)).Items, x => x.TarkovId == nl545.TarkovId);
            Assert.Equal((1, 0), (nlSearch.AcquisitionMethodCount, nlSearch.QuestPathCount));
            Assert.Equal(12, await db.SourceSnapshots.CountAsync());
        }

        Assert.Equal("Unchanged", (await Run(database, source)).Status);
        await using (var db = database.Context())
        {
            Assert.Equal(initialOffers, await db.TraderOffers.CountAsync());
            Assert.Equal(initialCosts, await db.TraderOfferCosts.CountAsync());
            Assert.Equal(initialCraftInputs, await db.CraftInputs.CountAsync());
            Assert.Equal(initialRewards, await db.TaskItemRewards.CountAsync());
            Assert.Equal(initialObjectives, await db.TaskObjectives.CountAsync());
            Assert.Equal(initialPresets, await db.ItemPresets.CountAsync());
        }

        var sale = source.Json["items"]["data"]!["items"]!["67d3ed3271c17ff82e0a5b0b"]!["buyFromTrader"]![0]!;
        sale["price"] = 700001;
        await using (var db = database.Context())
            await db.Database.ExecuteSqlRawAsync("CREATE FUNCTION reject_generalized_snapshot() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'test failure'; END $$; CREATE TRIGGER reject_generalized_snapshot BEFORE INSERT ON \"SourceSnapshots\" FOR EACH ROW EXECUTE FUNCTION reject_generalized_snapshot();");
        Assert.Equal("Failed", (await Run(database, source)).Status);
        await using (var db = database.Context())
        {
            Assert.False(await db.TraderOffers.AnyAsync(x => x.Price == 700001m));
            Assert.Equal(initialOffers, await db.TraderOffers.CountAsync());
            Assert.Equal(initialCraftInputs, await db.CraftInputs.CountAsync());
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_generalized_snapshot ON \"SourceSnapshots\"; DROP FUNCTION reject_generalized_snapshot();");
        }

        source.Json["items"]["data"]!["items"]!["67d3ed3271c17ff82e0a5b0b"]!["buyFromTrader"]!.AsArray().RemoveAt(1);
        source.Json["barters"]["data"]![1]!["requiredItems"]!.AsArray().RemoveAt(1);
        source.Json["crafts"]["data"]![0]!["requiredItems"]!.AsArray().RemoveAt(0);
        source.Json["crafts"]["data"]!.AsArray().RemoveAt(1);
        // Remove a unique reward. Index 3 is the deliberately duplicated FMJ row and
        // no longer owns a persistence row after canonical reward deduplication.
        source.Json["tasks"]["data"]!["tasks"]!["5d25e4ca86f77409dd5cdf2c"]!["startRewards"]!["items"]!.AsArray().RemoveAt(0);
        source.Json["tasks"]["data"]!["tasks"]!["59c9392986f7742f6923add2"]!["objectives"] = new JsonArray();
        source.Json["items"]["data"]!["items"]!["68d66850cc802b243f0627a9"]!.AsObject().Remove("properties");
        source.Json["items"]["data"]!["items"]!["707265736574000000000012"]!.AsObject().Remove("properties");
        Assert.Equal("Succeeded", (await Run(database, source)).Status);

        await using (var db = database.Context())
        {
            Assert.Equal(initialOffers - 1, await db.TraderOffers.CountAsync());
            Assert.Equal(initialCosts - 1, await db.TraderOfferCosts.CountAsync());
            Assert.Equal(initialCraftInputs - 4, await db.CraftInputs.CountAsync());
            Assert.Equal(initialRewards - 1, await db.TaskItemRewards.CountAsync());
            Assert.True(await db.TaskObjectives.CountAsync() < initialObjectives);
            Assert.Single(await db.Crafts.ToArrayAsync());
            Assert.Single(await db.TraderOffers.Where(x => x.SourceType == OfferSourceType.MoneySale && x.OfferedItem.TarkovId == "67d3ed3271c17ff82e0a5b0b").ToArrayAsync());
            Assert.Empty(await db.ItemPresets.ToArrayAsync());
        }
    }

    private static async Task<SyncOutcome> Run(ItemEndpointTests.QueryDatabase database, GeneralizedHandler source)
    {
        await using var db = database.Context();
        using var http = new HttpClient(source, false);
        var client = new TarkovJsonClient(http, Options.Create(new TarkovJsonOptions()), NullLogger<TarkovJsonClient>.Instance);
        return await new SyncService(db, client, Options.Create(new SyncOptions
            { MinimumItems = 1, MinimumTasks = 1, MinimumTraders = 1, MinimumCrafts = 1 }), NullLogger<SyncService>.Instance).RunAsync();
    }

    private sealed class GeneralizedHandler : HttpMessageHandler
    {
        public Dictionary<string, JsonNode> Json { get; } = AcquisitionFixtures.Payloads();
        public GeneralizedHandler()
        {
            var capturedItems = JsonNode.Parse(UpstreamFixtures.Read("weapon-presets/items.json"))!;
            var capturedEnglish = JsonNode.Parse(UpstreamFixtures.Read("weapon-presets/items-en.json"))!;
            foreach (var id in new[] { "68c16b9ab6b75a8a480520a6", "68d66850cc802b243f0627a9", "707265736574000000000012" })
                Json["items"]["data"]!["items"]![id] = capturedItems["data"]!["items"]![id]!.DeepClone();
            foreach (var pair in capturedEnglish["data"]!.AsObject())
                Json["items_en"]["data"]![pair.Key] = pair.Value!.DeepClone();
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent(Json[request.RequestUri!.Segments.Last()].ToJsonString()) });
    }
}
