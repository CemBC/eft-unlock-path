using System.Globalization;
using System.Text.Json;

namespace EftUnlock.Infrastructure.Upstream;

public static class ImportMapper
{
    public static ImportResult Map(ImportSources sources) => new Mapping().Map(sources);

    // Per-call state only: mapping has no I/O, clock, database, or shared mutable state.
    private sealed class Mapping
    {
        private string mode = GameModes.Regular;
        private readonly List<ImportDiagnostic> diagnostics = [];
        private readonly List<ImportItem> items = [];
        private readonly List<ImportItemBrowserStats> itemBrowserStats = [];
        private readonly List<ImportItemPreset> itemPresets = [];
        private readonly List<ImportTrader> traders = [];
        private readonly List<ImportTask> tasks = [];
        private readonly List<ImportPrerequisite> prerequisites = [];
        private readonly List<ImportTraderRequirement> traderRequirements = [];
        private readonly List<ImportGlobalVariableRequirement> variables = [];
        private readonly List<ImportDialogueRequirement> dialogues = [];
        private readonly List<ImportDialogueTrader> dialogueTraders = [];
        private readonly List<ImportOffer> offers = [];
        private readonly List<ImportHideoutStation> hideoutStations = [];
        private readonly List<ImportCraft> crafts = [];
        private readonly List<ImportTaskItemReward> rewards = [];
        private readonly List<ImportTaskObjective> objectives = [];

        public ImportResult Map(ImportSources source)
        {
            mode = source.Tasks?.GameMode ?? string.Empty;
            if (!GameModes.TryParse(mode, out var parsedMode) || parsedMode.ToSourceValue() != mode)
            {
                Error("UnsupportedMode", "tasks", $"Unsupported game-mode provenance: {mode}.");
                return Result();
            }
            var taskData = Data(source.Tasks, "tasks")?.Tasks;
            var itemData = Data(source.Items, "items")?.Items;
            var traderData = Data(source.Traders, "traders");
            var barterData = Data(source.Barters, "barters");
            var craftData = Data(source.Crafts, "crafts");
            var hideoutData = Data(source.Hideout, "hideout");
            var taskEnglish = Data(source.TasksEnglish, "tasks_en");
            var itemEnglish = Data(source.ItemsEnglish, "items_en");
            var traderEnglish = Data(source.TradersEnglish, "traders_en");
            var hideoutEnglish = Data(source.HideoutEnglish, "hideout_en");
            if (taskData is null || itemData is null || traderData is null || barterData is null || craftData is null || hideoutData is null ||
                taskEnglish is null || itemEnglish is null || traderEnglish is null || hideoutEnglish is null)
            {
                Error("MissingDataset", "$", "All ten datasets and their required collections must be present.");
                return Result();
            }
            if (diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error)) return Result();
            taskEnglish = new(taskEnglish, StringComparer.Ordinal);
            itemEnglish = new(itemEnglish, StringComparer.Ordinal);
            traderEnglish = new(traderEnglish, StringComparer.Ordinal);
            hideoutEnglish = new(hideoutEnglish, StringComparer.Ordinal);

            var taskIds = Index(taskData, x => x.Id, "tasks");
            var itemIds = Index(itemData, x => x.Id, "items");
            var traderIds = Index(traderData, x => x.Id, "traders");
            var stationIds = Index(hideoutData, x => x.Id, "hideout");
            foreach (var (id, trader) in traderData.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (trader is null) continue;
                traders.Add(new(id, Localize(trader.Name, "$.data.*.name", source.Traders.Envelope.Translations,
                    traderEnglish, $"traders/{id}/name"), trader.ImageLink));
            }
            foreach (var (id, item) in itemData.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (item is null) continue;
                foreach (var (type, index) in item.Types.Select((value, index) => (value, index)))
                    Required(type, $"items/{id}/types/{index}");
                var category = item.Types.FirstOrDefault();
                items.Add(new(id, Localize(item.Name, "$.data.items.*.name", source.Items.Envelope.Translations,
                    itemEnglish, $"items/{id}/name"), item.ShortName is null ? null :
                    Localize(item.ShortName, "$.data.items.*.shortName", source.Items.Envelope.Translations,
                        itemEnglish, $"items/{id}/shortName"), item.IconLink, category));
                var description = item.Description is null ? null : Localize(item.Description,
                    "$.data.items.*.description", source.Items.Envelope.Translations, itemEnglish, $"items/{id}/description");
                itemBrowserStats.Add(MapBrowserStats(id, item, description));
                if (item.Properties?.PropertiesType == "ItemPropertiesPreset")
                {
                    var path = $"items/{id}/properties";
                    if (string.IsNullOrWhiteSpace(item.Properties.BaseItem))
                        Error("MalformedPreset", path + "/baseItem", "Preset has no base item.");
                    else
                    {
                        Reference(item.Properties.BaseItem, itemIds, path + "/baseItem");
                        var baseItem = itemData.GetValueOrDefault(item.Properties.BaseItem);
                        if (baseItem?.Types.Contains("gun", StringComparer.Ordinal) == true)
                        {
                            if (!item.Types.Contains("preset", StringComparer.Ordinal))
                                Error("MalformedPreset", $"items/{id}/types", "Weapon preset is not tagged as a preset.");
                            else if (!Array(item.ContainsItems, $"items/{id}/containsItems")
                                .Any(x => x?.Item == item.Properties.BaseItem))
                                Error("MalformedPreset", $"items/{id}/containsItems", "Weapon preset does not contain its declared base item.");
                            else itemPresets.Add(new(id, item.Properties.BaseItem));
                        }
                    }
                }
                foreach (var (sale, index) in Array(item.BuyFromTrader, $"items/{id}/buyFromTrader").Select((x, i) => (x, i)))
                {
                    var path = $"items/{id}/buyFromTrader/{index}";
                    if (sale is null) { Error("Malformed", path, "Null money offer."); continue; }
                    Reference(sale.Trader, traderIds, path + "/trader");
                    if (sale.TaskUnlock is not null) Reference(sale.TaskUnlock, taskIds, path + "/taskUnlock");
                    Reference(sale.CurrencyItem, itemIds, path + "/currencyItem");
                    Required(sale.Currency, path + "/currency");
                    Positive(sale.Price, path + "/price");
                    NonNegative(sale.RestockAmount, path + "/restockAmount");
                    offers.Add(new(mode, ImportOfferType.MoneySale, null, id, 1m, sale.Trader,
                        sale.MinTraderLevel, sale.TaskUnlock, sale.CurrencyItem,
                        GpCoinQuantity.Normalize(sale.CurrencyItem, sale.Price),
                        sale.BuyLimit, sale.RestockAmount, []));
                }
            }
            foreach (var (id, task) in taskData.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (task is null) continue;
                var path = $"tasks/{id}";
                if (task.Trader is not null) Reference(task.Trader, traderIds, path + "/trader");
                tasks.Add(new(id, Localize(task.Name, "$.data.tasks.*.name", source.Tasks!.Envelope.Translations,
                    taskEnglish, path + "/name"), task.Trader, task.MinPlayerLevel, task.FactionName, task.WikiLink));
                var prerequisiteIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var (requirement, index) in Array(task.TaskRequirements, path + "/taskRequirements").Select((x, i) => (x, i)))
                {
                    var location = path + $"/taskRequirements/{index}";
                    if (requirement is null) { Error("Malformed", location, "Null prerequisite."); continue; }
                    Reference(requirement.Task, taskIds, location + "/task");
                    var statuses = Array(requirement.Status, location + "/status");
                    foreach (var status in statuses) Required(status, location + "/status");
                    if (!prerequisiteIds.Add(requirement.Task))
                        Error("DuplicatePrerequisite", location, "Repeated task pair has no documented grouping semantics.");
                    prerequisites.Add(new(id, requirement.Task, statuses.ToArray()));
                }
                foreach (var (requirement, index) in Array(task.TraderRequirements, path + "/traderRequirements").Select((x, i) => (x, i)))
                {
                    var location = path + $"/traderRequirements/{index}";
                    if (requirement is null) { Error("Malformed", location, "Null trader requirement."); continue; }
                    Reference(requirement.Trader, traderIds, location + "/trader");
                    Required(requirement.RequirementType, location + "/requirementType");
                    Required(requirement.CompareMethod, location + "/compareMethod");
                    traderRequirements.Add(new(id, requirement.Id, requirement.Trader,
                        requirement.RequirementType, requirement.CompareMethod, requirement.Value));
                }
                MapOtherRequirements(id, task.OtherRequirements, traderIds);
                MapRewards(id, task.StartRewards, ImportTaskItemRewardState.Start, itemIds, path + "/startRewards");
                MapRewards(id, task.FinishRewards, ImportTaskItemRewardState.Finish, itemIds, path + "/finishRewards");
                MapObjectives(id, task.Objectives, path + "/objectives");
            }
            foreach (var (barter, index) in barterData.Select((x, i) => (x, i)))
            {
                var path = $"barters/{index}";
                if (barter is null) { Error("Malformed", path, "Null barter."); continue; }
                Required(barter.Id, path + "/id");
                Reference(barter.OfferedItem?.Item, itemIds, path + "/offeredItem/item");
                Reference(barter.Trader, traderIds, path + "/trader");
                if (barter.TaskUnlock is not null) Reference(barter.TaskUnlock, taskIds, path + "/taskUnlock");
                var costs = MapCosts(barter.RequiredItems, itemIds, path + "/requiredItems");
                if (barter.OfferedItem is not null)
                {
                    Positive(barter.OfferedItem.Count, path + "/offeredItem/count");
                    NonNegative(barter.RestockAmount, path + "/restockAmount");
                    offers.Add(new(mode, ImportOfferType.Barter, barter.Id, barter.OfferedItem.Item,
                        barter.OfferedItem.Count, barter.Trader, barter.MinTraderLevel, barter.TaskUnlock,
                        null, null, barter.BuyLimit, barter.RestockAmount, costs));
                }
            }
            var usedStations = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (craft, index) in craftData.Select((x, i) => (x, i)))
            {
                var path = $"crafts/{index}";
                if (craft is null) { Error("Malformed", path, "Null craft."); continue; }
                Required(craft.Id, path + "/id");
                Reference(craft.ProductItem?.Item, itemIds, path + "/productItem/item");
                Reference(craft.Station, stationIds, path + "/station");
                if (craft.TaskUnlock is not null) Reference(craft.TaskUnlock, taskIds, path + "/taskUnlock");
                var inputs = MapCraftInputs(craft.RequiredItems, itemIds, path + "/requiredItems");
                if (craft.ProductItem is not null)
                {
                    Positive(craft.ProductItem.Count, path + "/productItem/count");
                    Positive(craft.Duration, path + "/duration");
                    NonNegative(craft.Level, path + "/level");
                    var gameEditions = Array(craft.GameEditions, path + "/gameEditions");
                    foreach (var (edition, editionIndex) in gameEditions.Select((value, editionIndex) => (value, editionIndex)))
                        Required(edition, path + $"/gameEditions/{editionIndex}");
                    if (stationIds.Contains(craft.Station)) usedStations.Add(craft.Station);
                    crafts.Add(new(mode, craft.Id, craft.ProductItem.Item, craft.ProductItem.Count, craft.TaskUnlock,
                        craft.Station, craft.Level, craft.Duration,
                        gameEditions.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(), inputs));
                }
            }
            foreach (var stationId in usedStations.Order(StringComparer.Ordinal))
            {
                var station = hideoutData[stationId]!;
                hideoutStations.Add(new(stationId, Localize(station.Name, "$.data.*.name", source.Hideout.Envelope.Translations,
                    hideoutEnglish, $"hideout/{stationId}/name")));
            }
            foreach (var group in offers.Where(x => x.MoneyKey is not null).GroupBy(x => x.MoneyKey).Where(x => x.Count() > 1))
                Warn("DuplicateMoneyKey", $"items/{group.Key!.OfferedItemId}/buyFromTrader",
                    $"{group.Count()} source rows share {group.Key}; all rows are retained for ownership-set replacement.");
            foreach (var group in offers.Where(x => x.SourceType == ImportOfferType.Barter).GroupBy(x => x.ExternalOfferId))
                if (group.Select(BarterSignature).Distinct(StringComparer.Ordinal).Count() > 1)
                    Error("ConflictingBarter", $"barters/{group.Key}", "One external offer ID has conflicting retained facts.");
            foreach (var group in crafts.GroupBy(x => x.ExternalCraftId, StringComparer.Ordinal))
                if (group.Count() > 1)
                    Error("DuplicateCraft", $"crafts/{group.Key}", "Craft IDs must be unique within a mode.");
            return Result();
        }

        private static string BarterSignature(ImportOffer offer) => JsonSerializer.Serialize(new
        {
            offer.OfferedItemId, offer.OutputQuantity, offer.TraderId, offer.MinTraderLevel, offer.TaskUnlockId,
            offer.BuyLimit, offer.RestockAmount,
            Costs = offer.Costs.OrderBy(x => x.RequiredItemId, StringComparer.Ordinal).ThenBy(x => x.Quantity)
        });

        private void MapRewards(string taskId, TaskRewardsSource source, ImportTaskItemRewardState state,
            HashSet<string> itemIds, string path)
        {
            var seen = new HashSet<(string Item, decimal Count, string Attributes)>();
            foreach (var (reward, index) in Array(source.Items, path + "/items").Select((x, i) => (x, i)))
            {
                var location = path + $"/items/{index}";
                if (reward is null) { Error("Malformed", location, "Null item reward."); continue; }
                Reference(reward.Item, itemIds, location + "/item");
                Positive(reward.Count, location + "/count");
                if (reward.Attributes.Count != 0)
                {
                    Error("UnsupportedRewardAttributes", location + "/attributes",
                        "Item reward attributes contain semantics that are not represented by the reward model.");
                    continue;
                }
                var signature = (reward.Item, reward.Count, CanonicalJson(JsonSerializer.SerializeToElement(reward.Attributes)));
                if (!seen.Add(signature))
                {
                    Warn("DuplicateTaskItemReward", location,
                        "Exact duplicate task item reward collapsed within its owning task and reward state.");
                    continue;
                }
                rewards.Add(new(mode, taskId, state, reward.Item, reward.Count));
            }
        }

        private void MapObjectives(string taskId, JsonElement[] source, string path)
        {
            var byId = new Dictionary<string, ImportTaskObjective>(StringComparer.Ordinal);
            foreach (var (objective, index) in source.Select((x, i) => (x, i)))
            {
                var location = path + "/" + index;
                if (objective.ValueKind != JsonValueKind.Object ||
                    !objective.TryGetProperty("id", out var idValue) || idValue.ValueKind != JsonValueKind.String ||
                    !objective.TryGetProperty("type", out var typeValue) || typeValue.ValueKind != JsonValueKind.String)
                { Error("Malformed", location, "Objective must be an object with string id and type."); continue; }
                var id = idValue.GetString();
                var type = typeValue.GetString();
                if (!Required(id, location + "/id") | !Required(type, location + "/type")) continue;
                foreach (var field in ObjectiveSourceValidation.InvalidFields(objective))
                    Error("Malformed", location + "/" + field, "Unexpected objective field type.");
                var mapped = new ImportTaskObjective(taskId, id!, type!, CanonicalJson(objective));
                if (byId.TryGetValue(id!, out var previous))
                {
                    if (previous != mapped) Error("ConflictingObjective", location, "Task-scoped objective ID has conflicting payloads.");
                }
                else { byId.Add(id!, mapped); objectives.Add(mapped); }
            }
        }

        private IReadOnlyList<ImportOfferCost> MapCosts(RequiredItemSource?[] source, HashSet<string> itemIds, string path) =>
            MapRequiredItems(source, itemIds, path, (x, _) => new ImportOfferCost(x.Item, GpCoinQuantity.Normalize(x.Item, x.Count)));

        private IReadOnlyList<ImportCraftInput> MapCraftInputs(RequiredItemSource?[] source, HashSet<string> itemIds, string path) =>
            MapRequiredItems(source, itemIds, path, (x, location) => new ImportCraftInput(x.Item, x.Count,
                Tool(x.Attributes, location + "/attributes/tool")));

        private IReadOnlyList<TOut> MapRequiredItems<TOut>(RequiredItemSource?[] source, HashSet<string> itemIds,
            string path, Func<RequiredItemSource, string, TOut> map)
        {
            var result = new List<TOut>();
            foreach (var (item, index) in Array(source, path).Select((x, i) => (x, i)))
            {
                var location = path + "/" + index;
                if (item is null) { Error("Malformed", location, "Null required item."); continue; }
                Reference(item.Item, itemIds, location + "/item");
                Positive(item.Count, location + "/count");
                result.Add(map(item, location));
            }
            return result;
        }

        private bool Tool(Dictionary<string, JsonElement>? attributes, string path)
        {
            if (attributes is null || !attributes.TryGetValue("tool", out var tool)) return false;
            if (tool.ValueKind is JsonValueKind.True or JsonValueKind.False) return tool.GetBoolean();
            Error("Malformed", path, "Tool attribute must be boolean.");
            return false;
        }

        private void Positive(decimal value, string path)
        {
            if (value <= 0) Error("Malformed", path, "Value must be greater than zero.");
        }

        private void NonNegative(decimal value, string path)
        {
            if (value < 0) Error("Malformed", path, "Value must not be negative.");
        }

        private static string CanonicalJson(JsonElement element)
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream)) WriteCanonical(element, writer);
            return System.Text.Encoding.UTF8.GetString(stream.ToArray());
        }

        private static void WriteCanonical(JsonElement element, Utf8JsonWriter writer)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal))
                { writer.WritePropertyName(property.Name); WriteCanonical(property.Value, writer); }
                writer.WriteEndObject();
            }
            else if (element.ValueKind == JsonValueKind.Array)
            { writer.WriteStartArray(); foreach (var value in element.EnumerateArray()) WriteCanonical(value, writer); writer.WriteEndArray(); }
            else element.WriteTo(writer);
        }

        private void MapOtherRequirements(string taskId, OtherRequirementSource?[]? source, HashSet<string> traderIds)
        {
            var globalById = new Dictionary<string, ImportGlobalVariableRequirement>(StringComparer.Ordinal);
            var dialogueById = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var (requirement, index) in Array(source, $"tasks/{taskId}/otherRequirements").Select((x, i) => (x, i)))
            {
                var path = $"tasks/{taskId}/otherRequirements/{index}";
                if (requirement is null) { Error("Malformed", path, "Null additional requirement."); continue; }
                if (!Required(requirement.Id, path + "/id")) continue;
                switch (requirement.Type)
                {
                    case "globalVariable":
                        var valid = Required(requirement.VariableId, path + "/variableId") & Required(requirement.CompareMethod, path + "/compareMethod");
                        if (requirement.Value is null) { Error("Malformed", path + "/value", "Numeric value is required."); valid = false; }
                        if (!valid) break;
                        var global = new ImportGlobalVariableRequirement(taskId, requirement.Id,
                            requirement.VariableId!, requirement.CompareMethod!, requirement.Value!.Value);
                        if (globalById.TryGetValue(requirement.Id, out var previous))
                        {
                            if (previous != global) Error("ConflictingCondition", path, "Condition ID has conflicting facts.");
                        }
                        else { globalById.Add(requirement.Id, global); variables.Add(global); }
                        break;
                    case "dialogue":
                        var references = Array(requirement.Traders, path + "/traders");
                        foreach (var trader in references) Reference(trader, traderIds, path + "/traders");
                        var distinct = references.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                        if (dialogueById.TryGetValue(requirement.Id, out var previousTraders))
                        {
                            if (!previousTraders.SequenceEqual(distinct)) Error("ConflictingCondition", path, "Condition ID has conflicting traders.");
                        }
                        else
                        {
                            dialogueById.Add(requirement.Id, distinct);
                            dialogues.Add(new(taskId, requirement.Id));
                            dialogueTraders.AddRange(distinct.Select(trader => new ImportDialogueTrader(taskId, requirement.Id, trader)));
                        }
                        break;
                    default:
                        Error("UnknownRequirementType", path + "/type", $"Unsupported additional requirement type: {requirement.Type}.");
                        break;
                }
            }
        }

        private T? Data<T>(SourceDocument<T>? document, string path) where T : class
        {
            if (document is null || document.Envelope?.Data is null)
            {
                Error("MissingDataset", path, "Dataset is required.");
                return null;
            }
            if (!string.Equals(document.GameMode, mode, StringComparison.Ordinal))
                Error("ModeMismatch", path, $"Expected {mode} provenance, got {document.GameMode}.");
            return document.Envelope.Data;
        }

        private HashSet<string> Index<T>(Dictionary<string, T?> source, Func<T, string> id, string path) where T : class
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (key, value) in source)
            {
                if (value is null) { Error("Malformed", path + "/" + key, "Null entity."); continue; }
                if (!Required(id(value), path + "/" + key + "/id")) continue;
                if (!string.Equals(key, id(value), StringComparison.Ordinal))
                    Error("IdMismatch", path + "/" + key, "Dictionary key and entity ID differ.");
                else result.Add(key);
            }
            return result;
        }

        private string Localize(string value, string translationPath, string[]? paths,
            Dictionary<string, string?> english, string location)
        {
            if (!Required(value, location)) return value;
            if (paths is null || !paths.Contains(translationPath, StringComparer.Ordinal))
                Error("MissingTranslationPath", location, $"Expected case-sensitive path {translationPath}.");
            english.TryGetValue(value, out var translated);
            if (!string.IsNullOrWhiteSpace(translated)) return translated;
            Warn("MissingTranslation", location, $"No non-empty English translation for '{value}'; source text retained.");
            return value;
        }

        private void Reference(string? id, HashSet<string> known, string path)
        {
            if (Required(id, path) && !known.Contains(id!))
                Error("MissingReference", path, $"No {mode} entity for '{id}'.");
        }

        private bool Required(string? value, string path)
        {
            if (!string.IsNullOrWhiteSpace(value)) return true;
            Error("Malformed", path, "Non-empty string is required.");
            return false;
        }

        private T[] Array<T>(T[]? value, string path)
        {
            if (value is not null) return value;
            Error("Malformed", path, "Array is required; missing/null is not an empty set.");
            return [];
        }

        private void Error(string code, string path, string message) => diagnostics.Add(new(DiagnosticSeverity.Error, code, path, message));
        private void Warn(string code, string path, string message) => diagnostics.Add(new(DiagnosticSeverity.Warning, code, path, message));
        private ImportResult Result() => new(diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error) ? null :
            new ImportData(mode, items.ToArray(), itemBrowserStats.ToArray(), itemPresets.ToArray(), traders.ToArray(), tasks.ToArray(), prerequisites.ToArray(),
                traderRequirements.ToArray(), variables.ToArray(), dialogues.ToArray(), dialogueTraders.ToArray(), offers.ToArray(),
                hideoutStations.ToArray(), crafts.ToArray(), rewards.ToArray(), objectives.ToArray()), diagnostics.ToArray());

        private static ImportItemBrowserStats MapBrowserStats(string id, ItemSource item, string? description)
        {
            var properties = item.Properties;
            var types = item.Types.ToHashSet(StringComparer.Ordinal);
            var browserCategory = properties?.PropertiesType == "ItemPropertiesAmmo" ? "ammo" :
                types.Contains("armorPlate") ? "armor-plates" :
                types.Contains("armor") ? "wearable-armor" :
                types.Contains("helmet") ? "helmets" :
                types.Contains("headphones") ? "headphones" :
                types.Contains("gun") ? "weapons" :
                types.Contains("mods") ? "weapon-mods" :
                types.Contains("meds") ? "medical" :
                properties?.PropertiesType == "ItemPropertiesFoodDrink" ? "food-drink" :
                types.Contains("keys") ? "keys" :
                types.Contains("backpack") ? "backpacks" :
                properties?.PropertiesType == "ItemPropertiesContainer" ? "containers" :
                types.Contains("barter") ? "barter-items" : "other";
            var itemType = browserCategory == "wearable-armor"
                ? properties?.PropertiesType == "ItemPropertiesChestRig" ? "Armored Rig" : "Body Armor"
                : browserCategory == "medical" ? properties?.PropertiesType switch
                {
                    "ItemPropertiesMedicalItem" => "Medical Item",
                    "ItemPropertiesPainkiller" => "Painkiller",
                    "ItemPropertiesMedKit" => "Medkit",
                    "ItemPropertiesStim" => "Stim",
                    "ItemPropertiesSurgicalKit" => "Surgical Kit",
                    _ => null
                } : null;
            var dimensions = properties?.Grids is { Length: > 0 }
                ? string.Join(" + ", properties.Grids.Select(x => $"{x.Width}×{x.Height}")) : null;
            return new(id, browserCategory, itemType, description, item.Weight, item.Width, item.Height, item.BasePrice,
                properties?.Caliber, properties?.Damage, properties?.PenetrationPower, properties?.ArmorDamage,
                properties?.InitialSpeed, properties?.FragmentationChance, properties?.AccuracyModifier ?? item.AccuracyModifier,
                properties?.RecoilModifier ?? item.RecoilModifier, properties?.Class, properties?.Durability,
                properties?.Material, properties?.BluntThroughput, properties?.SpeedPenalty, properties?.TurnPenalty,
                properties?.ErgoPenalty, properties?.RicochetX, properties?.RicochetY, properties?.RicochetZ,
                properties?.BlocksHeadset, properties?.Zones ?? [], properties?.AmbientVolume,
                properties?.DistanceModifier, properties?.Ergonomics ?? item.ErgonomicsModifier,
                properties?.RecoilVertical, properties?.RecoilHorizontal, properties?.FireRate, properties?.Uses,
                properties?.UseTime, properties?.Cures ?? [], properties?.PainkillerDuration, properties?.EnergyImpact,
                properties?.HydrationImpact, properties?.Hitpoints, properties?.MaxHealPerUse,
                properties?.HpCostLightBleeding, properties?.HpCostHeavyBleeding, properties?.MinLimbHealth,
                properties?.MaxLimbHealth, BuildStimEffects(properties?.StimEffects), properties?.Energy, properties?.Hydration,
                properties?.Units, properties?.Capacity, dimensions);
        }

        private static string[] BuildStimEffects(JsonElement[]? effects)
        {
            if (effects is null) return [];
            return effects.Where(x => x.ValueKind == JsonValueKind.Object).Select(effect =>
            {
                static string? Text(JsonElement source, string name) => source.TryGetProperty(name, out var value) &&
                    value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                static decimal? Number(JsonElement source, string name) => source.TryGetProperty(name, out var value) &&
                    value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number) ? number : null;
                var type = Text(effect, "type") ?? "Effect";
                var skill = Text(effect, "skill");
                var value = Number(effect, "value");
                var duration = Number(effect, "duration");
                var delay = Number(effect, "delay");
                var chance = Number(effect, "chance");
                var percent = effect.TryGetProperty("percent", out var percentElement) &&
                    percentElement.ValueKind == JsonValueKind.True;
                return ItemBrowserEffectCodec.Encode(new(skill is null ? type : $"{type}: {skill}", value, percent,
                    duration, delay, chance));
            }).ToArray();
        }
    }
}
