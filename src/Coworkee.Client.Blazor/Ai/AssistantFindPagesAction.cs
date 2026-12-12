using System.Text.Json;
using Coworkee.Client.Blazor.Localization;

namespace Coworkee.Client.Blazor.Ai;

/// <summary><c>find_pages</c>: the pages the user may open (<see cref="AssistantPageCatalog"/>) that match words, with their address templates and parameters.</summary>
internal sealed class AssistantFindPagesAction(AssistantPageCatalog catalog, CoworkeeLocalizer l) : IAssistantClientAction
{
    private const int MaxPages = 20;

    public string Name => "find_pages";

    public string Description =>
        "Finds pages of the app the user may open, also detail pages and pages outside the menu: title, menu path, address template and its parameters "
        + "(route or query, type, description). Fill the template with real values (ids from a tool result) and open it with navigate.";

    public bool Answers => true;

    public JsonElement Parameters { get; } = AssistantArguments.Schema(
        """
        {"type":"object","properties":{"text":{"type":"string","description":"Words of the title, menu path, description or address"},
        "group":{"type":"string","description":"Only pages under this menu path"}}}
        """);

    public async Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        var words = (AssistantArguments.String(arguments, "text") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(10).ToList();
        var group = AssistantArguments.String(arguments, "group");
        var pages = (await catalog.PagesAsync(cancellationToken))
            .Where(p => group is null || p.Group?.Contains(group, StringComparison.CurrentCultureIgnoreCase) == true)
            .Select(p => (Page: p, Score: words.Count(w => Text(p).Contains(w, StringComparison.CurrentCultureIgnoreCase))))
            .Where(p => words.Count == 0 || p.Score > 0)
            .OrderByDescending(p => p.Score)
            .Take(MaxPages)
            .Select(p => p.Page)
            .ToList();
        return new AssistantActionResult(true, l["Looked for pages: {0}", pages.Count], Answer: new { pages });
    }

    private static string Text(AssistantPageInfo page) => $"{page.Title} {page.Group} {page.Description} {page.Template}";
}
