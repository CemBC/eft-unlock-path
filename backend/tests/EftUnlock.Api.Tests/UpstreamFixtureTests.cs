using System.Text;
using System.Text.Json.Nodes;
using EftUnlock.Infrastructure.Upstream;
using Xunit;

namespace EftUnlock.Api.Tests;

internal static class UpstreamFixtures
{
    public static byte[] Read(string file) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", file));
    public static byte[] ReadForCurrentDtos(string file)
    {
        var bytes = Read(file);
        var json = JsonNode.Parse(bytes)!;
        if (json["data"] is not JsonObject data || data["tasks"] is not JsonObject taskRows) return bytes;
        foreach (var task in taskRows.Select(x => x.Value!))
        {
            task["startRewards"] ??= new JsonObject { ["items"] = new JsonArray() };
            task["finishRewards"] ??= new JsonObject { ["items"] = new JsonArray() };
            task["objectives"] ??= new JsonArray();
        }
        return Encoding.UTF8.GetBytes(json.ToJsonString());
    }
    public static SourceDocument<T> Load<T>(string file) => new("regular", SourceJson.Parse<T>(ReadForCurrentDtos(file), file));
    public static ImportSources Sources() => new(
        Load<TasksSource>("tasks-base.json"), Load<Dictionary<string, string?>>("tasks-en.json"),
        Load<ItemsSource>("items-base.json"), Load<Dictionary<string, string?>>("items-en.json"),
        Load<Dictionary<string, TraderSource?>>("traders-base.json"), Load<Dictionary<string, string?>>("traders-en.json"),
        Load<BarterSource?[]>("barters-base.json"),
        new("regular", new SourceEnvelope<CraftSource?[]> { Data = [] }),
        new("regular", new SourceEnvelope<Dictionary<string, HideoutStationSource?>> { Data = [] }),
        new("regular", new SourceEnvelope<Dictionary<string, string?>> { Data = [] }));
}

public sealed class UpstreamFixtureTests
{
    private const string Ammo = "5aafbde786f774389d0cbc0f";
    private const string Market = "5ac345dc86f774288030817f";
    private const string Courier = "60e71d6d7fcf9c556f325055";
    private const string First = "657315ddab5a49b71f098853";
    private const string Mechanic = "5a7c2eca46aef81a7ca2145d";
    private const string Roubles = "5449016a4bdc2d6f028b456f";

    [Fact]
    public void PhaseZeroMapsNormalAndQuestGatedTraderAcquisitions()
    {
        var result = ImportMapper.Map(UpstreamFixtures.Sources());
        Assert.Empty(result.Diagnostics);
        var data = Assert.IsType<ImportData>(result.Data);
        Assert.Equal("regular", data.GameMode);
        Assert.Equal(7, data.Items.Count);
        Assert.Equal(7, data.Traders.Count);
        Assert.Equal(20, data.Tasks.Count);
        Assert.Equal(6, data.TraderOffers.Count);
        Assert.Equal(4, data.TraderOffers.Count(x => x.SourceType == ImportOfferType.MoneySale));
        Assert.Equal(2, data.TraderOffers.Count(x => x.SourceType == ImportOfferType.Barter));
        Assert.Equal("Synthetic translation 0010", data.Items.Single(x => x.TarkovId == Ammo).Name);
        Assert.Equal("Synthetic translation 0051", data.Traders.Single(x => x.TarkovId == Mechanic).Name);
        Assert.Equal("Synthetic translation 0032", data.Tasks.Single(x => x.TarkovId == Market).Name);
        Assert.Contains(data.TraderOffers, x => x.ExternalOfferId == "6aacf0b6321213603307d89b5" && x.TaskUnlockId is null);
        Assert.Contains(data.TraderOffers, x => x.OfferedItemId == "5696686a4bdc2da3298b456a" && x.TaskUnlockId is null && x.Price == 170m);
    }

    [Fact]
    public void AmmunitionCaseHasSeparateMoneyAndBarterUnlocks()
    {
        var data = ImportMapper.Map(UpstreamFixtures.Sources()).Data!;
        var money = Assert.Single(data.TraderOffers, x => x.OfferedItemId == Ammo && x.SourceType == ImportOfferType.MoneySale);
        Assert.Null(money.ExternalOfferId);
        Assert.Equal(Market, money.TaskUnlockId);
        Assert.Equal(Mechanic, money.TraderId);
        Assert.Equal(2, money.MinTraderLevel);
        Assert.Equal(2, money.BuyLimit);
        Assert.Equal(new MoneySaleKey("regular", Ammo, Mechanic, 2, Market, Roubles), money.MoneyKey);
        var barter = Assert.Single(data.TraderOffers, x => x.OfferedItemId == Ammo && x.SourceType == ImportOfferType.Barter && x.TaskUnlockId is not null);
        Assert.Equal("6aacf114321213603308074b5", barter.ExternalOfferId);
        Assert.Equal(Courier, barter.TaskUnlockId);
        Assert.Equal(Mechanic, barter.TraderId);
        Assert.Equal(1, barter.MinTraderLevel);
        Assert.Null(barter.CurrencyItemId);
        Assert.Null(barter.MoneyKey);
    }

    [Fact]
    public void ExplicitPrerequisitesPreserveMultipleAndNonCompletionStatuses()
    {
        var data = ImportMapper.Map(UpstreamFixtures.Sources()).Data!;
        var health = Assert.Single(data.TaskPrerequisites, x => x.TaskId == "5a68663e86f774501078f78a");
        Assert.Equal("5a68661a86f774500f48afb0", health.RequiredTaskId);
        Assert.Equal(new[] { "complete" }, health.RequiredStatuses);
        Assert.Equal(new[] { "complete", "active" }, data.TaskPrerequisites.Single(x => x.TaskId == "597a0e5786f77426d66c0636").RequiredStatuses);
        Assert.Equal(new[] { "failed" }, data.TaskPrerequisites.Single(x => x.TaskId == "59c93e8e86f7742a406989c4").RequiredStatuses);
        Assert.Equal(0, data.Tasks.Single(x => x.TarkovId == Market).MinPlayerLevel);
        Assert.Equal(5, data.Tasks.Single(x => x.TarkovId == health.TaskId).MinPlayerLevel);
        var reputation = data.TaskTraderRequirements.Single(x => x.TaskId == "61e6e5e0f5b9633f6719ed95");
        Assert.Equal("reputation", reputation.RequirementType);
        Assert.Equal("<", reputation.CompareMethod);
        Assert.Equal(-1m, reputation.Value);
        Assert.Equal("59a9280b86f77477925e27cb", reputation.SourceRequirementId);
    }

    [Fact]
    public void PhaseZeroPointFiveGatesRetainConditionIdsAndNeverBecomeQuestEdges()
    {
        var source = UpstreamFixtures.Sources();
        // Combine independent fixture projections for coverage, not a production snapshot.
        foreach (var file in new[] { "tasks-global-variable-requirements.json", "tasks-dialogue-requirements.json" })
            foreach (var (id, task) in UpstreamFixtures.Load<TasksSource>("phase-0.5/" + file).Envelope.Data.Tasks)
                source.Tasks.Envelope.Data.Tasks[id] = task;
        foreach (var pair in UpstreamFixtures.Load<Dictionary<string, string?>>("phase-0.5/requirements-tasks-en.json").Envelope.Data)
            source.TasksEnglish.Envelope.Data[pair.Key] = pair.Value;
        var result = ImportMapper.Map(source);
        Assert.Empty(result.Diagnostics);
        var data = result.Data!;
        var global = Assert.Single(data.TaskGlobalVariableRequirements, x => x.TaskId == Market);
        Assert.Equal(new ImportGlobalVariableRequirement(Market, "6a3cf4f0a9f9fe8ad8d54dea", "6a3c0fefbea2d2ad581c090b", ">=", 5m), global);
        Assert.Equal(3m, data.TaskGlobalVariableRequirements.Single(x => x.TaskId == Courier).Value);
        Assert.Equal(1m, data.TaskGlobalVariableRequirements.Single(x => x.TaskId == "5ac3467986f7741d6224abc2").Value);
        Assert.Equal(3m, data.TaskGlobalVariableRequirements.Single(x => x.TaskId == "5ac3477486f7741d651d6885").Value);
        Assert.Equal(3, data.TaskDialogueRequirements.Count);
        Assert.Contains(new ImportDialogueRequirement(First, "68dfd6d220b777b168d7ef72"), data.TaskDialogueRequirements);
        Assert.Contains(new ImportDialogueTrader(First, "68dfd6d220b777b168d7ef72", "54cb57776803fa99248b456e"), data.TaskDialogueRequirementTraders);
        Assert.DoesNotContain(data.TaskPrerequisites, x => x.TaskId == Market || x.TaskId == Courier || x.TaskId == First);
    }

    [Fact]
    public void NumericConditionsPreserveFractionAndComparatorWithoutInterpretation()
    {
        var source = UpstreamFixtures.Sources();
        var task = source.Tasks.Envelope.Data.Tasks[Market]!;
        source.Tasks.Envelope.Data.Tasks[Market] = task with
        {
            OtherRequirements = [task.OtherRequirements[0]! with { CompareMethod = "!=", Value = -1.375m }]
        };
        var result = ImportMapper.Map(source);
        Assert.True(result.IsValid);
        var condition = result.Data!.TaskGlobalVariableRequirements.Single(x => x.TaskId == Market);
        Assert.Equal("!=", condition.CompareMethod);
        Assert.Equal(-1.375m, condition.Value);
    }

    [Fact]
    public void MissingOrEmptyTranslationRetainsSourceTextAndReportsWarning()
    {
        var source = UpstreamFixtures.Sources();
        var key = source.Items.Envelope.Data.Items[Ammo]!.Name;
        source.ItemsEnglish.Envelope.Data.Remove(key);
        source.ItemsEnglish.Envelope.Data[key.ToUpperInvariant()] = "Incorrect case must not match";
        source.TradersEnglish.Envelope.Data[source.Traders.Envelope.Data[Mechanic]!.Name] = "";
        var result = ImportMapper.Map(source);
        Assert.True(result.IsValid);
        Assert.Equal(key, result.Data!.Items.Single(x => x.TarkovId == Ammo).Name);
        Assert.Equal(2, result.Diagnostics.Count(x => x.Code == "MissingTranslation" && x.Severity == DiagnosticSeverity.Warning));
    }

    [Fact]
    public void LocaleKeysAndTranslationPathsAreCaseSensitive()
    {
        var source = UpstreamFixtures.Sources();
        Assert.True(source.ItemsEnglish.Envelope.Data.ContainsKey("Front_plate"));
        Assert.True(source.ItemsEnglish.Envelope.Data.ContainsKey("front_plate"));
        source.ItemsEnglish.Envelope.Data["Front_plate"] = "UPPER";
        source.ItemsEnglish.Envelope.Data["front_plate"] = "lower";
        source.Items.Envelope.Data.Items[Ammo] = source.Items.Envelope.Data.Items[Ammo]! with { Name = "Front_plate", ShortName = "front_plate" };
        var item = ImportMapper.Map(source).Data!.Items.Single(x => x.TarkovId == Ammo);
        Assert.Equal("UPPER", item.Name);
        Assert.Equal("lower", item.ShortName);
        source = source with { Items = source.Items with { Envelope = source.Items.Envelope with { Translations = ["$.data.items.*.Name", "$.data.items.*.shortName"] } } };
        AssertError(ImportMapper.Map(source), "MissingTranslationPath");
    }

    [Fact]
    public void MapsPrimaryStructuredItemTypeAsCategory()
    {
        var source = UpstreamFixtures.Sources();
        source.Items.Envelope.Data.Items[Ammo] = source.Items.Envelope.Data.Items[Ammo]! with { Types = ["ammo", "noFlea"] };
        var item = ImportMapper.Map(source).Data!.Items.Single(x => x.TarkovId == Ammo);
        Assert.Equal("ammo", item.Category);
    }

    [Fact]
    public void CapturedWeaponPresetsMapOnlyFromStructuredBaseRelationship()
    {
        const string baseId = "68c16b9ab6b75a8a480520a6";
        const string defaultPresetId = "68d66850cc802b243f0627a9";
        const string piladPresetId = "707265736574000000000012";
        var source = UpstreamFixtures.Sources();
        var captured = UpstreamFixtures.Load<ItemsSource>("weapon-presets/items.json");
        foreach (var id in new[] { baseId, defaultPresetId, piladPresetId })
            source.Items.Envelope.Data.Items[id] = captured.Envelope.Data.Items[id];
        foreach (var pair in UpstreamFixtures.Load<Dictionary<string, string?>>("weapon-presets/items-en.json").Envelope.Data)
            source.ItemsEnglish.Envelope.Data[pair.Key] = pair.Value;

        var result = ImportMapper.Map(source);

        Assert.True(result.IsValid, string.Join(";", result.Diagnostics));
        Assert.Equal(new[] { defaultPresetId, piladPresetId }, result.Data!.ItemPresets
            .Where(x => x.BaseItemId == baseId).Select(x => x.PresetItemId).OrderBy(x => x));
        Assert.Contains(result.Data.TraderOffers, x => x.OfferedItemId == defaultPresetId &&
            x.SourceType == ImportOfferType.MoneySale && x.TraderId == "58330581ace78e27b8b10cee" &&
            x.MinTraderLevel == 3 && x.Price == 182739m && x.TaskUnlockId is null);

        source.Items.Envelope.Data.Items[piladPresetId] = source.Items.Envelope.Data.Items[piladPresetId]! with
            { Properties = null };
        var withoutRelation = ImportMapper.Map(source);
        Assert.True(withoutRelation.IsValid);
        Assert.DoesNotContain(withoutRelation.Data!.ItemPresets, x => x.PresetItemId == piladPresetId);
    }

    [Fact]
    public void WeaponPresetMustContainItsDeclaredBaseAndAttachmentsDoNotInheritIt()
    {
        const string baseId = "68c16b9ab6b75a8a480520a6";
        const string presetId = "68d66850cc802b243f0627a9";
        var source = UpstreamFixtures.Sources();
        var captured = UpstreamFixtures.Load<ItemsSource>("weapon-presets/items.json");
        source.Items.Envelope.Data.Items[baseId] = captured.Envelope.Data.Items[baseId];
        source.Items.Envelope.Data.Items[presetId] = captured.Envelope.Data.Items[presetId]! with { ContainsItems = [] };

        var result = ImportMapper.Map(source);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, x => x.Code == "MalformedPreset" && x.Path.EndsWith("/containsItems"));
    }

    [Theory]
    [InlineData("task")]
    [InlineData("trader")]
    [InlineData("currency")]
    [InlineData("dialogue")]
    [InlineData("prerequisite")]
    [InlineData("barter-item")]
    public void MissingReferencesInvalidateWholeCandidate(string reference)
    {
        var source = UpstreamFixtures.Sources();
        switch (reference)
        {
            case "task": source.Tasks.Envelope.Data.Tasks.Remove(Market); break;
            case "trader": source.Traders.Envelope.Data.Remove(Mechanic); break;
            case "currency": source.Items.Envelope.Data.Items.Remove(Roubles); break;
            case "prerequisite": source.Tasks.Envelope.Data.Tasks.Remove("5a68661a86f774500f48afb0"); break;
            case "barter-item":
                source.Barters.Envelope.Data[1] = source.Barters.Envelope.Data[1]! with { OfferedItem = new() { Item = "missing-item", Count = 1 } };
                break;
            case "dialogue":
                var task = source.Tasks.Envelope.Data.Tasks[First]!;
                source.Tasks.Envelope.Data.Tasks[First] = task with { OtherRequirements = [task.OtherRequirements[0]! with { Traders = ["missing-trader"] }] };
                break;
        }
        AssertError(ImportMapper.Map(source), "MissingReference");
    }

    [Fact]
    public void MixedModeProvenanceIsRejectedBeforeResolvingReferences()
    {
        var source = UpstreamFixtures.Sources();
        AssertError(ImportMapper.Map(source with { Traders = source.Traders with { GameMode = "pve" } }), "ModeMismatch");
        AssertError(ImportMapper.Map(source with { TasksEnglish = source.TasksEnglish with { GameMode = "pve" } }), "ModeMismatch");
    }

    [Theory]
    [InlineData("unknown", "UnknownRequirementType")]
    [InlineData("variable", "Malformed")]
    [InlineData("value", "Malformed")]
    [InlineData("conflict", "ConflictingCondition")]
    [InlineData("array", "Malformed")]
    [InlineData("id", "IdMismatch")]
    public void MalformedConditionsAndEntitiesReturnDiagnostics(string mutation, string code)
    {
        var source = UpstreamFixtures.Sources();
        var task = source.Tasks.Envelope.Data.Tasks[Market]!;
        var condition = task.OtherRequirements[0]!;
        source.Tasks.Envelope.Data.Tasks[Market] = mutation switch
        {
            "unknown" => task with { OtherRequirements = [condition with { Type = "future-gate" }] },
            "variable" => task with { OtherRequirements = [condition with { VariableId = null }] },
            "value" => task with { OtherRequirements = [condition with { Value = null }] },
            "conflict" => task with { OtherRequirements = [condition, condition with { Value = 9m }] },
            "array" => task with { TaskRequirements = null! },
            _ => task with { Id = "different-id" }
        };
        AssertError(ImportMapper.Map(source), code);
    }

    [Fact]
    public void EmptyDialogueRetainsConditionAndDuplicateTradersCreateOneJoin()
    {
        var source = UpstreamFixtures.Sources();
        var task = source.Tasks.Envelope.Data.Tasks[First]!;
        var condition = task.OtherRequirements[0]!;
        source.Tasks.Envelope.Data.Tasks[First] = task with { OtherRequirements = [condition with { Traders = [] }] };
        var empty = ImportMapper.Map(source).Data!;
        Assert.Contains(empty.TaskDialogueRequirements, x => x.TaskId == First);
        Assert.Empty(empty.TaskDialogueRequirementTraders);
        source.Tasks.Envelope.Data.Tasks[First] = task with { OtherRequirements = [condition with { Traders = [Mechanic, Mechanic] }] };
        Assert.Single(ImportMapper.Map(source).Data!.TaskDialogueRequirementTraders);
    }

    [Fact]
    public void MoneyKeyIgnoresCommerceAndCollisionRowsRemainDistinct()
    {
        var source = UpstreamFixtures.Sources();
        var item = source.Items.Envelope.Data.Items[Ammo]!;
        var original = ImportMapper.Map(source).Data!.TraderOffers.Single(x => x.OfferedItemId == Ammo && x.MoneyKey is not null);
        source.Items.Envelope.Data.Items[Ammo] = item with { BuyFromTrader = [item.BuyFromTrader[0], item.BuyFromTrader[0]! with { BuyLimit = 99 }] };
        var result = ImportMapper.Map(source);
        Assert.True(result.IsValid);
        var duplicates = result.Data!.TraderOffers.Where(x => x.MoneyKey == original.MoneyKey).ToArray();
        Assert.Equal(2, duplicates.Length);
        Assert.Equal(new int?[] { 2, 99 }, duplicates.Select(x => x.BuyLimit));
        Assert.Contains(result.Diagnostics, x => x.Code == "DuplicateMoneyKey");
        var json = JsonNode.Parse(UpstreamFixtures.Read("items-base.json"))!;
        json["data"]!["items"]![Ammo]!["buyFromTrader"]![0]!["price"] = 1;
        source = source with { Items = new("regular", SourceJson.Parse<ItemsSource>(Encoding.UTF8.GetBytes(json.ToJsonString()), "items")) };
        Assert.Equal(original.MoneyKey, ImportMapper.Map(source).Data!.TraderOffers.Single(x => x.OfferedItemId == Ammo && x.MoneyKey is not null).MoneyKey);
    }

    [Theory]
    [InlineData("missing-unlock")]
    [InlineData("wrong-array")]
    [InlineData("null-data")]
    [InlineData("missing-data")]
    public void InvalidJsonShapesFailParsingInsteadOfBecomingEmptyData(string mutation)
    {
        var json = JsonNode.Parse(UpstreamFixtures.Read("items-base.json"))!;
        switch (mutation)
        {
            case "missing-unlock": json["data"]!["items"]![Ammo]!["buyFromTrader"]![0]!.AsObject().Remove("taskUnlock"); break;
            case "wrong-array": json["data"]!["items"]![Ammo]!["buyFromTrader"] = new JsonObject(); break;
            case "null-data": json["data"] = null; break;
            case "missing-data": json.AsObject().Remove("data"); break;
        }
        var exception = Assert.Throws<SourcePayloadException>(() => SourceJson.Parse<ItemsSource>(Encoding.UTF8.GetBytes(json.ToJsonString()), "regular/items"));
        Assert.Equal("regular/items", exception.Endpoint);
    }

    private static void AssertError(ImportResult result, string code)
    {
        Assert.False(result.IsValid);
        Assert.Null(result.Data);
        Assert.Contains(result.Diagnostics, x => x.Code == code && x.Severity == DiagnosticSeverity.Error && x.Path.Length > 0);
    }
}
