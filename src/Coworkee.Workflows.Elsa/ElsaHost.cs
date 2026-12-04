using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Workflows.Elsa;

/// <summary>
/// Elsa's definitions, instances and switches are global: only the administrators of the system organisation manage them (the Elsa API and Studio,
/// the workflows page), so an administrator of one organisation never changes or runs what others depend on.
/// </summary>
internal static class ElsaHost
{
    public static readonly Error Forbidden = Error.Forbidden("elsa.host_only", "Elsa workflows are managed from the system tenant.");

    public static async Task<bool> IsHostAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<ICurrentUser>().TenantId is { } tenantId
        && await services.GetRequiredService<ITenantDirectory>().IsSystemTenantAsync(tenantId, cancellationToken);
}
