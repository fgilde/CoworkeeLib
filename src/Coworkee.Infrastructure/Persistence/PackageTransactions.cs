using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace Coworkee.Infrastructure.Persistence;

/// <summary>
/// On the app's context: its transaction is the transaction of every context an <see cref="IEntityDbContextSource"/> opened on its connection. SQL Server
/// refuses a command that is not in the pending transaction of its connection, and a context that does not know of the transaction would tell the change
/// sinks "committed" at the end of its save.
/// </summary>
internal sealed class PackageTransactions(IServiceProvider services, EntityDbContexts contexts) : DbTransactionInterceptor, ISaveChangesInterceptor
{
    /// <summary>Whether <paramref name="context"/> works on the connection of <paramref name="app"/>.</summary>
    internal static bool SharesConnection(DbContext context, DbContext app) =>
        app.Database.IsRelational() && context.Database.IsRelational() && ReferenceEquals(context.Database.GetDbConnection(), app.Database.GetDbConnection());

    /// <summary>Puts <paramref name="context"/> into the transaction <paramref name="app"/> is in now, or out of one that is over.</summary>
    internal static void Join(DbContext context, DbContext app)
    {
        if (!ReferenceEquals(context, app) && SharesConnection(context, app))
        {
            Join(context, app.Database.CurrentTransaction?.GetDbTransaction());
        }
    }

    public override DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
    {
        JoinOpened(eventData.Context, result);
        return result;
    }

    public override ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        JoinOpened(eventData.Context, result);
        return ValueTask.FromResult(result);
    }

    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => JoinOpened(eventData.Context, null);

    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        JoinOpened(eventData.Context, null);
        return Task.CompletedTask;
    }

    public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => JoinOpened(eventData.Context, null);

    public override Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        JoinOpened(eventData.Context, null);
        return Task.CompletedTask;
    }

    // EF disposes the transaction of a failed save without a rollback event: the opened contexts would keep it
    public void SaveChangesFailed(DbContextErrorEventData eventData) => JoinOpened(eventData.Context, eventData.Context?.Database.CurrentTransaction?.GetDbTransaction());

    public Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        SaveChangesFailed(eventData);
        return Task.CompletedTask;
    }

    // the event carries the transaction: the app's context does not have it yet when it starts, and still has it when it ends
    private void JoinOpened(DbContext? app, DbTransaction? transaction)
    {
        if (app is null)
        {
            return;
        }

        foreach (var context in contexts.Opened(services))
        {
            if (!ReferenceEquals(context, app) && SharesConnection(context, app))
            {
                Join(context, transaction);
            }
        }
    }

    private static void Join(DbContext context, DbTransaction? transaction)
    {
        if (ReferenceEquals(context.Database.CurrentTransaction?.GetDbTransaction(), transaction))
        {
            return;
        }

        // EF refuses a transaction while it holds another one
        context.Database.UseTransaction(null);
        if (transaction is not null)
        {
            context.Database.UseTransaction(transaction);
        }
    }
}
