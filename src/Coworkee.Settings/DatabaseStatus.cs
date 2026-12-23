using Coworkee.Application.Status;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Outbox;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.Settings;

internal sealed class DatabaseStatus(CoworkeeDbContext db, IOptions<CoworkeeServicesOptions> tools) : ISystemStatusActions
{
    public const string Retry = "outbox-retry";
    public const string Delete = "outbox-delete";
    private const int OutboxWarning = 100;
    private const int MaxAttempts = OutboxProcessor<CoworkeeDbContext>.MaxAttempts;

    public string Section => "database";

    public async Task<SystemStatusSection> GetAsync(CancellationToken cancellationToken)
    {
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        var outbox = db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null);
        // the backlog still goes out; dead messages (attempts used up) stay until an administrator retries or deletes them
        var backlog = await outbox.CountAsync(m => m.Attempts < MaxAttempts, cancellationToken);
        var retrying = await outbox.CountAsync(m => m.Attempts < MaxAttempts && m.Error != null, cancellationToken);
        var dead = await outbox.CountAsync(m => m.Attempts >= MaxAttempts, cancellationToken);
        var failing = await outbox.Where(m => m.Error != null).OrderByDescending(m => m.OccurredAt).Take(5)
            .Select(m => new { m.Id, m.Type, m.Error, m.OccurredAt, m.Attempts }).ToListAsync(cancellationToken);
        return new SystemStatusSection("database", "Database",
        [
            new("Provider", db.Database.ProviderName ?? "-"),
            new("Server version", await ServerVersionAsync(cancellationToken)),
            new("Pending migrations", pending.Count.ToString(), pending.Count == 0 ? SystemStatusLevel.Ok : SystemStatusLevel.Warning, Detail: pending.Count == 0 ? null : string.Join(", ", pending)),
            new("Outbox backlog", backlog.ToString(), backlog >= OutboxWarning ? SystemStatusLevel.Warning : SystemStatusLevel.Ok),
            new("Outbox messages with errors", retrying.ToString(), retrying == 0 ? SystemStatusLevel.Ok : SystemStatusLevel.Warning),
            new("Dead outbox messages", dead.ToString(), dead == 0 ? SystemStatusLevel.Ok : SystemStatusLevel.Error),
        ],
        [.. failing.Select(m => new SystemStatusProblem(m.Type, m.Error!, m.OccurredAt, m.Attempts >= MaxAttempts ? m.Id.ToString() : null))], Order: 1,
        Links: tools.Value.ToolLinks(("webdatastudio", "WebDataStudio")),
        Actions: dead == 0 ? null : [new(Retry, "Retry", "Retry all dead messages", dead), new(Delete, "Delete", "Delete all dead messages", dead, Destructive: true)]);
    }

    public async Task<Result<int>> RunAsync(string action, string? key, CancellationToken cancellationToken)
    {
        if (action is not (Retry or Delete))
        {
            return Error.NotFound("system_status.action", "The status section has no such action.");
        }

        var dead = db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null && m.Attempts >= MaxAttempts);
        if (key is not null)
        {
            if (!Guid.TryParse(key, out var id))
            {
                return Error.NotFound("system_status.item", "The message is gone or not dead.");
            }

            dead = dead.Where(m => m.Id == id);
        }

        // bulk on purpose (hundreds of dead messages): outbox messages are not audited, the handler writes one audit entry for the action
        var changed = action == Retry
            ? await dead.ExecuteUpdateAsync(m => m.SetProperty(x => x.Attempts, 0).SetProperty(x => x.NextAttemptAt, (DateTimeOffset?)null), cancellationToken)
            : await dead.ExecuteDeleteAsync(cancellationToken);
        return key is not null && changed == 0 ? (Result<int>)Error.NotFound("system_status.item", "The message is gone or not dead.") : changed;
    }

    private async Task<string> ServerVersionAsync(CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != System.Data.ConnectionState.Open;
        if (opened)
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            return connection.ServerVersion;
        }
        finally
        {
            if (opened)
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }
}
