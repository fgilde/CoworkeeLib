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
        + "Use it when the user asks how to create something or to show him; do not create it yourself then. Pages with a New button outside their lists "
        + "(document and mail templates) offer their own create dialog the same way. Where there is none, show the New button with highlight instead.";

    public bool Answers => true;

    public JsonElement Parameters { get; } = AssistantArguments.Schema(
        """
        {"type":"object","properties":{"table":{"type":"string","description":"The list's data set or key (or the page's create key read_page lists) when the page has several"},
        "values":{"type":"object","additionalProperties":{"type":"string"},"description":"Values for the form by property name, e.g. {\"Name\":\"Drill\"}"}}}
        """);

    public async Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        var tables = surface.Tables;
        var creates = surface.Creates;
        var name = AssistantArguments.String(arguments, "table");
        Dictionary<string, string>? values = null;
        if (arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty("values", out var given) && given.ValueKind == JsonValueKind.Object)
        {
            values = given.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText());
        }

        // a list's create dialog first; a page's own one (a New button outside its lists) when the name says so or the page has no list
        var own = name is null ? null : creates.LastOrDefault(c => Same(c.Key, name) || Same(c.Title, name));
        if (own is null && AssistantSetTableStateAction.Find(tables, name) is { } table)
        {
            return await table.OpenCreateAsync(values) switch
            {
                AssistantCreateStatus.Opened => Opened(),
                AssistantCreateStatus.OpenedWithoutValues => new AssistantActionResult(true, l["Opened the create form without values"], Answer: new { status = "opened_without_values" }),
                _ => new AssistantActionResult(false, l["This list cannot create records here"], Answer: new { status = "no_create" }),
            };
        }

        own ??= name is null && tables.Count == 0 ? creates.LastOrDefault() : null;
        if (own is null)
        {
            return new AssistantActionResult(false, l["No list to change on this page"],
                Answer: new { status = "no_table", tables = tables.Select(t => t.EntitySet).Concat(creates.Select(c => c.Key)).ToList() });
        }

        // not awaited: the dialog stays open until the user saves or cancels, the assistant answers now
        _ = own.OpenAsync(values ?? new Dictionary<string, string>());
        return Opened();
    }

    private AssistantActionResult Opened() => new(true, l["Opened the create form"], Answer: new { status = "opened" });

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}
