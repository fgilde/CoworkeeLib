namespace Coworkee.Workflows.Elsa;

/// <summary>What the trigger "Entity changed" starts on (any tenant; the workflow runs in the tenant of the change).</summary>
public sealed record EntityChangeStimulus(string EntityType, string Action);

/// <summary>What a running instance waits for with "Entity changed": a change of its own tenant only.</summary>
public sealed record TenantEntityChangeStimulus(string EntityType, string Action, Guid? TenantId);
