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

    public async Task<long> CountAsync(DateTimeOffset before, CancellationToken cancellationToken) => (await UnusedAsync(before, cancellationToken)).Count;

    public async Task<long> DeleteAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        var deleted = 0L;
        foreach (var id in await UnusedAsync(before, cancellationToken))
        {
            if (await applications.FindByIdAsync(id.ToString(), cancellationToken) is { } application)
            {
                await applications.DeleteAsync(application, cancellationToken);
                deleted++;
            }
        }

        return deleted;
    }

    // the self-registered clients (dcr_, at most MaxClients) without a token since the day, their properties read in memory; deleted through the manager,
    // which takes their authorizations and tokens along and tells the Applications page
    private async Task<List<Guid>> UnusedAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        var date = before.UtcDateTime;
        var marked = await db.Set<OpenIddictEntityFrameworkCoreApplication<Guid>>().AsNoTracking()
            .Where(a => a.ClientId!.StartsWith(DynamicRegistration.ClientIdPrefix) && a.Properties != null)
            .Where(a => !a.Tokens.Any(t => t.CreationDate >= date))
            .Select(a => new { a.Id, a.Properties })
            .ToListAsync(cancellationToken);
        return [.. marked.Where(a => DynamicRegistration.Read(a.Properties) is { Adopted: false } registration && registration.RegisteredAt < before).Select(a => a.Id)];
    }
}
