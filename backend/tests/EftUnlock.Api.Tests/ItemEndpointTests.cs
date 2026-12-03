using System.Net;
using System.Data.Common;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Queries;
using EftUnlock.Infrastructure.Sync;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class ItemEndpointTests
{
    [LocalPostgresFact]
    public async Task ItemBrowserSupportsComparisonFiltersSortingCardPaginationAcquisitionAndModes()
    {
        await using var database = await QueryDatabase.Create();
        long acquiredItemId;
        await using (var db = database.Context())
        {
            var ammo = Enumerable.Range(0, 25).Select(index => new Item
            {
                TarkovId = $"browser-ammo-{index:D2}", Name = $"Ammo {index:D2}", Category = "ammo",
                UpdatedAt = DateTimeOffset.UtcNow
            }).ToArray();
            var weapons = Enumerable.Range(0, 25).Select(index => new Item
            {
                TarkovId = $"browser-weapon-{index:D2}", Name = $"Weapon {index:D2}", Category = "gun",
                UpdatedAt = DateTimeOffset.UtcNow
            }).ToArray();
            var backpacks = Enumerable.Range(0, 25).Select(index => new Item
            {
                TarkovId = $"browser-backpack-{index:D2}", Name = $"Backpack {index:D2}", Category = "backpack",
                UpdatedAt = DateTimeOffset.UtcNow
            }).ToArray();
            var food = Enumerable.Range(0, 25).Select(index => new Item
            {
                TarkovId = $"browser-food-{index:D2}", Name = $"Food {index:D2}", Category = "food",
                UpdatedAt = DateTimeOffset.UtcNow
            }).ToArray();
            var medical = Enumerable.Range(0, 3).Select(index => new Item
            {
                TarkovId = $"browser-medical-{index:D2}", Name = $"Medical {index:D2}", Category = "medkit",
                UpdatedAt = DateTimeOffset.UtcNow
            }).ToArray();
            var pveAmmo = new Item { TarkovId = "browser-ammo-00", Name = "PvE Ammo", Category = "ammo", GameMode = "pve", UpdatedAt = DateTimeOffset.UtcNow };
            var currency = new Item { TarkovId = "browser-currency", Name = "Browser currency", UpdatedAt = DateTimeOffset.UtcNow };
            var trader = new Trader { TarkovId = "browser-trader", Name = "Browser trader" };
            db.AddRange(ammo); db.AddRange(weapons); db.AddRange(backpacks); db.AddRange(food); db.AddRange(medical);
            db.AddRange(pveAmmo, currency, trader);
            await db.SaveChangesAsync();
            acquiredItemId = ammo[0].Id;
            db.ItemBrowserStats.AddRange(ammo.Select((item, index) => new ItemBrowserStats
            {
                Item = item, BrowserCategory = "ammo", Caliber = index % 2 == 0 ? "CaliberA" : "CaliberB",
                Damage = index, PenetrationPower = 100 - index, ArmorDamage = index * 2,
                InitialSpeed = 500 + index, FragmentationChance = index / 100m
            }));
            db.ItemBrowserStats.AddRange(weapons.Select((item, index) => new ItemBrowserStats
            {
                Item = item, BrowserCategory = "weapons", Caliber = "WeaponCaliber", Ergonomics = index,
                RecoilVertical = 100 - index, Weight = 2 + index / 10m
            }));
            db.ItemBrowserStats.AddRange(backpacks.Select((item, index) => new ItemBrowserStats
            {
                Item = item, BrowserCategory = "backpacks", Capacity = index + 10, Width = index % 3 + 2,
                Height = index % 4 + 3, Weight = index / 10m, SpeedPenalty = -index / 100m,
                ErgoPenalty = -index / 200m, GridDimensions = $"{index + 10} slots"
            }));
            db.ItemBrowserStats.AddRange(food.Select((item, index) => new ItemBrowserStats
            {
                Item = item, BrowserCategory = "food-drink", Energy = index - 5, Hydration = 5 - index, Units = index + 1
            }));
            db.ItemBrowserStats.AddRange(medical.Select((item, index) => new ItemBrowserStats
            {
                Item = item, BrowserCategory = "medical", ItemType = index == 0 ? "Stim" : "Medkit",
                Uses = index + 1, UseTime = 3 - index, Hitpoints = index == 0 ? null : 100 + index,
                MaxHealPerUse = index == 0 ? null : 20 + index,
                StimEffects = index == 0
                    ? ["{\"name\":\"Strength\",\"value\":10,\"percent\":false,\"durationSeconds\":300,\"delaySeconds\":1,\"chance\":1}",
                        "{\"name\":\"EnergyRate\",\"value\":-0.25,\"percent\":false,\"durationSeconds\":120,\"delaySeconds\":120,\"chance\":0.5}",
                        "{\"name\":\"HandsTremor\",\"value\":0,\"percent\":false,\"durationSeconds\":30,\"delaySeconds\":270,\"chance\":1}"]
                    : index == 1 ? ["HealthRate · 1 · 300s · after 1s"] : []
            }));
            db.ItemBrowserStats.Add(new ItemBrowserStats { Item = pveAmmo, BrowserCategory = "ammo", Caliber = "PveCaliber", Damage = 999 });
            db.TraderOffers.Add(new TraderOffer { SourceType = OfferSourceType.MoneySale, OfferedItem = ammo[0], CurrencyItem = currency, Trader = trader });
            await db.SaveChangesAsync();
        }
        using var outage = new OutageHandler();
        var commands = new QueryCommands();
        await using var app = database.App(outage, commands);
        using var http = app.CreateClient();

        var stopwatch = Stopwatch.StartNew();
        var comparison = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=ammo"))!;
        stopwatch.Stop();
        Assert.Equal("comparison", comparison.Presentation);
        Assert.Equal(25, comparison.Items.Count);
        Assert.Equal(25, comparison.PageSize);
        Assert.Equal(1, comparison.TotalPages);
        Assert.True(comparison.Items.Single(x => x.Id == acquiredItemId.ToString()).HasAcquisitionData);
        Assert.False(comparison.Items.Single(x => x.Name == "Ammo 01").HasAcquisitionData);
        Assert.Equal(new[] { "CaliberA", "CaliberB" }, comparison.Filters.Calibers);
        Assert.Equal(5, commands.Sql.Count); // readiness, caliber options, count, rows, batched acquisition counts
        Assert.DoesNotContain(commands.Sql, sql => sql.Contains("SourceSnapshots", StringComparison.Ordinal));
        Console.WriteLine($"ITEM_BROWSER_COMPARISON rows={comparison.Items.Count} commands={commands.Sql.Count} elapsed_ms={stopwatch.Elapsed.TotalMilliseconds:F3}");

        commands.Sql.Clear();
        var numericSort = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=ammo&sort=damage&direction=desc"))!;
        Assert.Equal(24m, numericSort.Items[0].Stats.Damage);
        var searched = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=ammo&search=Ammo%2007"))!;
        Assert.Equal("Ammo 07", Assert.Single(searched.Items).Name);
        Assert.Equal(new[] { "CaliberB" }, searched.Filters.Calibers);
        var filtered = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=ammo&caliber=CaliberA&minDamage=10&maxDamage=14"))!;
        Assert.Equal(new decimal?[] { 10m, 12m, 14m }, filtered.Items.Select(x => x.Stats.Damage));
        Assert.Equal(new[] { "CaliberA", "CaliberB" }, filtered.Filters.Calibers);

        var cards = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=weapons&page=2&pageSize=20"))!;
        Assert.Equal("cards", cards.Presentation);
        Assert.Equal(5, cards.Items.Count);
        Assert.Equal("Weapon 20", cards.Items[0].Name);
        Assert.Equal(2, cards.TotalPages);

        var backpackRows = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=backpacks&sort=capacity&direction=desc&minCapacity=20"))!;
        Assert.Equal("comparison", backpackRows.Presentation);
        Assert.Equal(15, backpackRows.Items.Count);
        Assert.Equal(1, backpackRows.TotalPages);
        Assert.Equal(34m, backpackRows.Items[0].Stats.Capacity);
        Assert.Equal(backpackRows.Items[0].Stats.Width * backpackRows.Items[0].Stats.Height,
            backpackRows.Items[0].Stats.ExternalSize);

        var foodByEnergy = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=food-drink&sort=energy&direction=desc&page=1&pageSize=2"))!;
        Assert.Equal(new decimal?[] { 19m, 18m }, foodByEnergy.Items.Select(x => x.Stats.Energy));
        Assert.Equal(13, foodByEnergy.TotalPages);
        var foodByHydration = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=food-drink&sort=hydration&direction=asc&page=1&pageSize=2"))!;
        Assert.Equal(new decimal?[] { -19m, -18m }, foodByHydration.Items.Select(x => x.Stats.Hydration));

        var medicalByHeal = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=medical&sort=hitpoints&direction=desc&pageSize=2"))!;
        Assert.Equal(new decimal?[] { 102m, 101m }, medicalByHeal.Items.Select(x => x.Stats.Hitpoints));
        var stim = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=medical&search=Medical%2000"))!.Items.Single();
        Assert.Equal("Stim", stim.Stats.ItemType);
        Assert.Collection(stim.Stats.Effects,
            effect => Assert.Equal("positive", effect.Classification),
            effect => { Assert.Equal("negative", effect.Classification); Assert.Equal(.5m, effect.Chance); },
            effect => Assert.Equal("other", effect.Classification));
        var legacyEffect = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=medical&search=Medical%2001"))!.Items.Single().Stats.Effects.Single();
        Assert.Equal("HealthRate", legacyEffect.Name);
        Assert.Equal(300m, legacyEffect.DurationSeconds);
        Assert.Equal("positive", legacyEffect.Classification);

        var pve = (await http.GetFromJsonAsync<ItemBrowserResponse>("/api/items/browser?category=ammo&gameMode=pve"))!;
        Assert.Equal("PvE Ammo", Assert.Single(pve.Items).Name);
        Assert.Equal(new[] { "PveCaliber" }, pve.Filters.Calibers);
        Assert.DoesNotContain(pve.Items, x => x.Name.StartsWith("Ammo", StringComparison.Ordinal));
        await Problem(http, "/api/items/browser?category=not-real", HttpStatusCode.BadRequest);
        Assert.Equal(0, outage.Calls);
    }

    [Fact]
    public void CuratedSearchConfigurationUsesResolvedStableIds()
    {
        Assert.Equal(18, CuratedSearchPreview.Ammo.Count);
        Assert.Equal(18, CuratedSearchPreview.Ammo.Select(x => x.TarkovId).Distinct().Count());
        Assert.Equal(new[]
        {
            "5.45x39mm 7N40", "5.45x39mm BP gs", "5.56x45mm M855A1", "5.56x45mm M855",
            "7.62x39mm BP gzh", "7.62x39mm PS gzh", ".300 Blackout AP", ".300 Blackout BCP FMJ",
            ".300 Blackout CBJ", "7.62x51mm M61", "7.62x51mm M80", "7.62x51mm M80A1",
            "7.62x54mm R LPS gzh", "7.62x54mm R PS gzh", "12/70 Flechette", "12/70 Piranha",
            "9x19mm AP 6.3", "9x19mm PBP gzh"
        }, CuratedSearchPreview.Ammo.Select(x => x.RequestedName));
        Assert.Equal("12/70 flechette", CuratedSearchPreview.Ammo[14].CanonicalName);
        Assert.Equal("5d6e6911a4b9361bd5780d52", CuratedSearchPreview.Ammo[14].TarkovId);
        Assert.Equal(14, CuratedSearchPreview.Armor.Count);
        Assert.Equal(14, CuratedSearchPreview.Armor.Select(x => x.TarkovId).Distinct().Count());
        Assert.Equal("6B43 Zabralo-Sh body armor (EMR)", CuratedSearchPreview.Armor[0].CanonicalName);
        Assert.Equal("HighCom Trooper TFO body armor (Coyote)", CuratedSearchPreview.Armor[^1].CanonicalName);
        Assert.Equal(14, CuratedSearchPreview.AmmoBoxes.Select(x => x.TarkovId).Distinct().Count());
    }

    [LocalPostgresFact]
    public async Task EmptyCategoryPreviewsAreCuratedEligibleModeIsolatedAndBounded()
    {
        await using var database = await QueryDatabase.Create();
        await using (var db = database.Context())
        {
            static Item NewItem(string id, string name, string category, string mode = "regular") => new()
            {
                TarkovId = id, Name = name, Category = category, GameMode = mode, UpdatedAt = DateTimeOffset.UtcNow
            };
            var ammo7N40 = NewItem(CuratedSearchPreview.Ammo[0].TarkovId, CuratedSearchPreview.Ammo[0].CanonicalName, "ammo");
            var ammoBp = NewItem(CuratedSearchPreview.Ammo[1].TarkovId, CuratedSearchPreview.Ammo[1].CanonicalName, "ammo");
            var ammoM855A1 = NewItem(CuratedSearchPreview.Ammo[2].TarkovId, CuratedSearchPreview.Ammo[2].CanonicalName, "ammo");
            var ammoFallbacks = Enumerable.Range(0, 25).Select(index =>
                NewItem($"ammo-fallback-{index:D2}", $"Fallback Ammo {index:D2}", "ammo")).ToArray();
            var boxConfigured = NewItem(CuratedSearchPreview.AmmoBoxes[7].TarkovId,
                CuratedSearchPreview.AmmoBoxes[7].CanonicalName, "ammoBox");
            var boxUnavailable = NewItem(CuratedSearchPreview.AmmoBoxes[0].TarkovId,
                CuratedSearchPreview.AmmoBoxes[0].CanonicalName, "ammoBox");
            var boxFallbacks = Enumerable.Range(0, 20).Select(index =>
                NewItem($"box-fallback-{index:D2}", $"Fallback Box {index:D2}", "ammoBox")).ToArray();
            var armorZabralo = NewItem(CuratedSearchPreview.Armor[0].TarkovId, CuratedSearchPreview.Armor[0].CanonicalName, "armor");
            var armorUnavailable = NewItem(CuratedSearchPreview.Armor[1].TarkovId, CuratedSearchPreview.Armor[1].CanonicalName, "armor");
            var armorThor = NewItem(CuratedSearchPreview.Armor[3].TarkovId, CuratedSearchPreview.Armor[3].CanonicalName, "armor");
            var armorFallbackSix = NewItem("armor-fallback-6", "Fallback class 6", "armor");
            var armorFallbackFour = NewItem("armor-fallback-4", "Fallback class 4", "armor");
            var plateUnavailable = NewItem("plate-unavailable", "Unavailable class 7", "armorPlate");
            var plateSixDurable = NewItem("plate-six-durable", "Class 6 durable", "armorPlate");
            var plateSix = NewItem("plate-six", "Class 6 standard", "armorPlate");
            var plateFive = NewItem("plate-five", "Class 5", "armorPlate");
            var pve7N40 = NewItem(ammo7N40.TarkovId, ammo7N40.Name, "ammo", "pve");
            var pveBp = NewItem(ammoBp.TarkovId, ammoBp.Name, "ammo", "pve");
            var pveFallback = NewItem("pve-ammo-fallback", "PvE fallback", "ammo", "pve");
            var currency = NewItem("preview-currency", "Preview currency", "barter");
            var trader = new Trader { TarkovId = "preview-trader", Name = "Preview trader" };
            var task = new QuestTask { TarkovId = "preview-task", Name = "Preview task", Trader = trader };
            db.AddRange(ammo7N40, ammoBp, ammoM855A1, boxConfigured, boxUnavailable, armorZabralo,
                armorUnavailable, armorThor, armorFallbackSix, armorFallbackFour, plateUnavailable,
                plateSixDurable, plateSix, plateFive, pve7N40, pveBp, pveFallback, currency, trader, task);
            db.AddRange(ammoFallbacks); db.AddRange(boxFallbacks);
            await db.SaveChangesAsync();
            db.ItemBrowserStats.AddRange(
                new() { Item = armorZabralo, BrowserCategory = "wearable-armor", ArmorClass = 6 },
                new() { Item = armorUnavailable, BrowserCategory = "wearable-armor", ArmorClass = 6 },
                new() { Item = armorThor, BrowserCategory = "wearable-armor", ArmorClass = 6 },
                new() { Item = armorFallbackSix, BrowserCategory = "wearable-armor", ArmorClass = 6 },
                new() { Item = armorFallbackFour, BrowserCategory = "wearable-armor", ArmorClass = 4 },
                new() { Item = plateUnavailable, BrowserCategory = "armor-plates", ArmorClass = 7, Durability = 100 },
                new() { Item = plateSixDurable, BrowserCategory = "armor-plates", ArmorClass = 6, Durability = 60 },
                new() { Item = plateSix, BrowserCategory = "armor-plates", ArmorClass = 6, Durability = 40 },
                new() { Item = plateFive, BrowserCategory = "armor-plates", ArmorClass = 5, Durability = 80 });
            var offered = new List<Item> { ammo7N40, ammoM855A1, boxConfigured, armorZabralo, armorThor,
                armorFallbackSix, armorFallbackFour, plateSixDurable, plateFive, pveBp, pveFallback };
            offered.AddRange(ammoFallbacks); offered.AddRange(boxFallbacks);
            db.TraderOffers.AddRange(offered.Select((item, index) => new TraderOffer
            {
                GameMode = item.GameMode, SourceType = OfferSourceType.MoneySale, OfferedItem = item,
                Trader = trader, CurrencyItem = currency, MinTraderLevel = index + 1
            }));
            db.TaskItemRewards.Add(new TaskItemReward
            {
                GameMode = "regular", Task = task, Item = plateSix, RewardState = TaskItemRewardState.Finish, Quantity = 1
            });
            await db.SaveChangesAsync();
        }

        using var outage = new OutageHandler();
        var commands = new QueryCommands();
        await using var app = database.App(outage, commands);
        using var http = app.CreateClient();

        var ammo = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=&category=ammo"))!;
        Assert.Equal(20, ammo.Items.Count);
        Assert.Equal(new[] { CuratedSearchPreview.Ammo[0].TarkovId, CuratedSearchPreview.Ammo[2].TarkovId },
            ammo.Items.Take(2).Select(x => x.TarkovId));
        Assert.DoesNotContain(ammo.Items, x => x.TarkovId == CuratedSearchPreview.Ammo[1].TarkovId);
        Assert.All(ammo.Items, x => Assert.True(x.AcquisitionMethodCount > 0 || x.QuestPathCount > 0));
        Assert.Equal(ammo.Items.Count, ammo.Items.Select(x => x.Id).Distinct().Count());
        Assert.Equal(4, commands.Sql.Count);
        Assert.DoesNotContain(commands.Sql, sql => sql.Contains("SourceSnapshots", StringComparison.Ordinal));

        commands.Sql.Clear();
        var boxes = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=&category=ammoBox"))!;
        Assert.Equal(CuratedSearchPreview.AmmoBoxes[7].TarkovId, boxes.Items[0].TarkovId);
        Assert.DoesNotContain(boxes.Items, x => x.TarkovId == CuratedSearchPreview.AmmoBoxes[0].TarkovId);
        Assert.Equal(20, boxes.Items.Count);
        Assert.Equal(4, commands.Sql.Count);

        var armor = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=&category=armor"))!;
        Assert.Equal(new[] { CuratedSearchPreview.Armor[0].TarkovId, CuratedSearchPreview.Armor[3].TarkovId,
            "armor-fallback-6", "armor-fallback-4" }, armor.Items.Select(x => x.TarkovId));
        Assert.DoesNotContain(armor.Items, x => x.TarkovId == CuratedSearchPreview.Armor[1].TarkovId);

        var plates = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=&category=armorPlate"))!;
        Assert.Equal(new[] { "plate-six-durable", "plate-six", "plate-five" }, plates.Items.Select(x => x.TarkovId));
        Assert.Equal(1, plates.Items.Single(x => x.TarkovId == "plate-six").QuestPathCount);
        Assert.DoesNotContain(plates.Items, x => x.TarkovId == "plate-unavailable");

        var pve = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=&category=ammo&gameMode=pve"))!;
        Assert.Equal(CuratedSearchPreview.Ammo[1].TarkovId, pve.Items[0].TarkovId);
        Assert.DoesNotContain(pve.Items, x => x.TarkovId == CuratedSearchPreview.Ammo[0].TarkovId);
        Assert.All(pve.Items, x => Assert.True(x.AcquisitionMethodCount > 0 || x.QuestPathCount > 0));

        var typed = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=Fallback&category=ammo"))!;
        Assert.Equal("ammo-fallback-00", typed.Items[0].TarkovId);
        Assert.DoesNotContain(typed.Items, x => x.TarkovId == CuratedSearchPreview.Ammo[0].TarkovId);
        Assert.Equal(0, outage.Calls);
    }

    [LocalPostgresFact]
    public async Task SearchMatchesNamesOrdersBoundsAndCountsPersistedOptions()
    {
        await using var database = await QueryDatabase.Create();
        await database.Import();
        await using (var db = database.Context())
        {
            db.Items.AddRange(new Item { TarkovId = "sort-z", Name = "zeta needle", Category = "ammo", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "sort-a", Name = "Alpha needle", Category = "ammo", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "sort-b", Name = "alpha needle", Category = "barter", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "literal", Name = "100%_literal", Category = "barter", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "browse-a", Name = "Alpha browse item", Category = "browseType", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "browse-b", Name = "Beta browse item", Category = "browseType", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "sig-exact", Name = "SIG SPEAR", Category = "gun", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "sig-phrase", Name = "The SIG SPEAR rifle", Category = "gun", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "sig-separated", Name = "SIG MCX SPEAR", Category = "gun", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "sig-only", Name = "SIG scope", Category = "gun", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "spear-only", Name = "SPEAR magazine", Category = "barter", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "sig-other-mode", Name = "SIG SPEAR PvE", Category = "gun", GameMode = "pve", UpdatedAt = DateTimeOffset.UtcNow },
                new Item { TarkovId = "other-mode", Name = "Ammunition case", GameMode = "pve", UpdatedAt = DateTimeOffset.UtcNow });
            for (var i = 0; i < 55; i++) db.Items.Add(new Item { TarkovId = $"bounded-{i}", Name = $"bounded {i:D2}", UpdatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }
        using var outage = new OutageHandler();
        await using var app = database.App(outage);
        using var http = app.CreateClient();
        var exact = await Search(http, "Synthetic translation 0010");
        var ammo = exact.Items[0];
        Assert.Equal("5aafbde786f774389d0cbc0f", ammo.TarkovId);
        Assert.Equal(2, ammo.QuestGatedUnlockCount);
        Assert.Contains((await Search(http, "tRaNsLaTiOn 0010")).Items, x => x == ammo);
        Assert.Equal(ammo, (await Search(http, "  Synthetic translation 0010  ")).Items[0]);
        var sig = await Search(http, "  sIg   spear  ");
        Assert.Equal(new[] { "sig-exact", "sig-phrase", "sig-separated" },
            sig.Items.Take(3).Select(x => x.TarkovId));
        Assert.Contains(sig.Items, x => x.TarkovId == "sig-only");
        Assert.Contains(sig.Items, x => x.TarkovId == "spear-only");
        Assert.DoesNotContain(sig.Items, x => x.TarkovId == "sig-other-mode");
        Assert.Equal(new[] { "sig-exact", "sig-phrase", "sig-separated", "sig-only" },
            (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=SIG%20SPEAR&category=gun"))!.Items.Select(x => x.TarkovId));
        var sorted = await Search(http, "needle");
        Assert.Equal(new[] { "Alpha needle", "alpha needle", "zeta needle" }, sorted.Items.Select(x => x.Name));
        var browse = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=&category=browseType"))!;
        Assert.Equal(new[] { "Alpha browse item", "Beta browse item" }, browse.Items.Select(x => x.Name));
        Assert.All(browse.Items, x => Assert.Equal("browseType", x.Category));
        Assert.Contains("ammo", browse.Categories); Assert.Contains("barter", browse.Categories); Assert.Contains("browseType", browse.Categories);
        var categoryAndText = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=needle&category=ammo"))!;
        Assert.Equal(new[] { "Alpha needle", "zeta needle" }, categoryAndText.Items.Select(x => x.Name));
        Assert.Empty((await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=&category=unknown"))!.Items);
        Assert.All(sorted.Items, x => Assert.Equal(0, x.QuestGatedUnlockCount));
        Assert.Equal(sorted.Items, (await Search(http, "needle")).Items);
        Assert.Single((await Search(http, "%_")).Items);
        Assert.Empty((await Search(http, "zzzxxyyunfindable")).Items);
        Assert.Equal(20, (await Search(http, "bounded")).Items.Count);
        Assert.Equal(50, (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=bounded&limit=50"))!.Items.Count);
        Assert.Equal("bounded-20", (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=bounded&page=2&pageSize=20"))!.Items[0].TarkovId);
        Assert.Equal(15, (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=bounded&page=3&pageSize=20"))!.Items.Count);
        Assert.Equal("Alpha needle", Assert.Single((await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=needle&limit=1"))!.Items).Name);
        foreach (var url in new[] { "/api/items?category=%20", "/api/items?search=a&limit=0", "/api/items?search=a&limit=51", "/api/items?search=a&limit=oops", "/api/items?search=" + new string('x', 101) })
            await Problem(http, url, HttpStatusCode.BadRequest);
        Assert.Equal(0, outage.Calls);
    }

    [LocalPostgresFact]
    public async Task SearchAcquisitionCountsStayInModeEvenForCrossModeRows()
    {
        await using var database = await QueryDatabase.Create();
        await using (var db = database.Context())
        {
            var regular = new Item { TarkovId = "mode-count", Name = "Mode count target", UpdatedAt = DateTimeOffset.UtcNow };
            var season = new Item { TarkovId = "mode-count", Name = "Mode count target", GameMode = "pvp-season", UpdatedAt = DateTimeOffset.UtcNow };
            var pve = new Item { TarkovId = "mode-count", Name = "Mode count target", GameMode = "pve", UpdatedAt = DateTimeOffset.UtcNow };
            var currency = new Item { TarkovId = "mode-currency", Name = "Mode currency", UpdatedAt = DateTimeOffset.UtcNow };
            var trader = new Trader { TarkovId = "mode-trader", Name = "Mode trader" };
            var task = new QuestTask { TarkovId = "mode-task", Name = "Mode task", Trader = trader };
            var station = new HideoutStation { TarkovId = "mode-station", Name = "Mode station" };
            db.AddRange(regular, season, pve, currency, trader, task, station);
            await db.SaveChangesAsync();
            db.TraderOffers.AddRange(
                new() { GameMode = "regular", SourceType = OfferSourceType.MoneySale, OfferedItem = regular, Trader = trader, CurrencyItem = currency },
                new() { GameMode = "pvp-season", SourceType = OfferSourceType.Barter, ExternalOfferId = "mode-barter", OfferedItem = season, Trader = trader, TaskUnlock = task },
                new() { GameMode = "pve", SourceType = OfferSourceType.Barter, ExternalOfferId = "cross-mode-barter", OfferedItem = regular, Trader = trader, TaskUnlock = task });
            db.Crafts.AddRange(
                new() { GameMode = "pve", ExternalCraftId = "mode-craft", OutputItem = pve, OutputQuantity = 1, HideoutStation = station, TaskUnlock = task },
                new() { GameMode = "pve", ExternalCraftId = "cross-mode-craft", OutputItem = regular, OutputQuantity = 1, HideoutStation = station });
            db.TaskItemRewards.AddRange(
                new() { GameMode = "pvp-season", Task = task, Item = season, RewardState = TaskItemRewardState.Start, Quantity = 1 },
                new() { GameMode = "pve", Task = task, Item = regular, RewardState = TaskItemRewardState.Finish, Quantity = 1 });
            await db.SaveChangesAsync();
        }
        using var outage = new OutageHandler();
        await using var app = database.App(outage);
        using var http = app.CreateClient();
        foreach (var (mode, total, path, gated) in new[]
                 {
                     ("regular", 1, 0, 0), ("pvp-season", 2, 2, 1), ("pve", 1, 1, 0)
                 })
        {
            var response = (await http.GetFromJsonAsync<ItemSearchResponse>(
                $"/api/items?search=Mode%20count%20target&tarkovId=mode-count&gameMode={mode}"))!;
            var item = Assert.Single(response.Items);
            Assert.Equal((total, path, gated),
                (item.AcquisitionMethodCount, item.QuestPathCount, item.QuestGatedUnlockCount));
        }
        Assert.Equal(0, outage.Calls);
    }

    [LocalPostgresFact]
    public async Task SearchUsesBoundedLogicalConnectionAcquisitions()
    {
        await using var database = await QueryDatabase.Create();
        await database.Import();
        using var outage = new OutageHandler();
        var commands = new QueryCommands();
        var connections = new ConnectionProbe();
        await using var app = database.App(outage, commands, connections);
        using var http = app.CreateClient();

        var response = await Search(http, "Synthetic translation 0010");

        Assert.NotEmpty(response.Items);
        Assert.InRange(connections.OpenDurations.Count, 1, 2);
        Console.WriteLine($"SEARCH_CONNECTIONS opens={connections.OpenDurations.Count} " +
            $"holds_ms={string.Join(',', connections.OpenDurations.Select(x => x.TotalMilliseconds.ToString("F3")))} " +
            $"commands={commands.Sql.Count}");
    }

    [LocalPostgresFact]
    public async Task OptionsDiscloseGatesAndRemainReadableDuringUpstreamOutage()
    {
        await using var database = await QueryDatabase.Create();
        await database.Import(); // includes duplicate source sale + barter, then repeats the import
        using var outage = new OutageHandler();
        var commands = new QueryCommands();
        await using var app = database.App(outage, commands);
        using var http = app.CreateClient();
        using (var scope = app.Services.CreateScope())
            Assert.Equal("Failed", (await scope.ServiceProvider.GetRequiredService<SyncService>().RunAsync()).Status);
        var upstreamCalls = outage.Calls;
        Assert.True(upstreamCalls > 0);
        var ammo = (await Search(http, "Synthetic translation 0010")).Items[0];
        var url = $"/api/items/{ammo.Id}/unlock-options";
        commands.Sql.Clear();
        var options = (await http.GetFromJsonAsync<UnlockOptionsResponse>(url))!;
        Assert.Equal(5, commands.Sql.Count); // readiness, item, offers, globals, dialogues with traders
        Assert.DoesNotContain(commands.Sql, x => x.Contains("TaskPrerequisites", StringComparison.Ordinal));
        Assert.Equal(ammo.Id, options.Item.Id);
        Assert.Equal(ammo.TarkovId, options.Item.TarkovId);
        Assert.Equal(ammo.QuestGatedUnlockCount, options.UnlockOptions.Count);
        Assert.Equal(2, options.UnlockOptions.Select(x => x.OfferId).Distinct().Count());
        var money = Assert.Single(options.UnlockOptions, x => x.SourceType == "MoneySale");
        Assert.Null(money.ExternalOfferId);
        Assert.Equal("5449016a4bdc2d6f028b456f", money.CurrencyItem!.TarkovId);
        Assert.Equal("Synthetic translation 0051", money.Trader.Name);
        Assert.Equal(2, money.LoyaltyLevel);
        Assert.Equal("5ac345dc86f774288030817f", money.UnlockTask.TarkovId);
        var gates = money.UnlockTask.AdditionalRequirements;
        Assert.True(gates.HasAdditionalGates);
        var global = Assert.Single(gates.GlobalVariableRequirements);
        Assert.Equal("6a3cf4f0a9f9fe8ad8d54dea", global.SourceConditionId);
        Assert.Equal("6a3c0fefbea2d2ad581c090b", global.VariableId);
        Assert.Equal(">=", global.CompareMethod);
        Assert.Equal(5m, global.Value);
        var dialogue = Assert.Single(gates.DialogueRequirements);
        Assert.Equal("68dfd6d220b777b168d7ef72", dialogue.SourceConditionId);
        Assert.Equal("Synthetic translation 0043", Assert.Single(dialogue.Traders).Name);
        var barter = Assert.Single(options.UnlockOptions, x => x.SourceType == "Barter");
        Assert.Equal("6aacf114321213603308074b5", barter.ExternalOfferId);
        Assert.Null(barter.CurrencyItem);
        Assert.Equal(1, barter.LoyaltyLevel);
        Assert.True(barter.UnlockTask.AdditionalRequirements.HasAdditionalGates);
        Assert.Empty(barter.UnlockTask.AdditionalRequirements.DialogueRequirements);
        Assert.Equal(new[] { barter.OfferId, money.OfferId }, options.UnlockOptions.Select(x => x.OfferId));
        Assert.Equal(await http.GetStringAsync(url), await http.GetStringAsync(url));
        var json = JsonNode.Parse(await http.GetStringAsync(url))!;
        Assert.Null(json["graph"]);
        Assert.Null(json["unlockOptions"]![0]!["unlockTask"]!["dependencyDepth"]);
        var all = await Search(http, "0001");
        var currency = Assert.Single(all.Items);
        Assert.Equal(0, currency.QuestGatedUnlockCount);
        Assert.Empty((await http.GetFromJsonAsync<UnlockOptionsResponse>($"/api/items/{currency.Id}/unlock-options"))!.UnlockOptions);
        await Problem(http, "/api/items/9223372036854775807/unlock-options", HttpStatusCode.NotFound);
        await Problem(http, "/api/items/not-a-number/unlock-options", HttpStatusCode.BadRequest);
        await Problem(http, "/api/items/0/unlock-options", HttpStatusCode.BadRequest);
        Assert.Equal(upstreamCalls, outage.Calls);
    }

    [LocalPostgresFact]
    public async Task EmptyDatabaseReturnsNotInitializedWithoutUpstreamFetch()
    {
        await using var database = await QueryDatabase.Create();
        using var outage = new OutageHandler();
        await using var app = database.App(outage);
        using var http = app.CreateClient();
        using var readiness = await http.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, readiness.StatusCode);
        await Problem(http, "/api/items?search=case", HttpStatusCode.ServiceUnavailable);
        await Problem(http, "/api/items/1/unlock-options", HttpStatusCode.ServiceUnavailable);
        Assert.Equal(0, outage.Calls);
    }

    private static async Task<ItemSearchResponse> Search(HttpClient http, string search) =>
        (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=" + Uri.EscapeDataString(search)))!;
    private static async Task Problem(HttpClient http, string path, HttpStatusCode status)
    {
        using var response = await http.GetAsync(path);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal((int)status, JsonNode.Parse(await response.Content.ReadAsStringAsync())!["status"]!.GetValue<int>());
    }

    internal sealed class OutageHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        { Calls++; throw new HttpRequestException("Simulated upstream outage"); }
    }

    internal sealed class QueryCommands : DbCommandInterceptor
    {
        public List<string> Sql { get; } = [];
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        { Sql.Add(command.CommandText); return ValueTask.FromResult(result); }
    }

    internal sealed class ConnectionProbe : DbConnectionInterceptor
    {
        private readonly Dictionary<DbConnection, long> opened = [];
        public List<TimeSpan> OpenDurations { get; } = [];

        public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            lock (opened) opened[connection] = Stopwatch.GetTimestamp();
            return Task.CompletedTask;
        }

        public override Task ConnectionClosedAsync(DbConnection connection, ConnectionEndEventData eventData)
        {
            lock (opened)
            {
                if (opened.Remove(connection, out var started))
                    OpenDurations.Add(Stopwatch.GetElapsedTime(started));
            }
            return Task.CompletedTask;
        }
    }

    private sealed class FixtureHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, JsonNode> json = new[] { ("tasks", "tasks-base.json"), ("tasks_en", "tasks-en.json"), ("items", "items-base.json"), ("items_en", "items-en.json"), ("traders", "traders-base.json"), ("traders_en", "traders-en.json"), ("barters", "barters-base.json") }
            .ToDictionary(x => x.Item1, x => JsonNode.Parse(UpstreamFixtures.ReadForCurrentDtos(x.Item2))!);
        public FixtureHandler()
        {
            var barters = json["barters"]["data"]!.AsArray();
            barters.Add(barters.First(x => x!["taskUnlock"] != null)!.DeepClone());
            json["crafts"] = new JsonObject { ["data"] = new JsonArray(), ["translations"] = new JsonArray() };
            json["hideout"] = new JsonObject { ["data"] = new JsonObject(), ["translations"] = new JsonArray("$.data.*.name") };
            json["hideout_en"] = new JsonObject { ["data"] = new JsonObject() };
            json["maps"] = JsonNode.Parse(UpstreamFixtures.Read("quest-semantics/maps.json"))!;
            json["maps_en"] = JsonNode.Parse(UpstreamFixtures.Read("quest-semantics/maps-en.json"))!;
            // Synthetic test association using a captured dialogue fact; never a production fixture rewrite.
            var tasks = json["tasks"]["data"]!["tasks"]!;
            var dialogue = tasks["657315ddab5a49b71f098853"]!["otherRequirements"]![0]!.DeepClone();
            tasks["5ac345dc86f774288030817f"]!["otherRequirements"]!.AsArray().Add(dialogue);
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json[request.RequestUri!.Segments.Last()].ToJsonString()) });
    }

    internal sealed class QueryDatabase(string admin, string name, string connection) : IAsyncDisposable
    {
        public static async Task<QueryDatabase> Create()
        {
            var config = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("EFT_SYNC_TEST_POSTGRES"));
            if (config.Host is not ("localhost" or "127.0.0.1" or "::1")) throw new InvalidOperationException("Only local PostgreSQL test databases are allowed.");
            var admin = config.ConnectionString;
            var name = "eft_sync_test_" + Guid.NewGuid().ToString("N");
            await using var db = new NpgsqlConnection(admin); await db.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE {name}", db); await command.ExecuteNonQueryAsync();
            config.Database = name;
            var result = new QueryDatabase(admin, name, config.ConnectionString);
            try { await using var context = result.Context(); await context.Database.MigrateAsync(); return result; }
            catch { await result.DisposeAsync(); throw; }
        }
        public UnlockDbContext Context() => new(new DbContextOptionsBuilder<UnlockDbContext>().UseNpgsql(connection).Options);
        public WebApplicationFactory<Program> App(OutageHandler outage, QueryCommands? commands = null,
            ConnectionProbe? connections = null) => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Postgres"] = connection }));
            builder.ConfigureServices(services => services.AddHttpClient<TarkovJsonClient>().ConfigurePrimaryHttpMessageHandler(() => outage));
            if (commands is not null) builder.ConfigureServices(services => services.AddDbContext<UnlockDbContext>(options => options.AddInterceptors(commands)));
            if (connections is not null) builder.ConfigureServices(services => services.AddDbContext<UnlockDbContext>(options => options.AddInterceptors(connections)));
        });
        public async Task Import()
        {
            using var handler = new FixtureHandler(); using var http = new HttpClient(handler);
            var client = new TarkovJsonClient(http, Options.Create(new TarkovJsonOptions()), NullLogger<TarkovJsonClient>.Instance);
            for (var i = 0; i < 2; i++)
            {
                await using var db = Context();
                var result = await new SyncService(db, client, Options.Create(new SyncOptions { MinimumItems = 1, MinimumTasks = 1, MinimumTraders = 1, MinimumCrafts = 0 }), NullLogger<SyncService>.Instance).RunAsync();
                Assert.Equal(i == 0 ? "Succeeded" : "Unchanged", result.Status);
            }
        }
        public async ValueTask DisposeAsync()
        {
            await using var db = new NpgsqlConnection(admin); await db.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP DATABASE {name} WITH (FORCE)", db); await command.ExecuteNonQueryAsync();
        }
    }
}
