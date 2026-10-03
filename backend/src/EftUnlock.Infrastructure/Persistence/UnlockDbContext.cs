using Microsoft.EntityFrameworkCore;

namespace EftUnlock.Infrastructure.Persistence;

public sealed class UnlockDbContext(DbContextOptions<UnlockDbContext> options) : DbContext(options)
{
    public DbSet<Item> Items => Set<Item>();
    public DbSet<ItemBrowserStats> ItemBrowserStats => Set<ItemBrowserStats>();
    public DbSet<ItemPreset> ItemPresets => Set<ItemPreset>();
    public DbSet<Trader> Traders => Set<Trader>();
    public DbSet<QuestTask> Tasks => Set<QuestTask>();
    public DbSet<TaskPrerequisite> TaskPrerequisites => Set<TaskPrerequisite>();
    public DbSet<TaskTraderRequirement> TaskTraderRequirements => Set<TaskTraderRequirement>();
    public DbSet<TraderOffer> TraderOffers => Set<TraderOffer>();
    public DbSet<TraderOfferCost> TraderOfferCosts => Set<TraderOfferCost>();
    public DbSet<HideoutStation> HideoutStations => Set<HideoutStation>();
    public DbSet<Craft> Crafts => Set<Craft>();
    public DbSet<CraftInput> CraftInputs => Set<CraftInput>();
    public DbSet<TaskItemReward> TaskItemRewards => Set<TaskItemReward>();
    public DbSet<TaskObjective> TaskObjectives => Set<TaskObjective>();
    public DbSet<TaskGlobalVariableRequirement> TaskGlobalVariableRequirements => Set<TaskGlobalVariableRequirement>();
    public DbSet<TaskDialogueRequirement> TaskDialogueRequirements => Set<TaskDialogueRequirement>();
    public DbSet<TaskDialogueRequirementTrader> TaskDialogueRequirementTraders => Set<TaskDialogueRequirementTrader>();
    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();
    public DbSet<SourceSnapshot> SourceSnapshots => Set<SourceSnapshot>();
    public DbSet<SeasonalQuestImportRun> SeasonalQuestImportRuns => Set<SeasonalQuestImportRun>();
    public DbSet<SeasonalQuest> SeasonalQuests => Set<SeasonalQuest>();
    public DbSet<SeasonalQuestEdge> SeasonalQuestEdges => Set<SeasonalQuestEdge>();
    public DbSet<SeasonalQuestEdgeOverride> SeasonalQuestEdgeOverrides => Set<SeasonalQuestEdgeOverride>();
    public DbSet<SeasonalQuestLayoutOverride> SeasonalQuestLayoutOverrides => Set<SeasonalQuestLayoutOverride>();
    public DbSet<SeasonalQuestNodeOverride> SeasonalQuestNodeOverrides => Set<SeasonalQuestNodeOverride>();
    public DbSet<SeasonalWikiPreview> SeasonalWikiPreviews => Set<SeasonalWikiPreview>();
    public DbSet<FeatureFlag> FeatureFlags => Set<FeatureFlag>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var items = model.Entity<Item>();
        items.HasKey(x => x.Id);
        items.HasIndex(x => new { x.GameMode, x.TarkovId }).IsUnique();
        items.HasIndex(x => x.Name);
        items.Property(x => x.TarkovId).HasColumnType("varchar");
        items.Property(x => x.GameMode).HasColumnType("varchar");

        var itemBrowserStats = model.Entity<ItemBrowserStats>();
        itemBrowserStats.HasKey(x => x.ItemId);
        itemBrowserStats.Property(x => x.BrowserCategory).HasColumnType("varchar");
        itemBrowserStats.Property(x => x.ItemType).HasColumnType("varchar");
        itemBrowserStats.Property(x => x.Caliber).HasColumnType("varchar");
        itemBrowserStats.Property(x => x.Material).HasColumnType("varchar");
        itemBrowserStats.Property(x => x.Weight).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.BasePrice).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.Damage).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.PenetrationPower).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.ArmorDamage).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.InitialSpeed).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.FragmentationChance).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.AccuracyModifier).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.RecoilModifier).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.Durability).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.BluntThroughput).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.SpeedPenalty).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.TurnPenalty).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.ErgoPenalty).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.RicochetX).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.RicochetY).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.RicochetZ).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.Coverage).HasColumnType("text[]").IsRequired();
        itemBrowserStats.Property(x => x.AmbientVolume).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.DistanceModifier).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.Ergonomics).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.RecoilVertical).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.RecoilHorizontal).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.FireRate).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.Uses).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.UseTime).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.Cures).HasColumnType("text[]").IsRequired();
        itemBrowserStats.Property(x => x.PainkillerDuration).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.EnergyImpact).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.HydrationImpact).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.Hitpoints).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.MaxHealPerUse).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.HpCostLightBleeding).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.HpCostHeavyBleeding).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.MinLimbHealth).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.MaxLimbHealth).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.StimEffects).HasColumnType("text[]").IsRequired();
        itemBrowserStats.Property(x => x.Energy).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.Hydration).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.Units).HasColumnType("numeric");
        itemBrowserStats.Property(x => x.Capacity).HasColumnType("numeric");
        itemBrowserStats.HasIndex(x => new { x.BrowserCategory, x.ItemId });
        itemBrowserStats.HasIndex(x => x.Caliber);
        itemBrowserStats.HasIndex(x => x.ArmorClass);
        itemBrowserStats.HasOne(x => x.Item).WithOne().HasForeignKey<ItemBrowserStats>(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);

        var itemPresets = model.Entity<ItemPreset>();
        itemPresets.HasKey(x => x.PresetItemId);
        itemPresets.HasIndex(x => x.BaseItemId);
        itemPresets.HasOne(x => x.PresetItem).WithMany().HasForeignKey(x => x.PresetItemId).OnDelete(DeleteBehavior.Cascade);
        itemPresets.HasOne(x => x.BaseItem).WithMany().HasForeignKey(x => x.BaseItemId).OnDelete(DeleteBehavior.Restrict);

        var traders = model.Entity<Trader>();
        traders.HasKey(x => x.Id);
        traders.HasIndex(x => new { x.GameMode, x.TarkovId }).IsUnique();
        traders.Property(x => x.TarkovId).HasColumnType("varchar");
        traders.Property(x => x.GameMode).HasColumnType("varchar");

        var tasks = model.Entity<QuestTask>();
        tasks.ToTable("Tasks");
        tasks.HasKey(x => x.Id);
        tasks.HasIndex(x => new { x.GameMode, x.TarkovId }).IsUnique();
        tasks.Property(x => x.TarkovId).HasColumnType("varchar");
        tasks.Property(x => x.GameMode).HasColumnType("varchar");
        tasks.Property(x => x.Faction).HasColumnType("varchar");
        tasks.HasOne(x => x.Trader).WithMany().HasForeignKey(x => x.TraderId).OnDelete(DeleteBehavior.Restrict);

        // Both graph directions restrict deletion: remove edges before stale tasks.
        var prerequisites = model.Entity<TaskPrerequisite>();
        prerequisites.HasKey(x => x.Id);
        prerequisites.HasIndex(x => new { x.TaskId, x.RequiredTaskId }).IsUnique();
        prerequisites.Property(x => x.RequiredStatuses).HasColumnType("text[]").IsRequired();
        prerequisites.HasOne(x => x.Task).WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Restrict);
        prerequisites.HasOne(x => x.RequiredTask).WithMany().HasForeignKey(x => x.RequiredTaskId).OnDelete(DeleteBehavior.Restrict);

        var requirements = model.Entity<TaskTraderRequirement>();
        requirements.HasKey(x => x.Id);
        requirements.Property(x => x.SourceRequirementId).HasColumnType("varchar");
        requirements.Property(x => x.RequirementType).HasColumnType("varchar");
        requirements.Property(x => x.CompareMethod).HasColumnType("varchar");
        requirements.Property(x => x.Value).HasColumnType("numeric");
        requirements.HasOne(x => x.Task).WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Restrict);
        requirements.HasOne(x => x.Trader).WithMany().HasForeignKey(x => x.TraderId).OnDelete(DeleteBehavior.Restrict);

        var offers = model.Entity<TraderOffer>();
        offers.ToTable("TraderOffers", table => table.HasCheckConstraint("CK_TraderOffers_SourceIdentity",
            "(\"SourceType\" = 'MoneySale' AND \"ExternalOfferId\" IS NULL AND \"CurrencyItemId\" IS NOT NULL) OR " +
            "(\"SourceType\" = 'Barter' AND \"ExternalOfferId\" IS NOT NULL AND \"CurrencyItemId\" IS NULL)"));
        offers.HasKey(x => x.Id);
        offers.Property(x => x.SourceType).HasConversion<string>().HasColumnType("varchar");
        offers.Property(x => x.ExternalOfferId).HasColumnType("varchar");
        offers.Property(x => x.GameMode).HasColumnType("varchar");
        offers.Property(x => x.OutputQuantity).HasColumnType("numeric").HasDefaultValue(1m);
        offers.Property(x => x.Price).HasColumnType("numeric");
        offers.Property(x => x.RestockAmount).HasColumnType("numeric");
        offers.HasIndex(x => new { x.GameMode, x.OfferedItemId, x.TraderId, x.MinTraderLevel, x.TaskUnlockId, x.CurrencyItemId })
            .HasDatabaseName("IX_TraderOffers_MoneySaleLookup").HasFilter("\"SourceType\" = 'MoneySale'");
        offers.HasIndex(x => new { x.GameMode, x.ExternalOfferId })
            .IsUnique().HasDatabaseName("UX_TraderOffers_BarterIdentity").HasFilter("\"SourceType\" = 'Barter'");
        offers.HasOne(x => x.OfferedItem).WithMany().HasForeignKey(x => x.OfferedItemId).OnDelete(DeleteBehavior.Restrict);
        offers.HasOne(x => x.CurrencyItem).WithMany().HasForeignKey(x => x.CurrencyItemId).OnDelete(DeleteBehavior.Restrict);
        offers.HasOne(x => x.Trader).WithMany().HasForeignKey(x => x.TraderId).OnDelete(DeleteBehavior.Restrict);
        offers.HasOne(x => x.TaskUnlock).WithMany().HasForeignKey(x => x.TaskUnlockId).OnDelete(DeleteBehavior.Restrict);

        var offerCosts = model.Entity<TraderOfferCost>();
        offerCosts.HasKey(x => x.Id);
        offerCosts.Property(x => x.Quantity).HasColumnType("numeric");
        offerCosts.HasIndex(x => x.TraderOfferId);
        offerCosts.HasOne(x => x.TraderOffer).WithMany(x => x.Costs).HasForeignKey(x => x.TraderOfferId).OnDelete(DeleteBehavior.Cascade);
        offerCosts.HasOne(x => x.RequiredItem).WithMany().HasForeignKey(x => x.RequiredItemId).OnDelete(DeleteBehavior.Restrict);

        var stations = model.Entity<HideoutStation>();
        stations.HasKey(x => x.Id);
        stations.Property(x => x.TarkovId).HasColumnType("varchar");
        stations.Property(x => x.GameMode).HasColumnType("varchar");
        stations.HasIndex(x => new { x.GameMode, x.TarkovId }).IsUnique();

        var crafts = model.Entity<Craft>();
        crafts.HasKey(x => x.Id);
        crafts.Property(x => x.ExternalCraftId).HasColumnType("varchar");
        crafts.Property(x => x.GameMode).HasColumnType("varchar");
        crafts.Property(x => x.OutputQuantity).HasColumnType("numeric");
        crafts.Property(x => x.GameEditions).HasColumnType("text[]").IsRequired();
        crafts.HasIndex(x => new { x.GameMode, x.ExternalCraftId }).IsUnique();
        crafts.HasIndex(x => x.OutputItemId);
        crafts.HasIndex(x => x.TaskUnlockId);
        crafts.HasIndex(x => x.HideoutStationId);
        crafts.HasOne(x => x.OutputItem).WithMany().HasForeignKey(x => x.OutputItemId).OnDelete(DeleteBehavior.Restrict);
        crafts.HasOne(x => x.TaskUnlock).WithMany().HasForeignKey(x => x.TaskUnlockId).OnDelete(DeleteBehavior.Restrict);
        crafts.HasOne(x => x.HideoutStation).WithMany().HasForeignKey(x => x.HideoutStationId).OnDelete(DeleteBehavior.Restrict);

        var craftInputs = model.Entity<CraftInput>();
        craftInputs.HasKey(x => x.Id);
        craftInputs.Property(x => x.Quantity).HasColumnType("numeric");
        craftInputs.HasIndex(x => x.CraftId);
        craftInputs.HasOne(x => x.Craft).WithMany(x => x.Inputs).HasForeignKey(x => x.CraftId).OnDelete(DeleteBehavior.Cascade);
        craftInputs.HasOne(x => x.RequiredItem).WithMany().HasForeignKey(x => x.RequiredItemId).OnDelete(DeleteBehavior.Restrict);

        var rewards = model.Entity<TaskItemReward>();
        rewards.ToTable("TaskItemRewards", table => table.HasCheckConstraint(
            "CK_TaskItemRewards_RewardState", "\"RewardState\" IN ('Start', 'Finish')"));
        rewards.HasKey(x => x.Id);
        rewards.Property(x => x.GameMode).HasColumnType("varchar");
        rewards.Property(x => x.RewardState).HasConversion<string>().HasColumnType("varchar");
        rewards.Property(x => x.Quantity).HasColumnType("numeric");
        rewards.HasIndex(x => x.TaskId);
        rewards.HasIndex(x => x.ItemId);
        rewards.HasOne(x => x.Task).WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
        rewards.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);

        var objectives = model.Entity<TaskObjective>();
        objectives.HasKey(x => x.Id);
        objectives.Property(x => x.ObjectiveId).HasColumnType("varchar");
        objectives.Property(x => x.ObjectiveType).HasColumnType("varchar");
        objectives.Property(x => x.RawPayload).HasColumnType("jsonb");
        objectives.HasIndex(x => new { x.TaskId, x.ObjectiveId }).IsUnique();
        objectives.HasOne(x => x.Task).WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);

        var variables = model.Entity<TaskGlobalVariableRequirement>();
        variables.HasKey(x => x.Id);
        variables.HasIndex(x => new { x.TaskId, x.SourceConditionId }).IsUnique();
        variables.Property(x => x.SourceConditionId).HasColumnType("varchar");
        variables.Property(x => x.VariableId).HasColumnType("varchar");
        variables.Property(x => x.CompareMethod).HasColumnType("varchar");
        variables.Property(x => x.Value).HasColumnType("numeric");
        variables.HasOne(x => x.Task).WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);

        var dialogues = model.Entity<TaskDialogueRequirement>();
        dialogues.HasKey(x => x.Id);
        dialogues.HasIndex(x => new { x.TaskId, x.SourceConditionId }).IsUnique();
        dialogues.Property(x => x.SourceConditionId).HasColumnType("varchar");
        dialogues.HasOne(x => x.Task).WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);

        var links = model.Entity<TaskDialogueRequirementTrader>();
        links.HasKey(x => new { x.DialogueRequirementId, x.TraderId });
        links.HasOne(x => x.DialogueRequirement).WithMany(x => x.Traders).HasForeignKey(x => x.DialogueRequirementId).OnDelete(DeleteBehavior.Cascade);
        links.HasOne(x => x.Trader).WithMany().HasForeignKey(x => x.TraderId).OnDelete(DeleteBehavior.Restrict);

        var syncRuns = model.Entity<SyncRun>();
        syncRuns.HasKey(x => x.Id);
        syncRuns.Property(x => x.GameMode).HasColumnType("varchar");
        syncRuns.Property(x => x.Status).HasColumnType("varchar");
        syncRuns.HasIndex(x => new { x.GameMode, x.Status, x.Id });
        var snapshots = model.Entity<SourceSnapshot>();
        snapshots.HasKey(x => x.Id);
        snapshots.Property(x => x.Endpoint).HasColumnType("varchar");
        snapshots.Property(x => x.GameMode).HasColumnType("varchar");
        snapshots.Property(x => x.Locale).HasColumnType("varchar");
        snapshots.Property(x => x.Hash).HasColumnType("varchar");
        snapshots.Property(x => x.Payload).HasColumnType("jsonb");
        snapshots.HasIndex(x => new { x.GameMode, x.Endpoint, x.Id });

        var seasonalRuns = model.Entity<SeasonalQuestImportRun>();
        seasonalRuns.HasKey(x => x.Id);
        seasonalRuns.Property(x => x.QuestlineKey).HasColumnType("varchar");
        seasonalRuns.Property(x => x.SeedUrl).HasColumnType("varchar");
        seasonalRuns.Property(x => x.Status).HasColumnType("varchar");
        seasonalRuns.Property(x => x.SourceType).HasConversion<string>().HasColumnType("varchar");
        seasonalRuns.Property(x => x.ContentHash).HasColumnType("varchar");
        seasonalRuns.HasIndex(x => new { x.SourceType, x.QuestlineKey, x.Status, x.Id });

        var seasonalQuests = model.Entity<SeasonalQuest>();
        seasonalQuests.HasKey(x => x.Id);
        seasonalQuests.Property(x => x.QuestlineKey).HasColumnType("varchar");
        seasonalQuests.Property(x => x.CanonicalKey).HasColumnType("varchar");
        seasonalQuests.Property(x => x.SourceType).HasConversion<string>().HasColumnType("varchar");
        seasonalQuests.Property(x => x.SourceUrl).HasColumnType("varchar");
        seasonalQuests.Property(x => x.ObjectivesJson).HasColumnType("jsonb");
        seasonalQuests.Property(x => x.RequirementsJson).HasColumnType("jsonb");
        seasonalQuests.Property(x => x.RewardsJson).HasColumnType("jsonb");
        seasonalQuests.HasIndex(x => new { x.QuestlineKey, x.CanonicalKey }).IsUnique();
        seasonalQuests.HasOne(x => x.ImportRun).WithMany().HasForeignKey(x => x.ImportRunId).OnDelete(DeleteBehavior.Restrict);

        var seasonalEdges = model.Entity<SeasonalQuestEdge>();
        seasonalEdges.HasKey(x => x.Id);
        seasonalEdges.Property(x => x.Outcome).HasConversion<string>().HasColumnType("varchar");
        seasonalEdges.HasIndex(x => new { x.FromQuestId, x.ToQuestId, x.Outcome }).IsUnique();
        seasonalEdges.HasOne(x => x.FromQuest).WithMany().HasForeignKey(x => x.FromQuestId).OnDelete(DeleteBehavior.Restrict);
        seasonalEdges.HasOne(x => x.ToQuest).WithMany().HasForeignKey(x => x.ToQuestId).OnDelete(DeleteBehavior.Restrict);
        seasonalEdges.HasOne(x => x.ImportRun).WithMany().HasForeignKey(x => x.ImportRunId).OnDelete(DeleteBehavior.Restrict);

        var seasonalEdgeOverrides = model.Entity<SeasonalQuestEdgeOverride>();
        seasonalEdgeOverrides.ToTable("SeasonalQuestEdgeOverrides", table =>
        {
            table.HasCheckConstraint("CK_SeasonalQuestEdgeOverrides_Kind", "\"Kind\" IN ('HideSource', 'AddManual')");
            table.HasCheckConstraint("CK_SeasonalQuestEdgeOverrides_Outcome", "\"Outcome\" IN ('Normal', 'Choice', 'Success', 'Failure')");
        });
        seasonalEdgeOverrides.HasKey(x => x.Id);
        seasonalEdgeOverrides.Property(x => x.QuestlineKey).HasColumnType("varchar");
        seasonalEdgeOverrides.Property(x => x.Kind).HasConversion<string>().HasColumnType("varchar");
        seasonalEdgeOverrides.Property(x => x.Outcome).HasConversion<string>().HasColumnType("varchar");
        seasonalEdgeOverrides.HasIndex(x => new { x.QuestlineKey, x.Kind, x.FromQuestId, x.ToQuestId, x.Outcome }).IsUnique();
        seasonalEdgeOverrides.HasOne(x => x.FromQuest).WithMany().HasForeignKey(x => x.FromQuestId).OnDelete(DeleteBehavior.Cascade);
        seasonalEdgeOverrides.HasOne(x => x.ToQuest).WithMany().HasForeignKey(x => x.ToQuestId).OnDelete(DeleteBehavior.Cascade);

        var seasonalLayouts = model.Entity<SeasonalQuestLayoutOverride>();
        seasonalLayouts.HasKey(x => x.Id);
        seasonalLayouts.Property(x => x.QuestlineKey).HasColumnType("varchar");
        seasonalLayouts.HasIndex(x => new { x.QuestlineKey, x.QuestId }).IsUnique();
        seasonalLayouts.HasOne(x => x.Quest).WithMany().HasForeignKey(x => x.QuestId).OnDelete(DeleteBehavior.Cascade);

        var seasonalNodeOverrides = model.Entity<SeasonalQuestNodeOverride>();
        seasonalNodeOverrides.HasKey(x => x.Id);
        seasonalNodeOverrides.Property(x => x.QuestlineKey).HasColumnType("varchar");
        seasonalNodeOverrides.Property(x => x.TraderTarkovId).HasColumnType("varchar");
        seasonalNodeOverrides.HasIndex(x => new { x.QuestlineKey, x.QuestId }).IsUnique();
        seasonalNodeOverrides.HasOne(x => x.Quest).WithMany().HasForeignKey(x => x.QuestId).OnDelete(DeleteBehavior.Cascade);

        var previews = model.Entity<SeasonalWikiPreview>();
        previews.HasKey(x => x.Id);
        previews.Property(x => x.QuestlineKey).HasColumnType("varchar");
        previews.Property(x => x.SeedUrl).HasColumnType("varchar");
        previews.Property(x => x.ContentHash).HasColumnType("varchar");
        previews.Property(x => x.PayloadJson).HasColumnType("jsonb");
        previews.HasIndex(x => x.ExpiresAt);

        var featureFlags = model.Entity<FeatureFlag>();
        featureFlags.HasKey(x => x.Name);
        featureFlags.Property(x => x.Name).HasColumnType("varchar");
        featureFlags.HasData(new FeatureFlag { Name = "seasonalQuestline", IsEnabled = false, UpdatedAt = DateTimeOffset.UnixEpoch });
    }
}
