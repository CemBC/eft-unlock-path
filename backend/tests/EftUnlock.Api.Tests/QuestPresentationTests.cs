using System.Text.Json;
using System.Text.Json.Nodes;
using System.Data.Common;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Queries;
using EftUnlock.Infrastructure.Sync;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class QuestPresentationTests
{
    private const string Market = "5ac345dc86f774288030817f";
    private const string Hunting = "5d25e4ca86f77409dd5cdf2c";
    private const string Fmj = "5fc275cf85fd526b824a571a";

    private static ImportSources Sources()
    {
        var source = UpstreamFixtures.Sources();
        foreach (var pair in UpstreamFixtures.Load<TasksSource>("quest-semantics/tasks.json").Envelope.Data.Tasks)
            source.Tasks.Envelope.Data.Tasks[pair.Key] = pair.Value;
        foreach (var pair in UpstreamFixtures.Load<Dictionary<string, string?>>("quest-semantics/tasks-en.json").Envelope.Data)
            source.TasksEnglish.Envelope.Data[pair.Key] = pair.Value;
        foreach (var pair in UpstreamFixtures.Load<ItemsSource>("quest-semantics/items.json").Envelope.Data.Items)
            // Context items resolve names/rewards; do not import unrelated sales requiring uncaptured tasks.
            if (!source.Items.Envelope.Data.Items.ContainsKey(pair.Key))
                source.Items.Envelope.Data.Items[pair.Key] = pair.Value! with { BuyFromTrader = [] };
        foreach (var pair in UpstreamFixtures.Load<Dictionary<string, string?>>("quest-semantics/items-en.json").Envelope.Data)
            source.ItemsEnglish.Envelope.Data[pair.Key] = pair.Value;
        return source;
    }

    private static ImportData Data()
    {
        var result = ImportMapper.Map(Sources());
        Assert.True(result.IsValid, string.Join(";", result.Diagnostics));
        return result.Data!;
    }
    private static Dictionary<string, ItemSummary> Items(ImportData data) => data.Items.ToDictionary(x => x.TarkovId,
        x => new ItemSummary(x.TarkovId, x.TarkovId, x.Name, x.ShortName, x.IconUrl), StringComparer.Ordinal);
    private static JsonElement Json(string value) => JsonDocument.Parse(value).RootElement.Clone();

    [Fact]
    public void LiveCaseRequirementsAreNotMissingDuringImportAndHuntingStartQuantityIsThirty()
    {
        var data = Data();
        foreach (var task in new[] { Market, Hunting })
        {
            Assert.Equal(0, data.Tasks.Single(x => x.TarkovId == task).MinPlayerLevel);
            Assert.DoesNotContain(data.TaskPrerequisites, x => x.TaskId == task);
            Assert.DoesNotContain(data.TaskTraderRequirements, x => x.TaskId == task);
            Assert.Single(data.TaskGlobalVariableRequirements, x => x.TaskId == task);
        }
        Assert.Equal(30, Assert.Single(data.TaskItemRewards, x => x.TaskId == Hunting && x.ItemId == Fmj && x.RewardState == ImportTaskItemRewardState.Start).Quantity);
        Assert.DoesNotContain(data.TaskItemRewards, x => x.TaskId == Market && x.RewardState == ImportTaskItemRewardState.Start);
        Assert.Contains(data.TaskItemRewards, x => x.TaskId == Market && x.RewardState == ImportTaskItemRewardState.Finish);
    }

    [Fact]
    public void MarketPlantItemsResolveAndUnknownGateNeverBecomesComparisonProse()
    {
        var data = Data();
        foreach (var objective in data.TaskObjectives.Where(x => x.TaskId == Market))
        {
            var normalized = QuestPresentation.Objective(objective.ObjectiveType, Json(objective.RawPayload), Items(data));
            Assert.Equal("Plant items", normalized.Label);
            Assert.Equal(1, normalized.Count);
            Assert.Equal("Synthetic translation 0078", Assert.Single(normalized.Items!).Name);
            Assert.All(normalized.Maps!, x => { Assert.False(x.Resolved); Assert.Null(x.Name); });
            Assert.NotEmpty(normalized.ZoneIds!);
        }
        var quest = new QuestGraphNode("79", Market, "Playing the Market", 0, 0, null, [], null, true,
            new([new("condition", "6a3c0fefbea2d2ad581c090b", ">=", 5)], []));
        var requirements = QuestPresentation.Requirements(quest, []);
        Assert.Null(requirements.MinimumPlayerLevel);
        Assert.Empty(requirements.TraderRequirements); // Mechanic LL2 is acquisition metadata only.
        var gate = Assert.Single(requirements.AdditionalGates);
        Assert.False(gate.Resolved); Assert.Null(gate.Label); Assert.Equal(5, gate.Value); Assert.Equal(">=", gate.CompareMethod);
    }

    [Fact]
    public void HuntingShootPreservesRealCurrentConstraintsWithoutInventingWikiRestrictions()
    {
        var data = Data();
        var raw = Json(Assert.Single(data.TaskObjectives, x => x.TaskId == Hunting).RawPayload);
        var maps = UpstreamFixtures.Load<MapsSource>("quest-semantics/maps.json").Envelope.Data;
        var english = UpstreamFixtures.Load<Dictionary<string, string?>>("quest-semantics/maps-en.json").Envelope.Data;
        Dictionary<string, string> Names(Dictionary<string, NamedReferenceSource> values) => values
            .Where(x => english.TryGetValue(x.Value.Name, out var name) && name is not null)
            .ToDictionary(x => x.Key, x => english[x.Value.Name]!);
        var normalized = QuestPresentation.Objective("shoot", raw, Items(data), Names(maps.Maps), Names(maps.Mobs));
        Assert.Equal(20, normalized.Count); Assert.Equal("kill", normalized.ShotType);
        Assert.Equal(new ObjectiveComparison(">=", 40), normalized.Distance);
        Assert.Empty(normalized.BodyParts!); // Live source does not require a headshot.
        Assert.Equal("Synthetic translation 0280", Assert.Single(normalized.Maps!).Name);
        Assert.Contains(normalized.Targets!, x => x.SourceId == "bossKojaniy" && x.Name == "Synthetic translation 0281");
        Assert.True(normalized.Targets!.Count > 1); // Do not narrow the source's boss alternatives.
        Assert.True(normalized.Weapons!.Count > 1);
        Assert.All(normalized.Weapons!, x => Assert.True(x.Resolved));
        Assert.True(Assert.Single(Assert.Single(normalized.WeaponModGroups!)).Resolved);
        Assert.False(normalized.Optional);
    }

    [Theory]
    [InlineData("plantItem")]
    [InlineData("shoot")]
    [InlineData("findItem")]
    [InlineData("giveItem")]
    [InlineData("visit")]
    [InlineData("extract")]
    public void SupportedActionsKeepUnknownDetailsPartialAndPreserveJsonTypes(string type)
    {
        var result = QuestPresentation.Objective(type, Json("""{"count":0,"optional":false,"maps":[],"future":{"enabled":true}}"""), new Dictionary<string, ItemSummary>());
        Assert.NotNull(result.Label); Assert.True(result.IsPartial); Assert.Contains("future", result.UnhandledFields);
        Assert.Equal(0, result.Count); Assert.False(result.Optional); Assert.Empty(result.Maps!); Assert.Null(result.FoundInRaid);
    }

    [Theory]
    [InlineData("count", "\"twenty\"")]
    [InlineData("optional", "null")]
    [InlineData("usingWeapon", "[1]")]
    [InlineData("usingWeaponMods", "[\"scope\"]")]
    [InlineData("distance", "{\"compareMethod\":\">\",\"value\":\"40\"}")]
    public void MalformedKnownObjectiveFieldsRejectTheCandidate(string field, string malformed)
    {
        var source = Sources();
        var task = source.Tasks.Envelope.Data.Tasks[Hunting]!;
        var raw = JsonNode.Parse(task.Objectives[0].GetRawText())!;
        raw[field] = JsonNode.Parse(malformed);
        source.Tasks.Envelope.Data.Tasks[Hunting] = task with { Objectives = [Json(raw.ToJsonString())] };
        var result = ImportMapper.Map(source);
        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, x => x.Code == "Malformed" && x.Path.EndsWith("/" + field, StringComparison.Ordinal));
    }

    [Fact]
    public void LiveEquipmentObjectsImportAndKeepItemReferences()
    {
        var source = Sources();
        var task = source.Tasks.Envelope.Data.Tasks[Hunting]!;
        // Exact field shapes from regular/tasks: tasks/5d25aed386f77442734d25d2/objectives/0
        // and tasks/66058cb9e8e4f17985230805/objectives/0.
        var objective = Json("""{"id":"equipment-example","type":"shoot","notWearing":[{"id":"545cdb794bdc2d3a198b456a","name":"6B43 Zabralo-Sh body armor (EMR)"}],"wearing":[[{"id":"607f20859ee58b18e41ecd90","name":"PACA Soft Armor (Rivals Edition)"}]]}""");
        source.Tasks.Envelope.Data.Tasks[Hunting] = task with { Objectives = [objective] };
        var result = ImportMapper.Map(source);
        Assert.True(result.IsValid, string.Join(";", result.Diagnostics));
        var mapped = Assert.Single(result.Data!.TaskObjectives, x => x.TaskId == Hunting);
        var presented = QuestPresentation.Objective(mapped.ObjectiveType, Json(mapped.RawPayload), Items(result.Data));
        Assert.Equal("545cdb794bdc2d3a198b456a", Assert.Single(presented.NotWearing!).SourceId);
        Assert.Equal("607f20859ee58b18e41ecd90", Assert.Single(Assert.Single(presented.WearingGroups!)).SourceId);
    }

    [Theory]
    [InlineData("notWearing", "[{\"name\":\"Missing ID\"}]")]
    [InlineData("notWearing", "[{\"id\":17,\"name\":\"Wrong ID type\"}]")]
    [InlineData("wearing", "[[{\"id\":\"item\",\"name\":null}]]")]
    public void MalformedEquipmentObjectsStillRejectTheCandidate(string field, string value)
    {
        var source = Sources();
        var task = source.Tasks.Envelope.Data.Tasks[Hunting]!;
        var objective = JsonNode.Parse("""{"id":"equipment-example","type":"shoot"}""")!;
        objective[field] = JsonNode.Parse(value);
        source.Tasks.Envelope.Data.Tasks[Hunting] = task with { Objectives = [Json(objective.ToJsonString())] };
        var result = ImportMapper.Map(source);
        var diagnostic = Assert.Single(result.Diagnostics, x => x.Code == "Malformed" && x.Path.EndsWith("/" + field, StringComparison.Ordinal));
        var exception = Assert.Throws<InvalidDataException>(() => SyncCandidate.Prepare(result));
        Assert.Contains(diagnostic.Path, exception.Message);
        Assert.Contains("Unexpected objective field type", exception.Message);
    }

    [Fact]
    public void MultipleTraderRequirementsAndPrerequisiteStatusesRemainSeparate()
    {
        var trader = new TraderSummary("1", "source", "Prapor");
        var quest = new QuestGraphNode("task", "task", "Quest", 0, 12, trader,
            [new("a", "level", ">=", 2, trader), new("b", "reputation", "<", -1, trader)], null, true, new([], []));
        var result = QuestPresentation.Requirements(quest, [new("previous", "external", "Previous quest", ["active", "failed"])]);
        Assert.Equal(12, result.MinimumPlayerLevel); Assert.Equal(2, result.TraderRequirements.Count);
        Assert.Contains("loyalty level at least 2", result.TraderRequirements[0].Label);
        Assert.Contains("standing less than -1", result.TraderRequirements[1].Label);
        Assert.Equal(new[] { "active", "failed" }, Assert.Single(result.PrerequisiteQuests).RequiredStatuses);
        Assert.Empty(result.AdditionalGates);
    }

    [Fact]
    public void EveryCapturedObjectiveVariantRemainsImportableWithoutInferringEdges()
    {
        var source = Sources();
        var variants = UpstreamFixtures.Load<JsonElement[]>("quest-semantics/objective-variants.json").Envelope.Data;
        Assert.Equal(20, variants.Length);
        foreach (var objective in variants)
        {
            source.Tasks.Envelope.Data.Tasks[Hunting] = source.Tasks.Envelope.Data.Tasks[Hunting]! with { Objectives = [objective] };
            var mapped = ImportMapper.Map(source);
            Assert.True(mapped.IsValid, string.Join(";", mapped.Diagnostics));
            var persisted = Assert.Single(mapped.Data!.TaskObjectives, x => x.TaskId == Hunting);
            Assert.Equal(objective.GetProperty("type").GetString(), persisted.ObjectiveType);
            Assert.DoesNotContain(mapped.Data.TaskPrerequisites, x => x.TaskId == Hunting);
            var presentation = QuestPresentation.Objective(persisted.ObjectiveType, Json(persisted.RawPayload), Items(mapped.Data));
            Assert.NotEmpty(presentation.SourceFields);
        }
    }

    [Fact]
    public void ReducedFixtureHashesMatchTheirCaptureManifest()
    {
        var manifest = JsonDocument.Parse(UpstreamFixtures.Read("quest-semantics/capture-manifest.json"));
        foreach (var entry in manifest.RootElement.EnumerateArray())
        {
            var bytes = UpstreamFixtures.Read("quest-semantics/" + entry.GetProperty("file").GetString());
            Assert.Equal(entry.GetProperty("fixtureSha256").GetString(), Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
            using var parsed = JsonDocument.Parse(bytes);
            Assert.Equal(JsonValueKind.Object, parsed.RootElement.ValueKind);
        }
    }

    [Fact]
    public void SecondaryItemConstraintsRemainVisibleAndMarkPresentationPartial()
    {
        var raw = Json("""{"type":"visit","requiredKeys":[["key-a","key-b"]]}""");
        var result = QuestPresentation.Objective("visit", raw, new Dictionary<string, ItemSummary>());
        Assert.True(result.IsPartial);
        var constraint = Assert.Single(result.Constraints);
        Assert.Equal("requiredKeys", constraint.Field);
        Assert.Equal(JsonValueKind.Array, constraint.Value[0].ValueKind);
        Assert.Equal("key-b", constraint.Value[0][1].GetString());
    }

    [LocalPostgresFact]
    public async Task ImportedLiveCasesReachGraphWithRewardsAndResolvedReferenceNames()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        await using var db = database.Context();
        using var http = new HttpClient(new CaseHandler());
        var client = new TarkovJsonClient(http, Options.Create(new TarkovJsonOptions()), NullLogger<TarkovJsonClient>.Instance);
        var sync = new SyncService(db, client, Options.Create(new SyncOptions { MinimumItems = 1, MinimumTasks = 1, MinimumTraders = 1, MinimumCrafts = 0 }), NullLogger<SyncService>.Instance);
        Assert.Equal("Succeeded", (await sync.RunAsync()).Status);
        Assert.Equal("Unchanged", (await sync.RunAsync()).Status);
        var mapSnapshot = Json((await db.SourceSnapshots.OrderByDescending(x => x.Id)
            .FirstAsync(x => x.Endpoint.EndsWith("/regular/maps"))).Payload);
        var localeSnapshot = Json((await db.SourceSnapshots.OrderByDescending(x => x.Id)
            .FirstAsync(x => x.Endpoint.EndsWith("/regular/maps_en"))).Payload);
        foreach (var (id, name) in new[]
        {
            ("55f2d3fd4bdc2d5f408b4567", "Synthetic translation 0173"),
            ("59fc81d786f774390775787e", "Synthetic translation 0253"),
            ("5704e3c2d2720bac5b8b4567", "Synthetic translation 0280")
        })
        {
            var entry = mapSnapshot.GetProperty("data").GetProperty("maps").GetProperty(id);
            Assert.Equal(id, entry.GetProperty("id").GetString());
            Assert.Equal(name, localeSnapshot.GetProperty("data").GetProperty(entry.GetProperty("name").GetString()!).GetString());
        }
        var boss = mapSnapshot.GetProperty("data").GetProperty("mobs").GetProperty("bossKojaniy");
        Assert.Equal("bossKojaniy", boss.GetProperty("id").GetString());
        Assert.Equal("Synthetic translation 0281", localeSnapshot.GetProperty("data").GetProperty(boss.GetProperty("name").GetString()!).GetString());
        var start = await db.TaskItemRewards.SingleAsync(x => x.Task.TarkovId == Hunting && x.Item.TarkovId == Fmj && x.RewardState == TaskItemRewardState.Start);
        var service = new AcquisitionGraphQueryService(db, NullLogger<AcquisitionGraphQueryService>.Instance,
            new ObjectiveReferenceCache(), new ObjectiveMetadataCache(NullLogger<ObjectiveMetadataCache>.Instance));
        var result = (await service.GetAsync(start.ItemId, "start:" + start.Id, default)).Response!;
        var quest = Assert.Single(result.Nodes.OfType<AcquisitionQuestGraphNode>());
        Assert.Equal(30, Assert.IsType<QuestStartItemAcquisition>(result.AcquisitionMethod).Quantity);
        Assert.Equal(30, Assert.Single(quest.StartItems, x => x.Item.TarkovId == Fmj).Quantity);
        Assert.NotEmpty(quest.CompletionRewards); Assert.Null(quest.Quest.MinPlayerLevel);
        Assert.Empty(quest.Requirements!.PrerequisiteQuests);
        Assert.DoesNotContain(result.Edges, x => x.Type == "QuestPrerequisite");
        var huntingPresentation = Assert.Single(quest.Objectives).Presentation!;
        var tasksSnapshot = Json((await db.SourceSnapshots.OrderByDescending(x => x.Id)
            .FirstAsync(x => x.Endpoint.EndsWith("/regular/tasks"))).Payload);
        var tasksLocaleSnapshot = Json((await db.SourceSnapshots.OrderByDescending(x => x.Id)
            .FirstAsync(x => x.Endpoint.EndsWith("/regular/tasks_en"))).Payload);
        var instructionKey = tasksSnapshot.GetProperty("data").GetProperty("tasks").GetProperty(Hunting)
            .GetProperty("objectives")[0].GetProperty("description").GetString()!;
        Assert.Equal(tasksLocaleSnapshot.GetProperty("data").GetProperty(instructionKey).GetString(),
            huntingPresentation.Instruction);
        Assert.Equal("Synthetic translation 0280", Assert.Single(huntingPresentation.Maps!).Name);
        Assert.Equal("Synthetic translation 0281", Assert.Single(huntingPresentation.Targets!, x => x.SourceId == "bossKojaniy").Name);
        var sale = await db.TraderOffers.FirstAsync(x => x.TaskUnlock!.TarkovId == Market && x.SourceType == OfferSourceType.MoneySale);
        var market = (await service.GetAsync(sale.OfferedItemId, "sale:" + sale.Id, default)).Response!;
        var marketQuest = Assert.Single(market.Nodes.OfType<AcquisitionQuestGraphNode>());
        Assert.Empty(marketQuest.StartItems); Assert.NotEmpty(marketQuest.CompletionRewards);
        Assert.Empty(marketQuest.Requirements!.TraderRequirements);
        Assert.Null(Assert.Single(marketQuest.Requirements.AdditionalGates).Label);
        Assert.All(marketQuest.Objectives.SelectMany(x => x.Presentation!.Maps!), map => Assert.True(map.Resolved));
        Assert.Equal(new[] { "Synthetic translation 0173", "Synthetic translation 0253" }, marketQuest.Objectives.SelectMany(x => x.Presentation!.Maps!)
            .Select(x => x.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());

        // Repeated graph requests reuse the parsed reference snapshot; a new committed locale
        // snapshot changes the version and refreshes names even in the same app instance.
        var counter = new ReferenceLoadCounter();
        await using var observedDb = new UnlockDbContext(new DbContextOptionsBuilder<UnlockDbContext>()
            .UseNpgsql(db.Database.GetConnectionString()).AddInterceptors(counter).Options);
        var observedCache = new ObjectiveReferenceCache();
        var woodsId = "5704e3c2d2720bac5b8b4567";
        Assert.Equal("Synthetic translation 0280", (await observedCache.LoadAsync(observedDb, "regular", [woodsId], default))["maps"][woodsId]);
        Assert.Equal("Synthetic translation 0280", (await observedCache.LoadAsync(observedDb, "regular", [woodsId], default))["maps"][woodsId]);
        Assert.Equal(1, counter.ReferenceLoads);

        var currentLocale = await db.SourceSnapshots.OrderByDescending(x => x.Id)
            .FirstAsync(x => x.Endpoint.EndsWith("/regular/maps_en"));
        var localeKey = mapSnapshot.GetProperty("data").GetProperty("maps").GetProperty(woodsId).GetProperty("name").GetString()!;
        var changedLocale = JsonNode.Parse(currentLocale.Payload)!;
        changedLocale["data"]![localeKey] = "Woods after sync";
        db.SourceSnapshots.Add(new SourceSnapshot { Endpoint = currentLocale.Endpoint, GameMode = currentLocale.GameMode,
            Locale = currentLocale.Locale, Hash = "changed-locale", Payload = changedLocale.ToJsonString(),
            FetchedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();

        Assert.Equal("Woods after sync", (await observedCache.LoadAsync(observedDb, "regular", [woodsId], default))["maps"][woodsId]);
        Assert.Equal(2, counter.ReferenceLoads);
    }

    private sealed class ReferenceLoadCounter : DbCommandInterceptor
    {
        public int ReferenceLoads { get; private set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("jsonb_each", StringComparison.Ordinal)) ReferenceLoads++;
            return ValueTask.FromResult(result);
        }
    }

    internal sealed class CaseHandler : HttpMessageHandler
    {
        private readonly ImportSources source = Sources();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var endpoint = request.RequestUri!.Segments.Last();
            object envelope = endpoint switch
            {
                "tasks" => source.Tasks.Envelope, "tasks_en" => source.TasksEnglish.Envelope,
                "items" => source.Items.Envelope, "items_en" => source.ItemsEnglish.Envelope,
                "traders" => source.Traders.Envelope, "traders_en" => source.TradersEnglish.Envelope,
                "barters" => source.Barters.Envelope, "crafts" => source.Crafts.Envelope,
                "hideout" => source.Hideout.Envelope, "hideout_en" => source.HideoutEnglish.Envelope,
                _ => JsonNode.Parse(UpstreamFixtures.Read("quest-semantics/" + endpoint.Replace('_', '-') + ".json"))!
            };
            var json = JsonSerializer.Serialize(envelope, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }
}
