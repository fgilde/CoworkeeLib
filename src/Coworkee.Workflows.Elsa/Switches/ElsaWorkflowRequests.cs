using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Workflows;
using Coworkee.Core.Results;
using Coworkee.Infrastructure.Persistence;
using VersionOptions = Elsa.Common.Models.VersionOptions;
using Elsa.Workflows;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Filters;
using INotificationSender = Elsa.Mediator.Contracts.INotificationSender;
using Elsa.Workflows.Management.Models;
using Elsa.Workflows.Management.Notifications;
using FluentValidation;
using Microsoft.Extensions.Configuration;

namespace Coworkee.Workflows.Elsa.Switches;

[RequiresPermission(ElsaPermissions.Manage)]
[Description("Lists the Elsa workflow definitions with their latest version, whether they are switched on, their running and faulted instances and who switched them last.")]
public sealed record GetElsaWorkflowsQuery : IQuery<Result<ElsaWorkflowListDto>>;

[RequiresPermission(ElsaPermissions.Manage)]
[Description("Switches an Elsa workflow definition on (publishes its latest version) or off (retracts it); a switched-off workflow stays off after a restart.")]
public sealed record SwitchElsaWorkflowCommand(string DefinitionId, bool Enabled) : ICommand<Result<ElsaWorkflowDto>>;

internal sealed class SwitchElsaWorkflowValidator : AbstractValidator<SwitchElsaWorkflowCommand>
{
    public SwitchElsaWorkflowValidator() => RuleFor(c => c.DefinitionId).NotEmpty().MaximumLength(WorkflowSwitch.DefinitionIdLength);
}

internal sealed class ElsaWorkflowHandlers(
    IWorkflowDefinitionStore definitions, IWorkflowInstanceStore instances, IWorkflowDefinitionPublisher publisher, INotificationSender notifications,
    ElsaWorkflowSwitches switches, CoworkeeDbContext db, IConfiguration configuration, IServiceProvider services)
    : IHandler<GetElsaWorkflowsQuery, Result<ElsaWorkflowListDto>>,
      IHandler<SwitchElsaWorkflowCommand, Result<ElsaWorkflowDto>>
{
    public async Task<Result<ElsaWorkflowListDto>> HandleAsync(GetElsaWorkflowsQuery request, CancellationToken cancellationToken)
    {
        if (!await ElsaHost.IsHostAsync(services, cancellationToken))
        {
            return ElsaHost.Forbidden;
        }

        var latest = (await definitions.FindManyAsync(new WorkflowDefinitionFilter { VersionOptions = VersionOptions.Latest }, cancellationToken))
            .Where(d => !d.IsSystem).ToList();
        var published = (await definitions.FindManyAsync(new WorkflowDefinitionFilter { VersionOptions = VersionOptions.Published }, cancellationToken))
            .ToDictionary(d => d.DefinitionId, d => d.Version, StringComparer.Ordinal);
        var stored = await switches.FindAsync(db, [.. latest.Select(d => d.DefinitionId)], cancellationToken);
        var rows = new List<ElsaWorkflowDto>();
        // ponytail: two counts per definition; one grouped query if apps ever keep hundreds of definitions
        foreach (var definition in latest.OrderBy(NameOf, StringComparer.CurrentCultureIgnoreCase))
        {
            rows.Add(await ToDtoAsync(definition, published.TryGetValue(definition.DefinitionId, out var version) ? version : null, stored, cancellationToken));
        }

        return new ElsaWorkflowListDto(rows, configuration[$"{ElsaWorkflowOptions.Section}:StudioUrl"] is { Length: > 0 } studio ? studio.TrimEnd('/') : null, stored is not null);
    }

    public async Task<Result<ElsaWorkflowDto>> HandleAsync(SwitchElsaWorkflowCommand request, CancellationToken cancellationToken)
    {
        if (!await ElsaHost.IsHostAsync(services, cancellationToken))
        {
            return ElsaHost.Forbidden;
        }

        var latest = await FindAsync(request.DefinitionId, VersionOptions.Latest, cancellationToken);
        if (latest is null || latest.IsSystem)
        {
            return Error.NotFound("elsa.workflow_not_found", $"There is no workflow {request.DefinitionId}.");
        }

        var current = await FindAsync(request.DefinitionId, VersionOptions.Published, cancellationToken);
        var retracted = current?.Version;
        if (request.Enabled && current is null)
        {
            // the version that ran before it was switched off, not a newer draft nobody published
            var remembered = (await switches.FindAsync(db, [request.DefinitionId], cancellationToken))?.GetValueOrDefault(request.DefinitionId)?.PublishedVersion;
            current = remembered is { } version && version != latest.Version ? await FindAsync(request.DefinitionId, VersionOptions.SpecificVersion(version), cancellationToken) : null;
            if (current is not null)
            {
                // without Elsa's publish checks (WorkflowDefinitionPublishing): this version passed them when it was published before
                current.IsPublished = true;
                await definitions.SaveAsync(current, cancellationToken);
                await notifications.SendAsync(new WorkflowDefinitionPublished(current, new AffectedWorkflows([])), cancellationToken);
            }
            else
            {
                var result = await publisher.PublishAsync(latest, cancellationToken);
                if (!result.Succeeded)
                {
                    return Error.Validation("elsa.workflow_invalid", string.Join(" ", result.ValidationErrors.Select(e => e.Message)));
                }

                current = latest;
            }
        }
        else if (!request.Enabled && current is not null)
        {
            await publisher.RetractAsync(current, cancellationToken);
            current = null;
        }

        // Elsa's notifications stored the switch already; stored again (idempotent) so a retry repairs what a failed attempt left behind
        await switches.RecordAsync(request.DefinitionId, request.Enabled, retracted, cancellationToken);
        return await ToDtoAsync(latest, current?.Version, await switches.FindAsync(db, [request.DefinitionId], cancellationToken), cancellationToken);
    }

    private Task<global::Elsa.Workflows.Management.Entities.WorkflowDefinition?> FindAsync(string definitionId, VersionOptions version, CancellationToken cancellationToken) =>
        definitions.FindAsync(new WorkflowDefinitionFilter { DefinitionId = definitionId, VersionOptions = version }, cancellationToken);

    // C# workflows have no name unless their builder gives one: their definition id is the class name
    private static string NameOf(global::Elsa.Workflows.Management.Entities.WorkflowDefinition definition) =>
        string.IsNullOrWhiteSpace(definition.Name) ? definition.DefinitionId : definition.Name;

    private async Task<ElsaWorkflowDto> ToDtoAsync(
        global::Elsa.Workflows.Management.Entities.WorkflowDefinition definition, int? publishedVersion, Dictionary<string, WorkflowSwitch>? switches, CancellationToken cancellationToken)
    {
        var running = await instances.CountAsync(new WorkflowInstanceFilter { DefinitionId = definition.DefinitionId, WorkflowStatus = WorkflowStatus.Running }, cancellationToken);
        var faulted = await instances.CountAsync(new WorkflowInstanceFilter { DefinitionId = definition.DefinitionId, WorkflowSubStatus = WorkflowSubStatus.Faulted }, cancellationToken);
        var switched = switches?.GetValueOrDefault(definition.DefinitionId);
        return new ElsaWorkflowDto(
            definition.DefinitionId, NameOf(definition), definition.Description, definition.ProviderName is not null, definition.Version, publishedVersion,
            publishedVersion is not null, running, faulted, switched?.ModifiedAt ?? switched?.CreatedAt, switched?.ModifiedBy ?? switched?.CreatedBy);
    }
}
