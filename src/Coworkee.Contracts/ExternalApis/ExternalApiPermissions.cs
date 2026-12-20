namespace Coworkee.Contracts.ExternalApis;

public static class ExternalApiPermissions
{
    public const string GroupName = "ExternalApis";

    /// <summary>Connections (with their credentials), operations and bindings of the tenant, and every job; implies <see cref="Send"/>.</summary>
    public const string Manage = "ExternalApis.Manage";

    /// <summary>Send records through the bindings of the sets the user may read, and follow his own jobs.</summary>
    public const string Send = "ExternalApis.Send";
}

public static class ExternalApiTopics
{
    /// <summary>A signal without payload: a connection, operation, binding or job of the tenant changed (the pages ask again).</summary>
    public const string Changed = "tenant:external-apis";
}
