using System.Data;
using System.Globalization;
using EftUnlock.Infrastructure.Persistence;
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
        "ammo", "armor-plates", "wearable-armor", "helmets", "headphones"
    };

    public static readonly IReadOnlySet<string> Sorts = new HashSet<string>(StringComparer.Ordinal)
    {
        "name", "damage", "penetration", "armorDamage", "velocity", "armorClass", "durability", "weight",
        "distanceModifier", "ergonomics"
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

        var optionQuery = baseQuery;
        var calibers = await optionQuery.Where(x => x.Caliber != null).Select(x => x.Caliber!).Distinct()
            .OrderBy(x => x).ToArrayAsync(ct);
        var materials = await optionQuery.Where(x => x.Material != null).Select(x => x.Material!).Distinct()
            .OrderBy(x => x).ToArrayAsync(ct);
        var armorClasses = await optionQuery.Where(x => x.ArmorClass != null).Select(x => x.ArmorClass!.Value).Distinct()
            .OrderBy(x => x).ToArrayAsync(ct);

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
            totalPages, new(calibers, materials, armorClasses));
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
            ("armorClass", true) => query.OrderBy(x => x.ArmorClass == null).ThenByDescending(x => x.ArmorClass),
            ("armorClass", false) => query.OrderBy(x => x.ArmorClass == null).ThenBy(x => x.ArmorClass),
            ("durability", true) => query.OrderBy(x => x.Durability == null).ThenByDescending(x => x.Durability),
            ("durability", false) => query.OrderBy(x => x.Durability == null).ThenBy(x => x.Durability),
            ("weight", true) => query.OrderBy(x => x.Weight == null).ThenByDescending(x => x.Weight),
            ("weight", false) => query.OrderBy(x => x.Weight == null).ThenBy(x => x.Weight),
            ("distanceModifier", true) => query.OrderBy(x => x.DistanceModifier == null).ThenByDescending(x => x.DistanceModifier),
            ("distanceModifier", false) => query.OrderBy(x => x.DistanceModifier == null).ThenBy(x => x.DistanceModifier),
            ("ergonomics", true) => query.OrderBy(x => x.Ergonomics == null).ThenByDescending(x => x.Ergonomics),
            ("ergonomics", false) => query.OrderBy(x => x.Ergonomics == null).ThenBy(x => x.Ergonomics),
            (_, true) => query.OrderByDescending(x => EF.Functions.Collate(x.Item.Name.ToLower(), "C"))
                .ThenByDescending(x => EF.Functions.Collate(x.Item.Name, "C")),
            _ => query.OrderBy(x => EF.Functions.Collate(x.Item.Name.ToLower(), "C"))
                .ThenBy(x => EF.Functions.Collate(x.Item.Name, "C"))
        };
        return ordered.ThenBy(x => x.ItemId);
    }

    private static ItemBrowserStatsDto ToStats(BrowserRow x) => new()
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
        MinLimbHealth = x.MinLimbHealth, MaxLimbHealth = x.MaxLimbHealth, StimEffects = x.StimEffects,
        Energy = x.Energy, Hydration = x.Hydration, Units = x.Units, Capacity = x.Capacity,
        GridDimensions = x.GridDimensions
    };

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
