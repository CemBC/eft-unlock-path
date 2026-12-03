using System.Text.Json;
using System.Text.Json.Nodes;
using EftUnlock.Infrastructure.Upstream;
using EftUnlock.Infrastructure;
using Xunit;

namespace EftUnlock.Api.Tests;

internal static class AcquisitionFixtures
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static ImportSources Sources()
    {
        var source = UpstreamFixtures.Sources();
        var items = source.Items.Envelope.Data.Items;
        var itemEnglish = source.ItemsEnglish.Envelope.Data;
        foreach (var file in new[] { "trader-sale-no-quest.json", "trader-sale-quest-gated.json", "multi-acquisition-item.json" })
            foreach (var (id, item) in UpstreamFixtures.Load<ItemsSource>("acquisition-redesign/" + file).Envelope.Data.Items)
                items[id] = item;
        foreach (var pair in UpstreamFixtures.Load<Dictionary<string, string?>>("acquisition-redesign/items-en.json").Envelope.Data)
            itemEnglish[pair.Key] = pair.Value;

        var barters = UpstreamFixtures.Load<BarterSource?[]>("acquisition-redesign/barter-no-quest.json").Envelope.Data
            .Concat(UpstreamFixtures.Load<BarterSource?[]>("acquisition-redesign/barter-quest-gated.json").Envelope.Data).ToArray();
        var crafts = UpstreamFixtures.Load<CraftSource?[]>("acquisition-redesign/craft-no-quest.json").Envelope.Data
            .Concat(UpstreamFixtures.Load<CraftSource?[]>("acquisition-redesign/craft-quest-gated.json").Envelope.Data).ToArray();
        var hideout = UpstreamFixtures.Load<Dictionary<string, HideoutStationSource?>>("acquisition-redesign/hideout-stations.json");
        var hideoutEnglish = UpstreamFixtures.Load<Dictionary<string, string?>>("acquisition-redesign/hideout-en.json");

        var taskEnglish = source.TasksEnglish.Envelope.Data;
        foreach (var pair in UpstreamFixtures.Load<Dictionary<string, string?>>("acquisition-redesign/tasks-en.json").Envelope.Data)
            taskEnglish[pair.Key] = pair.Value;
        var rewardJson = JsonNode.Parse(UpstreamFixtures.Read("acquisition-redesign/quest-reward.json"))!;
        var startJson = JsonNode.Parse(UpstreamFixtures.Read("acquisition-redesign/quest-provided-item.json"))!;
        var objectiveJson = JsonNode.Parse(UpstreamFixtures.Read("acquisition-redesign/task-objectives.json"))!;

        AddTask(source, rewardJson, "63ab180c87413d64ae0ac20a", finish: Rewards(rewardJson, "63ab180c87413d64ae0ac20a", "finishRewards"));
        var start = Rewards(startJson, "5d25e4ca86f77409dd5cdf2c", "startRewards");
        AddTask(source, startJson, "5d25e4ca86f77409dd5cdf2c", start:
            [.. start, start.Single(x => x!.Item == "5fc275cf85fd526b824a571a")]);
        AddTask(source, objectiveJson, "63a9b229813bba58a50c9ee5", objectives: Objectives(objectiveJson, "63a9b229813bba58a50c9ee5"));
        AddTask(source, objectiveJson, "59c9392986f7742f6923add2", objectives: Objectives(objectiveJson, "59c9392986f7742f6923add2"));

        foreach (var id in barters.Where(x => x is not null).SelectMany(x => x!.RequiredItems.Select(y => y!.Item).Append(x.OfferedItem.Item))
            .Concat(crafts.Where(x => x is not null).SelectMany(x => x!.RequiredItems.Select(y => y!.Item).Append(x.ProductItem.Item)))
            .Concat(source.Tasks.Envelope.Data.Tasks.Values.Where(x => x is not null).SelectMany(x => x!.StartRewards.Items.Concat(x.FinishRewards.Items).Where(y => y is not null).Select(y => y!.Item)))
            .Distinct(StringComparer.Ordinal))
            AddContextItem(items, itemEnglish, id);

        // Preserve a real money-sale collision shape without assigning either row a fabricated identity.
        var collisionItem = items["67d3ed3271c17ff82e0a5b0b"]!;
        items[collisionItem.Id] = collisionItem with { BuyFromTrader = [collisionItem.BuyFromTrader[0], collisionItem.BuyFromTrader[0]] };

        return source with
        {
            Barters = new("regular", new SourceEnvelope<BarterSource?[]> { Data = barters }),
            Crafts = new("regular", new SourceEnvelope<CraftSource?[]> { Data = crafts }),
            Hideout = hideout,
            HideoutEnglish = hideoutEnglish
        };
    }

    public static Dictionary<string, JsonNode> Payloads()
    {
        var source = Sources();
        return new()
        {
            ["tasks"] = Node(source.Tasks.Envelope), ["tasks_en"] = Node(source.TasksEnglish.Envelope),
            ["items"] = Node(source.Items.Envelope), ["items_en"] = Node(source.ItemsEnglish.Envelope),
            ["traders"] = Node(source.Traders.Envelope), ["traders_en"] = Node(source.TradersEnglish.Envelope),
            ["barters"] = Node(source.Barters.Envelope), ["crafts"] = Node(source.Crafts.Envelope),
            ["hideout"] = Node(source.Hideout.Envelope), ["hideout_en"] = Node(source.HideoutEnglish.Envelope),
            ["maps"] = JsonNode.Parse(UpstreamFixtures.Read("quest-semantics/maps.json"))!,
            ["maps_en"] = JsonNode.Parse(UpstreamFixtures.Read("quest-semantics/maps-en.json"))!
        };
    }

    private static JsonNode Node<T>(SourceEnvelope<T> envelope) => JsonSerializer.SerializeToNode(envelope, JsonOptions)!;

    private static void AddContextItem(Dictionary<string, ItemSource?> items, Dictionary<string, string?> english, string id)
    {
        if (items.ContainsKey(id)) return;
        items[id] = new() { Id = id, Name = id, ShortName = null, IconLink = null, BuyFromTrader = [] };
        english[id] = id;
    }

    private static void AddTask(ImportSources source, JsonNode fixture, string id, RewardItemSource?[]? start = null,
        RewardItemSource?[]? finish = null, JsonElement[]? objectives = null)
    {
        source.Tasks.Envelope.Data.Tasks[id] = new()
        {
            Id = id, Name = id, Trader = null, TaskRequirements = [], TraderRequirements = [], OtherRequirements = [],
            StartRewards = new() { Items = start ?? [] }, FinishRewards = new() { Items = finish ?? [] }, Objectives = objectives ?? []
        };
        source.TasksEnglish.Envelope.Data[id] = fixture["data"]!["tasks"]![id]!["name"]?.GetValue<string>() ?? id;
    }

    private static RewardItemSource?[] Rewards(JsonNode fixture, string taskId, string state) =>
        fixture["data"]!["tasks"]![taskId]![state]!["items"]!.AsArray().Select(x => new RewardItemSource
        {
            Item = x!["item"]!.GetValue<string>(), Count = x["count"]!.GetValue<decimal>(),
            Attributes = x["attributes"]!.Deserialize<Dictionary<string, JsonElement>>()!
        }).Cast<RewardItemSource?>().ToArray();

    private static JsonElement[] Objectives(JsonNode fixture, string taskId) =>
        fixture["data"]!["tasks"]![taskId]!["objectives"]!.AsArray().Select(x =>
            JsonDocument.Parse(x!.ToJsonString()).RootElement.Clone()).ToArray();
}

public sealed class GeneralizedAcquisitionFixtureTests
{
    [Theory]
    [InlineData("regular")]
    [InlineData("pvp-season")]
    [InlineData("pve")]
    public void FractionalGpBarterCostsNormalizeWithoutChangingOtherItems(string mode)
    {
        var source = AcquisitionFixtures.Sources();
        source.Items.Envelope.Data.Items[GpCoinQuantity.ItemId] = new()
        { Id = GpCoinQuantity.ItemId, Name = GpCoinQuantity.ItemId, ShortName = null, IconLink = null, BuyFromTrader = [] };
        source.ItemsEnglish.Envelope.Data[GpCoinQuantity.ItemId] = "GP coin";
        var saleItem = source.Items.Envelope.Data.Items.Values.First(x => x?.BuyFromTrader.Length > 0)!;
        var sale = saleItem.BuyFromTrader[0]!;
        source.Items.Envelope.Data.Items[saleItem.Id] = saleItem with
        { BuyFromTrader = [sale with { CurrencyItem = GpCoinQuantity.ItemId, Price = 93.57m }] };
        var original = source.Barters.Envelope.Data.First(x => x is not null)!;
        var gpBarters = new[] { 2.65m, 69.79m, 93.57m, 3.00m }.Select((count, index) => original with
        {
            Id = "gp-cost-" + index,
            RequiredItems = [new RequiredItemSource { Item = GpCoinQuantity.ItemId, Count = count },
                new RequiredItemSource { Item = original.RequiredItems[0]!.Item, Count = 2.5m }]
        }).Cast<BarterSource?>().ToArray();
        source = source with
        {
            Tasks = source.Tasks with { GameMode = mode }, TasksEnglish = source.TasksEnglish with { GameMode = mode },
            Items = source.Items with { GameMode = mode }, ItemsEnglish = source.ItemsEnglish with { GameMode = mode },
            Traders = source.Traders with { GameMode = mode }, TradersEnglish = source.TradersEnglish with { GameMode = mode },
            Barters = source.Barters with { GameMode = mode, Envelope = source.Barters.Envelope with { Data = gpBarters } },
            Crafts = source.Crafts with { GameMode = mode }, Hideout = source.Hideout with { GameMode = mode },
            HideoutEnglish = source.HideoutEnglish with { GameMode = mode }
        };
        var result = ImportMapper.Map(source);
        Assert.True(result.IsValid, string.Join(";", result.Diagnostics));
        var offers = result.Data!.TraderOffers.Where(x => x.SourceType == ImportOfferType.Barter).OrderBy(x => x.ExternalOfferId).ToArray();
        Assert.Equal(new[] { 3m, 70m, 94m, 3m }, offers.Select(x => x.Costs.Single(c => c.RequiredItemId == GpCoinQuantity.ItemId).Quantity));
        Assert.All(offers, x => Assert.Equal(2.5m, x.Costs.Single(c => c.RequiredItemId != GpCoinQuantity.ItemId).Quantity));
        Assert.All(offers, x => Assert.Equal(mode, x.GameMode));
        Assert.Equal(94m, Assert.Single(result.Data.TraderOffers, x => x.SourceType == ImportOfferType.MoneySale &&
            x.OfferedItemId == saleItem.Id && x.CurrencyItemId == GpCoinQuantity.ItemId).Price);
    }

    [Theory]
    [InlineData("regular")]
    [InlineData("pvp-season")]
    [InlineData("pve")]
    public void CompatibleFixturesMapWithCanonicalModeProvenance(string mode)
    {
        var source = AcquisitionFixtures.Sources();
        source = source with
        {
            Tasks = source.Tasks with { GameMode = mode }, TasksEnglish = source.TasksEnglish with { GameMode = mode },
            Items = source.Items with { GameMode = mode }, ItemsEnglish = source.ItemsEnglish with { GameMode = mode },
            Traders = source.Traders with { GameMode = mode }, TradersEnglish = source.TradersEnglish with { GameMode = mode },
            Barters = source.Barters with { GameMode = mode }, Crafts = source.Crafts with { GameMode = mode },
            Hideout = source.Hideout with { GameMode = mode }, HideoutEnglish = source.HideoutEnglish with { GameMode = mode }
        };

        var result = ImportMapper.Map(source);

        Assert.True(result.IsValid, string.Join(";", result.Diagnostics));
        Assert.Equal(mode, result.Data!.GameMode);
        Assert.All(result.Data.TraderOffers, offer => Assert.Equal(mode, offer.GameMode));
        Assert.All(result.Data.Crafts, craft => Assert.Equal(mode, craft.GameMode));
        Assert.All(result.Data.TaskItemRewards, reward => Assert.Equal(mode, reward.GameMode));
    }

    [Fact]
    public void ExactDuplicateTaskItemRewardsCollapseWithoutInventingHiddenSemantics()
    {
        const string taskId = "665eeca92f7aedcc900b0437";
        const string itemId = "66507eabf5ddb0818b085b68";
        var source = AcquisitionFixtures.Sources();
        source.Items.Envelope.Data.Items[itemId] = new()
        { Id = itemId, Name = itemId, ShortName = null, IconLink = null, BuyFromTrader = [] };
        source.ItemsEnglish.Envelope.Data[itemId] = "2A2-(b-TG) stimulant injector";
        var reward = new RewardItemSource { Item = itemId, Count = 6, Attributes = [] };
        source.Tasks.Envelope.Data.Tasks[taskId] = new()
        {
            Id = taskId, Name = taskId, Trader = null, TaskRequirements = [], TraderRequirements = [],
            OtherRequirements = [], StartRewards = new() { Items = [] },
            FinishRewards = new() { Items = [reward, reward] }, Objectives = []
        };
        source.TasksEnglish.Envelope.Data[taskId] = "Thirsty - Secrets";

        var result = ImportMapper.Map(source);

        Assert.True(result.IsValid, string.Join(";", result.Diagnostics));
        var mapped = Assert.Single(result.Data!.TaskItemRewards, x =>
            x.TaskId == taskId && x.ItemId == itemId && x.RewardState == ImportTaskItemRewardState.Finish);
        Assert.Equal(6, mapped.Quantity);
        Assert.Contains(result.Diagnostics, x => x.Code == "DuplicateTaskItemReward" &&
            x.Path == $"tasks/{taskId}/finishRewards/items/1");

        source.Tasks.Envelope.Data.Tasks[taskId] = source.Tasks.Envelope.Data.Tasks[taskId]! with
        {
            FinishRewards = new() { Items = [reward with
            {
                Attributes = new() { ["futureQualifier"] = JsonDocument.Parse("true").RootElement.Clone() }
            }] }
        };
        var unsupported = ImportMapper.Map(source);
        Assert.False(unsupported.IsValid);
        Assert.Contains(unsupported.Diagnostics, x => x.Code == "UnsupportedRewardAttributes" &&
            x.Path == $"tasks/{taskId}/finishRewards/items/0/attributes");
    }

    [Fact]
    public void EditionRestrictedAndUnrestrictedCraftsRemainDistinct()
    {
        var source = AcquisitionFixtures.Sources();
        var craft = source.Crafts.Envelope.Data.First(x => x is not null)!;
        const string restrictedId = "edition-restricted-craft";
        source = source with { Crafts = source.Crafts with { Envelope = source.Crafts.Envelope with
        {
            Data = [craft with { GameEditions = [] }, craft with
            {
                Id = restrictedId, GameEditions = ["edge_of_darkness", "eod_tue_edition"]
            }]
        } } };

        var result = ImportMapper.Map(source);

        Assert.True(result.IsValid, string.Join(";", result.Diagnostics));
        Assert.Empty(result.Data!.Crafts.Single(x => x.ExternalCraftId == craft.Id).GameEditions);
        Assert.Equal(new[] { "edge_of_darkness", "eod_tue_edition" },
            result.Data.Crafts.Single(x => x.ExternalCraftId == restrictedId).GameEditions);
    }

    [Fact]
    public void MapsAllProvenAcquisitionShapesAndPreservesObjectiveJson()
    {
        var result = ImportMapper.Map(AcquisitionFixtures.Sources());
        Assert.DoesNotContain(result.Diagnostics, x => x.Severity == DiagnosticSeverity.Error);
        var data = result.Data!;
        Assert.Contains(data.TraderOffers, x => x.SourceType == ImportOfferType.MoneySale && x.TaskUnlockId is null && x.Price == 689440m);
        Assert.Contains(data.TraderOffers, x => x.SourceType == ImportOfferType.MoneySale && x.TaskUnlockId == "5ac345dc86f774288030817f");
        var normalBarter = Assert.Single(data.TraderOffers, x => x.ExternalOfferId == "6aacf0d4321213603307e8ff2-5fc275cf85fd526b824a571a");
        Assert.Null(normalBarter.TaskUnlockId); Assert.Equal(20m, normalBarter.OutputQuantity); Assert.Equal(3m, Assert.Single(normalBarter.Costs).Quantity);
        Assert.NotNull(Assert.Single(data.TraderOffers, x => x.ExternalOfferId == "6aacf114321213603308074b5").TaskUnlockId);
        var normalCraft = Assert.Single(data.Crafts, x => x.ExternalCraftId == "6558d7894626375d6735670c");
        Assert.Null(normalCraft.TaskUnlockId); Assert.Equal(30m, normalCraft.OutputQuantity); Assert.Contains(normalCraft.Inputs, x => x.IsTool);
        Assert.Equal("63a9b229813bba58a50c9ee5", Assert.Single(data.Crafts, x => x.ExternalCraftId == "655b4669b71eeb7c4168c625").TaskUnlockId);
        Assert.Equal("Synthetic translation 0057", Assert.Single(data.HideoutStations).Name);
        Assert.Contains(data.TaskItemRewards, x => x.RewardState == ImportTaskItemRewardState.Finish);
        Assert.Single(data.TaskItemRewards, x => x.RewardState == ImportTaskItemRewardState.Start && x.ItemId == "5fc275cf85fd526b824a571a");
        Assert.Contains(result.Diagnostics, x => x.Code == "DuplicateTaskItemReward");
        var objective = Assert.Single(data.TaskObjectives, x => x.ObjectiveType == "shoot");
        using var raw = JsonDocument.Parse(objective.RawPayload);
        Assert.Equal("shoot", raw.RootElement.GetProperty("type").GetString());
        Assert.True(raw.RootElement.TryGetProperty("shotType", out _));
        Assert.DoesNotContain(data.TaskPrerequisites, x => x.TaskId == objective.TaskId && x.RequiredTaskId == objective.ObjectiveId);
    }

    [Fact]
    public void NewRequiredShapesRejectMissingCollectionsAndReferences()
    {
        var craft = JsonNode.Parse(UpstreamFixtures.Read("acquisition-redesign/craft-no-quest.json"))!;
        craft["data"]![0]!.AsObject().Remove("requiredItems");
        Assert.Throws<SourcePayloadException>(() => SourceJson.Parse<CraftSource?[]>(JsonSerializer.SerializeToUtf8Bytes(craft), "regular/crafts"));

        var tasks = AcquisitionFixtures.Payloads()["tasks"];
        tasks["data"]!["tasks"]!.AsObject().First().Value!.AsObject().Remove("objectives");
        Assert.Throws<SourcePayloadException>(() => SourceJson.Parse<TasksSource>(JsonSerializer.SerializeToUtf8Bytes(tasks), "regular/tasks"));

        var source = AcquisitionFixtures.Sources();
        source.Hideout.Envelope.Data.Clear();
        var result = ImportMapper.Map(source);
        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, x => x.Code == "MissingReference" && x.Path.EndsWith("/station", StringComparison.Ordinal));
    }

    [Fact]
    public void ObjectiveIdentityIsTaskScopedAndCanonicalJsonIsStable()
    {
        var source = AcquisitionFixtures.Sources();
        var tasks = source.Tasks.Envelope.Data.Tasks.Where(x => x.Value!.Objectives.Length > 0).Take(2).ToArray();
        var sharedId = tasks[0].Value!.Objectives[0].GetProperty("id").GetString()!;
        var second = JsonNode.Parse(tasks[1].Value!.Objectives[0].GetRawText())!.AsObject();
        second["id"] = sharedId;
        source.Tasks.Envelope.Data.Tasks[tasks[1].Key] = tasks[1].Value! with
            { Objectives = [JsonDocument.Parse(second.ToJsonString()).RootElement.Clone()] };
        var data = ImportMapper.Map(source).Data!;
        Assert.Equal(2, data.TaskObjectives.Count(x => x.ObjectiveId == sharedId));
        Assert.All(data.TaskObjectives, x => Assert.Equal(x.RawPayload, JsonNode.Parse(x.RawPayload)!.ToJsonString()));
    }
}
