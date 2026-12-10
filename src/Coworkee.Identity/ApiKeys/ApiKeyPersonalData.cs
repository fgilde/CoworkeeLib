using Coworkee.Application.Privacy;
using Coworkee.Contracts.Widgets;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;

namespace Coworkee.Identity.ApiKeys;

internal sealed class ApiKeyPersonalData(CoworkeeDbContext db, HybridCache cache) : IPersonalDataContributor
{
    public string Section => "apiKeys";

    public async Task<object?> ExportAsync(PersonalDataSubject subject, CancellationToken cancellationToken) =>
        await Mine(subject).AsNoTracking().OrderBy(k => k.CreatedAt)
            .Select(k => new { k.Name, k.Description, k.Prefix, k.Scopes, k.CreatedAt, k.ExpiresAt, k.LastUsedAt, k.LastUsedIp, k.RevokedAt })
            .ToListAsync(cancellationToken);

    /// <summary>His keys go; keys of others he revoked keep the revocation, without his id.</summary>
    public async Task EraseAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        // ExecuteDelete skips the save interceptors: the origins of his publishable keys leave the widget CORS here
        if (await Mine(subject).ExecuteDeleteAsync(cancellationToken) > 0)
        {
            await cache.RemoveByTagAsync(WidgetOrigin.CacheTag, cancellationToken);
        }

        var erased = (Guid?)PersonalDataSubject.ErasedUserId;
        await db.Set<ApiKey>().IgnoreQueryFilters().Where(k => k.RevokedBy == subject.UserId).ExecuteUpdateAsync(s => s.SetProperty(k => k.RevokedBy, erased), cancellationToken);
    }

    private IQueryable<ApiKey> Mine(PersonalDataSubject subject) => db.Set<ApiKey>().IgnoreQueryFilters().Where(k => k.UserId == subject.UserId);
}
