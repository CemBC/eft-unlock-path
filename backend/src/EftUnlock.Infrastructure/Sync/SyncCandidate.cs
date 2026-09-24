using System.Security.Cryptography;
using System.Text.Json;
using EftUnlock.Infrastructure.Upstream;

namespace EftUnlock.Infrastructure.Sync;

public static class SyncCandidate
{
    public static string CanonicalHash(string json)
    {
        using var document = JsonDocument.Parse(json);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) Write(document.RootElement, writer);
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }

    private static void Write(JsonElement element, Utf8JsonWriter writer)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            writer.WriteStartObject();
            foreach (var property in element.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal))
            { writer.WritePropertyName(property.Name); Write(property.Value, writer); }
            writer.WriteEndObject();
        }
        else if (element.ValueKind == JsonValueKind.Array)
        { writer.WriteStartArray(); foreach (var value in element.EnumerateArray()) Write(value, writer); writer.WriteEndArray(); }
        else element.WriteTo(writer);
    }

    public static ImportData Prepare(ImportResult result)
    {
        if (!result.IsValid || result.Diagnostics.Any(x => x.Severity == DiagnosticSeverity.Error))
        {
            var errors = result.Diagnostics.Where(x => x.Severity == DiagnosticSeverity.Error).ToArray();
            var details = errors.Take(5).Select(x => $"{x.Code} at {x.Path}" +
                (x.Code == "Malformed" ? $": {x.Message}" : ""));
            throw new InvalidDataException($"Mapper rejected candidate ({errors.Length} errors): " +
                string.Join("; ", details) + (errors.Length > 5 ? $"; and {errors.Length - 5} more" : ""));
        }
        var data = result.Data!;
        if (!GameModes.TryParse(data.GameMode, out var parsedMode) || parsedMode.ToSourceValue() != data.GameMode ||
            data.Items.Count == 0 || data.Tasks.Count == 0 || data.Traders.Count == 0)
            throw new InvalidDataException("Incomplete or unsupported replacement candidate.");
        var requirements = data.TaskTraderRequirements.GroupBy(TraderRequirementKey).Select(group =>
        {
            if (group.Distinct().Count() != 1) throw new InvalidDataException("Conflicting trader requirement identity.");
            return group.First();
        }).ToArray();
        var offers = data.TraderOffers.Where(x => x.SourceType == ImportOfferType.MoneySale).ToList();
        offers.AddRange(data.TraderOffers.Where(x => x.SourceType == ImportOfferType.Barter)
            .GroupBy(x => x.ExternalOfferId, StringComparer.Ordinal).Select(x => x.First()));
        return data with { TaskTraderRequirements = requirements, TraderOffers = offers };
    }

    public static object TraderRequirementKey(ImportTraderRequirement x) => x.SourceRequirementId is not null
        ? (object)(x.TaskId, x.SourceRequirementId)
        : (x.TaskId, x.TraderId, x.RequirementType, x.CompareMethod, x.Value);
}
