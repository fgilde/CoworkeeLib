using Coworkee.Contracts.Workflows;
using Coworkee.Domain;

namespace Coworkee.Workflows;

/// <summary>
/// Whether an automated process (an Elsa workflow definition) may start: one row per definition that was switched, global like the definitions.
/// Without a row a process is on. Only the system organisation switches processes; a change reloads its open workflow pages.
/// </summary>
[Realtime(WorkflowPermissions.Elsa)]
public sealed class WorkflowSwitch : AuditedEntity
{
    public const int DefinitionIdLength = 200;

    public required string DefinitionId { get; set; }

    public bool Enabled { get; set; }

    /// <summary>The version that was published when the process was switched off: switching it on publishes that one again, not a newer draft.</summary>
    public int? PublishedVersion { get; set; }
}
