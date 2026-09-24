using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using EftUnlock.Infrastructure.Upstream;
using EftUnlock.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EftUnlock.Api.Tests;

public sealed class TarkovJsonClientTests
{
    [Theory]
    [InlineData(GameMode.RegularPvp, "regular")]
    [InlineData(GameMode.SeasonalPvp, "pvp-season")]
    [InlineData(GameMode.Pve, "pve")]
    public async Task FetchesTheRequestedCanonicalMode(GameMode mode, string sourceValue)
    {
        using var http = new HttpClient(new Handler((request, _) =>
        {
            Assert.Equal($"/{sourceValue}/items_en", request.RequestUri!.AbsolutePath);
            return Task.FromResult(Ok("items-en.json"));
        }));

        var result = await Client(http).GetItemsEnglishAsync(mode);

        Assert.Equal(sourceValue, result.GameMode);
        Assert.EndsWith($"/{sourceValue}/items_en", result.Capture!.Endpoint, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TwelveMethodsUseConfiguredBaseAndRegularPathsWithRealFixtureShapes()
    {
        var paths = new List<string>();
        var files = new Dictionary<string, string>
        {
            ["tasks"] = "tasks-base.json", ["tasks_en"] = "tasks-en.json",
            ["items"] = "items-base.json", ["items_en"] = "items-en.json",
            ["traders"] = "traders-base.json", ["traders_en"] = "traders-en.json", ["barters"] = "barters-base.json",
            ["crafts"] = "acquisition-redesign/craft-no-quest.json", ["hideout"] = "acquisition-redesign/hideout-stations.json",
            ["hideout_en"] = "acquisition-redesign/hideout-en.json",
            ["maps"] = "quest-semantics/maps.json", ["maps_en"] = "quest-semantics/maps-en.json"
        };
        using var http = new HttpClient(new Handler((request, _) =>
        {
            Assert.Equal("fixture.invalid", request.RequestUri!.Host);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.StartsWith("/mirror/regular/", request.RequestUri.AbsolutePath);
            paths.Add(request.RequestUri.AbsolutePath);
            return Task.FromResult(Ok(files[request.RequestUri.Segments.Last()]));
        }));
        var client = Client(http, new() { BaseUrl = "https://fixture.invalid/mirror" });
        var sources = new ImportSources(await client.GetTasksAsync(), await client.GetTasksEnglishAsync(),
            await client.GetItemsAsync(), await client.GetItemsEnglishAsync(), await client.GetTradersAsync(),
            await client.GetTradersEnglishAsync(), await client.GetBartersAsync(), await client.GetCraftsAsync(),
            await client.GetHideoutAsync(), await client.GetHideoutEnglishAsync());
        await client.GetMapsAsync();
        await client.GetMapsEnglishAsync();
        Assert.Equal(12, paths.Distinct().Count());
        Assert.NotNull(sources.Items.Capture);
        Assert.Equal("https://fixture.invalid/mirror/regular/items", sources.Items.Capture.Endpoint);
        Assert.Equal(System.Text.Encoding.UTF8.GetString(UpstreamFixtures.Read("items-base.json")), sources.Items.Capture.Payload);
        Assert.InRange(sources.Items.Capture.FetchedAt, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow);
    }

    [Theory]
    [InlineData(408)]
    [InlineData(429)]
    [InlineData(503)]
    public async Task TransientHttpFailureRetriesThenSucceeds(int status)
    {
        var calls = 0;
        using var http = new HttpClient(new Handler((_, _) => Task.FromResult(++calls < 3
            ? new HttpResponseMessage((HttpStatusCode)status) : Ok("tasks-en.json"))));
        var result = await Client(http).GetTasksEnglishAsync();
        Assert.Equal(3, calls);
        Assert.Equal("regular", result.GameMode);
    }

    [Fact]
    public async Task TransportFailuresHaveBoundedRetries()
    {
        var calls = 0;
        using var http = new HttpClient(new Handler((_, _) =>
        {
            calls++;
            throw new HttpRequestException("Simulated network outage");
        }));
        var exception = await Assert.ThrowsAsync<UpstreamRequestException>(() => Client(http).GetItemsAsync());
        Assert.Equal(3, calls);
        Assert.Equal(UpstreamFailure.Transport, exception.Failure);
        Assert.Equal("regular/items", exception.Endpoint);
    }

    [Theory]
    [InlineData(404, 1)]
    [InlineData(503, 3)]
    public async Task HttpErrorsExposeStatusAndDoNotRetryPermanentFailures(int status, int expectedCalls)
    {
        var calls = 0;
        using var http = new HttpClient(new Handler((_, _) =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status));
        }));
        var exception = await Assert.ThrowsAsync<UpstreamRequestException>(() => Client(http).GetBartersAsync());
        Assert.Equal(expectedCalls, calls);
        Assert.Equal((HttpStatusCode)status, exception.StatusCode);
        Assert.Equal(UpstreamFailure.Http, exception.Failure);
    }

    [Fact]
    public async Task MalformedJsonIsNotRetried()
    {
        var calls = 0;
        using var http = new HttpClient(new Handler((_, _) =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{broken") });
        }));
        await Assert.ThrowsAsync<SourcePayloadException>(() => Client(http).GetTasksAsync());
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task CurrentTasksShapeMayOmitOtherRequirementsWhenThereAreNoAdditionalGates()
    {
        var calls = 0;
        using var http = new HttpClient(new Handler((_, _) =>
        {
            calls++;
            return Task.FromResult(Ok("schema-drift-2026-09-21/tasks-missing-other-requirements.json"));
        }));

        var document = await Client(http).GetTasksAsync();

        Assert.Equal(1, calls);
        var task = Assert.Single(document.Envelope.Data.Tasks).Value!;
        Assert.Equal("6761ff17cdc36bd66102e9d0", task.Id);
        Assert.Empty(task.TaskRequirements);
        Assert.Empty(task.TraderRequirements);
        Assert.Empty(task.OtherRequirements);
    }

    [Fact]
    public void ExplicitNullOtherRequirementsRemainsInvalid()
    {
        var json = JsonNode.Parse(UpstreamFixtures.Read("schema-drift-2026-09-21/tasks-missing-other-requirements.json"))!;
        json["data"]!["tasks"]!["6761ff17cdc36bd66102e9d0"]!["otherRequirements"] = null;

        Assert.Throws<SourcePayloadException>(() => SourceJson.Parse<TasksSource>(
            Encoding.UTF8.GetBytes(json.ToJsonString()), "regular/tasks"));
    }

    [Fact]
    public async Task CallerCancellationIsPropagatedWithoutRetries()
    {
        var calls = 0;
        using var cancellation = new CancellationTokenSource();
        using var http = new HttpClient(new Handler(async (_, token) =>
        {
            calls++;
            cancellation.Cancel();
            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, token);
            return Ok("tasks-en.json");
        }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client(http).GetTasksEnglishAsync(cancellation.Token));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task TotalTimeoutIsReportedSeparatelyFromCallerCancellation()
    {
        using var http = new HttpClient(new Handler(async (_, token) =>
        {
            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, token);
            return Ok("tasks-en.json");
        }));
        var exception = await Assert.ThrowsAsync<UpstreamRequestException>(() =>
            Client(http, new() { Timeout = TimeSpan.FromMilliseconds(50) }).GetTasksEnglishAsync());
        Assert.Equal(UpstreamFailure.Timeout, exception.Failure);
    }

    [Fact]
    public async Task TimeoutAlsoCoversResponseBodyAfterHeadersArrive()
    {
        using var http = new HttpClient(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new WaitingStream())
        })));
        var exception = await Assert.ThrowsAsync<UpstreamRequestException>(() =>
            Client(http, new() { Timeout = TimeSpan.FromMilliseconds(50) }).GetTasksAsync());
        Assert.Equal(UpstreamFailure.Timeout, exception.Failure);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PayloadLimitAppliesWithAndWithoutContentLength(bool knownLength)
    {
        using var http = new HttpClient(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = knownLength ? new ByteArrayContent(UpstreamFixtures.Read("items-base.json"))
                : new UnknownLengthContent(UpstreamFixtures.Read("items-base.json"))
        })));
        var exception = await Assert.ThrowsAsync<UpstreamRequestException>(() =>
            Client(http, new() { MaxResponseBytes = 100 }).GetItemsAsync());
        Assert.Equal(UpstreamFailure.PayloadTooLarge, exception.Failure);
    }

    [Fact]
    public void InvalidConfigurationIsRejected()
    {
        using var http = new HttpClient(new Handler((_, _) => throw new InvalidOperationException("Must not send")));
        Assert.Throws<ArgumentException>(() => Client(http, new() { MaxRetries = 100 }));
        Assert.False(new TarkovJsonOptions { BaseUrl = "file:///local" }.IsValid());
        Assert.False(new TarkovJsonOptions { Timeout = TimeSpan.Zero }.IsValid());
    }

    private static TarkovJsonClient Client(HttpClient http, TarkovJsonOptions? options = null) =>
        new(http, Options.Create(options ?? new() { RetryDelay = TimeSpan.Zero }), NullLogger<TarkovJsonClient>.Instance);
    private static HttpResponseMessage Ok(string file) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(UpstreamFixtures.ReadForCurrentDtos(file)) };

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }

    private sealed class UnknownLengthContent(byte[] bytes) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(bytes).AsTask();
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
    }

    private sealed class WaitingStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
