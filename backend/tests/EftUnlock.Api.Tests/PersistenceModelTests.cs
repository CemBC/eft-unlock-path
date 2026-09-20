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
        string[] tables = ["Items", "Traders", "Tasks", "TaskPrerequisites", "TaskTraderRequirements",
            "TraderOffers", "TaskGlobalVariableRequirements", "TaskDialogueRequirements",
            "TaskDialogueRequirementTraders", "SyncRuns", "SourceSnapshots"];
        Assert.Equal(tables.Order(), db.Model.GetEntityTypes().Select(x => x.GetTableName()).Order());
        Assert.All(db.Model.GetEntityTypes().SelectMany(x => x.GetForeignKeys()), fk =>
            Assert.All(fk.Properties, property => Assert.False(property.IsShadowProperty())));
        foreach (var type in new[] { typeof(Item), typeof(Trader), typeof(QuestTask) })
            AssertUnique(db.Model.FindEntityType(type)!, "GameMode", "TarkovId");
        Assert.Equal("jsonb", db.Model.FindEntityType(typeof(SourceSnapshot))!.FindProperty("Payload")!.GetColumnType());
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
    public void OffersHaveSourceSpecificUniqueKeysAndRequiredUnlock()
    {
        using var db = CreateContext();
        var entity = db.Model.FindEntityType(typeof(TraderOffer))!;
        var money = AssertUnique(entity, "GameMode", "OfferedItemId", "TraderId", "MinTraderLevel", "TaskUnlockId", "CurrencyItemId");
        Assert.Equal("\"SourceType\" = 'MoneySale'", money.GetFilter());
        var barter = AssertUnique(entity, "GameMode", "ExternalOfferId");
        Assert.Equal("\"SourceType\" = 'Barter'", barter.GetFilter());
        Assert.False(entity.FindProperty("TaskUnlockId")!.IsNullable);
        Assert.True(entity.FindProperty("ExternalOfferId")!.IsNullable);
        Assert.True(entity.FindProperty("CurrencyItemId")!.IsNullable);
        Assert.All(entity.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
        foreach (var column in new[] { "OfferedItemId", "TaskUnlockId", "TraderId", "CurrencyItemId" })
            Assert.Contains(entity.GetIndexes(), x => x.Properties.Select(p => p.Name).SequenceEqual([column]));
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
    public void InitialMigrationMatchesModelAndGeneratesPostgresConstraintsOffline()
    {
        using var db = CreateContext();
        Assert.Single(db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.GetService<IMigrator>().GenerateScript();
        Assert.Contains("\"RequiredStatuses\" text[] NOT NULL", sql);
        Assert.Contains("\"Payload\" jsonb NOT NULL", sql);
        Assert.Contains("CONSTRAINT \"CK_TraderOffers_SourceIdentity\" CHECK", sql);
        Assert.Contains("'MoneySale' AND \"ExternalOfferId\" IS NULL AND \"CurrencyItemId\" IS NOT NULL", sql);
        Assert.Contains("'Barter' AND \"ExternalOfferId\" IS NOT NULL AND \"CurrencyItemId\" IS NULL", sql);
        Assert.Contains("CREATE UNIQUE INDEX \"UX_TraderOffers_MoneySaleIdentity\"", sql);
        Assert.Contains("WHERE \"SourceType\" = 'MoneySale'", sql);
        Assert.Contains("ON DELETE RESTRICT", sql);
        Assert.Contains("ON DELETE CASCADE", sql);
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
