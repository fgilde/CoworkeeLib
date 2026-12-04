using Coworkee.Contracts.Realtime;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Coworkee.Workflows.Elsa.Switches;

/// <summary>
/// Which Elsa workflow definitions are switched off, kept in the app's database (<see cref="WorkflowSwitch"/>): Elsa's own publish state of a code-first
/// workflow is overwritten at every start. Studio's publish and retract and the workflows page write it; the workflow providers read it at start.
/// Without the table (the migration is missing) nothing can be switched off for good: reads see no switch and writes are skipped, with a warning.
/// </summary>
internal sealed partial class ElsaWorkflowSwitches(IServiceScopeFactory scopes, ILogger<ElsaWorkflowSwitches> logger)
{
    public static readonly string Topic = RealtimeTopics.Type(nameof(WorkflowSwitch));

    private static readonly TimeSpan[] Retries = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(9)];

    /// <summary>The switched-off definitions; a passing database error is tried again and then fails, so a start never publishes a switched-off workflow.</summary>
    public async Task<HashSet<string>> DisabledAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            await using var scope = scopes.CreateAsyncScope();
            try
            {
                var off = await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<WorkflowSwitch>().AsNoTracking()
                    .Where(s => !s.Enabled).Select(s => s.DefinitionId).ToListAsync(cancellationToken);
                return off.ToHashSet(StringComparer.Ordinal);
            }
            catch (Exception exception) when (IsMissingTable(exception))
            {
                // without the table nothing can have been switched off either
                LogMissingTable(exception);
                return [];
            }
            catch (Exception exception) when (exception is not OperationCanceledException && attempt < Retries.Length)
            {
                LogRetry(exception, attempt + 1);
                await Task.Delay(Retries[attempt], cancellationToken);
            }
        }
    }

    /// <summary>The switches of these definitions, or null when the table is missing.</summary>
    public async Task<Dictionary<string, WorkflowSwitch>?> FindAsync(CoworkeeDbContext db, IReadOnlyCollection<string> definitionIds, CancellationToken cancellationToken)
    {
        try
        {
            return await db.Set<WorkflowSwitch>().AsNoTracking().Where(s => definitionIds.Contains(s.DefinitionId))
                .ToDictionaryAsync(s => s.DefinitionId, StringComparer.Ordinal, cancellationToken);
        }
        catch (Exception exception) when (IsMissingTable(exception))
        {
            LogMissingTable(exception);
            return null;
        }
    }

    /// <summary>
    /// Stores the switch as the current user (audited) in a save of its own, idempotently: a retry repairs a row an earlier attempt missed. A definition that
    /// was never switched off needs no row to be on. The open workflow pages reload either way.
    /// </summary>
    public async Task RecordAsync(string definitionId, bool enabled, int? publishedVersion, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        try
        {
            var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
            var row = await db.Set<WorkflowSwitch>().SingleOrDefaultAsync(s => s.DefinitionId == definitionId, cancellationToken);
            var version = enabled ? null : publishedVersion ?? row?.PublishedVersion;
            if (row is null && !enabled)
            {
                db.Add(new WorkflowSwitch { DefinitionId = definitionId, Enabled = false, PublishedVersion = version });
            }
            else if (row is not null && (row.Enabled != enabled || row.PublishedVersion != version))
            {
                (row.Enabled, row.PublishedVersion) = (enabled, version);
            }

            if (db.ChangeTracker.HasChanges())
            {
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception exception) when (IsMissingTable(exception))
        {
            LogMissingTable(exception);
        }
        catch (DbUpdateException exception)
        {
            // another instance stored the same switch at the same moment
            LogRace(exception, definitionId);
        }

        await PublishAsync(scope.ServiceProvider, cancellationToken);
    }

    // the pages belong to the system organisation; a publish from code without a signed-in user reaches them too
    private static async Task PublishAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantId = await services.GetRequiredService<ITenantDirectory>().GetSystemTenantIdAsync(cancellationToken);
        await services.GetRequiredService<IRealtimePublisher>().PublishAsync(tenantId, Topic, RealtimeEventTypes.Signal, new object(), cancellationToken);
    }

    /// <summary>The table of the switches does not exist (Postgres 42P01, SQL Server 208, SQLite "no such table").</summary>
    public static bool IsMissingTable(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UndefinedTable } or SqlException { Number: 208 }
                || (current is SqliteException { SqliteErrorCode: 1 } && current.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The table cw.WorkflowSwitches is missing (add the migration WorkflowSwitches): no Elsa workflow stays switched off after a restart")]
    private partial void LogMissingTable(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The switched-off Elsa workflows could not be read (attempt {Attempt}); trying again")]
    private partial void LogRetry(Exception exception, int attempt);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The switch of the Elsa workflow {DefinitionId} was stored by another instance")]
    private partial void LogRace(Exception exception, string definitionId);
}
