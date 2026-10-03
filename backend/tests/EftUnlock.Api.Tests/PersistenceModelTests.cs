using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class PersistenceModelTests
{
    private static UnlockDbContext CreateContext() => new UnlockDbContextFactory().CreateDbContext([]);

    [Fact]
    public void ModelContainsOnlyDocumentedTablesAndNoShadowForeignKeys()
    {
        using var db = CreateContext();
        string[] tables = ["Items", "ItemBrowserStats", "Traders", "Tasks", "TaskPrerequisites", "TaskTraderRequirements",
            "TraderOffers", "TraderOfferCosts", "HideoutStations", "ItemPresets", "Crafts", "CraftInputs", "TaskItemRewards",
            "TaskObjectives", "TaskGlobalVariableRequirements", "TaskDialogueRequirements",
            "TaskDialogueRequirementTraders", "SyncRuns", "SourceSnapshots", "FeatureFlags", "SeasonalQuestImportRuns",
            "SeasonalWikiPreviews", "SeasonalQuests", "SeasonalQuestEdges", "SeasonalQuestEdgeOverrides",
            "SeasonalQuestLayoutOverrides", "SeasonalQuestNodeOverrides"];
        Assert.Equal(tables.Order(), db.Model.GetEntityTypes().Select(x => x.GetTableName()).Order());
        Assert.All(db.Model.GetEntityTypes().SelectMany(x => x.GetForeignKeys()), fk =>
            Assert.All(fk.Properties, property => Assert.False(property.IsShadowProperty())));
        foreach (var type in new[] { typeof(Item), typeof(Trader), typeof(QuestTask) })
            AssertUnique(db.Model.FindEntityType(type)!, "GameMode", "TarkovId");
        Assert.Equal("jsonb", db.Model.FindEntityType(typeof(SourceSnapshot))!.FindProperty("Payload")!.GetColumnType());
        var browserStats = db.Model.FindEntityType(typeof(ItemBrowserStats))!;
        Assert.Equal("ItemId", Assert.Single(browserStats.FindPrimaryKey()!.Properties).Name);
        Assert.Equal("text[]", browserStats.FindProperty(nameof(ItemBrowserStats.Coverage))!.GetColumnType());
        Assert.Equal(DeleteBehavior.Cascade, Assert.Single(browserStats.GetForeignKeys()).DeleteBehavior);
        Assert.Contains(browserStats.GetIndexes(), x => x.Properties.Select(p => p.Name)
            .SequenceEqual([nameof(ItemBrowserStats.BrowserCategory), nameof(ItemBrowserStats.ItemId)]));
    }

    [Fact]
    public void PrerequisitesUseInternalKeyStatusArrayAndTwoRestrictedTaskRelationships()
    {
        using var db = CreateContext();
        var entity = db.Model.FindEntityType(typeof(TaskPrerequisite))!;
        Assert.Equal("Id", Assert.Single(entity.FindPrimaryKey()!.Properties).Name);
        AssertUnique(entity, "TaskId", "RequiredTaskId");
        var statuses = entity.FindProperty("RequiredStatuses")!;
        Assert.Equal("text[]", statuses.GetColumnType());
        Assert.False(statuses.IsNullable);
        Assert.Equal(2, entity.GetForeignKeys().Count());
        Assert.All(entity.GetForeignKeys(), fk =>
        {
            Assert.Equal(typeof(QuestTask), fk.PrincipalEntityType.ClrType);
            Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        });
        Assert.Contains(entity.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual(["RequiredTaskId"]));
    }

    [Fact]
    public void TraderAcquisitionsAllowOptionalQuestGatesAndAmbiguousMoneyRows()
    {
        using var db = CreateContext();
        var entity = db.Model.FindEntityType(typeof(TraderOffer))!;
        var money = Assert.Single(entity.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual(
            ["GameMode", "OfferedItemId", "TraderId", "MinTraderLevel", "TaskUnlockId", "CurrencyItemId"]));
        Assert.False(money.IsUnique);
        Assert.Equal("\"SourceType\" = 'MoneySale'", money.GetFilter());
        var barter = AssertUnique(entity, "GameMode", "ExternalOfferId");
        Assert.Equal("\"SourceType\" = 'Barter'", barter.GetFilter());
        Assert.True(entity.FindProperty("TaskUnlockId")!.IsNullable);
        Assert.True(entity.FindProperty("ExternalOfferId")!.IsNullable);
        Assert.True(entity.FindProperty("CurrencyItemId")!.IsNullable);
        Assert.All(entity.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
        foreach (var column in new[] { "OfferedItemId", "TaskUnlockId", "TraderId", "CurrencyItemId" })
            Assert.Contains(entity.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual([column]));
    }

    [Fact]
    public void ItemPresetUsesPresetIdentityAndIndexedBaseRelationship()
    {
        using var db = CreateContext();
        var entity = db.Model.FindEntityType(typeof(ItemPreset))!;
        Assert.Equal(nameof(ItemPreset.PresetItemId), Assert.Single(entity.FindPrimaryKey()!.Properties).Name);
        Assert.Contains(entity.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual([nameof(ItemPreset.BaseItemId)]));
        Assert.Equal(DeleteBehavior.Cascade, entity.GetForeignKeys().Single(x =>
            x.Properties.Single().Name == nameof(ItemPreset.PresetItemId)).DeleteBehavior);
        Assert.Equal(DeleteBehavior.Restrict, entity.GetForeignKeys().Single(x =>
            x.Properties.Single().Name == nameof(ItemPreset.BaseItemId)).DeleteBehavior);
    }

    [Fact]
    public void BarterCostsCraftsRewardsAndObjectivesPreserveTheirOwnSemantics()
    {
        using var db = CreateContext();
        var costs = db.Model.FindEntityType(typeof(TraderOfferCost))!;
        Assert.Equal("numeric", costs.FindProperty(nameof(TraderOfferCost.Quantity))!.GetColumnType());
        Assert.Equal(DeleteBehavior.Cascade, costs.GetForeignKeys().Single(x => x.PrincipalEntityType.ClrType == typeof(TraderOffer)).DeleteBehavior);
        Assert.Equal(DeleteBehavior.Restrict, costs.GetForeignKeys().Single(x => x.PrincipalEntityType.ClrType == typeof(Item)).DeleteBehavior);

        var stations = db.Model.FindEntityType(typeof(HideoutStation))!;
        AssertUnique(stations, "GameMode", "TarkovId");
        var crafts = db.Model.FindEntityType(typeof(Craft))!;
        AssertUnique(crafts, "GameMode", "ExternalCraftId");
        Assert.True(crafts.FindProperty(nameof(Craft.TaskUnlockId))!.IsNullable);
        Assert.Equal("numeric", crafts.FindProperty(nameof(Craft.OutputQuantity))!.GetColumnType());
        Assert.Contains(crafts.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual([nameof(Craft.OutputItemId)]));
        Assert.Contains(crafts.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual([nameof(Craft.TaskUnlockId)]));
        Assert.Contains(crafts.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual([nameof(Craft.HideoutStationId)]));
        var inputs = db.Model.FindEntityType(typeof(CraftInput))!;
        Assert.Equal("numeric", inputs.FindProperty(nameof(CraftInput.Quantity))!.GetColumnType());
        Assert.Equal(DeleteBehavior.Cascade, inputs.GetForeignKeys().Single(x => x.PrincipalEntityType.ClrType == typeof(Craft)).DeleteBehavior);

        var rewards = db.Model.FindEntityType(typeof(TaskItemReward))!;
        Assert.DoesNotContain(rewards.GetIndexes(), x => x.IsUnique);
        Assert.Equal("numeric", rewards.FindProperty(nameof(TaskItemReward.Quantity))!.GetColumnType());
        Assert.Equal(DeleteBehavior.Cascade, rewards.GetForeignKeys().Single(x => x.PrincipalEntityType.ClrType == typeof(QuestTask)).DeleteBehavior);
        Assert.Contains(rewards.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual([nameof(TaskItemReward.TaskId)]));
        Assert.Contains(rewards.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual([nameof(TaskItemReward.ItemId)]));

        var objectives = db.Model.FindEntityType(typeof(TaskObjective))!;
        AssertUnique(objectives, "TaskId", "ObjectiveId");
        Assert.Equal("jsonb", objectives.FindProperty(nameof(TaskObjective.RawPayload))!.GetColumnType());
        Assert.Equal(DeleteBehavior.Cascade, Assert.Single(objectives.GetForeignKeys()).DeleteBehavior);
    }

    [Fact]
    public void AdditionalRequirementsRetainFactsAndCascadeOnlyThroughOwnership()
    {
        using var db = CreateContext();
        foreach (var type in new[] { typeof(TaskGlobalVariableRequirement), typeof(TaskDialogueRequirement) })
        {
            var entity = db.Model.FindEntityType(type)!;
            AssertUnique(entity, "TaskId", "SourceConditionId");
            var fk = Assert.Single(entity.GetForeignKeys());
            Assert.Equal(typeof(QuestTask), fk.PrincipalEntityType.ClrType);
            Assert.Equal(DeleteBehavior.Cascade, fk.DeleteBehavior);
        }
        var variable = db.Model.FindEntityType(typeof(TaskGlobalVariableRequirement))!;
        Assert.Equal("numeric", variable.FindProperty("Value")!.GetColumnType());
        Assert.False(variable.FindProperty("VariableId")!.IsNullable);
        Assert.False(variable.FindProperty("CompareMethod")!.IsNullable);
        var links = db.Model.FindEntityType(typeof(TaskDialogueRequirementTrader))!;
        Assert.Equal(new[] { "DialogueRequirementId", "TraderId" }, links.FindPrimaryKey()!.Properties.Select(x => x.Name));
        Assert.Equal(DeleteBehavior.Cascade, links.GetForeignKeys().Single(x => x.PrincipalEntityType.ClrType == typeof(TaskDialogueRequirement)).DeleteBehavior);
        Assert.Equal(DeleteBehavior.Restrict, links.GetForeignKeys().Single(x => x.PrincipalEntityType.ClrType == typeof(Trader)).DeleteBehavior);
    }

    [Fact]
    public void MigrationsMatchModelAndGeneratePostgresConstraintsOffline()
    {
        using var db = CreateContext();
        Assert.Equal(10, db.Database.GetMigrations().Count());
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.GetService<IMigrator>().GenerateScript();
        Assert.Contains("\"RequiredStatuses\" text[] NOT NULL", sql);
        Assert.Contains("\"Payload\" jsonb NOT NULL", sql);
        Assert.Contains("CONSTRAINT \"CK_TraderOffers_SourceIdentity\" CHECK", sql);
        Assert.Contains("'MoneySale' AND \"ExternalOfferId\" IS NULL AND \"CurrencyItemId\" IS NOT NULL", sql);
        Assert.Contains("'Barter' AND \"ExternalOfferId\" IS NOT NULL AND \"CurrencyItemId\" IS NULL", sql);
        Assert.Contains("DROP INDEX \"UX_TraderOffers_MoneySaleIdentity\"", sql);
        Assert.Contains("CREATE INDEX \"IX_TraderOffers_MoneySaleLookup\"", sql);
        Assert.Contains("CREATE TABLE \"Crafts\"", sql);
        Assert.Contains("\"GameEditions\" text[] NOT NULL", sql);
        Assert.Contains("CREATE TABLE \"TaskItemRewards\"", sql);
        Assert.Contains("CREATE TABLE \"ItemPresets\"", sql);
        Assert.Contains("ADD \"GameMode\" varchar NOT NULL DEFAULT 'regular'", sql);
        Assert.Contains("IX_SyncRuns_GameMode_Status_Id", sql);
        Assert.Contains("IX_SourceSnapshots_GameMode_Endpoint_Id", sql);
        Assert.Contains("\"Outcome\" IN ('Normal', 'Choice', 'Success', 'Failure')", sql);
        Assert.Contains("\"RawPayload\" jsonb NOT NULL", sql);
        Assert.Contains("WHERE \"SourceType\" = 'MoneySale'", sql);
        Assert.Contains("ON DELETE RESTRICT", sql);
        Assert.Contains("ON DELETE CASCADE", sql);
        Assert.Contains("CREATE TABLE \"SeasonalQuests\"", sql);
        Assert.Contains("CREATE TABLE \"SeasonalQuestEdges\"", sql);
        Assert.Contains("CREATE TABLE \"SeasonalWikiPreviews\"", sql);
        Assert.Contains("CREATE TABLE \"FeatureFlags\"", sql);
        Assert.Contains("CREATE TABLE \"SeasonalQuestEdgeOverrides\"", sql);
        Assert.Contains("CREATE TABLE \"SeasonalQuestLayoutOverrides\"", sql);
        Assert.Contains("CREATE TABLE \"SeasonalQuestNodeOverrides\"", sql);
        Assert.Contains("CK_SeasonalQuestEdgeOverrides_Outcome", sql);
        Assert.Contains("\"QuestlineKey\" varchar NOT NULL", sql);
        Assert.Contains("CREATE UNIQUE INDEX \"IX_SeasonalQuests_QuestlineKey_CanonicalKey\"", sql);
        Assert.Contains("'seasonalQuestline', FALSE", sql);
        Assert.Contains("CREATE TABLE \"ItemBrowserStats\"", sql);
        Assert.Contains("CREATE INDEX \"IX_ItemBrowserStats_BrowserCategory_ItemId\"", sql);
    }

    [Fact]
    public void ApiResolvesConfiguredPostgresContextWithoutConnecting()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:Postgres"] = "Host=localhost;Database=phase2_model_test" })));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<UnlockDbContext>();
        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", db.Database.ProviderName);
        Assert.Equal("Host=localhost;Database=phase2_model_test", db.Database.GetConnectionString());
    }

    private static IIndex AssertUnique(IEntityType entity, params string[] properties) =>
        Assert.Single(entity.GetIndexes(), x => x.IsUnique && x.Properties.Select(p => p.Name).SequenceEqual(properties));
}
