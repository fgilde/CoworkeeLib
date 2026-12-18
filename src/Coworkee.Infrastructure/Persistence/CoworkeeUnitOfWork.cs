using Coworkee.Application;
using Coworkee.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Infrastructure.Persistence;

/// <summary>
/// Saves the external contexts with changes first, then the app's context; there is no transaction across the databases. Contexts on the connection of
/// the app's context (a package's context, <see cref="IEntityDbContextSource"/>) are saved with it in one transaction: all of it or nothing.
/// </summary>
internal sealed class CoworkeeUnitOfWork(IServiceProvider services, CoworkeeDbContext app) : IUnitOfWork
{
    // ponytail: the app's context only; external contexts in a transaction of their own count when a shared load reads them
    public bool InTransaction => app.Database.CurrentTransaction is not null;

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        var shared = new List<DbContext>();
        foreach (var context in services.GetService<EntityDbContexts>()?.All(services) ?? [])
        {
            if (!context.ChangeTracker.HasChanges())
            {
                continue;
            }

            if (PackageTransactions.SharesConnection(context, app))
            {
                shared.Add(context);
            }
            else
            {
                await SaveAsync(context, cancellationToken);
            }
        }

        if (shared.Count == 0)
        {
            await SaveAsync(app, cancellationToken);
            return;
        }

        // ponytail: an execution strategy that retries refuses this transaction (EF throws, nothing is saved); wrap it in the strategy when an app needs both
        await using var transaction = InTransaction ? null : await app.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            foreach (var context in shared)
            {
                // a context opened inside a transaction of the caller without joining it
                PackageTransactions.Join(context, app);
                await SaveAsync(context, cancellationToken);
            }

            await SaveAsync(app, cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch when (transaction is not null)
        {
            // the rollback tells the change sinks to drop what the saves handed them
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private static async Task SaveAsync(DbContext context, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrencyConflictException("The entity was changed by someone else.", exception);
        }
    }
}
