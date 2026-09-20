namespace EftUnlock.Infrastructure.Upstream;

public static class ImportMapper
{
    public static ImportResult Map(ImportSources sources) => new Mapping().Map(sources);

    // Per-call state only: mapping has no I/O, clock, database, or shared mutable state.
    private sealed class Mapping
    {
        private const string Mode = "regular";
        private readonly List<ImportDiagnostic> diagnostics = [];
        private readonly List<ImportItem> items = [];
        private readonly List<ImportTrader> traders = [];
        private readonly List<ImportTask> tasks = [];
        private readonly List<ImportPrerequisite> prerequisites = [];
        private readonly List<ImportTraderRequirement> traderRequirements = [];
        private readonly List<ImportGlobalVariableRequirement> variables = [];
        private readonly List<ImportDialogueRequirement> dialogues = [];
        private readonly List<ImportDialogueTrader> dialogueTraders = [];
        private readonly List<ImportOffer> offers = [];

        public ImportResult Map(ImportSources source)
        {
            var taskData = Data(source.Tasks, "tasks")?.Tasks;
            var itemData = Data(source.Items, "items")?.Items;
            var traderData = Data(source.Traders, "traders");
            var barterData = Data(source.Barters, "barters");
            var taskEnglish = Data(source.TasksEnglish, "tasks_en");
            var itemEnglish = Data(source.ItemsEnglish, "items_en");
            var traderEnglish = Data(source.TradersEnglish, "traders_en");
            if (taskData is null || itemData is null || traderData is null || barterData is null ||
                taskEnglish is null || itemEnglish is null || traderEnglish is null)
            {
                Error("MissingDataset", "$", "All seven datasets and their required collections must be present.");
                return Result();
            }
            if (diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error)) return Result();
            taskEnglish = new(taskEnglish, StringComparer.Ordinal);
            itemEnglish = new(itemEnglish, StringComparer.Ordinal);
            traderEnglish = new(traderEnglish, StringComparer.Ordinal);

            var taskIds = Index(taskData, x => x.Id, "tasks");
            var itemIds = Index(itemData, x => x.Id, "items");
            var traderIds = Index(traderData, x => x.Id, "traders");
            foreach (var (id, trader) in traderData.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (trader is null) continue;
                traders.Add(new(id, Localize(trader.Name, "$.data.*.name", source.Traders.Envelope.Translations,
                    traderEnglish, $"traders/{id}/name"), trader.ImageLink));
            }
            foreach (var (id, item) in itemData.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (item is null) continue;
                items.Add(new(id, Localize(item.Name, "$.data.items.*.name", source.Items.Envelope.Translations,
                    itemEnglish, $"items/{id}/name"), item.ShortName is null ? null :
                    Localize(item.ShortName, "$.data.items.*.shortName", source.Items.Envelope.Translations,
                        itemEnglish, $"items/{id}/shortName"), item.IconLink));
                foreach (var (sale, index) in Array(item.BuyFromTrader, $"items/{id}/buyFromTrader").Select((x, i) => (x, i)))
                {
                    var path = $"items/{id}/buyFromTrader/{index}";
                    if (sale is null) { Error("Malformed", path, "Null money offer."); continue; }
                    if (sale.TaskUnlock is null) continue;
                    Reference(sale.Trader, traderIds, path + "/trader");
                    Reference(sale.TaskUnlock, taskIds, path + "/taskUnlock");
                    Reference(sale.CurrencyItem, itemIds, path + "/currencyItem");
                    offers.Add(new(Mode, ImportOfferType.MoneySale, null, id, sale.Trader,
                        sale.MinTraderLevel, sale.TaskUnlock, sale.CurrencyItem, sale.BuyLimit));
                }
            }
            foreach (var (id, task) in taskData.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (task is null) continue;
                var path = $"tasks/{id}";
                if (task.Trader is not null) Reference(task.Trader, traderIds, path + "/trader");
                tasks.Add(new(id, Localize(task.Name, "$.data.tasks.*.name", source.Tasks.Envelope.Translations,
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
            }
            foreach (var (barter, index) in barterData.Select((x, i) => (x, i)))
            {
                var path = $"barters/{index}";
                if (barter is null) { Error("Malformed", path, "Null barter."); continue; }
                if (barter.TaskUnlock is null) continue;
                Required(barter.Id, path + "/id");
                Reference(barter.OfferedItem?.Item, itemIds, path + "/offeredItem/item");
                Reference(barter.Trader, traderIds, path + "/trader");
                Reference(barter.TaskUnlock, taskIds, path + "/taskUnlock");
                if (barter.OfferedItem is not null)
                    offers.Add(new(Mode, ImportOfferType.Barter, barter.Id, barter.OfferedItem.Item,
                        barter.Trader, barter.MinTraderLevel, barter.TaskUnlock, null, barter.BuyLimit));
            }
            foreach (var group in offers.Where(x => x.MoneyKey is not null).GroupBy(x => x.MoneyKey).Where(x => x.Count() > 1))
                Warn("DuplicateMoneyKey", $"items/{group.Key!.OfferedItemId}/buyFromTrader",
                    $"{group.Count()} source rows share {group.Key}; retained for Phase 4 coalescing.");
            foreach (var group in offers.Where(x => x.SourceType == ImportOfferType.Barter).GroupBy(x => x.ExternalOfferId))
                if (group.Distinct().Count() > 1)
                    Error("ConflictingBarter", $"barters/{group.Key}", "One external offer ID has conflicting retained facts.");
            return Result();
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
            if (!string.Equals(document.GameMode, Mode, StringComparison.Ordinal))
                Error("ModeMismatch", path, $"Expected regular provenance, got {document.GameMode}.");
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
                Error("MissingReference", path, $"No regular-mode entity for '{id}'.");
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
            new ImportData(Mode, items.ToArray(), traders.ToArray(), tasks.ToArray(), prerequisites.ToArray(),
                traderRequirements.ToArray(), variables.ToArray(), dialogues.ToArray(), dialogueTraders.ToArray(), offers.ToArray()), diagnostics.ToArray());
    }
}
