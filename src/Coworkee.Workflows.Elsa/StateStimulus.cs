namespace Coworkee.Workflows.Elsa;

/// <summary>What the trigger "Workflow state reached" starts on (any tenant; the workflow runs in the tenant of the transition); Elsa matches stimuli by the hash of these values.</summary>
public sealed record StateStimulus(string EntityType, string State);

/// <summary>What a running instance waits for with "Workflow state reached": a transition of its own tenant only.</summary>
public sealed record TenantStateStimulus(string EntityType, string State, Guid? TenantId);
