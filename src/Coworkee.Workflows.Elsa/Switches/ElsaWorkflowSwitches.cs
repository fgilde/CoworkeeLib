using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Coworkee.Workflows.Elsa.Switches;

/// <summary>
/// Which Elsa workflow definitions are switched off, kept in the app's database (<see cref="WorkflowSwitch"/>): Elsa's own publish state of a code-first
/// workflow is overwritten at every start. Studio's publish and retract and the workflows page write it; the workflow providers read it at start.
/// </summary>
internal sealed partial class ElsaWorkflowSwitches(IServiceScopeFactory scopes, ILogger<ElsaWorkflowSwitches> logger)
{
    public async Task<HashSet<string>> DisabledAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        try
        {
            var off = await scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Set<WorkflowSwitch>().AsNoTracking()
                .Where(s => !s.Enabled).Select(s => s.DefinitionId).ToListAsync(cancellationToken);
            return off.ToHashSet(StringComparer.Ordinal);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // without the table (the migration is missing) nothing can have been switched off either
            LogUnreadable(exception);
            return [];
        }
    }

    /// <summary>Stores the switch as the current user (audited, realtime) in a save of its own; a definition that was never switched off needs no row to be on.</summary>
    public async Task RecordAsync(string definitionId, bool enabled, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
        var row = await db.Set<WorkflowSwitch>().SingleOrDefaultAsync(s => s.DefinitionId == definitionId, cancellationToken);
        if (row?.Enabled == enabled || (row is null && enabled))
        {
            return;
        }

        if (row is null)
        {
            db.Add(new WorkflowSwitch { DefinitionId = definitionId, Enabled = enabled });
        }
        else
        {
            row.Enabled = enabled;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (row is null)
        {
            // another instance stored the same switch at the same moment
            LogRace(exception, definitionId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The switched-off Elsa workflows could not be read (is the migration for cw.WorkflowSwitches missing?); all start as published")]
    private partial void LogUnreadable(Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The switch of the Elsa workflow {DefinitionId} was stored by another instance")]
    private partial void LogRace(Exception exception, string definitionId);
}
