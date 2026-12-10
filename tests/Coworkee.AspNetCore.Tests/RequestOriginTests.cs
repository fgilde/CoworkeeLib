using System.Net;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.AspNetCore.Tests;

public sealed class RequestOriginTests
{
    private static DefaultHttpContext Context(string? peer, string? forwardedFor = null, string? host = null, string? forwardedHost = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(Options.Create(new ForwardedHeadersTrustOptions()));
        services.AddSingleton<TrustedProxies>();
        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        context.Connection.RemoteIpAddress = peer is null ? null : IPAddress.Parse(peer);
        if (forwardedFor is not null)
        {
            context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        }

        if (host is not null)
        {
            context.Request.Headers.Host = host;
        }

        if (forwardedHost is not null)
        {
            context.Request.Headers["X-Forwarded-Host"] = forwardedHost;
        }

        return context;
    }

    [Theory]
    [InlineData("10.0.0.5", "198.51.100.1, 203.0.113.7", "203.0.113.7")]
    [InlineData("198.51.100.9", "1.2.3.4", "198.51.100.9")]
    [InlineData("10.0.0.5", "6.6.6.6, 203.0.113.7, 10.0.0.9", "203.0.113.7")]
    [InlineData("::ffff:10.0.0.5", "203.0.113.7", "203.0.113.7")]
    [InlineData("10.0.0.5", "10.0.0.7", "10.0.0.7")]
    [InlineData("10.0.0.5", "garbage, 10.0.0.9", "10.0.0.9")]
    [InlineData("10.0.0.5", "2001:db8::1", "2001:db8::1")]
    [InlineData("10.0.0.5", null, "10.0.0.5")]
    [InlineData("10.0.0.5", "198.51.100.1, 203.0.113.7:51234", "203.0.113.7")]
    [InlineData("10.0.0.5", "[2001:db8::7]:443", "2001:db8::7")]
    public void Forwarded_for_is_trusted_only_from_known_proxies(string peer, string? forwardedFor, string expected) =>
        RequestOrigin.ClientAddress(Context(peer, forwardedFor)).ShouldBe(IPAddress.Parse(expected));

    [Fact]
    public void A_missing_client_address_matches_no_range()
    {
        RequestOrigin.ClientAddress(Context(null)).ShouldBeNull();
        RequestOrigin.ClientAddress(Context(null, "203.0.113.7")).ShouldBeNull();
        IpRange.AnyContains([IpRange.Parse("0.0.0.0/0")], null).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Tracking.Example.com:8443")]
    [InlineData("tracking.example.com.")]
    [InlineData("TRACKING.example.com.:443")]
    public void Host_drops_port_case_and_trailing_dot(string header) =>
        RequestOrigin.Host(Context("198.51.100.9", host: header)).ShouldBe("tracking.example.com");

    [Fact]
    public void Forwarded_host_counts_only_from_a_trusted_peer()
    {
        RequestOrigin.Host(Context("10.0.0.5", host: "internal:8080", forwardedHost: "Public.Example.com, other")).ShouldBe("public.example.com");
        RequestOrigin.Host(Context("198.51.100.9", host: "real.example.com", forwardedHost: "evil.example.com")).ShouldBe("real.example.com");
    }

    [Fact]
    public void Forwarded_scheme_counts_only_from_a_trusted_peer_and_only_http_or_https()
    {
        static DefaultHttpContext With(string peer, string proto)
        {
            var context = Context(peer);
            context.Request.Scheme = "http";
            context.Request.Headers["X-Forwarded-Proto"] = proto;
            return context;
        }

        RequestOrigin.Scheme(With("10.0.0.5", "HTTPS, http")).ShouldBe("https");
        RequestOrigin.Scheme(With("198.51.100.9", "https")).ShouldBe("http");
        RequestOrigin.Scheme(With("10.0.0.5", "javascript")).ShouldBe("http");
    }

    [Fact]
    public void Hosts_match_exactly_after_normalizing()
    {
        RequestOrigin.HostMatches("tracking.example.com", ["Tracking.Example.com."]).ShouldBeTrue();
        RequestOrigin.HostMatches("evil-tracking.example.com", ["tracking.example.com"]).ShouldBeFalse();
        RequestOrigin.HostMatches("sub.tracking.example.com", ["tracking.example.com"]).ShouldBeFalse();
        RequestOrigin.HostMatches("", [""]).ShouldBeFalse();
    }
}
