using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EftUnlock.Infrastructure.Upstream;

public sealed class TarkovJsonOptions
{
    public string BaseUrl { get; set; } = "https://json.tarkov.dev/";
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(15);
    public int MaxRetries { get; set; } = 2;
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromMilliseconds(250);
    public int MaxResponseBytes { get; set; } = 64 * 1024 * 1024;

    public bool IsValid() => Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
        && Timeout > TimeSpan.Zero && Timeout <= TimeSpan.FromMinutes(2)
        && MaxRetries is >= 0 and <= 3 && RetryDelay >= TimeSpan.Zero && RetryDelay <= TimeSpan.FromSeconds(5)
        && MaxResponseBytes is > 0 and <= 128 * 1024 * 1024;
}

public enum UpstreamFailure { Http, Transport, Timeout, PayloadTooLarge }
public sealed class UpstreamRequestException(string endpoint, UpstreamFailure failure, HttpStatusCode? status = null, Exception? inner = null)
    : Exception($"Upstream {endpoint} failed: {failure}{(status is null ? "" : $" ({(int)status})")}.", inner)
{
    public string Endpoint { get; } = endpoint;
    public UpstreamFailure Failure { get; } = failure;
    public HttpStatusCode? StatusCode { get; } = status;
}

public sealed class TarkovJsonClient
{
    private readonly HttpClient http;
    private readonly TarkovJsonOptions options;
    private readonly ILogger<TarkovJsonClient> logger;

    public TarkovJsonClient(HttpClient http, IOptions<TarkovJsonOptions> options, ILogger<TarkovJsonClient> logger)
    {
        this.http = http;
        this.options = options.Value;
        this.logger = logger;
        if (!this.options.IsValid()) throw new ArgumentException("Invalid TarkovJson configuration.", nameof(options));
        http.BaseAddress = new Uri(this.options.BaseUrl.TrimEnd('/') + "/");
        // One linked deadline covers all attempts, delays, and response body reads.
        http.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
    }

    public Task<SourceDocument<TasksSource>> GetTasksAsync(CancellationToken ct = default) => GetTasksAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<TasksSource>> GetTasksAsync(GameMode mode, CancellationToken ct = default) => Fetch<TasksSource>(mode, "tasks", ct);
    public Task<SourceDocument<MapsSource>> GetMapsAsync(CancellationToken ct = default) => GetMapsAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<MapsSource>> GetMapsAsync(GameMode mode, CancellationToken ct = default) => Fetch<MapsSource>(mode, "maps", ct);
    public Task<SourceDocument<Dictionary<string, string?>>> GetMapsEnglishAsync(CancellationToken ct = default) => GetMapsEnglishAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<Dictionary<string, string?>>> GetMapsEnglishAsync(GameMode mode, CancellationToken ct = default) => Fetch<Dictionary<string, string?>>(mode, "maps_en", ct);
    public Task<SourceDocument<ItemsSource>> GetItemsAsync(CancellationToken ct = default) => GetItemsAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<ItemsSource>> GetItemsAsync(GameMode mode, CancellationToken ct = default) => Fetch<ItemsSource>(mode, "items", ct);
    public Task<SourceDocument<Dictionary<string, TraderSource?>>> GetTradersAsync(CancellationToken ct = default) => GetTradersAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<Dictionary<string, TraderSource?>>> GetTradersAsync(GameMode mode, CancellationToken ct = default) => Fetch<Dictionary<string, TraderSource?>>(mode, "traders", ct);
    public Task<SourceDocument<BarterSource?[]>> GetBartersAsync(CancellationToken ct = default) => GetBartersAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<BarterSource?[]>> GetBartersAsync(GameMode mode, CancellationToken ct = default) => Fetch<BarterSource?[]>(mode, "barters", ct);
    public Task<SourceDocument<CraftSource?[]>> GetCraftsAsync(CancellationToken ct = default) => GetCraftsAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<CraftSource?[]>> GetCraftsAsync(GameMode mode, CancellationToken ct = default) => Fetch<CraftSource?[]>(mode, "crafts", ct);
    public Task<SourceDocument<Dictionary<string, HideoutStationSource?>>> GetHideoutAsync(CancellationToken ct = default) => GetHideoutAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<Dictionary<string, HideoutStationSource?>>> GetHideoutAsync(GameMode mode, CancellationToken ct = default) => Fetch<Dictionary<string, HideoutStationSource?>>(mode, "hideout", ct);
    public Task<SourceDocument<Dictionary<string, string?>>> GetTasksEnglishAsync(CancellationToken ct = default) => GetTasksEnglishAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<Dictionary<string, string?>>> GetTasksEnglishAsync(GameMode mode, CancellationToken ct = default) => Fetch<Dictionary<string, string?>>(mode, "tasks_en", ct);
    public Task<SourceDocument<Dictionary<string, string?>>> GetItemsEnglishAsync(CancellationToken ct = default) => GetItemsEnglishAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<Dictionary<string, string?>>> GetItemsEnglishAsync(GameMode mode, CancellationToken ct = default) => Fetch<Dictionary<string, string?>>(mode, "items_en", ct);
    public Task<SourceDocument<Dictionary<string, string?>>> GetTradersEnglishAsync(CancellationToken ct = default) => GetTradersEnglishAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<Dictionary<string, string?>>> GetTradersEnglishAsync(GameMode mode, CancellationToken ct = default) => Fetch<Dictionary<string, string?>>(mode, "traders_en", ct);
    public Task<SourceDocument<Dictionary<string, string?>>> GetHideoutEnglishAsync(CancellationToken ct = default) => GetHideoutEnglishAsync(GameMode.RegularPvp, ct);
    public Task<SourceDocument<Dictionary<string, string?>>> GetHideoutEnglishAsync(GameMode mode, CancellationToken ct = default) => Fetch<Dictionary<string, string?>>(mode, "hideout_en", ct);

    private async Task<SourceDocument<T>> Fetch<T>(GameMode mode, string dataset, CancellationToken cancellationToken)
    {
        var sourceMode = mode.ToSourceValue();
        var endpoint = sourceMode + "/" + dataset;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(options.Timeout);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    using var response = await http.GetAsync(endpoint, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                    if (!response.IsSuccessStatusCode)
                        throw new HttpRequestException("Unsuccessful upstream response.", null, response.StatusCode);
                    if (response.Content.Headers.ContentLength > options.MaxResponseBytes)
                        throw new UpstreamRequestException(endpoint, UpstreamFailure.PayloadTooLarge);
                    await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
                    using var bytes = new MemoryStream();
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await stream.ReadAsync(buffer, deadline.Token)) != 0)
                    {
                        if (bytes.Length + read > options.MaxResponseBytes)
                            throw new UpstreamRequestException(endpoint, UpstreamFailure.PayloadTooLarge);
                        bytes.Write(buffer, 0, read);
                    }
                    deadline.Token.ThrowIfCancellationRequested();
                    var payload = SourceJson.Parse<T>(bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length)), endpoint);
                    deadline.Token.ThrowIfCancellationRequested();
                    return new(sourceMode, payload)
                    {
                        Capture = new(new Uri(http.BaseAddress!, endpoint).AbsoluteUri,
                            System.Text.Encoding.UTF8.GetString(bytes.GetBuffer(), 0, checked((int)bytes.Length)), DateTimeOffset.UtcNow)
                    };
                }
                catch (HttpRequestException exception)
                {
                    if (attempt >= options.MaxRetries || !Transient(exception.StatusCode))
                        throw new UpstreamRequestException(endpoint, exception.StatusCode is null ? UpstreamFailure.Transport : UpstreamFailure.Http,
                            exception.StatusCode, exception);
                    logger.LogWarning("Retrying upstream {Endpoint} after attempt {Attempt}, status {StatusCode}", endpoint, attempt + 1, exception.StatusCode);
                }
                catch (IOException exception)
                {
                    if (attempt >= options.MaxRetries)
                        throw new UpstreamRequestException(endpoint, UpstreamFailure.Transport, inner: exception);
                    logger.LogWarning("Retrying upstream {Endpoint} after body read failure on attempt {Attempt}", endpoint, attempt + 1);
                }
                await Task.Delay(options.RetryDelay, deadline.Token);
            }
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpstreamRequestException(endpoint, UpstreamFailure.Timeout, inner: exception);
        }
    }

    private static bool Transient(HttpStatusCode? status) => status is null or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)status >= 500;
}
