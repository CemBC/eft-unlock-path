using System.Text.Json;

namespace EftUnlock.Infrastructure.Upstream;

public sealed class SourcePayloadException(string endpoint, string? jsonPath, Exception inner)
    : Exception($"Invalid upstream JSON for {endpoint} at {jsonPath ?? "$"}.", inner)
{
    public string Endpoint { get; } = endpoint;
    public string? JsonPath { get; } = jsonPath;
}

public static class SourceJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true
    };

    public static SourceEnvelope<T> Parse<T>(ReadOnlySpan<byte> json, string endpoint)
    {
        try
        {
            var result = JsonSerializer.Deserialize<SourceEnvelope<T>>(json, Options)
                ?? throw new JsonException("Expected an envelope.");
            if (result.Data is null) throw new JsonException("Expected non-null data.");
            return result;
        }
        catch (JsonException exception)
        {
            throw new SourcePayloadException(endpoint, exception.Path, exception);
        }
    }
}
