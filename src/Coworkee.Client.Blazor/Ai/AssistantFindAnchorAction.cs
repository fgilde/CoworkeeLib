using System.Text.Json;
using Coworkee.Client.Blazor.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Ai;

/// <summary><c>find_anchor</c>: the places the user can be shown (<c>highlight</c>) that match words: the anchors of the open page and the menu entries he sees.</summary>
internal sealed class AssistantFindAnchorAction(IServiceProvider services, GuideSpotlight spotlight, CoworkeeLocalizer l) : IAssistantClientAction
{
    private const int MaxAnchors = 20;

    public string Name => "find_anchor";

    public string Description =>
        "Finds places on the open page and in the menu to show with highlight: buttons, list tools, facets, tabs, settings fields and menu entries (nav:<href>), "
        + "with their labels. Without text it lists them all.";

    public bool Answers => true;

    public JsonElement Parameters { get; } = AssistantArguments.Schema(
        """{"type":"object","properties":{"text":{"type":"string","description":"Words of the label, e.g. export or themes"}}}""");

    public async Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        var words = (AssistantArguments.String(arguments, "text") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(10).ToList();
        IReadOnlyList<GuideAnchorInfo> page;
        try
        {
            page = await spotlight.AnchorsAsync(cancellationToken);
        }
        catch (JSException)
        {
            page = [];
        }

        // resolved here: the ui context lists every client action, this one too
        var menu = (await services.GetRequiredService<AssistantUiContext>().MenuAsync())
            .Select(p => new GuideAnchorInfo("nav:" + p.Href, p.Group is null ? p.Title : $"{p.Group} > {p.Title}"));
        var anchors = page.Concat(menu)
            .Select(a => (Anchor: a, Score: words.Count(w => a.Label.Contains(w, StringComparison.CurrentCultureIgnoreCase) || a.Key.Contains(w, StringComparison.OrdinalIgnoreCase))))
            .Where(a => words.Count == 0 || a.Score > 0)
            .OrderByDescending(a => a.Score)
            .Take(MaxAnchors)
            .Select(a => a.Anchor)
            .ToList();
        return new AssistantActionResult(true, l["Looked for places: {0}", anchors.Count], Answer: new { anchors });
    }
}
