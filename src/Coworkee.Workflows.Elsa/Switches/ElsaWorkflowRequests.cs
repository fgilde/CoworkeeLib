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
using FluentValidation;
using Microsoft.EntityFrameworkCore;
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
    IWorkflowDefinitionStore definitions, IWorkflowInstanceStore instances, IWorkflowDefinitionPublisher publisher, CoworkeeDbContext db, IConfiguration configuration)
    : IHandler<GetElsaWorkflowsQuery, Result<ElsaWorkflowListDto>>,
      IHandler<SwitchElsaWorkflowCommand, Result<ElsaWorkflowDto>>
{
    public async Task<Result<ElsaWorkflowListDto>> HandleAsync(GetElsaWorkflowsQuery request, CancellationToken cancellationToken)
    {
        var latest = (await definitions.FindManyAsync(new WorkflowDefinitionFilter { VersionOptions = VersionOptions.Latest }, cancellationToken))
            .Where(d => !d.IsSystem).ToList();
        var published = (await definitions.FindManyAsync(new WorkflowDefinitionFilter { VersionOptions = VersionOptions.Published }, cancellationToken))
            .ToDictionary(d => d.DefinitionId, d => d.Version, StringComparer.Ordinal);
        var switches = await SwitchesAsync(latest.Select(d => d.DefinitionId).ToList(), cancellationToken);
        var rows = new List<ElsaWorkflowDto>();
        // ponytail: two counts per definition; one grouped query if apps ever keep hundreds of definitions
        foreach (var definition in latest.OrderBy(NameOf, StringComparer.CurrentCultureIgnoreCase))
        {
            rows.Add(await ToDtoAsync(definition, published.TryGetValue(definition.DefinitionId, out var version) ? version : null, switches, cancellationToken));
        }

        return new ElsaWorkflowListDto(rows, configuration[$"{ElsaWorkflowOptions.Section}:StudioUrl"] is { Length: > 0 } studio ? studio.TrimEnd('/') : null);
    }

    public async Task<Result<ElsaWorkflowDto>> HandleAsync(SwitchElsaWorkflowCommand request, CancellationToken cancellationToken)
    {
        var latest = await definitions.FindAsync(new WorkflowDefinitionFilter { DefinitionId = request.DefinitionId, VersionOptions = VersionOptions.Latest }, cancellationToken);
        if (latest is null || latest.IsSystem)
        {
            return Error.NotFound("elsa.workflow_not_found", $"There is no workflow {request.DefinitionId}.");
        }

        var current = await definitions.FindAsync(new WorkflowDefinitionFilter { DefinitionId = request.DefinitionId, VersionOptions = VersionOptions.Published }, cancellationToken);
        // publishing and retracting store the switch through WorkflowSwitchRecorder, as they do from Elsa Studio
        if (request.Enabled && current is null)
        {
            var result = await publisher.PublishAsync(latest, cancellationToken);
            if (!result.Succeeded)
            {
                return Error.Validation("elsa.workflow_invalid", string.Join(" ", result.ValidationErrors.Select(e => e.Message)));
            }

            current = latest;
        }
        else if (!request.Enabled && current is not null)
        {
            await publisher.RetractAsync(current, cancellationToken);
            current = null;
        }

        return await ToDtoAsync(latest, current?.Version, await SwitchesAsync([request.DefinitionId], cancellationToken), cancellationToken);
    }

    // C# workflows have no name unless their builder gives one: their definition id is the class name
    private static string NameOf(global::Elsa.Workflows.Management.Entities.WorkflowDefinition definition) =>
        string.IsNullOrWhiteSpace(definition.Name) ? definition.DefinitionId : definition.Name;

    private async Task<Dictionary<string, WorkflowSwitch>> SwitchesAsync(List<string> definitionIds, CancellationToken cancellationToken) =>
        await db.Set<WorkflowSwitch>().AsNoTracking().Where(s => definitionIds.Contains(s.DefinitionId)).ToDictionaryAsync(s => s.DefinitionId, StringComparer.Ordinal, cancellationToken);

    private async Task<ElsaWorkflowDto> ToDtoAsync(
        global::Elsa.Workflows.Management.Entities.WorkflowDefinition definition, int? publishedVersion, Dictionary<string, WorkflowSwitch> switches, CancellationToken cancellationToken)
    {
        var running = await instances.CountAsync(new WorkflowInstanceFilter { DefinitionId = definition.DefinitionId, WorkflowStatus = WorkflowStatus.Running }, cancellationToken);
        var faulted = await instances.CountAsync(new WorkflowInstanceFilter { DefinitionId = definition.DefinitionId, WorkflowSubStatus = WorkflowSubStatus.Faulted }, cancellationToken);
        var switched = switches.GetValueOrDefault(definition.DefinitionId);
        return new ElsaWorkflowDto(
            definition.DefinitionId, NameOf(definition), definition.Description, definition.ProviderName is not null, definition.Version, publishedVersion,
            publishedVersion is not null, running, faulted, switched?.ModifiedAt ?? switched?.CreatedAt, switched?.ModifiedBy ?? switched?.CreatedBy);
    }
}
