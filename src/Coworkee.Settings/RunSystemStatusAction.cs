using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Application.Status;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Settings;

/// <summary>
/// An administrator retries or deletes what a status section shows as failed (dead outbox messages, failed background jobs), one by
/// <paramref name="Key"/> or all; only in the system organisation, written to the audit log, open status pages reload. The number of items it changed.
/// </summary>
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record RunSystemStatusAction(string Section, string Action, string? Key = null) : ICommand<Result<int>>;

internal sealed class RunSystemStatusActionValidator : AbstractValidator<RunSystemStatusAction>
{
    public RunSystemStatusActionValidator()
    {
        RuleFor(r => r.Section).NotEmpty().MaximumLength(100);
        RuleFor(r => r.Action).NotEmpty().MaximumLength(100);
        RuleFor(r => r.Key).MaximumLength(200);
    }
}

internal sealed class RunSystemStatusActionHandler(
    IEnumerable<ISystemStatusContributor> contributors, ICurrentUser currentUser, IServiceProvider services, CoworkeeDbContext db, TimeProvider time)
    : IHandler<RunSystemStatusAction, Result<int>>
{
    private static readonly Error SystemOnly = Error.Forbidden("system_status.system_only", "The status of the installation is shown in the system tenant.");

    public async Task<Result<int>> HandleAsync(RunSystemStatusAction command, CancellationToken cancellationToken)
    {
        if (!await currentUser.IsInSystemTenantAsync(services, cancellationToken))
        {
            return SystemOnly;
        }

        if (contributors.OfType<ISystemStatusActions>().FirstOrDefault(c => c.Section == command.Section) is not { } section)
        {
            return Error.NotFound("system_status.section", "The status section has no such action.");
        }

        var result = await section.RunAsync(command.Action, command.Key, cancellationToken);
        if (!result.IsSuccess)
        {
            return result;
        }

        db.Add(new AuditEntry
        {
            TenantId = currentUser.TenantId,
            EntityType = "SystemStatus." + command.Section,
            EntityId = command.Key ?? "*",
            Action = command.Action.Contains("delete", StringComparison.OrdinalIgnoreCase) ? AuditAction.Deleted : AuditAction.Updated,
            ActorId = currentUser.UserId,
            ImpersonatorId = currentUser.ImpersonatorId,
            OccurredAt = time.GetUtcNow(),
            Reason = $"{command.Action}: {result.Value}",
        });
        // ponytail: sent before the pipeline commits; the other pages reload a moment later, an after-commit hook if one ever shows the old state
        if (services.GetService<IRealtimePublisher>() is { } realtime)
        {
            await realtime.PublishAsync(currentUser.TenantId, RealtimeTopics.SystemStatus, "changed", new { command.Section }, cancellationToken);
        }

        return result;
    }
}
