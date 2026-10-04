using System.Data;
using System.Globalization;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.Queries;

public sealed class ItemBrowserQueryService(UnlockDbContext db)
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 50;
    public const int MaximumPage = 1000;
    public const int MaximumSearchLength = 100;

    public static readonly IReadOnlySet<string> Categories = new HashSet<string>(StringComparer.Ordinal)
    {
        "all", "ammo", "armor-plates", "wearable-armor", "helmets", "headphones", "weapons",
        "weapon-mods", "medical", "food-drink", "keys", "backpacks", "containers", "barter-items", "other"
    };

    public static readonly IReadOnlySet<string> ComparisonCategories = new HashSet<string>(StringComparer.Ordinal)
    {
        "ammo", "armor-plates", "wearable-armor", "helmets", "headphones", "backpacks"
    };

    public static readonly IReadOnlySet<string> Sorts = new HashSet<string>(StringComparer.Ordinal)
    {
        "name", "damage", "penetration", "armorDamage", "velocity", "fragmentation", "armorClass", "durability",
        "material", "weight", "distanceModifier", "ergonomics", "itemType", "blocksHeadset", "capacity",
        "externalSize", "speedPenalty", "turnPenalty", "ergoPenalty", "energy", "hydration", "uses", "useTime",
        "hitpoints", "maxHealPerUse"
    };

    public Task<bool> IsReadyAsync(GameMode gameMode, CancellationToken ct) =>
        db.ItemBrowserStats.AsNoTracking().AnyAsync(x => x.Item.GameMode == gameMode.ToSourceValue(), ct);

    public async Task<ItemBrowserResponse> BrowseAsync(GameMode gameMode, ItemBrowserQuery request, CancellationToken ct)
    {
        var mode = gameMode.ToSourceValue();
        var comparison = ComparisonCategories.Contains(request.Category);
        var search = request.Search?.Trim() ?? string.Empty;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        IQueryable<ItemBrowserStats> baseQuery = db.ItemBrowserStats.AsNoTracking().Where(x => x.Item.GameMode == mode);
        if (request.Category != "all") baseQuery = baseQuery.Where(x => x.BrowserCategory == request.Category);
        if (search.Length > 0)
        {
            var normalized = search.ToLower();
            baseQuery = baseQuery.Where(x => x.Item.Name.ToLower().Contains(normalized) ||
                (x.Item.ShortName != null && x.Item.ShortName.ToLower().Contains(normalized)));
        }

        var calibers = request.Category == "ammo"
            ? await baseQuery.Where(x => x.Caliber != null).Select(x => x.Caliber!).Distinct().OrderBy(x => x).ToArrayAsync(ct)
            : [];
        string[] materials = [];
        int[] armorClasses = [];
        var itemTypes = request.Category == "wearable-armor"
            ? await baseQuery.Where(x => x.ItemType != null).Select(x => x.ItemType!).Distinct().OrderBy(x => x).ToArrayAsync(ct)
            : [];

        var query = ApplyFilters(baseQuery, request);
        var totalItems = await query.CountAsync(ct);
        query = ApplySort(query, request.Sort, request.Descending);
        var page = comparison ? 1 : request.Page;
        var pageSize = comparison ? totalItems : request.PageSize;
        var rows = await (comparison ? query : query.Skip((page - 1) * request.PageSize).Take(request.PageSize))
            .Select(x => new BrowserRow(x.ItemId, x.Item.TarkovId, x.Item.Name, x.Item.ShortName, x.Item.IconUrl,
                x.BrowserCategory, x.Description, x.ItemType, x.Weight, x.Width, x.Height, x.BasePrice, x.Caliber,
                x.Damage, x.PenetrationPower, x.ArmorDamage, x.InitialSpeed, x.FragmentationChance,
                x.AccuracyModifier, x.RecoilModifier, x.ArmorClass, x.Durability, x.Material, x.BluntThroughput,
                x.SpeedPenalty, x.TurnPenalty, x.ErgoPenalty, x.RicochetX, x.RicochetY, x.RicochetZ,
                x.BlocksHeadset, x.Coverage, x.AmbientVolume, x.DistanceModifier, x.Ergonomics,
                x.RecoilVertical, x.RecoilHorizontal, x.FireRate, x.Uses, x.UseTime, x.Cures,
                x.PainkillerDuration, x.EnergyImpact, x.HydrationImpact, x.Hitpoints, x.MaxHealPerUse,
                x.HpCostLightBleeding, x.HpCostHeavyBleeding, x.MinLimbHealth, x.MaxLimbHealth, x.StimEffects, x.Energy,
                x.Hydration, x.Units, x.Capacity, x.GridDimensions))
            .ToArrayAsync(ct);

        var itemIds = rows.Select(x => x.ItemId).ToArray();
        Dictionary<long, MethodCount> counts;
        var directOffers = db.TraderOffers.AsNoTracking().Where(x => x.GameMode == mode && itemIds.Contains(x.OfferedItemId))
                .Select(x => new { ItemId = x.OfferedItemId, HasQuestPath = x.TaskUnlockId != null });
        var presetOffers = from preset in db.ItemPresets.AsNoTracking()
            where itemIds.Contains(preset.BaseItemId) && preset.BaseItemId != preset.PresetItemId
            join offer in db.TraderOffers.AsNoTracking().Where(x => x.GameMode == mode)
                on preset.PresetItemId equals offer.OfferedItemId
            select new { ItemId = preset.BaseItemId, HasQuestPath = offer.TaskUnlockId != null };
        var crafts = db.Crafts.AsNoTracking().Where(x => x.GameMode == mode && itemIds.Contains(x.OutputItemId))
            .Select(x => new { ItemId = x.OutputItemId, HasQuestPath = x.TaskUnlockId != null });
        var rewards = db.TaskItemRewards.AsNoTracking().Where(x => x.GameMode == mode && itemIds.Contains(x.ItemId))
            .Select(x => new { x.ItemId, HasQuestPath = true });
        counts = itemIds.Length == 0 ? [] : await directOffers.Concat(presetOffers).Concat(crafts).Concat(rewards)
            .GroupBy(x => x.ItemId).Select(x => new MethodCount(x.Key, x.Count(), x.Count(y => y.HasQuestPath)))
            .ToDictionaryAsync(x => x.ItemId, ct);

        var items = rows.Select(x =>
        {
            counts.TryGetValue(x.ItemId, out var count);
            return new ItemBrowserEntry(x.ItemId.ToString(CultureInfo.InvariantCulture), x.TarkovId, x.Name,
                x.ShortName, x.IconUrl, x.BrowserCategory, x.Description, count is not null,
                count?.Total ?? 0, count?.QuestPaths ?? 0, ToStats(x));
        }).ToArray();
        var totalPages = comparison ? 1 : Math.Max(1, (int)Math.Ceiling(totalItems / (double)request.PageSize));
        await transaction.CommitAsync(ct);
        return new(request.Category, comparison ? "comparison" : "cards", items, page, pageSize, totalItems,
            totalPages, new(calibers, materials, armorClasses, itemTypes));
    }

    private static IQueryable<ItemBrowserStats> ApplyFilters(IQueryable<ItemBrowserStats> query, ItemBrowserQuery x)
    {
        if (x.Caliber is not null) query = query.Where(y => y.Caliber == x.Caliber);
        if (x.Material is not null) query = query.Where(y => y.Material == x.Material);
        if (x.MinDamage is not null) query = query.Where(y => y.Damage >= x.MinDamage);
        if (x.MaxDamage is not null) query = query.Where(y => y.Damage <= x.MaxDamage);
        if (x.MinPenetration is not null) query = query.Where(y => y.PenetrationPower >= x.MinPenetration);
        if (x.MaxPenetration is not null) query = query.Where(y => y.PenetrationPower <= x.MaxPenetration);
        if (x.MinArmorDamage is not null) query = query.Where(y => y.ArmorDamage >= x.MinArmorDamage);
        if (x.MaxArmorDamage is not null) query = query.Where(y => y.ArmorDamage <= x.MaxArmorDamage);
        if (x.MinVelocity is not null) query = query.Where(y => y.InitialSpeed >= x.MinVelocity);
        if (x.MaxVelocity is not null) query = query.Where(y => y.InitialSpeed <= x.MaxVelocity);
        if (x.MinArmorClass is not null) query = query.Where(y => y.ArmorClass >= x.MinArmorClass);
        if (x.MaxArmorClass is not null) query = query.Where(y => y.ArmorClass <= x.MaxArmorClass);
        if (x.MinWeight is not null) query = query.Where(y => y.Weight >= x.MinWeight);
        if (x.MaxWeight is not null) query = query.Where(y => y.Weight <= x.MaxWeight);
        if (x.ItemType is not null) query = query.Where(y => y.ItemType == x.ItemType);
        if (x.BlocksHeadset is not null) query = query.Where(y => y.BlocksHeadset == x.BlocksHeadset);
        if (x.MinCapacity is not null) query = query.Where(y => y.Capacity >= x.MinCapacity);
        if (x.MaxCapacity is not null) query = query.Where(y => y.Capacity <= x.MaxCapacity);
        return query;
    }

    private static IQueryable<ItemBrowserStats> ApplySort(IQueryable<ItemBrowserStats> query, string sort, bool descending)
    {
        IOrderedQueryable<ItemBrowserStats> ordered = (sort, descending) switch
        {
            ("damage", true) => query.OrderBy(x => x.Damage == null).ThenByDescending(x => x.Damage),
            ("damage", false) => query.OrderBy(x => x.Damage == null).ThenBy(x => x.Damage),
            ("penetration", true) => query.OrderBy(x => x.PenetrationPower == null).ThenByDescending(x => x.PenetrationPower),
            ("penetration", false) => query.OrderBy(x => x.PenetrationPower == null).ThenBy(x => x.PenetrationPower),
            ("armorDamage", true) => query.OrderBy(x => x.ArmorDamage == null).ThenByDescending(x => x.ArmorDamage),
            ("armorDamage", false) => query.OrderBy(x => x.ArmorDamage == null).ThenBy(x => x.ArmorDamage),
            ("velocity", true) => query.OrderBy(x => x.InitialSpeed == null).ThenByDescending(x => x.InitialSpeed),
            ("velocity", false) => query.OrderBy(x => x.InitialSpeed == null).ThenBy(x => x.InitialSpeed),
            ("fragmentation", true) => query.OrderBy(x => x.FragmentationChance == null).ThenByDescending(x => x.FragmentationChance),
            ("fragmentation", false) => query.OrderBy(x => x.FragmentationChance == null).ThenBy(x => x.FragmentationChance),
            ("armorClass", true) => query.OrderBy(x => x.ArmorClass == null).ThenByDescending(x => x.ArmorClass),
            ("armorClass", false) => query.OrderBy(x => x.ArmorClass == null).ThenBy(x => x.ArmorClass),
            ("durability", true) => query.OrderBy(x => x.Durability == null).ThenByDescending(x => x.Durability),
            ("durability", false) => query.OrderBy(x => x.Durability == null).ThenBy(x => x.Durability),
            ("weight", true) => query.OrderBy(x => x.Weight == null).ThenByDescending(x => x.Weight),
            ("weight", false) => query.OrderBy(x => x.Weight == null).ThenBy(x => x.Weight),
            ("material", true) => query.OrderBy(x => x.Material == null)
                .ThenByDescending(x => EF.Functions.Collate(x.Material!.ToLower(), "C")),
            ("material", false) => query.OrderBy(x => x.Material == null)
                .ThenBy(x => EF.Functions.Collate(x.Material!.ToLower(), "C")),
            ("distanceModifier", true) => query.OrderBy(x => x.DistanceModifier == null).ThenByDescending(x => x.DistanceModifier),
            ("distanceModifier", false) => query.OrderBy(x => x.DistanceModifier == null).ThenBy(x => x.DistanceModifier),
            ("ergonomics", true) => query.OrderBy(x => x.Ergonomics == null).ThenByDescending(x => x.Ergonomics),
            ("ergonomics", false) => query.OrderBy(x => x.Ergonomics == null).ThenBy(x => x.Ergonomics),
            ("itemType", true) => query.OrderBy(x => x.ItemType == null)
                .ThenByDescending(x => EF.Functions.Collate(x.ItemType!.ToLower(), "C")),
            ("itemType", false) => query.OrderBy(x => x.ItemType == null)
                .ThenBy(x => EF.Functions.Collate(x.ItemType!.ToLower(), "C")),
            ("blocksHeadset", true) => query.OrderBy(x => x.BlocksHeadset == null).ThenByDescending(x => x.BlocksHeadset),
            ("blocksHeadset", false) => query.OrderBy(x => x.BlocksHeadset == null).ThenBy(x => x.BlocksHeadset),
            ("capacity", true) => query.OrderBy(x => x.Capacity == null).ThenByDescending(x => x.Capacity),
            ("capacity", false) => query.OrderBy(x => x.Capacity == null).ThenBy(x => x.Capacity),
            ("externalSize", true) => query.OrderBy(x => x.Width == null || x.Height == null)
                .ThenByDescending(x => x.Width * x.Height),
            ("externalSize", false) => query.OrderBy(x => x.Width == null || x.Height == null)
                .ThenBy(x => x.Width * x.Height),
            ("speedPenalty", true) => query.OrderBy(x => x.SpeedPenalty == null).ThenByDescending(x => x.SpeedPenalty),
            ("speedPenalty", false) => query.OrderBy(x => x.SpeedPenalty == null).ThenBy(x => x.SpeedPenalty),
            ("turnPenalty", true) => query.OrderBy(x => x.TurnPenalty == null).ThenByDescending(x => x.TurnPenalty),
            ("turnPenalty", false) => query.OrderBy(x => x.TurnPenalty == null).ThenBy(x => x.TurnPenalty),
            ("ergoPenalty", true) => query.OrderBy(x => x.ErgoPenalty == null).ThenByDescending(x => x.ErgoPenalty),
            ("ergoPenalty", false) => query.OrderBy(x => x.ErgoPenalty == null).ThenBy(x => x.ErgoPenalty),
            ("energy", true) => query.OrderBy(x => x.Energy == null).ThenByDescending(x => x.Energy),
            ("energy", false) => query.OrderBy(x => x.Energy == null).ThenBy(x => x.Energy),
            ("hydration", true) => query.OrderBy(x => x.Hydration == null).ThenByDescending(x => x.Hydration),
            ("hydration", false) => query.OrderBy(x => x.Hydration == null).ThenBy(x => x.Hydration),
            ("uses", true) => query.OrderBy(x => x.Uses == null).ThenByDescending(x => x.Uses),
            ("uses", false) => query.OrderBy(x => x.Uses == null).ThenBy(x => x.Uses),
            ("useTime", true) => query.OrderBy(x => x.UseTime == null).ThenByDescending(x => x.UseTime),
            ("useTime", false) => query.OrderBy(x => x.UseTime == null).ThenBy(x => x.UseTime),
            ("hitpoints", true) => query.OrderBy(x => x.Hitpoints == null).ThenByDescending(x => x.Hitpoints),
            ("hitpoints", false) => query.OrderBy(x => x.Hitpoints == null).ThenBy(x => x.Hitpoints),
            ("maxHealPerUse", true) => query.OrderBy(x => x.MaxHealPerUse == null).ThenByDescending(x => x.MaxHealPerUse),
            ("maxHealPerUse", false) => query.OrderBy(x => x.MaxHealPerUse == null).ThenBy(x => x.MaxHealPerUse),
            (_, true) => query.OrderByDescending(x => EF.Functions.Collate(x.Item.Name.ToLower(), "C"))
                .ThenByDescending(x => EF.Functions.Collate(x.Item.Name, "C")),
            _ => query.OrderBy(x => EF.Functions.Collate(x.Item.Name.ToLower(), "C"))
                .ThenBy(x => EF.Functions.Collate(x.Item.Name, "C"))
        };
        return ordered.ThenBy(x => x.ItemId);
    }

    private static ItemBrowserStatsDto ToStats(BrowserRow x)
    {
        var effects = x.StimEffects.Select(ItemBrowserEffectCodec.Decode).ToArray();
        return new()
        {
            ItemType = x.ItemType, Weight = x.Weight, Width = x.Width, Height = x.Height, BasePrice = x.BasePrice,
            Caliber = x.Caliber, Damage = x.Damage, PenetrationPower = x.PenetrationPower,
            ArmorDamage = x.ArmorDamage, InitialSpeed = x.InitialSpeed, FragmentationChance = x.FragmentationChance,
            AccuracyModifier = x.AccuracyModifier, RecoilModifier = x.RecoilModifier, ArmorClass = x.ArmorClass,
            Durability = x.Durability, Material = x.Material, BluntThroughput = x.BluntThroughput,
            SpeedPenalty = x.SpeedPenalty, TurnPenalty = x.TurnPenalty, ErgoPenalty = x.ErgoPenalty,
            RicochetX = x.RicochetX, RicochetY = x.RicochetY, RicochetZ = x.RicochetZ,
            BlocksHeadset = x.BlocksHeadset, Coverage = x.Coverage, AmbientVolume = x.AmbientVolume,
            DistanceModifier = x.DistanceModifier, Ergonomics = x.Ergonomics, RecoilVertical = x.RecoilVertical,
            RecoilHorizontal = x.RecoilHorizontal, FireRate = x.FireRate, Uses = x.Uses, UseTime = x.UseTime,
            Cures = x.Cures, PainkillerDuration = x.PainkillerDuration, EnergyImpact = x.EnergyImpact,
            HydrationImpact = x.HydrationImpact, Hitpoints = x.Hitpoints, MaxHealPerUse = x.MaxHealPerUse,
            HpCostLightBleeding = x.HpCostLightBleeding, HpCostHeavyBleeding = x.HpCostHeavyBleeding,
            MinLimbHealth = x.MinLimbHealth, MaxLimbHealth = x.MaxLimbHealth,
            StimEffects = effects.Select(ItemBrowserEffectCodec.Display).ToArray(),
            Effects = effects.Select(effect => new ItemBrowserEffectDto(effect.Name, effect.Value, effect.Percent,
                effect.DurationSeconds, effect.DelaySeconds, effect.Chance,
                effect.Value > 0 ? "positive" : effect.Value < 0 ? "negative" : "other")).ToArray(),
            Energy = x.Energy, Hydration = x.Hydration, Units = x.Units, Capacity = x.Capacity,
            ExternalSize = x.Width is not null && x.Height is not null ? x.Width * x.Height : null,
            GridDimensions = x.GridDimensions
        };
    }

    private sealed record MethodCount(long ItemId, int Total, int QuestPaths);
    private sealed record BrowserRow(long ItemId, string TarkovId, string Name, string? ShortName, string? IconUrl,
        string BrowserCategory, string? Description, string? ItemType, decimal? Weight, int? Width, int? Height,
        decimal? BasePrice, string? Caliber, decimal? Damage, decimal? PenetrationPower, decimal? ArmorDamage,
        decimal? InitialSpeed, decimal? FragmentationChance, decimal? AccuracyModifier, decimal? RecoilModifier,
        int? ArmorClass, decimal? Durability, string? Material, decimal? BluntThroughput, decimal? SpeedPenalty,
        decimal? TurnPenalty, decimal? ErgoPenalty, decimal? RicochetX, decimal? RicochetY, decimal? RicochetZ,
        bool? BlocksHeadset, string[] Coverage, decimal? AmbientVolume, decimal? DistanceModifier,
        decimal? Ergonomics, decimal? RecoilVertical, decimal? RecoilHorizontal, decimal? FireRate,
        decimal? Uses, decimal? UseTime, string[] Cures, decimal? PainkillerDuration, decimal? EnergyImpact,
        decimal? HydrationImpact, decimal? Hitpoints, decimal? MaxHealPerUse, decimal? HpCostLightBleeding,
        decimal? HpCostHeavyBleeding, decimal? MinLimbHealth, decimal? MaxLimbHealth, string[] StimEffects,
        decimal? Energy, decimal? Hydration, decimal? Units,
        decimal? Capacity, string? GridDimensions);
}
