using Elsa.Workflows;

namespace Coworkee.Workflows.Elsa.Activities;

internal static class ElsaValues
{
    /// <summary>Who started or last moved a workflow, kept with the instance: a timer resumes it without input.</summary>
    public const string PropertyPrefix = "Coworkee:";

    /// <summary>A Guid from the workflow input or the instance's properties, which arrive as a Guid, a string or a JSON value depending on how they were stored.</summary>
    public static Guid? Guid(ActivityExecutionContext context, string key) => System.Guid.TryParse(Value(context, key)?.ToString(), out var id) ? id : null;

    public static string? Text(ActivityExecutionContext context, string key) => Value(context, key)?.ToString();

    private static object? Value(ActivityExecutionContext context, string key) =>
        context.WorkflowInput.TryGetValue(key, out var value) ? value
        : context.WorkflowExecutionContext.Properties.TryGetValue(PropertyPrefix + key, out var kept) ? kept
        : null;
}
