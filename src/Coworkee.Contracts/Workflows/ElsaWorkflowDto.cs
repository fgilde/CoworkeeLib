namespace Coworkee.Contracts.Workflows;

/// <summary>An Elsa workflow definition on the workflows page: its latest version, whether it may start, its instances and who switched it last.</summary>
/// <param name="CodeFirst">Written in C# (<c>AddWorkflow&lt;T&gt;()</c>) or from a provider, not drawn in Elsa Studio.</param>
/// <param name="Enabled">A version is published: its triggers start instances.</param>
/// <param name="Running">Instances that run or wait (a delay, an approval, a signal).</param>
/// <param name="Faulted">Instances that ended with an error.</param>
public sealed record ElsaWorkflowDto(
    string DefinitionId,
    string Name,
    string? Description,
    bool CodeFirst,
    int Version,
    int? PublishedVersion,
    bool Enabled,
    long Running,
    long Faulted,
    DateTimeOffset? SwitchedAt,
    Guid? SwitchedBy);

/// <summary>The definitions and the address of Elsa Studio (null without a designer).</summary>
public sealed record ElsaWorkflowListDto(IReadOnlyList<ElsaWorkflowDto> Workflows, string? StudioUrl);

public sealed record ElsaWorkflowSwitchRequest(bool Enabled);
