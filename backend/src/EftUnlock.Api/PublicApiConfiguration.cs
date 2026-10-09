using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using EftUnlock.Infrastructure.Queries;
using Microsoft.OpenApi;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace EftUnlock.Api;

public static class PublicApiConfiguration
{
    public const string PublicRateLimitPolicy = "public-reads";
    public const string ExpensiveRateLimitPolicy = "expensive-reads";
    public const string AdminRateLimitPolicy = "admin-sync";
    public const string AdminSeasonalRateLimitPolicy = "admin-seasonal";

    public static void AddPublicApi(this WebApplicationBuilder builder)
    {
        var openApiServerUrl = builder.Configuration["PublicOpenApi:ServerUrl"]?.Trim().TrimEnd('/');
        if (!string.IsNullOrEmpty(openApiServerUrl) &&
            (!Uri.TryCreate(openApiServerUrl, UriKind.Absolute, out var openApiServer) ||
             openApiServer.Scheme != Uri.UriSchemeHttps || openApiServer.UserInfo.Length != 0 ||
             openApiServer.Query.Length != 0 || openApiServer.Fragment.Length != 0 || openApiServer.AbsolutePath != "/"))
            throw new InvalidOperationException("PublicOpenApi:ServerUrl must be an HTTPS origin without credentials, path, query, or fragment.");
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        });
        builder.Services.AddOptions<ApiRateLimitOptions>().Bind(builder.Configuration.GetSection("RateLimits"))
            .Validate(x => x.IsValid(), "Invalid RateLimits configuration.").ValidateOnStart();
        builder.Services.AddRateLimiter(options =>
        {
            var limits = builder.Configuration.GetSection("RateLimits").Get<ApiRateLimitOptions>() ?? new();
            var identityOptions = builder.Configuration.GetSection("TrustedClientIdentity").Get<TrustedClientIdentityOptions>() ?? new();
            var identity = identityOptions.IsValid() ? new TrustedClientIdentity(identityOptions) : null;
            if (builder.Environment.IsProduction() && identity is null)
                throw new InvalidOperationException("TrustedClientIdentity requires an exact Host and forwarding-rule IP in production.");
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, token) =>
            {
                if (!context.HttpContext.Response.HasStarted)
                {
                    if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                        context.HttpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var seasonalAdmin = context.HttpContext.Request.Path.StartsWithSegments("/api/admin/seasonal-wiki");
                    await ApiErrors.Problem(429,
                        seasonalAdmin ? "seasonal_admin_rate_limit_exceeded" : "rate_limit_exceeded",
                        seasonalAdmin ? "Seasonal admin request rate limit reached" : "Too many requests").ExecuteAsync(context.HttpContext);
                }
            };
            options.AddPolicy(PublicRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context, identity),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.PublicPermitLimit, Window = limits.PublicWindow, QueueLimit = 0 }));
            options.AddPolicy(ExpensiveRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context, identity),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.ExpensivePermitLimit, Window = limits.ExpensiveWindow, QueueLimit = 0 }));
            options.AddPolicy(AdminRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context, identity),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.AdminPermitLimit, Window = limits.AdminWindow, QueueLimit = 0 }));
            options.AddPolicy(AdminSeasonalRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context, identity),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.AdminSeasonalPermitLimit, Window = limits.AdminSeasonalWindow, QueueLimit = 0 }));
        });
        builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
        {
            var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
            if (builder.Environment.IsDevelopment()) origins = [.. origins, "http://localhost:5173"];
            if (origins.Any(origin => !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.AbsolutePath != "/" || origin.Contains('*')))
                throw new InvalidOperationException("Cors:AllowedOrigins must contain explicit HTTP(S) origins without credentials, paths, queries, or wildcards.");
            if (origins.Length > 0) policy.WithOrigins(origins.Select(x => x.TrimEnd('/')).ToArray());
            policy.WithMethods("GET", "POST", "PUT").WithHeaders("Accept", "Content-Type", AdminAuthentication.AntiforgeryHeader)
                .AllowCredentials();
        }));
        builder.Services.AddOpenApi("v1", options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new() { Title = "EFT Unlock Path", Version = "v1", Description = "Local regular-mode item acquisition and quest-path API. Additional gates and acquisition costs are not prerequisite edges." };
                return Task.CompletedTask;
            });
            options.AddSchemaTransformer((schema, context, _) =>
            {
                // All response properties are emitted, including explicit nulls and computed flags.
                if (context.JsonTypeInfo.Type.Namespace == "EftUnlock.Infrastructure.Queries" || context.JsonTypeInfo.Type == typeof(PublicApiProblem))
                    if (schema.Properties is not null) schema.Required = schema.Properties.Keys.ToHashSet();
                if (context.JsonPropertyInfo?.Name == "sourceType")
                    schema.Enum = [JsonValue.Create("MoneySale"), JsonValue.Create("Barter")];
                if (context.JsonPropertyInfo?.Name == "rewardState")
                    schema.Enum = [JsonValue.Create("Finish"), JsonValue.Create("Start")];
                if (context.JsonPropertyInfo?.Name == "selectedItemRelation")
                    schema.Enum = [JsonValue.Create("Direct"), JsonValue.Create("AssembledPreset")];
                var propertyInfo = context.JsonPropertyInfo?.AttributeProvider as System.Reflection.PropertyInfo;
                if (context.JsonPropertyInfo?.Name == "type" && propertyInfo?.DeclaringType == typeof(AcquisitionGraphEdge))
                    schema.Enum = [JsonValue.Create("QuestPrerequisite"), JsonValue.Create("QuestUnlocksAcquisition"),
                        JsonValue.Create("AcquisitionProducesItem"), JsonValue.Create("QuestRewardsItem"),
                        JsonValue.Create("QuestProvidesStartItem")];
                var acquisitionId = context.JsonPropertyInfo?.Name == "id" &&
                    propertyInfo?.DeclaringType is not null && typeof(AcquisitionMethod).IsAssignableFrom(propertyInfo.DeclaringType);
                var graphNodeId = context.JsonPropertyInfo?.Name == "id" && propertyInfo?.DeclaringType is not null &&
                    typeof(AcquisitionGraphNode).IsAssignableFrom(propertyInfo.DeclaringType);
                var graphEdgeId = context.JsonPropertyInfo?.Name == "id" && propertyInfo?.DeclaringType == typeof(AcquisitionGraphEdge);
                if (acquisitionId)
                {
                    schema.Pattern = "^((sale|finish|start):[1-9][0-9]*|(barter|craft):.+)$";
                    schema.Description = "Opaque acquisition reference. Barter and craft suffixes are upstream IDs; sale and reward references are scoped to the current persisted snapshot.";
                }
                else if (graphNodeId)
                { schema.Pattern = "^(item|quest|acquisition):.+$"; schema.Description = "Deterministic response-scoped graph node ID."; }
                else if (graphEdgeId)
                { schema.Pattern = "^(quest-prerequisite|quest-unlocks-acquisition|acquisition-produces-item|quest-rewards-item|quest-provides-start-item):.+$"; schema.Description = "Deterministic semantic graph edge ID."; }
                else if (context.JsonPropertyInfo?.Name is "id" or "offerId" or "fromTaskId" or "toTaskId")
                { schema.Pattern = "^[1-9][0-9]*$"; schema.Description = "Positive decimal string of the persisted internal ID (Int64)."; }
                if (context.JsonPropertyInfo?.Name is "fromNodeId" or "toNodeId")
                { schema.Pattern = "^(item|quest|acquisition):.+$"; schema.Description = "Graph node ID in this response."; }
                return Task.CompletedTask;
            });
            options.AddOperationTransformer((operation, _, _) =>
            {
                var itemBrowser = operation.OperationId == "BrowseItems";
                foreach (var parameter in operation.Parameters ?? [])
                {
                    if (parameter is not OpenApiParameter mutable) continue;
                    switch (parameter.Name)
                    {
                        case "search":
                            mutable.Required = false;
                            mutable.Description = itemBrowser
                                ? "Optional name/short-name substring search within the selected browser category, at most 100 characters."
                                : "Optional token-aware item-name search, at most 100 characters and 12 distinct normalized tokens. Empty or whitespace search browses alphabetically.";
                            mutable.Schema = new OpenApiSchema { Type = JsonSchemaType.String };
                            break;
                        case "limit":
                            mutable.Description = "Legacy page-size name, 1-50; default 20. Cannot be combined with pageSize.";
                            mutable.Schema = new OpenApiSchema { Type = JsonSchemaType.Integer, Minimum = "1", Maximum = "50", Default = JsonValue.Create(20) };
                            break;
                        case "pageSize":
                            mutable.Description = itemBrowser
                                ? "Card page size, 1-50; default 20. Ignored by comparison categories."
                                : "Page size, 1-50; default 20. Cannot be combined with limit.";
                            mutable.Schema = new OpenApiSchema { Type = JsonSchemaType.Integer, Minimum = "1", Maximum = "50", Default = JsonValue.Create(20) };
                            break;
                        case "page":
                            mutable.Description = itemBrowser
                                ? "One-based card page number, 1-1000; default 1. Ignored by comparison categories."
                                : "One-based page number, 1-100; default 1.";
                            mutable.Schema = new OpenApiSchema { Type = JsonSchemaType.Integer, Minimum = "1", Maximum = itemBrowser ? "1000" : "100", Default = JsonValue.Create(1) };
                            break;
                        case "category" when itemBrowser:
                            mutable.Required = true;
                            mutable.Description = "Item Browser category.";
                            mutable.Schema = new OpenApiSchema { Type = JsonSchemaType.String,
                                Enum = ItemBrowserQueryService.Categories.Order().Select(x => (JsonNode)JsonValue.Create(x)).ToList() };
                            break;
                        case "direction" when itemBrowser:
                            mutable.Schema = new OpenApiSchema { Type = JsonSchemaType.String,
                                Enum = [JsonValue.Create("asc"), JsonValue.Create("desc")], Default = JsonValue.Create("asc") };
                            break;
                        case "sort" when itemBrowser:
                            mutable.Schema = new OpenApiSchema { Type = JsonSchemaType.String,
                                Enum = ItemBrowserQueryService.Sorts.Order().Select(x => (JsonNode)JsonValue.Create(x)).ToList(), Default = JsonValue.Create("name") };
                            break;
                        case "minArmorClass" or "maxArmorClass" when itemBrowser:
                            mutable.Schema = new OpenApiSchema { Type = JsonSchemaType.Integer };
                            break;
                        case "minDamage" or "maxDamage" or "minPenetration" or "maxPenetration" or
                            "minArmorDamage" or "maxArmorDamage" or "minVelocity" or "maxVelocity" or
                            "minWeight" or "maxWeight" or "minCapacity" or "maxCapacity" when itemBrowser:
                            mutable.Schema = new OpenApiSchema { Type = JsonSchemaType.Number };
                            break;
                        case "methodId":
                            mutable.Required = true;
                            mutable.Description = "Acquisition method ID returned by acquisition-methods.";
                            mutable.Schema = new OpenApiSchema { Type = JsonSchemaType.String,
                                Pattern = "^((sale|finish|start):[1-9][0-9]*|(barter|craft):.+)$" };
                            break;
                        case "itemId": case "offerId":
                            mutable.Description = parameter.Name == "offerId" ? "Persisted option ID from unlock-options. Required only when multiple options exist." : "Persisted positive item ID returned by search.";
                            mutable.Schema = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^0*[1-9][0-9]*$", Description = "Positive Int64 decimal string; zero and overflow are rejected." };
                            break;
                    }
                }
                return Task.CompletedTask;
            });
        });
    }

    private static string ClientKey(HttpContext context, TrustedClientIdentity? identity)
    {
        if (identity is not null) return identity.PartitionKey(context);
        var address = context.Connection.RemoteIpAddress;
        return (address?.IsIPv4MappedToIPv6 == true ? address.MapToIPv4() : address)?.ToString() ?? "unknown";
    }
}
