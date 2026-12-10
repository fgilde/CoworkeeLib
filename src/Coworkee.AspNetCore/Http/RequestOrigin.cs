using System.Net;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AspNetCore.Http;

/// <summary>The proxies whose <c>X-Forwarded-*</c> headers are believed, parsed once per host from <see cref="ForwardedHeadersTrustOptions"/>.</summary>
public sealed class TrustedProxies(IOptions<ForwardedHeadersTrustOptions> options)
{
    private readonly IReadOnlyList<IpRange> _ranges = IpRange.ParseList(string.Join('\n', options.Value.TrustedProxies.Count > 0 ? (IEnumerable<string>)options.Value.TrustedProxies : ForwardedHeadersTrustOptions.DefaultTrustedProxies));

    public bool IsTrusted(IPAddress? address) => IpRange.AnyContains(_ranges, address);
}

/// <summary>
/// Who calls and for which host, behind proxies. <c>X-Forwarded-For</c> counts only as far as the peers that wrote it are trusted, read from the right,
/// so a client's own header never decides. ponytail: the RFC 7239 <c>Forwarded</c> header is not read; add it when a proxy sends only that.
/// </summary>
public static class RequestOrigin
{
    /// <summary>The first untrusted address of the chain (or the last trusted one when it ends); null when the connection has no address.</summary>
    public static IPAddress? ClientAddress(HttpContext context)
    {
        var trusted = context.RequestServices.GetRequiredService<TrustedProxies>();
        var current = Peer(context);
        var chain = context.Request.Headers.GetCommaSeparatedValues("X-Forwarded-For");
        for (var i = chain.Length - 1; i >= 0 && current is not null && trusted.IsTrusted(current); i--)
        {
            // some proxies write "ip:port" or "[ipv6]:port"; IPEndPoint reads both and bare addresses
            if (!IPEndPoint.TryParse(chain[i].Trim().Trim('"'), out var next))
            {
                break;
            }

            current = Unmap(next.Address);
        }

        return current;
    }

    /// <summary>The host the visitor asked for: the leftmost <c>X-Forwarded-Host</c> from a trusted peer, else the <c>Host</c> header; lower case, without port or trailing dot.</summary>
    public static string Host(HttpContext context)
    {
        var forwarded = context.Request.Headers.GetCommaSeparatedValues("X-Forwarded-Host");
        return Normalize(forwarded.Length > 0 && FromTrustedPeer(context) ? forwarded[0] : context.Request.Host.Host);
    }

    /// <summary>The scheme the visitor used: the leftmost <c>X-Forwarded-Proto</c> (http or https) from a trusted peer, else the request's; lower case.</summary>
    public static string Scheme(HttpContext context)
    {
        var forwarded = context.Request.Headers.GetCommaSeparatedValues("X-Forwarded-Proto");
        var scheme = forwarded.Length > 0 && FromTrustedPeer(context) ? forwarded[0].Trim().ToLowerInvariant() : null;
        return scheme is "http" or "https" ? scheme : context.Request.Scheme.ToLowerInvariant();
    }

    /// <summary>
    /// <paramref name="origin"/> (normalized) is the page origin the visitor asked for, behind proxies too. With <paramref name="comparePort"/> the
    /// port must match <see cref="Port"/> as well; without it (rate limit partitions) any port of the host counts.
    /// </summary>
    public static bool IsRequestOrigin(HttpContext context, string origin, bool comparePort = false) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.Scheme == Scheme(context) && uri.Host == Host(context)
        && (!comparePort || uri.Port == Port(context));

    /// <summary>
    /// The port the visitor asked for: from a trusted peer the port of the leftmost <c>X-Forwarded-Host</c>, else its <c>X-Forwarded-Port</c>, else
    /// the default port of <see cref="Scheme"/> when it forwarded the host; otherwise the request's own port, else the scheme's default.
    /// </summary>
    public static int Port(HttpContext context)
    {
        var scheme = Scheme(context);
        var standard = scheme == "https" ? 443 : 80;
        var forwardedHost = context.Request.Headers.GetCommaSeparatedValues("X-Forwarded-Host");
        var forwardedPort = context.Request.Headers.GetCommaSeparatedValues("X-Forwarded-Port");
        if ((forwardedHost.Length > 0 || forwardedPort.Length > 0) && FromTrustedPeer(context))
        {
            if (forwardedHost.Length > 0 && HostString.FromUriComponent(forwardedHost[0].Trim()).Port is { } hostPort)
            {
                return hostPort;
            }

            if (forwardedPort.Length > 0 && int.TryParse(forwardedPort[0].Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port)
                && port is > 0 and <= 65535)
            {
                return port;
            }

            if (forwardedHost.Length > 0)
            {
                return standard;
            }
        }

        return context.Request.Host.Port ?? standard;
    }

    private static bool FromTrustedPeer(HttpContext context) =>
        context.RequestServices.GetRequiredService<TrustedProxies>().IsTrusted(Peer(context));

    private static IPAddress? Peer(HttpContext context) => context.Connection.RemoteIpAddress is { } peer ? Unmap(peer) : null;

    /// <summary>Exact compare of normalized hosts.</summary>
    public static bool HostMatches(string host, IReadOnlyList<string> domains)
    {
        var wanted = Normalize(host);
        return wanted.Length > 0 && domains.Any(d => Normalize(d) == wanted);
    }

    private static IPAddress Unmap(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    private static string Normalize(string host)
    {
        host = host.Trim();
        if (host.StartsWith('['))
        {
            var end = host.IndexOf(']');
            host = end > 0 ? host[..(end + 1)] : host;
        }
        else if (host.Count(c => c == ':') == 1)
        {
            host = host[..host.IndexOf(':')];
        }

        return host.TrimEnd('.').ToLowerInvariant();
    }
}
