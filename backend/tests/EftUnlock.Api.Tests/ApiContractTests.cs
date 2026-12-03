using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Queries;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Identity;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class ApiContractTests
{
    private const string AdminUsername = "test-owner";
    private static readonly string AdminPasswordHash = new PasswordHasher<AdminOperator>()
        .HashPassword(new AdminOperator(AdminUsername), "test-password-value");

    [Fact]
    public async Task OpenApiDescribesEveryPublicRouteAndResponseWithoutDatabaseAccess()
    {
        await using var app = new WebApplicationFactory<Program>();
        using var http = app.CreateClient();
        var json = await http.GetStringAsync("/openapi/v1.json");
        await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "openapi-v1.json"), json);
        var document = JsonNode.Parse(json)!;
        Assert.StartsWith("3.", document["openapi"]!.GetValue<string>());
        var paths = document["paths"]!.AsObject();
        Assert.Equal(new[] { "/api/features", "/api/items", "/api/items/{itemId}/acquisition-methods", "/api/items/{itemId}/acquisition-path", "/api/items/{itemId}/unlock-options", "/api/items/{itemId}/unlock-path", "/api/items/browser", "/api/seasonal-questline", "/health/live", "/health/ready" }, paths.Select(x => x.Key).Order());
        Assert.DoesNotContain(paths.Select(x => x.Key), path => path.StartsWith("/api/admin", StringComparison.Ordinal) || path.StartsWith("/api/internal", StringComparison.Ordinal));
        foreach (var path in paths.Where(x => x.Key.StartsWith("/api/items", StringComparison.Ordinal)))
        {
            var operation = path.Value!["get"]!;
            Assert.NotNull(operation["operationId"]);
            Assert.NotNull(operation["responses"]!["200"]!["content"]);
            if (path.Key.StartsWith("/api/"))
                foreach (var status in new[] { "400", "500", "503" })
                    Assert.NotNull(operation["responses"]![status]!["content"]!["application/problem+json"]!["schema"]);
        }
        Assert.NotNull(paths["/health/ready"]!["get"]!["responses"]!["503"]);
        var search = paths["/api/items"]!["get"]!["parameters"]!.AsArray();
        Assert.False(search.Single(x => x!["name"]!.GetValue<string>() == "search")!["required"]?.GetValue<bool>() ?? false);
        Assert.Equal(50, search.Single(x => x!["name"]!.GetValue<string>() == "limit")!["schema"]!["maximum"]!.GetValue<int>());
        var browser = paths["/api/items/browser"]!["get"]!["parameters"]!.AsArray();
        Assert.True(browser.Single(x => x!["name"]!.GetValue<string>() == "category")!["required"]!.GetValue<bool>());
        Assert.Equal(1000, browser.Single(x => x!["name"]!.GetValue<string>() == "page")!["schema"]!["maximum"]!.GetValue<int>());
        Assert.Equal("number", browser.Single(x => x!["name"]!.GetValue<string>() == "minDamage")!["schema"]!["type"]!.GetValue<string>());
        var graph = paths["/api/items/{itemId}/unlock-path"]!["get"]!;
        Assert.NotNull(graph["responses"]!["404"]);
        Assert.False(graph["parameters"]!.AsArray().Single(x => x!["name"]!.GetValue<string>() == "offerId")!["required"]?.GetValue<bool>() ?? false);
        var acquisitionGraph = paths["/api/items/{itemId}/acquisition-path"]!["get"]!;
        var methodParameter = acquisitionGraph["parameters"]!.AsArray().Single(x => x!["name"]!.GetValue<string>() == "methodId")!;
        Assert.True(methodParameter["required"]!.GetValue<bool>());
        Assert.Contains("sale|finish|start", methodParameter["schema"]!["pattern"]!.GetValue<string>());
        var schemas = document["components"]!["schemas"]!.AsObject();
        Assert.DoesNotContain(schemas.Select(x => x.Key), name => name.StartsWith("Admin", StringComparison.Ordinal) ||
            name.StartsWith("SeasonalWiki", StringComparison.Ordinal) || name.StartsWith("SeasonalEditor", StringComparison.Ordinal) ||
            name == "SeasonalQuestlineToggleRequest");
        Assert.DoesNotContain("TraderOffer", schemas.Select(x => x.Key));
        Assert.DoesNotContain("QuestTask", schemas.Select(x => x.Key));
        Assert.Equal(new[] { "MoneySale", "Barter" }, schemas["UnlockOption"]!["properties"]!["sourceType"]!["enum"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Contains("externalOfferId", schemas["UnlockOption"]!["required"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Contains("hasAdditionalGates", schemas["AdditionalRequirements"]!["required"]!.AsArray().Select(x => x!.GetValue<string>()));
        var acquisitions = schemas["AcquisitionMethod"]!;
        Assert.Equal("type", acquisitions["discriminator"]!["propertyName"]!.GetValue<string>());
        Assert.Equal(5, acquisitions["anyOf"]!.AsArray().Count);
        Assert.Equal("^((sale|finish|start):[1-9][0-9]*|(barter|craft):.+)$",
            schemas["AcquisitionMethodTraderSaleAcquisition"]!["properties"]!["id"]!["pattern"]!.GetValue<string>());
        Assert.Contains(schemas["AcquisitionMethodTraderSaleAcquisition"]!["properties"]!["taskUnlock"]!["oneOf"]!.AsArray(),
            x => x?["type"]?.GetValue<string>() == "null");
        Assert.NotNull(schemas["AcquisitionMethodTraderSaleAcquisition"]!["properties"]!["producedItem"]!["$ref"]);
        Assert.Equal(new[] { "Direct", "AssembledPreset" },
            schemas["AcquisitionMethodTraderSaleAcquisition"]!["properties"]!["selectedItemRelation"]!["enum"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.NotNull(schemas["AcquisitionMethodQuestCompletionRewardAcquisition"]!["properties"]!["sourceTask"]!["$ref"]);
        Assert.Contains("gameEditions", schemas["AcquisitionMethodCraftAcquisition"]!["required"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal("nodeType", schemas["AcquisitionGraphNode"]!["discriminator"]!["propertyName"]!.GetValue<string>());
        Assert.Equal(5, schemas["AcquisitionGraphNode"]!["anyOf"]!.AsArray().Count);
        Assert.NotNull(schemas["TaskObjectiveSummary"]!["properties"]!["presentation"]);
        Assert.NotNull(schemas["ObjectivePresentation"]!["properties"]!["weaponModGroups"]);
        Assert.NotNull(schemas["ObjectivePresentation"]!["properties"]!["instruction"]);
        Assert.NotNull(schemas["QuestRequirementSummary"]!["properties"]!["additionalGates"]);
        Assert.Contains("resolved", schemas["PresentedGate"]!["required"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Contains("startItems", schemas["AcquisitionGraphNodeAcquisitionQuestGraphNode"]!["required"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal(new[] { "AcquisitionProducesItem", "QuestPrerequisite", "QuestProvidesStartItem", "QuestRewardsItem", "QuestUnlocksAcquisition" },
            schemas["AcquisitionGraphEdge"]!["properties"]!["type"]!["enum"]!.AsArray().Select(x => x!.GetValue<string>()).Order());
        Assert.Contains("acquisitionMethodCount", schemas["ItemSearchEntry"]!["required"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Contains("questPathCount", schemas["ItemSearchEntry"]!["required"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal("integer", schemas["QuestGraphNode"]!["properties"]!["dependencyDepth"]!["type"]!.GetValue<string>());
        Assert.Contains("null", schemas["UnlockOption"]!["properties"]!["externalOfferId"]!["type"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Contains(schemas["UnlockOption"]!["properties"]!["currencyItem"]!["oneOf"]!.AsArray(), x => x?["type"]?.GetValue<string>() == "null");
        Assert.Equal(new[] { "code", "status", "title", "type" }, schemas["PublicApiProblem"]!["required"]!.AsArray().Select(x => x!.GetValue<string>()).Order());
        ValidateReferences(document, document);
    }

    [Fact]
    public async Task OpenApiUsesTheConfiguredCanonicalHttpsServerOrigin()
    {
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["PublicOpenApi:ServerUrl"] = "https://api.example.test/" })));
        using var http = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("http://localhost") });
        var document = JsonNode.Parse(await http.GetStringAsync("/openapi/v1.json"))!;

        Assert.Equal("https://api.example.test/", document["servers"]![0]!["url"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task UnexpectedFailuresAreSanitizedInEveryEnvironment(string environment)
    {
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "Host=localhost;Database=unused;Username=unused;Password=unused",
                ["AllowedHosts"] = "localhost",
                ["AdminSync:Enabled"] = "true",
                ["AdminSync:Token"] = "test-token-with-at-least-32-characters",
                ["AdminAuth:Enabled"] = "true", ["AdminAuth:Username"] = AdminUsername,
                ["AdminAuth:PasswordHash"] = AdminPasswordHash,
                ["AdminAuth:SessionSecret"] = "test-session-secret-with-at-least-thirty-two-bytes",
                ["SchedulerOidc:Audience"] = "https://api.eftunlockpath.com/api/internal/scheduled-sync",
                ["SchedulerOidc:ServiceAccountEmail"] = "test-scheduler@example.iam.gserviceaccount.com",
                ["SchedulerOidc:Subject"] = "123456789012345678901",
                ["SyncSchedule:Enabled"] = "false",
                ["Proxy:RedirectHttps"] = "false"
            }));
            builder.ConfigureServices(services => services.AddScoped<UnlockDbContext>(_ => throw new InvalidOperationException("Password=secret; SELECT * FROM private; stack-trace; raw-upstream-payload")));
        });
        using var http = app.CreateClient();
        var problem = await Error(http, "/api/items?search=case", HttpStatusCode.InternalServerError, "internal_error");
        Assert.Equal("An unexpected error occurred", problem["title"]!.GetValue<string>());
        Assert.Equal("Healthy", await http.GetStringAsync("/health/live"));
        Assert.NotNull(await http.GetStringAsync("/openapi/v1.json"));
    }

    [Fact]
    public async Task CorsAllowsCredentialsOnlyForConfiguredOrigins()
    {
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Cors:AllowedOrigins:0"] = "http://localhost:5173" })));
        using var http = app.CreateClient();
        foreach (var origin in new[] { "http://localhost:5173", "https://unapproved.invalid" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, "/api/items");
            request.Headers.Add("Origin", origin); request.Headers.Add("Access-Control-Request-Method", "GET");
            using var response = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal(origin == "http://localhost:5173", response.Headers.Contains("Access-Control-Allow-Origin"));
            Assert.Equal(origin == "http://localhost:5173", response.Headers.Contains("Access-Control-Allow-Credentials"));
        }
    }

    [Fact]
    public async Task CorsDefaultsToNoCrossOriginAccess()
    {
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.UseEnvironment("Staging"));
        using var http = app.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("Origin", "http://localhost:5173");
        using var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [LocalPostgresFact]
    public async Task ErrorCodesIdentifiersAndMetadataMatchPublicContract()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        await database.Import();
        using var outage = new ItemEndpointTests.OutageHandler();
        await using var app = database.App(outage);
        using var http = app.CreateClient();
        var readiness = await http.GetFromJsonAsync<ReadinessResponse>("/health/ready");
        Assert.NotNull(readiness); Assert.True(readiness.DatabaseAvailable); Assert.True(readiness.DataReady); Assert.NotNull(readiness.LastSuccessfulSyncAt);
        Assert.Equal(0, outage.Calls);
        var item = (await http.GetFromJsonAsync<ItemSearchResponse>("/api/items?search=Synthetic%20translation%200010"))!.Items[0];
        var url = $"/api/items/{item.Id}";
        var options = (await http.GetFromJsonAsync<UnlockOptionsResponse>(url + "/unlock-options"))!;
        Assert.Equal(item.QuestGatedUnlockCount, options.UnlockOptions.Count);
        foreach (var option in options.UnlockOptions)
        {
            var response = (await http.GetFromJsonAsync<UnlockPathResponse>(url + "/unlock-path?offerId=" + option.OfferId))!;
            Assert.Equal(option.OfferId, response.Offer.Id); Assert.Equal(option.SourceType, response.Offer.SourceType);
            Assert.Equal(option.ExternalOfferId, response.Offer.ExternalOfferId);
            Assert.Equal(option.UnlockTask.Id, response.UnlockTask.Id);
            Assert.Empty(response.Graph.Edges);
            Assert.True(response.Graph.Metadata.HasAdditionalGates);
            Assert.Equal(0, response.Graph.Metadata.SkippedCycleEdgeCount);
            if (option.SourceType == "MoneySale") Assert.Null(response.Offer.ExternalOfferId);
            else Assert.NotNull(response.Offer.ExternalOfferId);
        }
        var money = options.UnlockOptions.Single(x => x.SourceType == "MoneySale");
        await using (var db = database.Context())
        {
            var taskId = long.Parse(money.UnlockTask.Id);
            db.TaskPrerequisites.Add(new() { TaskId = taskId, RequiredTaskId = taskId, RequiredStatuses = ["active"] });
            await db.SaveChangesAsync();
        }
        var cycleJson = await http.GetStringAsync(url + "/unlock-path?offerId=" + money.OfferId);
        var cycle = JsonNode.Parse(cycleJson)!;
        Assert.Equal(1, cycle["graph"]!["metadata"]!["skippedCycleEdgeCount"]!.GetValue<int>());
        Assert.True(cycle["graph"]!["metadata"]!["isPartial"]!.GetValue<bool>());
        Assert.Empty(cycle["graph"]!["edges"]!.AsArray());
        Assert.Null(cycle["offer"]!["externalOfferId"]);
        Assert.Contains("\"externalOfferId\":null", cycleJson);
        Assert.Equal(cycleJson, await http.GetStringAsync(url + "/unlock-path?offerId=" + money.OfferId));
        Assert.Equal(await http.GetStringAsync("/api/items"), await http.GetStringAsync("/api/items?search=%20"));
        await Error(http, "/api/items?search=" + new string('a', 101), HttpStatusCode.BadRequest, "invalid_search");
        foreach (var limit in new[] { "0", "51", "bad", "99999999999" })
            await Error(http, "/api/items?search=case&limit=" + limit, HttpStatusCode.BadRequest, "invalid_limit");
        await Error(http, "/api/items?search=case&limit=1&limit=2", HttpStatusCode.BadRequest, "invalid_limit");
        await Error(http, "/api/items/bad/unlock-options", HttpStatusCode.BadRequest, "invalid_item_id");
        await Error(http, "/api/items/9223372036854775807/unlock-options", HttpStatusCode.NotFound, "item_not_found");
        await Error(http, url + "/unlock-path?offerId=9223372036854775807", HttpStatusCode.NotFound, "unlock_option_not_found");
        await Error(http, url + "/unlock-path?offerId=bad", HttpStatusCode.BadRequest, "invalid_offer_id");
        await Error(http, url + "/unlock-path", HttpStatusCode.BadRequest, "offer_selection_required");
        await Error(http, "/not-a-route", HttpStatusCode.NotFound, "route_not_found");
        Assert.Equal("Healthy", await http.GetStringAsync("/health/live"));
        Assert.Equal(0, outage.Calls);
    }

    private static async Task<JsonNode> Error(HttpClient http, string url, HttpStatusCode status, string code)
    {
        using var response = await http.GetAsync(url);
        Assert.Equal(status, response.StatusCode); Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal(new[] { "code", "status", "title", "type" }, problem.AsObject().Select(x => x.Key).Order());
        Assert.Equal("about:blank", problem["type"]!.GetValue<string>()); Assert.Equal((int)status, problem["status"]!.GetValue<int>());
        Assert.Equal(code, problem["code"]!.GetValue<string>());
        Assert.DoesNotContain("secret", problem.ToJsonString()); Assert.DoesNotContain("SELECT", problem.ToJsonString());
        return problem;
    }
    private static void ValidateReferences(JsonNode node, JsonNode document)
    {
        if (node is JsonObject obj)
        {
            if (obj["$ref"] is JsonValue reference)
            {
                var path = reference.GetValue<string>(); Assert.StartsWith("#/", path);
                JsonNode? target = document;
                foreach (var segment in path[2..].Split('/')) target = target?[segment.Replace("~1", "/").Replace("~0", "~")];
                Assert.NotNull(target);
            }
            foreach (var value in obj.Select(x => x.Value).OfType<JsonNode>()) ValidateReferences(value, document);
        }
        else if (node is JsonArray array) foreach (var value in array.OfType<JsonNode>()) ValidateReferences(value, document);
    }
}
