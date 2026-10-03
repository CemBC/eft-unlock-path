using EftUnlock.Infrastructure.Upstream;
using System.Text.Json.Nodes;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class ItemBrowserMappingTests
{
    [Fact]
    public void CapturedItemPropertiesMapToNormalizedBrowserStats()
    {
        var sources = UpstreamFixtures.Sources();
        var captured = UpstreamFixtures.Load<ItemsSource>("item-browser/items.json");
        foreach (var (id, item) in captured.Envelope.Data.Items)
        {
            sources.Items.Envelope.Data.Items[id] = item;
            if (item is null) continue;
            sources.ItemsEnglish.Envelope.Data[item.Name] = "Browser " + id;
            if (item.ShortName is not null) sources.ItemsEnglish.Envelope.Data[item.ShortName] = "Short " + id;
            if (item.Description is not null) sources.ItemsEnglish.Envelope.Data[item.Description] = "Description " + id;
        }

        var result = ImportMapper.Map(sources);

        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics));
        var stats = result.Data!.ItemBrowserStats.ToDictionary(x => x.ItemId);

        var ammo = stats["54527a984bdc2d4e668b4567"];
        Assert.Equal("ammo", ammo.BrowserCategory);
        Assert.Equal("Caliber556x45NATO", ammo.Caliber);
        Assert.Equal(54m, ammo.Damage);
        Assert.Equal(31m, ammo.PenetrationPower);
        Assert.Equal(37m, ammo.ArmorDamage);
        Assert.Equal(922m, ammo.InitialSpeed);
        Assert.Equal(.5m, ammo.FragmentationChance);

        var plate = stats["64afc71497cf3a403c01ff38"];
        Assert.Equal("armor-plates", plate.BrowserCategory);
        Assert.Equal(6, plate.ArmorClass);
        Assert.Equal(60m, plate.Durability);
        Assert.Equal("Ceramic", plate.Material);
        Assert.Equal(.28m, plate.BluntThroughput);

        var armor = stats["545cdb794bdc2d3a198b456a"];
        Assert.Equal("wearable-armor", armor.BrowserCategory);
        Assert.Equal("Body Armor", armor.ItemType);
        Assert.Equal(-.09m, armor.SpeedPenalty);
        var rig = stats["544a5caa4bdc2d1a388b4568"];
        Assert.Equal("wearable-armor", rig.BrowserCategory);
        Assert.Equal("Armored Rig", rig.ItemType);

        var helmet = stats["5645bc214bdc2d363b8b4571"];
        Assert.Equal("helmets", helmet.BrowserCategory);
        Assert.False(helmet.BlocksHeadset);
        Assert.Contains("Collider Type Ears", helmet.Coverage);
        Assert.Equal(.2m, helmet.RicochetX);

        var headphones = stats["5645bcc04bdc2d363b8b4572"];
        Assert.Equal("headphones", headphones.BrowserCategory);
        Assert.Equal(1.03m, headphones.DistanceModifier);
        Assert.Equal(-50m, headphones.AmbientVolume);

        var weapon = stats["5447a9cd4bdc2dbd208b4567"];
        Assert.Equal("weapons", weapon.BrowserCategory);
        Assert.Equal(48m, weapon.Ergonomics);
        Assert.Equal(119m, weapon.RecoilVertical);
        Assert.Equal(342m, weapon.RecoilHorizontal);

        var medical = stats["544fb25a4bdc2dfb738b4567"];
        Assert.Equal("medical", medical.BrowserCategory);
        Assert.Equal("Medical Item", medical.ItemType);
        Assert.Equal(1m, medical.Uses);
        Assert.Equal(new[] { "LightBleeding" }, medical.Cures);
        var stim = stats["5c0e530286f7747fa1419862"];
        Assert.Equal("medical", stim.BrowserCategory);
        Assert.Equal("Stim", stim.ItemType);
        Assert.Equal(new[] { "Pain", "Contusion" }, stim.Cures);
        var effects = stim.StimEffects.Select(value => JsonNode.Parse(value)!.AsObject()).ToArray();
        Assert.Collection(effects,
            effect => AssertEffect(effect, "HealthRate", 1m, false, 300m, 1m, 1m),
            effect => AssertEffect(effect, "Skill: Metabolism", 20m, false, 300m, 1m, 1m),
            effect => AssertEffect(effect, "HandsTremor", 0m, false, 30m, 270m, 1m));

        var backpack = stats["544a5cde4bdc2d39388b456b"];
        Assert.Equal("backpacks", backpack.BrowserCategory);
        Assert.Equal(16m, backpack.Capacity);
        Assert.Equal("4×4", backpack.GridDimensions);
        var container = stats["544a11ac4bdc2d470e8b456a"];
        Assert.Equal("containers", container.BrowserCategory);
        Assert.Equal(4m, container.Capacity);
        Assert.Equal("2×2", container.GridDimensions);
    }

    private static void AssertEffect(JsonObject effect, string name, decimal value, bool percent,
        decimal duration, decimal delay, decimal chance)
    {
        Assert.Equal(name, effect["name"]!.GetValue<string>());
        Assert.Equal(value, effect["value"]!.GetValue<decimal>());
        Assert.Equal(percent, effect["percent"]!.GetValue<bool>());
        Assert.Equal(duration, effect["durationSeconds"]!.GetValue<decimal>());
        Assert.Equal(delay, effect["delaySeconds"]!.GetValue<decimal>());
        Assert.Equal(chance, effect["chance"]!.GetValue<decimal>());
    }
}
