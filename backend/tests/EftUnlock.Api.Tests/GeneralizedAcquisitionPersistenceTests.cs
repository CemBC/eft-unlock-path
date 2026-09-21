using System.Text.Json;
using EftUnlock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class GeneralizedAcquisitionPersistenceTests
{
    [LocalPostgresFact]
    public async Task PostgreSqlPersistsEveryAcquisitionShapeAndOwnedChildren()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        long barterId;
        long craftId;
        await using (var db = database.Context())
        {
            var output = new Item { TarkovId = "output", Name = "Shared output", UpdatedAt = DateTimeOffset.UtcNow };
            var currency = new Item { TarkovId = "currency", Name = "Currency", UpdatedAt = DateTimeOffset.UtcNow };
            var ingredient = new Item { TarkovId = "ingredient", Name = "Ingredient", UpdatedAt = DateTimeOffset.UtcNow };
            var trader = new Trader { TarkovId = "trader", Name = "Trader" };
            var unlock = new QuestTask { TarkovId = "unlock", Name = "Unlock task", Trader = trader };
            var prerequisite = new QuestTask { TarkovId = "prerequisite", Name = "Prerequisite", Trader = trader };
            var station = new HideoutStation { TarkovId = "workbench", Name = "Workbench" };
            db.AddRange(output, currency, ingredient, trader, unlock, prerequisite, station);
            await db.SaveChangesAsync();

            // Identical source identity facts are intentionally representable because live money rows have no ID.
            db.TraderOffers.AddRange(
                new() { SourceType = OfferSourceType.MoneySale, OfferedItem = output, Trader = trader, MinTraderLevel = 2, CurrencyItem = currency, Price = 100, BuyLimit = 1 },
                new() { SourceType = OfferSourceType.MoneySale, OfferedItem = output, Trader = trader, MinTraderLevel = 2, CurrencyItem = currency, Price = 200, BuyLimit = 2 },
                new() { SourceType = OfferSourceType.MoneySale, OfferedItem = output, Trader = trader, MinTraderLevel = 3, CurrencyItem = currency, TaskUnlock = unlock, Price = 300 });
            var barter = new TraderOffer
            {
                SourceType = OfferSourceType.Barter, ExternalOfferId = "barter-id", OfferedItem = output,
                OutputQuantity = 20, Trader = trader, MinTraderLevel = 4,
                Costs = [new() { RequiredItem = ingredient, Quantity = 2.5m }]
            };
            db.TraderOffers.Add(barter);
            var craft = new Craft
            {
                ExternalCraftId = "craft-id", OutputItem = output, OutputQuantity = 30, HideoutStation = station,
                StationLevel = 3, DurationSeconds = 15000,
                Inputs = [new() { RequiredItem = ingredient, Quantity = 1.5m, IsTool = true }]
            };
            var gatedCraft = new Craft
            {
                ExternalCraftId = "gated-craft-id", OutputItem = output, OutputQuantity = 50,
                HideoutStation = station, StationLevel = 3, TaskUnlock = unlock
            };
            db.Crafts.AddRange(craft, gatedCraft);
            db.TaskItemRewards.AddRange(
                new() { Task = unlock, RewardState = TaskItemRewardState.Finish, Item = output, Quantity = 1 },
                new() { Task = unlock, RewardState = TaskItemRewardState.Finish, Item = output, Quantity = 2 },
                new() { Task = unlock, RewardState = TaskItemRewardState.Start, Item = output, Quantity = 1 });
            db.TaskObjectives.AddRange(
                new() { Task = unlock, ObjectiveId = "task-scoped", ObjectiveType = "shoot", RawPayload = "{\"type\":\"shoot\",\"count\":2,\"variant\":{\"kill\":true}}" },
                new() { Task = prerequisite, ObjectiveId = "task-scoped", ObjectiveType = "visit", RawPayload = "{\"type\":\"visit\",\"zones\":[\"zone-a\"]}" });
            db.TaskPrerequisites.Add(new() { Task = unlock, RequiredTask = prerequisite, RequiredStatuses = ["complete", "active"] });
            await db.SaveChangesAsync();
            barterId = barter.Id;
            craftId = craft.Id;
        }

        await using (var db = database.Context())
        {
            Assert.Equal(2, await db.TraderOffers.CountAsync(x => x.SourceType == OfferSourceType.MoneySale && x.TaskUnlockId == null && x.MinTraderLevel == 2));
            Assert.Single(await db.TraderOffers.Where(x => x.SourceType == OfferSourceType.MoneySale && x.TaskUnlockId != null).ToArrayAsync());
            var barter = await db.TraderOffers.Include(x => x.Costs).SingleAsync(x => x.ExternalOfferId == "barter-id");
            Assert.Equal((20m, 2.5m), (barter.OutputQuantity, Assert.Single(barter.Costs).Quantity));
            var craft = await db.Crafts.Include(x => x.HideoutStation).Include(x => x.Inputs).SingleAsync(x => x.ExternalCraftId == "craft-id");
            Assert.Equal(("Workbench", 3, 15000, 30m), (craft.HideoutStation.Name, craft.StationLevel, craft.DurationSeconds, craft.OutputQuantity));
            Assert.Equal((1.5m, true), (Assert.Single(craft.Inputs).Quantity, Assert.Single(craft.Inputs).IsTool));
            Assert.NotNull((await db.Crafts.SingleAsync(x => x.ExternalCraftId == "gated-craft-id")).TaskUnlockId);
            Assert.Equal(2, await db.TaskItemRewards.CountAsync(x => x.RewardState == TaskItemRewardState.Finish));
            Assert.Single(await db.TaskItemRewards.Where(x => x.RewardState == TaskItemRewardState.Start).ToArrayAsync());
            Assert.Equal(2, await db.TaskObjectives.CountAsync(x => x.ObjectiveId == "task-scoped"));
            var raw = (await db.TaskObjectives.SingleAsync(x => x.ObjectiveType == "shoot")).RawPayload;
            using var json = JsonDocument.Parse(raw);
            Assert.True(json.RootElement.GetProperty("variant").GetProperty("kill").GetBoolean());
            Assert.Equal(["complete", "active"], (await db.TaskPrerequisites.SingleAsync()).RequiredStatuses);

            db.TraderOffers.Remove(await db.TraderOffers.SingleAsync(x => x.Id == barterId));
            db.Crafts.Remove(await db.Crafts.SingleAsync(x => x.Id == craftId));
            await db.SaveChangesAsync();
            Assert.Empty(await db.TraderOfferCosts.Where(x => x.TraderOfferId == barterId).ToArrayAsync());
            Assert.Empty(await db.CraftInputs.Where(x => x.CraftId == craftId).ToArrayAsync());
        }
    }
}
