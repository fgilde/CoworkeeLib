using System.Text.Json;
using Coworkee.Client.Blazor.Localization;

namespace Coworkee.Client.Blazor.Ai;

/// <summary><c>open_tab</c>: opens a tab of the open page (the tab hosts the page registered with <see cref="AssistantSurface"/>) by key or label.</summary>
internal sealed class AssistantOpenTabAction(AssistantSurface surface, CoworkeeLocalizer l) : IAssistantClientAction
{
    public string Name => "open_tab";

    public string Description => "Opens a tab of the open page (settings, account, user detail) by its key or label; read_page lists the tabs.";

    public bool Answers => true;

    public JsonElement Parameters { get; } = AssistantArguments.Schema(
        """
        {"type":"object","properties":{"tab":{"type":"string","description":"The tab's key or label"},
        "host":{"type":"string","description":"The tab host when the page has several: settings, profile or user"}},"required":["tab"]}
        """);

    public async Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        var wanted = AssistantArguments.String(arguments, "tab") ?? string.Empty;
        var host = AssistantArguments.String(arguments, "host");
        var key = wanted;
        if (wanted.Split(':', 3) is ["tab", var anchorHost, var anchorTab])
        {
            host ??= anchorHost;
            key = anchorTab;
        }

        var found = surface.Tabs.Where(t => host is null || t.Host == host)
            .SelectMany(t => t.Tabs.Select(tab => (Host: t, Tab: tab)))
            .OrderBy(t => string.Equals(t.Tab.Key, key, StringComparison.OrdinalIgnoreCase) ? 0 : string.Equals(t.Tab.Label, key, StringComparison.CurrentCultureIgnoreCase) ? 1 : 2)
            .FirstOrDefault(t => string.Equals(t.Tab.Key, key, StringComparison.OrdinalIgnoreCase)
                || t.Tab.Label.Contains(key, StringComparison.CurrentCultureIgnoreCase));
        if (found.Host is null || key.Length == 0)
        {
            return new AssistantActionResult(false, l["There is no tab {0}", wanted], Answer: new { status = "not_found", tab = wanted });
        }

        await found.Host.OpenAsync(found.Tab.Key);
        return new AssistantActionResult(true, l["Opened the tab {0}", found.Tab.Label], Answer: new { status = "opened", tab = $"tab:{found.Host.Host}:{found.Tab.Key}" });
    }
}
