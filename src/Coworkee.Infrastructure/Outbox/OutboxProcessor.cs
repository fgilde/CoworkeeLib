using System.Text.Json;
using Coworkee.Contracts.Configuration;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Infrastructure.Outbox;

public sealed partial class OutboxProcessor<TContext>(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OutboxProcessor<TContext>> logger)
    where TContext : CoworkeeDbContext
{
    public const int MaxAttempts = 5;

    /// <summary>How long a claimed message is left to its round before another round takes it again (its process may have stopped).</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    public async Task<int> ProcessBatchAsync(int batchSize, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var claimed = clock.GetUtcNow();
        var messages = await ClaimAsync(db, claimed, batchSize, cancellationToken);

        // each outcome is saved at once: a batch cut off (scale-in, redeploy) neither runs what it handled again nor forgets an attempt
        for (var index = 0; index < messages.Count; index++)
        {
            var message = messages[index];
            // a long batch (handlers waiting for timeouts) gives back what it did not reach before another round may take it
            if (clock.GetUtcNow() - claimed > Lease / 2)
            {
                await GiveBackAsync(db, messages.Skip(index));
                return index;
            }

            try
            {
                var type = Type.GetType(message.Type, throwOnError: true)!;
                var payload = JsonSerializer.Deserialize(message.Payload, type)!;
                using var actor = CurrentUserScope.Begin(new ImpersonatedUser(message.ActorId, message.TenantId, message.ImpersonatorId));
                await using var handlerScope = scopes.CreateAsyncScope();
                if (payload is IDomainEvent domainEvent)
                {
                    await DomainEventDispatch.DispatchAsync(domainEvent, handlerScope.ServiceProvider, cancellationToken);
                }

                foreach (var relay in handlerScope.ServiceProvider.GetServices<IOutboxRelay>())
                {
                    await relay.RelayAsync(message, payload, cancellationToken);
                }

                message.ProcessedAt = clock.GetUtcNow();
                message.NextAttemptAt = null;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // stopping: this one keeps its claim and counted attempt, the rest goes back
                await GiveBackAsync(db, messages.Skip(index + 1));
                throw;
            }
            // a handler's own timeout (TaskCanceledException) is a failure like any other
            catch (Exception exception)
            {
                message.NextAttemptAt = clock.GetUtcNow().AddSeconds(Math.Pow(2, message.Attempts));
                message.Error = exception.Message;
                LogFailed(exception, message.Id);
            }

            await db.SaveChangesAsync(CancellationToken.None);
        }

        return messages.Count;
    }

    // the attempt counts when a round takes the message, so one whose round never ends (its process stopped) still runs out of attempts;
    // other rounds skip it until the lease ends. The transaction only spans the claim: it holds the row locks; SQLite has none and needs none
    private async Task<List<OutboxMessage>> ClaimAsync(TContext db, DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.IsSqlite() ? null : await db.Database.BeginTransactionAsync(cancellationToken);
        var messages = await Pending(db, now, batchSize).ToListAsync(cancellationToken);
        foreach (var message in messages)
        {
            message.Attempts++;
            message.NextAttemptAt = now + Lease;
        }

        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return messages;
    }

    private static async Task GiveBackAsync(TContext db, IEnumerable<OutboxMessage> messages)
    {
        foreach (var message in messages)
        {
            message.Attempts--;
            message.NextAttemptAt = null;
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }

    // rows another instance holds are skipped, not waited for
    private static IQueryable<OutboxMessage> Pending(TContext db, DateTimeOffset now, int batchSize) => db.Database.Provider() switch
    {
        DatabaseProviders.SqlServer => db.Set<OutboxMessage>().FromSql($"""
            SELECT TOP ({batchSize}) * FROM cw.OutboxMessages WITH (UPDLOCK, READPAST, ROWLOCK)
            WHERE ProcessedAt IS NULL AND Attempts < {MaxAttempts} AND (NextAttemptAt IS NULL OR NextAttemptAt <= {now})
            ORDER BY OccurredAt
            """),
        // ponytail: SQLite has one writer at a time and no row locks; several processes may pick the same message, handlers are idempotent through the inbox
        DatabaseProviders.Sqlite => db.Set<OutboxMessage>()
            .Where(m => m.ProcessedAt == null && m.Attempts < MaxAttempts && (m.NextAttemptAt == null || m.NextAttemptAt <= now))
            .OrderBy(m => m.OccurredAt).Take(batchSize),
        _ => db.Set<OutboxMessage>().FromSql($"""
            SELECT * FROM cw."OutboxMessages"
            WHERE "ProcessedAt" IS NULL AND "Attempts" < {MaxAttempts} AND ("NextAttemptAt" IS NULL OR "NextAttemptAt" <= {now})
            ORDER BY "OccurredAt" LIMIT {batchSize} FOR UPDATE SKIP LOCKED
            """),
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {MessageId} failed")]
    private partial void LogFailed(Exception exception, Guid messageId);
}
