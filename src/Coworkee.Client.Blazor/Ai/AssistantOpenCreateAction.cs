using System.Text.Json;
using Coworkee.Client.Blazor.Localization;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// <c>open_create</c>: teaching mode. Opens the create dialog of a list on the open page, prefilled where the list takes values
/// (<c>OnCreateWith</c>); the user checks and saves himself. Nothing is written by the assistant.
/// </summary>
internal sealed class AssistantOpenCreateAction(AssistantSurface surface, CoworkeeLocalizer l) : IAssistantClientAction
{
    public string Name => "open_create";

    public string Description =>
        "Opens the create dialog of a list on the open page, prefilled with values (property names of the record), for the user to check and save himself. "
        + "Use it when the user asks how to create something or to show him; do not create it yourself then. A page whose New button is outside a list "
        + "(anchor action:<page>:new) is shown with highlight instead.";

    public bool Answers => true;

    public JsonElement Parameters { get; } = AssistantArguments.Schema(
        """
        {"type":"object","properties":{"table":{"type":"string","description":"The list's data set or key when the page has several"},
        "values":{"type":"object","additionalProperties":{"type":"string"},"description":"Values for the form by property name, e.g. {\"Name\":\"Drill\"}"}}}
        """);

    public async Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        var tables = surface.Tables;
        if (AssistantSetTableStateAction.Find(tables, AssistantArguments.String(arguments, "table")) is not { } table)
        {
            return new AssistantActionResult(false, l["No list to change on this page"], Answer: new { status = "no_table", tables = tables.Select(t => t.EntitySet).ToList() });
        }

        Dictionary<string, string>? values = null;
        if (arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty("values", out var given) && given.ValueKind == JsonValueKind.Object)
        {
            values = given.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText());
        }

        return await table.OpenCreateAsync(values) switch
        {
            AssistantCreateStatus.Opened => new AssistantActionResult(true, l["Opened the create form"], Answer: new { status = "opened" }),
            AssistantCreateStatus.OpenedWithoutValues => new AssistantActionResult(true, l["Opened the create form without values"], Answer: new { status = "opened_without_values" }),
            _ => new AssistantActionResult(false, l["This list cannot create records here"], Answer: new { status = "no_create" }),
        };
    }
}
