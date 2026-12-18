using Coworkee.Application;
using Coworkee.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Infrastructure.Persistence;

/// <summary>
/// Saves the external contexts with changes first, then the app's context; there is no transaction across the databases. Contexts on the connection of
/// the app's context (a package's context, <see cref="IEntityDbContextSource"/>) are saved with it in one transaction: all of it or nothing.
/// </summary>
/// <remarks>
/// When such a save fails, nothing of it is in the database and the change trackers of these contexts and of the app's context are emptied: some had
/// accepted their changes already, so a second save would write the rest without them. The caller does the work again. Not supported together with
/// contexts on the app's connection: an ambient <c>TransactionScope</c> or a transaction the connection was enlisted in by hand (the unit of work begins a
/// transaction of the app's context), and an execution strategy that retries (EF refuses the transaction; nothing is saved).
/// </remarks>
internal sealed class CoworkeeUnitOfWork(IServiceProvider services, CoworkeeDbContext app) : IUnitOfWork
{
    private const string Savepoint = "CoworkeeUnitOfWork";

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

        // in a transaction of the caller a savepoint takes its place: the caller may still commit after a failure
        var transaction = InTransaction ? null : await app.Database.BeginTransactionAsync(cancellationToken);
        var savepoint = transaction is null && app.Database.CurrentTransaction is { SupportsSavepoints: true };
        try
        {
            if (savepoint)
            {
                await app.Database.CurrentTransaction!.CreateSavepointAsync(Savepoint, cancellationToken);
            }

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
        catch
        {
            await UndoAsync(transaction, savepoint);
            // a context saved before the failure holds its rows as saved, the others still hold theirs as pending
            foreach (var context in shared.Append(app))
            {
                context.ChangeTracker.Clear();
            }

            throw;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }

            // out of a transaction that is over, also for a context no interceptor of the app's context knows (an external one on its connection)
            foreach (var context in shared)
            {
                PackageTransactions.Join(context, app);
            }
        }
    }

    // the rollback tells the change sinks to drop what the saves handed them; when it fails too, the failure of the save is the one to report
    private async Task UndoAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction, bool savepoint)
    {
        try
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            else if (savepoint && app.Database.CurrentTransaction is { } current)
            {
                await current.RollbackToSavepointAsync(Savepoint, CancellationToken.None);
            }
        }
        catch (Exception)
        {
            // disposing the transaction ends it; the connection that could not roll back is broken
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
