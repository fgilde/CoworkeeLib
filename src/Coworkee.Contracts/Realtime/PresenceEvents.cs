namespace Coworkee.Contracts.Realtime;

/// <summary>
/// Who of the tenant is online and with which status: <see cref="Changed"/> with a <see cref="PresenceDto"/> on <see cref="Topic"/>, for every change
/// of a connection or a status.
/// </summary>
public static class PresenceEvents
{
    public const string Topic = "tenant:presence";
    public const string Changed = "presence.changed";

    /// <summary>The ids of the people online (those who appear offline are left out).</summary>
    public const string Path = "/api/v1/realtime/presence";

    /// <summary>The people online with their status (<see cref="PresenceDto"/>).</summary>
    public const string UsersPath = "/api/v1/realtime/presence/users";

    /// <summary>GET the statuses and the own one (<see cref="UserStatusSetupDto"/>), PUT a <see cref="SetUserStatusRequest"/>.</summary>
    public const string StatusPath = "/api/v1/realtime/status";

    /// <summary>PUT a <see cref="SetUserAwayRequest"/>.</summary>
    public const string AwayPath = "/api/v1/realtime/status/away";
}
