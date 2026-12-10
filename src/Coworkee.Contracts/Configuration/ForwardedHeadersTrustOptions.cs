namespace Coworkee.Contracts.Configuration;

/// <summary>Which peers may tell the app the real client address and host through <c>X-Forwarded-For</c> and <c>X-Forwarded-Host</c>.</summary>
public sealed class ForwardedHeadersTrustOptions
{
    public const string Section = "Coworkee:ForwardedHeaders";

    /// <summary>Loopback, private networks and the CGNAT range container ingresses use: trusted when <see cref="TrustedProxies"/> is empty.</summary>
    public static readonly string[] DefaultTrustedProxies =
        ["127.0.0.0/8", "::1/128", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10", "fc00::/7"];

    /// <summary>Addresses or ranges of trusted proxies. Configured entries replace <see cref="DefaultTrustedProxies"/>, which apply only while none are configured.</summary>
    public List<string> TrustedProxies { get; set; } = [];
}
