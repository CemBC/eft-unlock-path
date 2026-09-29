using System.Data.Common;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using EftUnlock.Infrastructure;
using EftUnlock.Infrastructure.Persistence;
using EftUnlock.Infrastructure.Queries;
using EftUnlock.Infrastructure.Sync;
using EftUnlock.Infrastructure.Upstream;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class AcquisitionPathPerformanceTests
{
    [LocalPostgresFact]
    public async Task CapturedQuestPathUsesBoundedSnapshotReads()
    {
        await using var database = await ItemEndpointTests.QueryDatabase.Create();
        await using (var db = database.Context())
        using (var source = new QuestPresentationTests.CaseHandler())
        using (var client = new HttpClient(source))
        {
            var upstream = new TarkovJsonClient(client, Options.Create(new TarkovJsonOptions()), NullLogger<TarkovJsonClient>.Instance);
            var sync = new SyncService(db, upstream, Options.Create(new SyncOptions
                { MinimumItems = 1, MinimumTasks = 1, MinimumTraders = 1, MinimumCrafts = 0 }), NullLogger<SyncService>.Instance);
            Assert.Equal("Succeeded", (await sync.RunAsync()).Status);
        }
        await using (var db = database.Context())
        using (var source = new QuestPresentationTests.CaseHandler())
        using (var client = new HttpClient(source))
        {
            var upstream = new TarkovJsonClient(client, Options.Create(new TarkovJsonOptions()), NullLogger<TarkovJsonClient>.Instance);
            var sync = new SyncService(db, upstream, Options.Create(new SyncOptions
                { MinimumItems = 1, MinimumTasks = 1, MinimumTraders = 1, MinimumCrafts = 0 }), NullLogger<SyncService>.Instance);
            Assert.Equal("Succeeded", (await sync.RunAsync(GameMode.Pve)).Status);
        }
        long itemId, rewardId, pveItemId, pveRewardId, saleItemId, saleId;
        await using (var db = database.Context())
        {
            var reward = await db.TaskItemRewards.Where(x => x.RewardState == TaskItemRewardState.Start &&
                x.GameMode == GameModes.Regular && db.TaskObjectives.Any(o => o.TaskId == x.TaskId))
                .Select(x => new { x.ItemId, x.Id }).FirstAsync();
            itemId = reward.ItemId;
            rewardId = reward.Id;
            var pveReward = await db.TaskItemRewards.Where(x => x.RewardState == TaskItemRewardState.Start &&
                x.GameMode == GameModes.Pve && db.TaskObjectives.Any(o => o.TaskId == x.TaskId))
                .Select(x => new { x.ItemId, x.Id }).FirstAsync();
            pveItemId = pveReward.ItemId;
            pveRewardId = pveReward.Id;
            var sale = await db.TraderOffers.Where(x => x.GameMode == GameModes.Regular && x.TaskUnlockId != null &&
                x.SourceType == OfferSourceType.MoneySale).Select(x => new { x.Id, x.OfferedItemId }).FirstAsync();
            saleItemId = sale.OfferedItemId;
            saleId = sale.Id;
        }

        var commands = new TimedCommands();
        using var outage = new ItemEndpointTests.OutageHandler();
        await using var app = database.App(outage).WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddDbContext<UnlockDbContext>(options => options.AddInterceptors(commands))));
        using var http = app.CreateClient();
        var url = $"/api/items/{itemId}/acquisition-path?methodId=start:{rewardId}";
        commands.Clear();
        var watch = Stopwatch.StartNew();
        var path = (await http.GetFromJsonAsync<AcquisitionPathResponse>(url))!;
        watch.Stop();
        Assert.NotEmpty(path.Nodes.OfType<AcquisitionQuestGraphNode>());
        Assert.Equal(3, SnapshotCommands(commands)); // version, map/mob load, objective metadata load
        Assert.Single(commands.Sql, x => x.Contains("jsonb_array_elements", StringComparison.Ordinal));
        Console.WriteLine($"PATH_COLD duration_ms={watch.Elapsed.TotalMilliseconds:F1} commands={commands.Sql.Count} " +
            $"snapshots={SnapshotCommands(commands)} objective_ms={ObjectiveDuration(commands):F1}");

        commands.Clear();
        watch.Restart();
        var cached = (await http.GetFromJsonAsync<AcquisitionPathResponse>(url))!;
        watch.Stop();
        Assert.Equal(JsonSerializer.Serialize(path), JsonSerializer.Serialize(cached));
        Assert.Equal(1, SnapshotCommands(commands)); // one shared version check, no JSONB expansion
        Assert.DoesNotContain(commands.Sql, x => x.Contains("jsonb_array_elements", StringComparison.Ordinal));
        Assert.InRange(commands.Sql.Count, 1, 12);
        Console.WriteLine($"PATH_HOT duration_ms={watch.Elapsed.TotalMilliseconds:F1} commands={commands.Sql.Count} " +
            $"snapshots={SnapshotCommands(commands)}");

        var instruction = path.Nodes.OfType<AcquisitionQuestGraphNode>()
            .SelectMany(q => q.Objectives.Select(o => new { q.Quest.TarkovId, o.ObjectiveId, Text = o.Presentation?.Instruction }))
            .First(x => x.Text is not null);
        string descriptionKey;
        await using (var db = database.Context())
        {
            var source = await db.SourceSnapshots.OrderByDescending(x => x.Id)
                .FirstAsync(x => x.Endpoint.EndsWith("/regular/tasks"));
            var locale = await db.SourceSnapshots.OrderByDescending(x => x.Id)
                .FirstAsync(x => x.Endpoint.EndsWith("/regular/tasks_en"));
            var sourceJson = JsonNode.Parse(source.Payload)!;
            descriptionKey = sourceJson["data"]!["tasks"]![instruction.TarkovId]!["objectives"]!.AsArray()
                .First(x => x!["id"]!.GetValue<string>() == instruction.ObjectiveId)!["description"]!.GetValue<string>();
            var updated = JsonNode.Parse(locale.Payload)!;
            updated["data"]![descriptionKey] = "Changed after committed snapshot";
            db.SourceSnapshots.Add(new SourceSnapshot { Endpoint = locale.Endpoint, GameMode = locale.GameMode,
                Locale = locale.Locale, Hash = "changed-task-locale", Payload = updated.ToJsonString(),
                FetchedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }

        commands.Clear();
        var refreshed = (await http.GetFromJsonAsync<AcquisitionPathResponse>(url))!;
        var changed = refreshed.Nodes.OfType<AcquisitionQuestGraphNode>()
            .SelectMany(q => q.Objectives).Single(x => x.ObjectiveId == instruction.ObjectiveId);
        Assert.Equal("Changed after committed snapshot", changed.Presentation!.Instruction);
        Assert.Equal(path.AcquisitionMethod.Id, refreshed.AcquisitionMethod.Id);
        Assert.Equal(path.Edges.Select(x => (x.FromNodeId, x.ToNodeId, x.Type)),
            refreshed.Edges.Select(x => (x.FromNodeId, x.ToNodeId, x.Type)));
        Assert.Equal(2, SnapshotCommands(commands)); // version plus one refresh
        Assert.Single(commands.Sql, x => x.Contains("jsonb_array_elements", StringComparison.Ordinal));

        await using (var db = database.Context())
        {
            var locale = await db.SourceSnapshots.OrderByDescending(x => x.Id)
                .FirstAsync(x => x.Endpoint.EndsWith("/regular/tasks_en"));
            var missing = JsonNode.Parse(locale.Payload)!;
            Assert.True(missing["data"]!.AsObject().Remove(descriptionKey));
            db.SourceSnapshots.Add(new SourceSnapshot { Endpoint = locale.Endpoint, GameMode = locale.GameMode,
                Locale = locale.Locale, Hash = "missing-task-locale-key", Payload = missing.ToJsonString(),
                FetchedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }
        var missingInstruction = (await http.GetFromJsonAsync<AcquisitionPathResponse>(url))!
            .Nodes.OfType<AcquisitionQuestGraphNode>().SelectMany(q => q.Objectives)
            .Single(x => x.ObjectiveId == instruction.ObjectiveId);
        Assert.Null(missingInstruction.Presentation!.Instruction);

        commands.Clear();
        var pve = (await http.GetFromJsonAsync<AcquisitionPathResponse>(
            $"/api/items/{pveItemId}/acquisition-path?methodId=start:{pveRewardId}&gameMode=pve"))!;
        var pveText = pve.Nodes.OfType<AcquisitionQuestGraphNode>()
            .SelectMany(q => q.Objectives).Single(x => x.ObjectiveId == instruction.ObjectiveId).Presentation!.Instruction;
        Assert.Equal(instruction.Text, pveText); // regular locale change cannot leak into PvE
        Assert.Equal(3, SnapshotCommands(commands)); // version plus mode-specific map and objective loads

        commands.Clear();
        var salePath = (await http.GetFromJsonAsync<AcquisitionPathResponse>(
            $"/api/items/{saleItemId}/acquisition-path?methodId=sale:{saleId}"))!;
        Assert.IsType<TraderSaleAcquisition>(salePath.AcquisitionMethod);
        Assert.Single(commands.Sql, x => x.Contains("FROM \"TraderOffers\"", StringComparison.Ordinal));
        Assert.InRange(SnapshotCommands(commands), 0, 1);
        Assert.Equal(0, outage.Calls);
    }

    private static int SnapshotCommands(TimedCommands commands) =>
        commands.Sql.Count(x => x.Contains("\"SourceSnapshots\"", StringComparison.Ordinal));

    private static double ObjectiveDuration(TimedCommands commands) =>
        commands.Sql.Zip(commands.Durations).Single(x => x.First.Contains("jsonb_array_elements", StringComparison.Ordinal))
            .Second.TotalMilliseconds;

    private sealed class TimedCommands : DbCommandInterceptor
    {
        public List<string> Sql { get; } = [];
        public List<TimeSpan> Durations { get; } = [];
        public void Clear() { Sql.Clear(); Durations.Clear(); }
        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            Sql.Add(command.CommandText);
            Durations.Add(eventData.Duration);
            return ValueTask.FromResult(result);
        }
    }
}
