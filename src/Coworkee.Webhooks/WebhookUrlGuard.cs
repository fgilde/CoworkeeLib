using System.Net;
using System.Net.Sockets;
using Coworkee.Settings.Midway;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks;

/// <summary>Keeps webhooks and external API calls away from the server's own network: https, standard ports and, after DNS resolution, public addresses only.</summary>
public sealed class WebhookUrlGuard(IOptions<WebhookOptions> options, MidwayRouting? midway = null)
{
    private WebhookOptions Options => options.Value;

    /// <summary>Why the address may not be used, or null; checks what is visible without DNS.</summary>
    public string? Check(string url) => Check(url, Options);

    /// <summary>Why the address may not be used under <paramref name="current"/> (the values that apply now), or null.</summary>
    public string? Check(string url, WebhookOptions current)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            return "Enter an absolute https address.";
        }

        // the system's own tools (n8n of the app host): no https, port or network rules
        if (uri.UserInfo.Length == 0 && IsTrusted(uri, current))
        {
            return null;
        }

        if (uri.Scheme == "http" && current.RequireHttps)
        {
            return "The address needs https.";
        }

        if (uri.UserInfo.Length > 0)
        {
            return "The address may not contain a user name or password.";
        }

        if (!uri.IsDefaultPort && !current.AllowedPorts.Contains(uri.Port))
        {
            return "Only the standard port is allowed.";
        }

        var literal = uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 ? IPAddress.Parse(uri.DnsSafeHost) : null;
        return !current.AllowPrivateNetworks && (uri.IsLoopback || (literal is not null && !IsPublic(literal)))
            ? "The address points into a private network."
            : null;
    }

    /// <summary>Whether <paramref name="url"/> lies below one of <see cref="WebhookOptions.TrustedUrls"/>: same scheme, host and port, path below.</summary>
    public static bool IsTrusted(string url, WebhookOptions current) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && IsTrusted(uri, current);

    private static bool IsTrusted(Uri uri, WebhookOptions current) =>
        current.TrustedUrls.Any(trusted => Uri.TryCreate(trusted, UriKind.Absolute, out var root)
            && root.Scheme == uri.Scheme && string.Equals(root.Host, uri.Host, StringComparison.OrdinalIgnoreCase) && root.Port == uri.Port
            && uri.AbsolutePath.StartsWith(root.AbsolutePath.EndsWith('/') ? root.AbsolutePath : root.AbsolutePath + "/", StringComparison.Ordinal));

    /// <summary>Connects only to public addresses of the host, so DNS cannot point a checked name somewhere else between check and send.</summary>
    public ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken) =>
        ConnectAsync(context, Options.AllowPrivateNetworks, cancellationToken);

    /// <param name="allowPrivate">Loopback, private and link-local addresses too: the client of deliveries made while private networks are allowed.</param>
    /// <remarks>
    /// While the services send through Midway's forward proxy (setting <c>Midway.RouteOutgoingRequests</c>), the handler connects to the proxy: then the
    /// destination of the request is checked here and the connection goes to exactly that proxy endpoint, which is inside the system.
    /// </remarks>
    public async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, bool allowPrivate, CancellationToken cancellationToken)
    {
        var (host, port) = (context.DnsEndPoint.Host, context.DnsEndPoint.Port);
        if (midway is { IsActive: true } && midway.IsProxy(host, port))
        {
            await AllowedAddressesAsync(Destination(context.InitialRequestMessage) ?? throw new WebhookBlockedException("The destination behind the proxy is unknown."),
                allowPrivate, cancellationToken);
            return await OpenAsync(await AllowedAddressesAsync(host, allowPrivate: true, cancellationToken), port, cancellationToken);
        }

        return await OpenAsync(await AllowedAddressesAsync(host, allowPrivate, cancellationToken), port, cancellationToken);
    }

    // an https call through the proxy opens a tunnel: a CONNECT to the proxy whose Host header names the destination; a plain http call names it in its address
    private static string? Destination(HttpRequestMessage request) =>
        request.Method == HttpMethod.Connect
            ? request.Headers.Host is { } authority && Uri.TryCreate($"https://{authority}", UriKind.Absolute, out var tunnel) ? tunnel.DnsSafeHost : null
            : request.RequestUri?.DnsSafeHost;

    private static async Task<IPAddress[]> AllowedAddressesAsync(string host, bool allowPrivate, CancellationToken cancellationToken)
    {
        var addresses = IPAddress.TryParse(host, out var literal) ? [literal] : await Dns.GetHostAddressesAsync(host, cancellationToken);
        var allowed = addresses.Where(a => allowPrivate || IsPublic(a)).ToArray();
        return allowed.Length > 0 ? allowed : throw new WebhookBlockedException($"{host} resolves to a private or reserved address.");
    }

    private static async Task<Stream> OpenAsync(IPAddress[] addresses, int port, CancellationToken cancellationToken)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var b = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return !(b[0] is 0 or 10 or 127 or >= 224
                     || (b[0] == 100 && b[1] is >= 64 and < 128)
                     || (b[0] == 169 && b[1] == 254)
                     || (b[0] == 172 && b[1] is >= 16 and < 32)
                     || (b[0] == 192 && b[1] == 168)
                     || (b[0] == 192 && b[1] == 0 && b[2] is 0 or 2)
                     || (b[0] == 198 && b[1] is 18 or 19));
        }

        // NAT64 (64:ff9b::/96) and 6to4 (2002::/16) carry an IPv4 address
        if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xff && b[3] == 0x9b)
        {
            return IsPublic(new IPAddress(b[12..16]));
        }

        if (b[0] == 0x20 && b[1] == 0x02)
        {
            return IsPublic(new IPAddress(b[2..6]));
        }

        return !(IPAddress.IsLoopback(address) || address.Equals(IPAddress.IPv6Any) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal
                 || address.IsIPv6Multicast || address.IsIPv6UniqueLocal);
    }
}
