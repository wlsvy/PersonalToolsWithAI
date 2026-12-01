using System.Net;
using System.Net.Sockets;

namespace RssServer;

/// HTTP client for feed fetches with an SSRF guard.
public static class FeedClient
{
    public const string PrivateAddrError = "fetching private or local addresses is disabled (RSS_ALLOW_PRIVATE_FETCH)";

    // Deny list: everything outside it counts as public.
    static readonly IPNetwork[] Denied =
    [
        .. new[]
        {
            // IPv4: unspecified/"this network", private, loopback, link-local, multicast, reserved (incl. broadcast).
            "0.0.0.0/8", "10.0.0.0/8", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.168.0.0/16", "224.0.0.0/4", "240.0.0.0/4",
            "100.64.0.0/10" /* CGNAT, also Tailscale */, "192.0.0.0/24", "192.0.2.0/24", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24",
            // IPv6: IPv4-compatible (incl. :: and ::1), link-local, multicast, ULA, documentation and special ranges.
            "::/96", "fe80::/10", "ff00::/8", "fc00::/7", "64:ff9b:1::/48", "100::/64", "2001::/32" /* Teredo */, "2001:db8::/32",
        }.Select(IPNetwork.Parse),
    ];

    static readonly IPNetwork Nat64 = IPNetwork.Parse("64:ff9b::/96");
    static readonly IPNetwork SixTo4 = IPNetwork.Parse("2002::/16");

    /// Deny-by-default for special ranges; IPv4 embedded in NAT64 / 6to4 addresses is checked as well.
    public static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var b = ip.GetAddressBytes();
        if (Nat64.Contains(ip)) return IsPublic(new IPAddress(b[12..16]));
        if (SixTo4.Contains(ip)) return IsPublic(new IPAddress(b[2..6]));
        return !Denied.Any(n => n.Contains(ip));
    }

    /// Unless private fetches are allowed, connections go only to public IPs checked after DNS resolution
    /// (covering redirects and DNS rebinding), and environment proxies are ignored.
    public static HttpClient Create(Config cfg)
    {
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = cfg.FetchTimeout,
            MaxAutomaticRedirections = 10, // SocketsHttpHandler only follows http(s) redirects
            AutomaticDecompression = DecompressionMethods.All,
        };
        if (!cfg.AllowPrivateFetch)
        {
            // A proxy would make the check apply to the proxy's IP instead of the feed's.
            handler.UseProxy = false;
            handler.ConnectCallback = async (ctx, ct) =>
            {
                var addrs = (await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, ct)).Where(IsPublic).ToArray();
                if (addrs.Length == 0) throw new HttpRequestException(PrivateAddrError);
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(addrs, ctx.DnsEndPoint.Port, ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            };
        }
        var client = new HttpClient(handler) { Timeout = cfg.FetchTimeout };
        client.DefaultRequestHeaders.UserAgent.TryParseAdd(cfg.UserAgent);
        return client;
    }

    /// Keeps only absolute http(s) links, so clients never get javascript: or data: URLs.
    public static string WebUrl(string? raw) =>
        Uri.TryCreate(raw, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https") && u.Host != "" ? raw! : "";
}
