namespace Coworkee.Contracts.Configuration;

/// <summary>
/// Midway, the debugging proxy of the app host (<c>Coworkee:Midway</c>). The app host fills the addresses when it runs Midway; without them the setting
/// <c>Midway.RouteOutgoingRequests</c> is not offered and nothing goes through Midway.
/// </summary>
public sealed class CoworkeeMidwayOptions
{
    public const string Section = "Coworkee:Midway";

    /// <summary>Midway's UI and API, as the services reach it: the certificate authority comes from <c>{Url}/api/ca.crt</c>.</summary>
    public string? Url { get; set; }

    /// <summary>Midway's forward proxy, which the outgoing calls of the services go through while <c>Midway.RouteOutgoingRequests</c> is on.</summary>
    public string? ProxyUrl { get; set; }

    /// <summary>Midway's capture listener: it answers every request itself and records it, a target for webhook tests.</summary>
    public string? CaptureUrl { get; set; }

    /// <summary>
    /// The default of the setting <c>Midway.RouteOutgoingRequests</c> (off): a value an administrator saved wins over it, <em>Reset</em> goes back to it.
    /// Without Midway's addresses it does nothing (the service logs a warning).
    /// </summary>
    public bool RouteOutgoingRequests { get; set; }

    /// <summary>Whether the app host wired Midway: its API and forward proxy are known.</summary>
    public bool IsWired => Uri.TryCreate(Url, UriKind.Absolute, out _) && Uri.TryCreate(ProxyUrl, UriKind.Absolute, out _);
}
