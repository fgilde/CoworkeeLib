namespace Coworkee.Contracts.Settings;

/// <summary>The settings of Midway, the debugging proxy of the app host; defined only while the app host wired it (<c>Coworkee:Midway</c>).</summary>
public static class MidwaySettings
{
    public const string Group = "Midway";

    /// <summary>Global: the outgoing HTTP calls of the services (webhook deliveries, external APIs) go through Midway's forward proxy.</summary>
    public const string RouteOutgoingRequests = "Midway.RouteOutgoingRequests";
}
