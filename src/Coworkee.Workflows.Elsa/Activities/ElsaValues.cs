using Elsa.Workflows;

namespace Coworkee.Workflows.Elsa.Activities;

internal static class ElsaValues
{
    /// <summary>The properties of an instance that hold who moved it last (<see cref="ElsaIdentity"/>); never taken from the workflow input.</summary>
    public const string PropertyPrefix = "Coworkee:";

    /// <summary>A Guid from the workflow input, which arrives as a Guid, a string or a JSON value depending on how it was stored.</summary>
    public static Guid? Guid(ActivityExecutionContext context, string key) =>
        context.WorkflowInput.TryGetValue(key, out var value) && System.Guid.TryParse(value?.ToString(), out var id) ? id : null;

    public static string? Text(ActivityExecutionContext context, string key) =>
        context.WorkflowInput.TryGetValue(key, out var value) ? value?.ToString() : null;

    /// <summary>
    /// The user, organisation or impersonator (<see cref="ElsaInputs.UserId"/>, ...) who moved the instance last, as the app authenticated them: the
    /// workflow input comes from whoever starts the workflow (Elsa's execute API takes any input), so identities never come from there.
    /// </summary>
    public static Guid? Identity(ActivityExecutionContext context, string key) => Identity(context.WorkflowExecutionContext.Properties, key);

    public static Guid? Identity(IDictionary<string, object> properties, string key) =>
        properties.TryGetValue(PropertyPrefix + key, out var value) && System.Guid.TryParse(value?.ToString(), out var id) ? id : null;
}
