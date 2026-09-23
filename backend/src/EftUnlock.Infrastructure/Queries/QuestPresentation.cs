using System.Globalization;
using System.Text.Json;

namespace EftUnlock.Infrastructure.Queries;

public sealed record ObjectiveReference(string SourceId, string? Name, bool Resolved, ItemSummary? Item = null);
public sealed record ObjectiveComparison(string CompareMethod, decimal Value);
public sealed record ObjectiveConstraint(string Field, JsonElement Value);
public sealed record ObjectivePresentation(
    string? Label, string? Instruction, bool IsPartial, decimal? Count, bool? Optional, bool? FoundInRaid,
    string? ShotType, ObjectiveComparison? Distance, IReadOnlyList<string>? BodyParts,
    IReadOnlyList<ObjectiveReference>? Items, IReadOnlyList<ObjectiveReference>? Maps,
    IReadOnlyList<ObjectiveReference>? Targets, IReadOnlyList<ObjectiveReference>? Weapons,
    IReadOnlyList<IReadOnlyList<ObjectiveReference>>? WeaponModGroups,
    IReadOnlyList<IReadOnlyList<ObjectiveReference>>? WearingGroups,
    IReadOnlyList<ObjectiveReference>? NotWearing, IReadOnlyList<string>? ZoneIds,
    IReadOnlyList<ObjectiveConstraint> Constraints, IReadOnlyList<string> SourceFields,
    IReadOnlyList<string> UnhandledFields);
public sealed record PresentedTraderRequirement(string Kind, bool Resolved, string? Label, GraphTraderRequirement Source);
public sealed record PresentedPrerequisite(string TaskId, string TarkovId, string Name, IReadOnlyList<string> RequiredStatuses);
public sealed record PresentedGate(string Kind, bool Resolved, string? Label, string SourceConditionId,
    string? VariableId, string? CompareMethod, decimal? Value, IReadOnlyList<TraderSummary> Traders);
public sealed record QuestRequirementSummary(int? MinimumPlayerLevel,
    IReadOnlyList<PresentedTraderRequirement> TraderRequirements,
    IReadOnlyList<PresentedPrerequisite> PrerequisiteQuests, IReadOnlyList<PresentedGate> AdditionalGates);

/// <summary>Presentation only: never creates quest edges or derives requirements from objectives.</summary>
public static class QuestPresentation
{
    private static readonly string[] ItemFields = ["items", "item", "questItem", "markerItem", "usingWeapon", "usingWeaponMods", "wearing", "notWearing", "containsAll", "useAny", "requiredKeys"];
    private static readonly string[] ConstraintFields = ["enemyHealthEffect", "playerHealthEffect", "healthEffect", "effects", "timeFromHour", "timeUntilHour", "dogTagLevel", "minDurability", "maxDurability", "exitName", "exitStatus", "buildAttributes", "containsCategory", "containsAll", "useAny", "requiredKeys", "skill", "level", "task", "status", "trader", "traders", "globalVariable", "compareMethod", "value"];
    private static readonly HashSet<string> KnownFields = new(ItemFields.Concat(ConstraintFields).Concat([
        "id", "type", "description", "count", "optional", "foundInRaid", "shotType", "distance", "bodyParts", "maps", "targetNames", "zones"]), StringComparer.Ordinal);

    public static int? MeaningfulLevel(int? level) => level > 0 ? level : null;

    public static QuestRequirementSummary Requirements(QuestGraphNode quest, IReadOnlyList<PresentedPrerequisite> prerequisites) => new(
        MeaningfulLevel(quest.MinPlayerLevel), quest.TraderRequirements.Select(x =>
        {
            var noun = x.Type switch { "level" => "loyalty level", "reputation" => "standing", _ => null };
            var comparator = x.CompareMethod switch { ">=" => "at least", ">" => "greater than", "<=" => "at most", "<" => "less than", "=" or "==" => "equal to", _ => null };
            var label = noun is not null && comparator is not null && IsDisplayName(x.Trader.Name, x.Trader.TarkovId)
                ? $"{x.Trader.Name}: {noun} {comparator} {x.Value.ToString(CultureInfo.InvariantCulture)}" : null;
            return new PresentedTraderRequirement(x.Type == "level" ? "TraderLoyalty" : x.Type == "reputation" ? "TraderStanding" : "TraderRequirement", label is not null, label, x);
        }).ToArray(), prerequisites,
        quest.AdditionalRequirements.GlobalVariableRequirements.Select(x => new PresentedGate("GlobalVariable", false, null,
            x.SourceConditionId, x.VariableId, x.CompareMethod, x.Value, []))
        .Concat(quest.AdditionalRequirements.DialogueRequirements.Select(x => new PresentedGate("Dialogue", false, null,
            x.SourceConditionId, null, null, null, x.Traders))).ToArray());

    public static IEnumerable<string> ItemIds(JsonElement payload) => ItemFields.SelectMany(field => Strings(Field(payload, field))).Distinct(StringComparer.Ordinal);
    public static IEnumerable<string> ReferenceIds(JsonElement payload) => Strings(Field(payload, "maps")).Concat(Strings(Field(payload, "targetNames"))).Distinct(StringComparer.Ordinal);

    public static ObjectivePresentation Objective(string type, JsonElement payload, IReadOnlyDictionary<string, ItemSummary> items,
        IReadOnlyDictionary<string, string>? mapNames = null, IReadOnlyDictionary<string, string>? targetNames = null)
    {
        var unhandled = payload.EnumerateObject().Where(x => !KnownFields.Contains(x.Name)).Select(x => x.Name).Order(StringComparer.Ordinal).ToArray();
        var action = type switch
        {
            "plantItem" or "plantQuestItem" => "Plant items", "giveItem" or "giveQuestItem" => "Hand over items",
            "findItem" or "findQuestItem" => "Find items", "visit" => "Visit the specified locations",
            "extract" => "Extract", "shoot" => Text(Field(payload, "shotType")) switch { "kill" => "Eliminate targets", "hit" => "Hit targets", _ => "Shoot targets" },
            "mark" => "Mark the specified locations", "buildWeapon" => "Build a weapon", "useItem" => "Use items",
            "sellItem" => "Sell items", "skill" => "Reach the specified skill level", "experience" => "Gain experience",
            // No guessed descriptions for opaque state/trader/task objective variants.
            _ => null
        };
        ObjectiveReference Item(string id) => items.TryGetValue(id, out var item) && IsDisplayName(item.Name, id)
            ? new(id, item.Name, true, item) : new(id, null, false);
        static ObjectiveReference Named(string id, IReadOnlyDictionary<string, string>? names) => names is not null && names.TryGetValue(id, out var name) && IsDisplayName(name, id)
            ? new(id, name, true) : new(id, null, false);
        IReadOnlyList<ObjectiveReference>? Refs(string field, Func<string, ObjectiveReference> resolve) => Field(payload, field) is { ValueKind: JsonValueKind.Array } value
            ? Strings(value).Select(resolve).ToArray() : null;
        IReadOnlyList<IReadOnlyList<ObjectiveReference>>? Groups(string field) => Field(payload, field) is { ValueKind: JsonValueKind.Array } value
            ? value.EnumerateArray().Select(group => (IReadOnlyList<ObjectiveReference>)Strings(group).Select(Item).ToArray()).ToArray() : null;
        var selectedItems = Refs("items", Item);
        if (selectedItems is null)
        {
            var single = Text(Field(payload, "item")) ?? Text(Field(payload, "questItem")) ?? Text(Field(payload, "markerItem"));
            if (single is not null) selectedItems = [Item(single)];
        }
        var maps = Refs("maps", id => Named(id, mapNames));
        var targets = Refs("targetNames", id => Named(id, targetNames));
        var weapons = Refs("usingWeapon", Item);
        var mods = Groups("usingWeaponMods");
        var wearing = Field(payload, "wearing") is { ValueKind: JsonValueKind.Array } wearingValue
            ? wearingValue.EnumerateArray().Select(group => (IReadOnlyList<ObjectiveReference>)EquipmentIds(group).Select(Item).ToArray()).ToArray() : null;
        var notWearing = Field(payload, "notWearing") is { ValueKind: JsonValueKind.Array } notWearingValue
            ? EquipmentIds(notWearingValue).Select(Item).ToArray() : null;
        var distance = Field(payload, "distance");
        var comparison = Text(Field(distance, "compareMethod"));
        var distanceValue = Number(Field(distance, "value"));
        var constraints = ConstraintFields.Where(field => payload.TryGetProperty(field, out _))
            .Select(field => new ObjectiveConstraint(field, payload.GetProperty(field).Clone())).ToArray();
        var allRefs = (selectedItems ?? []).Concat(maps ?? []).Concat(targets ?? []).Concat(weapons ?? [])
            .Concat((mods ?? []).SelectMany(x => x)).Concat((wearing ?? []).SelectMany(x => x)).Concat(notWearing ?? []);
        return new(action, null, action is null || unhandled.Length != 0 || constraints.Length != 0 || allRefs.Any(x => !x.Resolved),
            Number(Field(payload, "count")), Boolean(Field(payload, "optional")), Boolean(Field(payload, "foundInRaid")),
            Text(Field(payload, "shotType")), comparison is not null && distanceValue is not null ? new(comparison, distanceValue.Value) : null,
            StringArray(Field(payload, "bodyParts")), selectedItems, maps, targets, weapons, mods, wearing, notWearing,
            Field(payload, "zones") is { ValueKind: JsonValueKind.Array } zones ? zones.EnumerateArray().Select(x => Text(Field(x, "id"))).OfType<string>().Distinct(StringComparer.Ordinal).ToArray() : null,
            constraints, payload.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal).ToArray(), unhandled);
    }

    public static bool IsDisplayName(string? name, string id) => !string.IsNullOrWhiteSpace(name) && name != id &&
        !name.StartsWith(id + " ", StringComparison.Ordinal);
    private static JsonElement Field(JsonElement element, string field) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(field, out var value) ? value : default;
    private static string? Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static decimal? Number(JsonElement value) => value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number) ? number : null;
    private static bool? Boolean(JsonElement value) => value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;
    private static string[]? StringArray(JsonElement value) => value.ValueKind == JsonValueKind.Array ? Strings(value).ToArray() : null;
    private static IEnumerable<string> EquipmentIds(JsonElement value)
    {
        foreach (var entry in value.EnumerateArray())
        {
            var id = Text(entry) ?? Text(Field(entry, "id"));
            if (id is not null) yield return id;
        }
    }
    private static IEnumerable<string> Strings(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } id) yield return id;
        if (value.ValueKind == JsonValueKind.Array)
            foreach (var entry in value.EnumerateArray()) foreach (var text in Strings(entry)) yield return text;
    }
}
