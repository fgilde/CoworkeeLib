using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Files.Attachments;

/// <param name="needsSet">A type named while the app runs: without an OData set of the type nobody sees its records (a type of the app's code is seen by its organisation then).</param>
internal sealed class RecordAttachmentType<TEntity>(string entityType, bool needsSet = false) : RecordAttachmentType(entityType)
    where TEntity : class
{
    internal override Task<IQueryable<Guid>?> VisibleIdsAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        needsSet && services.GetService<ODataEntityRegistry>()?.FindSet(typeof(TEntity)) is null
            ? Task.FromResult<IQueryable<Guid>?>(null)
            : ODataEntityAccess.VisibleIdsAsync<TEntity>(services, cancellationToken);

    internal override IQueryable<Guid>? ExistingIds(CoworkeeDbContext db) => db.Model.FindEntityType(typeof(TEntity)) is null ? null : db.Set<TEntity>().IgnoreQueryFilters().Select(e => EF.Property<Guid>(e, "Id"));
}
