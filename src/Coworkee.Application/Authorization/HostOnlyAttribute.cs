namespace Coworkee.Application.Authorization;

/// <summary>
/// On a command or query that changes or reads something of the whole installation (shared by every tenant): only users of the system tenant
/// send it, on top of its permissions. Admins of other tenants may hold the same permissions; this keeps them out.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class HostOnlyAttribute : Attribute;
