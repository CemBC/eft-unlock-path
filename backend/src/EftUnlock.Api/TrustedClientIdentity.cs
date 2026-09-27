using System.Net;

namespace EftUnlock.Api;

public sealed class TrustedClientIdentityOptions
{
    public string Host { get; set; } = "";
    public string ForwardingRuleIp { get; set; } = "";

    public bool IsValid() => Host.Length > 0 && !Host.Contains(':') && !Host.Contains('*') &&
        IPAddress.TryParse(ForwardingRuleIp, out _);
}

internal sealed class TrustedClientIdentity(TrustedClientIdentityOptions options)
{
    private readonly IPAddress forwardingRule = Normalize(IPAddress.Parse(options.ForwardingRuleIp));

    public string PartitionKey(HttpContext context)
    {
        // Cloud Run ingress must be internal-and-cloud-load-balancing. Google appends the
        // verified client and forwarding-rule IPs at the right end of X-Forwarded-For;
        // earlier addresses may be supplied by the caller and must never select a key.
        if (string.Equals(context.Request.Host.Host, options.Host, StringComparison.OrdinalIgnoreCase))
        {
            var chain = context.Request.Headers["X-Forwarded-For"].ToString();
            var lastComma = chain.LastIndexOf(',');
            if (lastComma > 0 && lastComma < chain.Length - 1 &&
                IPAddress.TryParse(chain.AsSpan(lastComma + 1).Trim(), out var last) &&
                Normalize(last).Equals(forwardingRule))
            {
                var previousComma = chain.LastIndexOf(',', lastComma - 1);
                var client = chain.AsSpan(previousComma + 1, lastComma - previousComma - 1).Trim();
                if (IPAddress.TryParse(client, out var verifiedClient))
                    return "lb:" + Normalize(verifiedClient);
            }
        }

        // Unknown chains remain in a shared partition; they cannot choose an IP by header.
        return "untrusted:" + (context.Connection.RemoteIpAddress is { } remote ? Normalize(remote).ToString() : "unknown");
    }

    private static IPAddress Normalize(IPAddress address) =>
        address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
