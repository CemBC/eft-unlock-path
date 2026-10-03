using System.Globalization;
using System.Text.Json;

namespace EftUnlock.Infrastructure.Upstream;

internal sealed record ItemBrowserEffectFact(
    string Name,
    decimal? Value,
    bool Percent,
    decimal? DurationSeconds,
    decimal? DelaySeconds,
    decimal? Chance);

internal static class ItemBrowserEffectCodec
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string Encode(ItemBrowserEffectFact effect) => JsonSerializer.Serialize(effect, JsonOptions);

    public static ItemBrowserEffectFact Decode(string value)
    {
        if (value.StartsWith('{'))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<ItemBrowserEffectFact>(value, JsonOptions);
                if (parsed is not null && parsed.Name.Length > 0) return parsed;
            }
            catch (JsonException)
            {
                // Decode the previous display-only representation during rolling deployment.
            }
        }

        var parts = value.Split(" · ", StringSplitOptions.TrimEntries);
        var number = parts.Length > 1 ? parts[1] : null;
        var percent = number?.EndsWith('%') == true;
        var numeric = percent ? number![..^1] : number;
        return new(parts.FirstOrDefault() ?? "Effect", Decimal(numeric), percent,
            parts.Length > 2 ? Seconds(parts[2]) : null,
            parts.Length > 3 && parts[3].StartsWith("after ", StringComparison.Ordinal)
                ? Seconds(parts[3][6..]) : null,
            null);
    }

    public static string Display(ItemBrowserEffectFact effect) => string.Join(" · ", new[]
    {
        effect.Name,
        effect.Value is null ? null : $"{effect.Value.Value.ToString(CultureInfo.InvariantCulture)}{(effect.Percent ? "%" : "")}",
        effect.DurationSeconds is null ? null : $"{effect.DurationSeconds.Value.ToString(CultureInfo.InvariantCulture)}s",
        effect.DelaySeconds is null or 0 ? null : $"after {effect.DelaySeconds.Value.ToString(CultureInfo.InvariantCulture)}s",
        effect.Chance is null or 1 ? null : $"{effect.Chance.Value.ToString(CultureInfo.InvariantCulture)} chance"
    }.Where(x => x is not null));

    private static decimal? Seconds(string value) => Decimal(value.EndsWith('s') ? value[..^1] : value);
    private static decimal? Decimal(string? value) => decimal.TryParse(value, NumberStyles.Number,
        CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
}
