using System.Text.Json;
using Coworkee.Client.Blazor.Localization;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// <c>highlight</c>: shows the user where something is on the open page (<see cref="GuideSpotlight"/>), after opening the drawer, the menu group
/// or the tab it sits in (<see cref="AssistantSurface.RevealAsync"/>). Only anchor keys of the known kinds (<see cref="GuideKeys"/>).
/// </summary>
internal sealed class AssistantHighlightAction(AssistantSurface surface, GuideSpotlight spotlight, CoworkeeLocalizer l) : IAssistantClientAction
{
    internal const int MaxText = 140;

    private static readonly HashSet<string> Kinds = ["nav", "navgroup", "appbar", "action", "table", "facet", "row", "record", "tab", "setting"];

    public string Name => "highlight";

    public string Description =>
        "Shows the user where something is on the open page: dims the page around it and explains it in a short text with a Got it button; opens the drawer, "
        + "menu group or tab first. target is an anchor key from find_anchor, find_setting or read_page: nav:<href>, navgroup:<menu text>, appbar:<item>, "
        + "action:<page>:new, table:<key>:search|new|export|views|columns, facet:<key>:<group>, row:<key>:<id>, record:<key>:<id> (the open record's header), tab:<host>:<tab>, setting:<tab>:<name>. "
        + "For a place on another page navigate first only when the user asked to go there; otherwise offer it.";

    public bool Answers => true;

    public JsonElement Parameters { get; } = AssistantArguments.Schema(
        """
        {"type":"object","properties":{"target":{"type":"string","description":"The anchor key"},
        "text":{"type":"string","description":"What to tell the user about it, at most 140 characters, in the user's language"}},"required":["target","text"]}
        """);

    public async Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        var target = AssistantArguments.String(arguments, "target") ?? string.Empty;
        var text = AssistantArguments.String(arguments, "text") ?? string.Empty;
        if (text.Length > MaxText)
        {
            text = text[..(MaxText - 1)] + "…";
        }

        var shown = false;
        if (Kinds.Contains(target.Split(':')[0]) && target.Contains(':', StringComparison.Ordinal))
        {
            await surface.RevealAsync(target);
            try
            {
                shown = await spotlight.ShowAsync(target, text, cancellationToken);
            }
            catch (JSException)
            {
            }
        }

        return shown
            ? new AssistantActionResult(true, l["Showed it on the page"], Answer: new { status = "shown" })
            : new AssistantActionResult(false, l["Could not find {0} on the page", target], Answer: new { status = "not_found" });
    }
}
