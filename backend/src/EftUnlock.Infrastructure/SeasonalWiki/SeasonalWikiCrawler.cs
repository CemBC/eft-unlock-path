using System.Net;
using System.Net.Http.Headers;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace EftUnlock.Infrastructure.SeasonalWiki;

public sealed class SeasonalWikiOptions
{
    public const string Host = "escapefromtarkov.fandom.com";
    public int MaxQuests { get; set; } = 100;
    public int MaxRedirects { get; set; } = 3;
    public int MaxRetries { get; set; } = 2;
    public long MaxResponseBytes { get; set; } = 2 * 1024 * 1024;
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(20);
    public TimeSpan TotalTimeout { get; set; } = TimeSpan.FromMinutes(3);
    public TimeSpan RequestDelay { get; set; } = TimeSpan.FromMilliseconds(250);
    public TimeSpan PreviewLifetime { get; set; } = TimeSpan.FromMinutes(45);
    public bool IsValid() => MaxQuests is >= 1 and <= 100 && MaxRedirects is >= 0 and <= 5 && MaxRetries is >= 0 and <= 3 &&
        MaxResponseBytes is >= 64 * 1024 and <= 4 * 1024 * 1024 && RequestTimeout >= TimeSpan.FromSeconds(5) &&
        RequestTimeout <= TimeSpan.FromMinutes(1) && TotalTimeout >= RequestTimeout && TotalTimeout <= TimeSpan.FromMinutes(5) &&
        RequestDelay >= TimeSpan.Zero && RequestDelay <= TimeSpan.FromSeconds(2) && PreviewLifetime >= TimeSpan.FromMinutes(30) &&
        PreviewLifetime <= TimeSpan.FromHours(1);
}

public sealed class SeasonalWikiException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public enum SeasonalWikiRelationOutcome { Normal, Choice, Success, Failure }
public enum SeasonalWikiRelationDirection { PreviousToCurrent, CurrentToNext }

public sealed record SeasonalWikiSourcePage(Uri RequestedUrl, Uri CanonicalUrl, long PageId, string Title, string Html);
public sealed record SeasonalWikiRelation(Uri TargetUrl, SeasonalWikiRelationDirection Direction, SeasonalWikiRelationOutcome Outcome);
public sealed record SeasonalWikiQuestDocument(string CanonicalKey, string Name, string? Trader,
    IReadOnlyList<string> Objectives, IReadOnlyList<string> Requirements, IReadOnlyList<string> Rewards,
    string SourceUrl, long PageId, IReadOnlyList<SeasonalWikiRelation> Relations, IReadOnlyList<string> Warnings);
public sealed record SeasonalWikiQuestPreview(string CanonicalKey, string Name, string? Trader,
    IReadOnlyList<string> Objectives, IReadOnlyList<string> Requirements, IReadOnlyList<string> Rewards,
    string SourceType, string SourceUrl, long PageId);
public sealed record SeasonalWikiEdgePreview(string FromCanonicalKey, string FromName, string Outcome,
    string ToCanonicalKey, string ToName);
public sealed record SeasonalWikiUnresolvedLink(string SourceQuest, string Url, string Reason);
public sealed record SeasonalWikiCrawlStats(int PagesFetched, int DuplicatePagesSkipped, long DurationMilliseconds);
public sealed record SeasonalWikiCrawlResult(string StartUrl, string QuestlineKey, IReadOnlyList<SeasonalWikiQuestPreview> Quests,
    IReadOnlyList<SeasonalWikiEdgePreview> Edges, IReadOnlyList<string> Warnings,
    IReadOnlyList<SeasonalWikiUnresolvedLink> UnresolvedLinks, SeasonalWikiCrawlStats CrawlStats, string ContentHash);

public static class SeasonalWikiUrlPolicy
{
    public static bool TryNormalize(string? value, out Uri normalized)
    {
        normalized = null!;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            !uri.Host.Equals(SeasonalWikiOptions.Host, StringComparison.OrdinalIgnoreCase) || !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            return false;
        return TryNormalizeWikiPath(uri.AbsolutePath, out normalized);
    }

    public static bool TryNormalizeRelation(Uri baseUri, string? href, out Uri normalized)
    {
        normalized = null!;
        if (string.IsNullOrWhiteSpace(href) || !Uri.TryCreate(baseUri, href, out var uri) ||
            uri.Scheme is not ("http" or "https") || !uri.Host.Equals(SeasonalWikiOptions.Host, StringComparison.OrdinalIgnoreCase) ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Query.Length != 0)
            return false;
        return TryNormalizeWikiPath(uri.AbsolutePath, out normalized);
    }

    public static Uri CanonicalPageUrl(string title) => new($"https://{SeasonalWikiOptions.Host}/wiki/{Uri.EscapeDataString(title.Replace(' ', '_'))}");

    public static string PageTitle(Uri uri) => Uri.UnescapeDataString(uri.AbsolutePath[6..]).Replace('_', ' ');

    public static bool IsAllowedApiUri(Uri uri) => uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
        uri.Host.Equals(SeasonalWikiOptions.Host, StringComparison.OrdinalIgnoreCase) && uri.AbsolutePath == "/api.php" && uri.UserInfo.Length == 0;

    private static bool TryNormalizeWikiPath(string path, out Uri normalized)
    {
        normalized = null!;
        if (!path.StartsWith("/wiki/", StringComparison.Ordinal) || path.Length <= 6) return false;
        string slug;
        try { slug = Uri.UnescapeDataString(path[6..]).Trim().Replace(' ', '_'); }
        catch (UriFormatException) { return false; }
        if (slug.Length is 0 or > 240 || slug.Contains(':') || slug.Contains('/') || slug is "." or "..") return false;
        normalized = new Uri($"https://{SeasonalWikiOptions.Host}/wiki/{Uri.EscapeDataString(slug)}");
        return true;
    }
}

public interface ISeasonalWikiPageSource
{
    Task<SeasonalWikiSourcePage> FetchAsync(Uri pageUrl, CancellationToken cancellationToken);
}

public sealed class SeasonalWikiClient(HttpClient http, Microsoft.Extensions.Options.IOptions<SeasonalWikiOptions> options) : ISeasonalWikiPageSource
{
    private readonly SeasonalWikiOptions settings = options.Value;

    public async Task<SeasonalWikiSourcePage> FetchAsync(Uri pageUrl, CancellationToken cancellationToken)
    {
        if (!SeasonalWikiUrlPolicy.TryNormalize(pageUrl.AbsoluteUri, out var normalized))
            throw new SeasonalWikiException("unsupported_wiki_url", "Unsupported Wiki URL");
        var title = SeasonalWikiUrlPolicy.PageTitle(normalized);
        var api = new Uri($"https://{SeasonalWikiOptions.Host}/api.php?action=parse&page={Uri.EscapeDataString(title)}&prop=text%7Cdisplaytitle&format=json&formatversion=2");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(settings.RequestTimeout);
        byte[] body;
        try { body = await SendAsync(api, timeout.Token); }
        catch (HttpRequestException)
        {
            throw new SeasonalWikiException("wiki_fetch_failed", "Wiki page could not be fetched");
        }
        try
        {
            using var json = JsonDocument.Parse(body);
            if (!json.RootElement.TryGetProperty("parse", out var parse))
                throw new SeasonalWikiException("wiki_page_not_found", "Wiki page could not be fetched");
            if (!parse.TryGetProperty("pageid", out var pageIdValue) || !pageIdValue.TryGetInt64(out var pageId) ||
                !parse.TryGetProperty("title", out var titleValue) || titleValue.ValueKind != JsonValueKind.String ||
                !parse.TryGetProperty("text", out var textValue) || textValue.ValueKind != JsonValueKind.String)
                throw new SeasonalWikiException("wiki_page_unrecognized", "Quest page format not recognized");
            var canonicalTitle = titleValue.GetString();
            var html = textValue.GetString();
            if (string.IsNullOrWhiteSpace(canonicalTitle) || string.IsNullOrWhiteSpace(html))
                throw new SeasonalWikiException("wiki_page_unrecognized", "Quest page format not recognized");
            return new(normalized, SeasonalWikiUrlPolicy.CanonicalPageUrl(canonicalTitle), pageId, canonicalTitle, html);
        }
        catch (JsonException)
        {
            throw new SeasonalWikiException("wiki_page_unrecognized", "Quest page format not recognized");
        }
    }

    private async Task<byte[]> SendAsync(Uri initial, CancellationToken cancellationToken)
    {
        var uri = initial;
        for (var redirect = 0; redirect <= settings.MaxRedirects; redirect++)
        {
            for (var attempt = 0; ; attempt++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                request.Headers.UserAgent.ParseAdd("EFTUnlockPath/1.0 (+https://eftunlockpath.com)");
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (IsRedirect(response.StatusCode))
                {
                    if (redirect == settings.MaxRedirects || response.Headers.Location is null)
                        throw new SeasonalWikiException("wiki_redirect_rejected", "Wiki redirect limit reached");
                    var target = response.Headers.Location.IsAbsoluteUri ? response.Headers.Location : new Uri(uri, response.Headers.Location);
                    if (!SeasonalWikiUrlPolicy.IsAllowedApiUri(target))
                        throw new SeasonalWikiException("wiki_redirect_rejected", "Wiki redirected to an unsupported host");
                    uri = target;
                    break;
                }
                if (IsTransient(response.StatusCode) && attempt < settings.MaxRetries)
                {
                    var retry = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMilliseconds(300 * (attempt + 1));
                    if (retry < TimeSpan.Zero) retry = TimeSpan.Zero;
                    await Task.Delay(retry > TimeSpan.FromSeconds(5) ? TimeSpan.FromSeconds(5) : retry, cancellationToken);
                    continue;
                }
                if (response.StatusCode == HttpStatusCode.Forbidden)
                    throw new SeasonalWikiException("wiki_access_blocked", "Wiki page access was blocked");
                if (!response.IsSuccessStatusCode)
                    throw new SeasonalWikiException("wiki_fetch_failed", "Wiki page could not be fetched");
                if (response.Content.Headers.ContentType?.MediaType is not "application/json")
                    throw new SeasonalWikiException("wiki_content_type_invalid", "Wiki returned an unsupported response");
                if (response.Content.Headers.ContentLength > settings.MaxResponseBytes)
                    throw new SeasonalWikiException("wiki_response_too_large", "Wiki response exceeded the size limit");
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var memory = new MemoryStream();
                var buffer = new byte[32768];
                while (true)
                {
                    var read = await stream.ReadAsync(buffer, cancellationToken);
                    if (read == 0) return memory.ToArray();
                    if (memory.Length + read > settings.MaxResponseBytes)
                        throw new SeasonalWikiException("wiki_response_too_large", "Wiki response exceeded the size limit");
                    memory.Write(buffer, 0, read);
                }
            }
        }
        throw new SeasonalWikiException("wiki_redirect_rejected", "Wiki redirect limit reached");
    }

    private static bool IsRedirect(HttpStatusCode code) => code is HttpStatusCode.Moved or HttpStatusCode.Redirect or
        HttpStatusCode.RedirectMethod or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;
    private static bool IsTransient(HttpStatusCode code) => code == HttpStatusCode.TooManyRequests ||
        code is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
}

public sealed class SeasonalWikiPageParser
{
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    public SeasonalWikiQuestDocument Parse(SeasonalWikiSourcePage source)
    {
        var document = new HtmlParser().ParseDocument(source.Html);
        var infobox = document.QuerySelector("#va-infobox0-content") ?? document.QuerySelector(".va-infobox-cont") ??
            throw new SeasonalWikiException("wiki_page_unrecognized", "Quest page format not recognized");
        var name = Clean(source.Title);
        var trader = infobox.QuerySelectorAll("tr").Select(row => new
        {
            Label = Clean(row.QuerySelector(".va-infobox-label")?.TextContent),
            Value = Clean(row.QuerySelector(".va-infobox-content")?.TextContent)
        }).FirstOrDefault(row => row.Label.Equals("Given by", StringComparison.OrdinalIgnoreCase))?.Value;

        var relations = new List<SeasonalWikiRelation>();
        var warnings = new List<string>();
        if (string.IsNullOrWhiteSpace(trader)) warnings.Add($"Trader unresolved for {name}.");
        var relationshipGroups = infobox.QuerySelectorAll("table.va-infobox-group")
            .Where(group => Clean(group.QuerySelector(".va-infobox-header")?.TextContent)
                .Equals("Related quests", StringComparison.OrdinalIgnoreCase));
        foreach (var cell in relationshipGroups.SelectMany(group => group.QuerySelectorAll(".va-infobox-content")))
        {
            var text = Clean(cell.TextContent);
            var mapping = Relation(text);
            var anchors = cell.QuerySelectorAll("a[href]");
            if (mapping is null)
            {
                if (anchors.Length > 0)
                    warnings.Add($"Unclassified related quest field '{RelationLabel(text)}' on {name}.");
                continue;
            }
            var validTargets = 0;
            foreach (var anchor in anchors)
                if (SeasonalWikiUrlPolicy.TryNormalizeRelation(source.CanonicalUrl, anchor.GetAttribute("href"), out var target))
                {
                    relations.Add(new(target, mapping.Value.Direction, mapping.Value.Outcome));
                    validTargets++;
                }
            if (validTargets == 0 && !IsEmptyRelation(text))
                warnings.Add($"Malformed related quest field '{RelationLabel(text)}' on {name}.");
        }

        return new($"fandom-page:{source.PageId}", name, string.IsNullOrWhiteSpace(trader) ? null : trader,
            Section(document, "Objectives"), Section(document, "Requirements"), Section(document, "Rewards"),
            source.CanonicalUrl.AbsoluteUri, source.PageId, relations.Distinct().ToArray(), warnings.Distinct().ToArray());
    }

    private static (SeasonalWikiRelationDirection Direction, SeasonalWikiRelationOutcome Outcome)? Relation(string text)
    {
        if (text.StartsWith("Previous:", StringComparison.OrdinalIgnoreCase))
            return (SeasonalWikiRelationDirection.PreviousToCurrent, SeasonalWikiRelationOutcome.Normal);
        if (text.StartsWith("Leads to:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Next:", StringComparison.OrdinalIgnoreCase) ||
            text.StartsWith("Required for:", StringComparison.OrdinalIgnoreCase))
            return (SeasonalWikiRelationDirection.CurrentToNext, SeasonalWikiRelationOutcome.Normal);
        if (text.StartsWith("Other choices:", StringComparison.OrdinalIgnoreCase))
            return (SeasonalWikiRelationDirection.CurrentToNext, SeasonalWikiRelationOutcome.Choice);
        if (text.StartsWith("Success:", StringComparison.OrdinalIgnoreCase))
            return (SeasonalWikiRelationDirection.CurrentToNext, SeasonalWikiRelationOutcome.Success);
        if (text.StartsWith("Failure:", StringComparison.OrdinalIgnoreCase))
            return (SeasonalWikiRelationDirection.CurrentToNext, SeasonalWikiRelationOutcome.Failure);
        return null;
    }

    private static string RelationLabel(string text)
    {
        var separator = text.IndexOf(':');
        var label = separator >= 0 ? text[..separator] : text;
        return label.Length <= 80 ? label : label[..80];
    }

    private static bool IsEmptyRelation(string text)
    {
        var separator = text.IndexOf(':');
        if (separator < 0) return false;
        var value = text[(separator + 1)..].Trim();
        return value.Length == 0 || value.Equals("None", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("N/A", StringComparison.OrdinalIgnoreCase) || value == "-";
    }

    private static string[] Section(IDocument document, string id)
    {
        var marker = document.GetElementById(id);
        var heading = marker?.Closest("h2, h3");
        if (heading is null) return [];
        var values = new List<string>();
        for (var node = heading.NextElementSibling; node is not null && node.TagName is not ("H2" or "H3"); node = node.NextElementSibling)
            foreach (var item in node.QuerySelectorAll("li"))
            {
                var value = Clean(item.TextContent);
                if (value.Length > 0 && !values.Contains(value, StringComparer.Ordinal)) values.Add(value);
            }
        return values.ToArray();
    }

    private static string Clean(string? value) => Spaces.Replace(value ?? "", " ").Trim();
}

public sealed class SeasonalWikiCrawler(ISeasonalWikiPageSource source, SeasonalWikiPageParser parser,
    Microsoft.Extensions.Options.IOptions<SeasonalWikiOptions> options)
{
    private readonly SeasonalWikiOptions settings = options.Value;

    public async Task<SeasonalWikiCrawlResult> CrawlAsync(string startUrl, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        if (!SeasonalWikiUrlPolicy.TryNormalize(startUrl, out var seed))
            throw new SeasonalWikiException("unsupported_wiki_url", "Unsupported Wiki URL");
        using var total = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        total.CancelAfter(settings.TotalTimeout);
        var queue = new Queue<Uri>(); queue.Enqueue(seed);
        var queued = new HashSet<string>(StringComparer.Ordinal) { seed.AbsoluteUri };
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        var quests = new Dictionary<string, SeasonalWikiQuestDocument>(StringComparer.Ordinal);
        var pending = new List<(string Current, Uri Target, SeasonalWikiRelationDirection Direction, SeasonalWikiRelationOutcome Outcome)>();
        var warnings = new List<string>();
        var unresolved = new List<SeasonalWikiUnresolvedLink>();
        var duplicates = 0;
        string? questlineKey = null;

        while (queue.Count > 0)
        {
            if (visited.Count >= settings.MaxQuests)
                throw new SeasonalWikiException("wiki_crawl_limit_reached", $"Crawl limit of {settings.MaxQuests} quests reached");
            var url = queue.Dequeue();
            if (!visited.Add(url.AbsoluteUri)) { duplicates++; continue; }
            try
            {
                if (visited.Count > 1 && settings.RequestDelay > TimeSpan.Zero) await Task.Delay(settings.RequestDelay, total.Token);
                var page = await source.FetchAsync(url, total.Token);
                var quest = parser.Parse(page);
                warnings.AddRange(quest.Warnings);
                if (url == seed) questlineKey = $"wiki-manual:{quest.CanonicalKey}";
                aliases[url.AbsoluteUri] = quest.CanonicalKey;
                aliases[page.CanonicalUrl.AbsoluteUri] = quest.CanonicalKey;
                if (!quests.TryAdd(quest.CanonicalKey, quest))
                {
                    duplicates++;
                    warnings.Add($"Duplicate canonical page skipped: {page.CanonicalUrl}");
                }
                foreach (var relation in quest.Relations)
                {
                    pending.Add((quest.CanonicalKey, relation.TargetUrl, relation.Direction, relation.Outcome));
                    if (queued.Add(relation.TargetUrl.AbsoluteUri)) queue.Enqueue(relation.TargetUrl); else duplicates++;
                }
            }
            catch (SeasonalWikiException error) when (url != seed)
            {
                warnings.Add($"{url}: {error.Message}");
                unresolved.Add(new("Linked quest", url.AbsoluteUri, error.Code));
            }
        }

        var edges = new List<SeasonalWikiEdgePreview>();
        foreach (var item in pending)
        {
            if (!aliases.TryGetValue(item.Target.AbsoluteUri, out var targetKey) || !quests.TryGetValue(targetKey, out var target))
            {
                if (!unresolved.Any(x => x.Url == item.Target.AbsoluteUri))
                    unresolved.Add(new(quests[item.Current].Name, item.Target.AbsoluteUri, "relationship_target_unresolved"));
                continue;
            }
            var current = quests[item.Current];
            var from = item.Direction == SeasonalWikiRelationDirection.PreviousToCurrent ? target : current;
            var to = item.Direction == SeasonalWikiRelationDirection.PreviousToCurrent ? current : target;
            edges.Add(new(from.CanonicalKey, from.Name, item.Outcome.ToString(), to.CanonicalKey, to.Name));
        }

        var questList = quests.Values.OrderBy(x => x.CanonicalKey, StringComparer.Ordinal).Select(x =>
            new SeasonalWikiQuestPreview(x.CanonicalKey, x.Name, x.Trader, x.Objectives, x.Requirements, x.Rewards,
                "WikiManual", x.SourceUrl, x.PageId)).ToArray();
        var edgeList = NormalizeChoiceEdges(edges, warnings).OrderBy(x => x.FromCanonicalKey, StringComparer.Ordinal).ThenBy(x => x.Outcome, StringComparer.Ordinal)
            .ThenBy(x => x.ToCanonicalKey, StringComparer.Ordinal).ToArray();
        var stableQuestlineKey = questlineKey ?? throw new SeasonalWikiException("wiki_page_unrecognized", "Quest page format not recognized");
        var hash = ComputeContentHash(seed.AbsoluteUri, stableQuestlineKey, questList, edgeList);
        stopwatch.Stop();
        return new(seed.AbsoluteUri, stableQuestlineKey, questList, edgeList, warnings.Distinct().ToArray(), unresolved.Distinct().ToArray(),
            new(visited.Count, duplicates, stopwatch.ElapsedMilliseconds), hash);
    }

    public static string ComputeContentHash(string startUrl, string questlineKey, IReadOnlyList<SeasonalWikiQuestPreview> quests,
        IReadOnlyList<SeasonalWikiEdgePreview> edges)
    {
        var normalized = JsonSerializer.Serialize(new { startUrl, questlineKey, quests, edges });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
    }

    private static IReadOnlyList<SeasonalWikiEdgePreview> NormalizeChoiceEdges(
        IEnumerable<SeasonalWikiEdgePreview> source, ICollection<string> warnings)
    {
        var normalized = new List<SeasonalWikiEdgePreview>();
        foreach (var pair in source.Distinct().GroupBy(EdgePairKey, StringComparer.Ordinal))
        {
            var edges = pair.ToArray();
            var choices = edges.Where(edge => edge.Outcome == nameof(SeasonalWikiRelationOutcome.Choice)).ToArray();
            if (choices.Length == 0)
            {
                normalized.AddRange(edges);
                continue;
            }

            var directionalHints = edges.Where(edge => edge.Outcome != nameof(SeasonalWikiRelationOutcome.Choice))
                .GroupBy(EdgeDirectionKey, StringComparer.Ordinal).Select(group => group.First()).ToArray();
            if (directionalHints.Length == 1)
            {
                normalized.Add(directionalHints[0] with { Outcome = nameof(SeasonalWikiRelationOutcome.Choice) });
                continue;
            }

            var choiceDirections = choices.GroupBy(EdgeDirectionKey, StringComparer.Ordinal).Select(group => group.First()).ToArray();
            if (directionalHints.Length == 0 && choiceDirections.Length == 1)
            {
                normalized.Add(choiceDirections[0]);
                continue;
            }

            var names = edges.SelectMany(edge => new[] { edge.FromName, edge.ToName }).Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal);
            warnings.Add($"Choice direction ambiguous between {string.Join(" and ", names)}; relationship omitted.");
        }
        return normalized.Distinct().ToArray();
    }

    private static string EdgePairKey(SeasonalWikiEdgePreview edge) =>
        string.CompareOrdinal(edge.FromCanonicalKey, edge.ToCanonicalKey) <= 0
            ? edge.FromCanonicalKey + "\0" + edge.ToCanonicalKey
            : edge.ToCanonicalKey + "\0" + edge.FromCanonicalKey;

    private static string EdgeDirectionKey(SeasonalWikiEdgePreview edge) =>
        edge.FromCanonicalKey + "\0" + edge.ToCanonicalKey;
}
