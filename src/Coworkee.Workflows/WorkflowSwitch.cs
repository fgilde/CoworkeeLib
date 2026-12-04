using Coworkee.Contracts.Workflows;
using Coworkee.Domain;

namespace Coworkee.Workflows;

/// <summary>
/// Whether an automated process (an Elsa workflow definition) may start: one row per definition that was switched, global like the definitions.
/// Without a row a process is on. A change reloads the open workflow pages of the organisation of whoever switched it.
/// </summary>
[Realtime(WorkflowPermissions.Elsa)]
public sealed class WorkflowSwitch : AuditedEntity
{
    public const int DefinitionIdLength = 200;

    public required string DefinitionId { get; set; }

    public bool Enabled { get; set; }
}
