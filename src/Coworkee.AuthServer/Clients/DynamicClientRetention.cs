using Coworkee.Application.Retention;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;

namespace Coworkee.AuthServer.Clients;

/// <summary>
/// Clients that registered themselves (<see cref="DynamicRegistration"/>) before the day and got no token since: a connection given up in ChatGPT or Claude
/// leaves its client behind, and every new connection registers another one. Clients an administrator changed (adopted) stay. Runs with the retention
/// module (Coworkee.Retention); without it they stay until deleted by hand, <see cref="Contracts.Configuration.DynamicClientRegistrationOptions.MaxClients"/>
/// bounds them either way.
/// </summary>
internal sealed class DynamicClientRetention(CoworkeeDbContext db, IOpenIddictApplicationManager applications) : IRetentionTarget
{
    public string Key => "auth-dynamic-clients";

    public string Title => "Unused self-registered applications";

    public string? Description => "Applications MCP clients registered themselves that have not signed anyone in since; the applications of the configuration and those made by hand stay.";

    public int? DefaultDays => 30;

    public async Task<long> CountAsync(DateTimeOffset before, CancellationToken cancellationToken) => await Unused(before).LongCountAsync(cancellationToken);

    // in batches: never more than one batch of rows in memory
    public async Task<long> DeleteAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        var deleted = 0L;
        while (await Unused(before).Select(a => a.Id).Take(Batch).ToListAsync(cancellationToken) is { Count: > 0 } batch)
        {
            var now = await DynamicRegistration.DeleteAsync(applications, batch, cancellationToken);
            deleted += now;
            if (now == 0)
            {
                break;
            }
        }

        return deleted;
    }

    private const int Batch = 100;

    // registered before the day (the id tells, DynamicRegistration.IdAt), not adopted, and without a token since
    private IQueryable<OpenIddictEntityFrameworkCoreApplication<Guid>> Unused(DateTimeOffset before)
    {
        var date = before.UtcDateTime;
        var registered = DynamicRegistration.IdAt(before);
        return DynamicRegistration.NotAdopted(db)
            .Where(a => string.Compare(a.ClientId, registered) < 0 && !a.Tokens.Any(t => t.CreationDate >= date))
            .OrderBy(a => a.ClientId);
    }
}
