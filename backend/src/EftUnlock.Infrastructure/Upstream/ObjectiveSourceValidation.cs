using System.Text.Json;

namespace EftUnlock.Infrastructure.Upstream;

internal static class ObjectiveSourceValidation
{
    // Variant fields are optional, but a present known field must retain its documented JSON type.
    public static IEnumerable<string> InvalidFields(JsonElement objective)
    {
        foreach (var field in new[] { "count" })
            if (objective.TryGetProperty(field, out var value) && value.ValueKind != JsonValueKind.Number &&
                !(value.ValueKind == JsonValueKind.Null && objective.GetProperty("type").GetString() == "taskStatus")) yield return field;
        foreach (var field in new[] { "optional", "foundInRaid" })
            if (objective.TryGetProperty(field, out var value) && value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) yield return field;
        foreach (var field in new[] { "items", "maps", "targetNames", "usingWeapon", "bodyParts" })
            if (objective.TryGetProperty(field, out var value) && !Strings(value)) yield return field;
        if (objective.TryGetProperty("notWearing", out var notWearing) && !Equipment(notWearing)) yield return "notWearing";
        if (objective.TryGetProperty("wearing", out var wearing) &&
            (wearing.ValueKind != JsonValueKind.Array || wearing.EnumerateArray().Any(x => !Equipment(x)))) yield return "wearing";
        foreach (var field in new[] { "usingWeaponMods" })
            if (objective.TryGetProperty(field, out var value) && (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(x => !Strings(x)))) yield return field;
        if (objective.TryGetProperty("distance", out var distance) && distance.ValueKind != JsonValueKind.Null &&
            (distance.ValueKind != JsonValueKind.Object || !distance.TryGetProperty("compareMethod", out var comparison) || comparison.ValueKind != JsonValueKind.String ||
             !distance.TryGetProperty("value", out var amount) || amount.ValueKind != JsonValueKind.Number)) yield return "distance";
    }
    private static bool Strings(JsonElement value) => value.ValueKind == JsonValueKind.Array && value.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String);
    private static bool Equipment(JsonElement value) => value.ValueKind == JsonValueKind.Array && value.EnumerateArray().All(x =>
        x.ValueKind == JsonValueKind.String ||
        (x.ValueKind == JsonValueKind.Object &&
         x.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(id.GetString()) &&
         x.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String &&
         (!x.TryGetProperty("shortName", out var shortName) || shortName.ValueKind == JsonValueKind.String)));
}
