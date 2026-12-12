using System.Text.Json;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Ai;

internal sealed class AssistantNavigateAction(
    NavigationManager nav, IEnumerable<INavigationContributor> contributors, VisibleNavigation navigation, AuthenticationStateProvider authentication,
    CoworkeePages pageLinks, AssistantPageCatalog catalog, IJSRuntime js, CoworkeeLocalizer l) : IAssistantClientAction
{
    public string Name => "navigate";

    public string Description =>
        "Opens a page of the app: an address from the page list, from find_pages or the link a tool returned. Never build an address yourself. "
        + "offer=true shows the user a \"Go there\" button instead of going; use it when the user did not ask to go there.";

    public JsonElement Parameters { get; } = AssistantArguments.Schema(
        """
        {"type":"object","properties":{"href":{"type":"string","description":"The address within the app, starting with /"},
        "offer":{"type":"boolean","description":"Show a Go there button instead of opening the page"}},"required":["href"]}
        """);

    public async Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        if (AssistantArguments.String(arguments, "href") is not { } href || !IsLocal(href))
        {
            return new AssistantActionResult(false, l["This address cannot be opened: {0}", AssistantArguments.String(arguments, "href") ?? string.Empty]);
        }

        // never a guessed address: only pages that exist and that the user may open
        var page = await catalog.ResolveAsync(href, cancellationToken);
        switch (page.Status)
        {
            case AssistantPageStatus.NotFound:
                return new AssistantActionResult(false, l["There is no page {0}", href]);
            case AssistantPageStatus.NotAllowed:
                return new AssistantActionResult(false, l["You may not open {0}", href]);
        }

        href = page.Href;
        if (arguments.TryGetProperty("offer", out var offer) && offer.ValueKind == JsonValueKind.True)
        {
            return new AssistantActionResult(true, l["Go there: {0}", page.Title ?? href], href, NewTab: false);
        }

        // an entry of the navigation opens as the menu opens it: in a new tab, or a page of the server in the layout on the frame page
        var (_, entries) = await navigation.BuildAsync((await authentication.GetAuthenticationStateAsync()).User);
        if (entries.FirstOrDefault(e => string.Equals(e.Href, href, StringComparison.OrdinalIgnoreCase)) is { } entry)
        {
            if (entry.OpenMode == Contracts.Settings.NavOpenMode.Standalone)
            {
                var standalone = NavigationItems.StandaloneHref(href, entry.ForceLoad);
                if (await OpenTabAsync(standalone, cancellationToken))
                {
                    return new AssistantActionResult(true, l["Opened {0} in a new tab", href]);
                }

                // the browser blocks a new tab that no click opened (the answer came later): the user's click on the note opens it
                return new AssistantActionResult(true, l["Open {0} in a new tab", href], standalone);
            }

            if (NavigationItems.InFrame(entry.OpenMode, href, entry.ForceLoad) && pageLinks.Href(NavigationItems.FrameHref(entry.Key)) is { } frame)
            {
                nav.NavigateTo(frame);
                return new AssistantActionResult(true, l["Opened {0}", href]);
            }
        }

        // pages outside the app (e.g. the workflow designer) need a full page load
        nav.NavigateTo(href, contributors.SelectMany(c => c.Items).Any(i => i.ForceLoad && i.Href == href));
        return new AssistantActionResult(true, l["Opened {0}", href]);
    }

    private async Task<bool> OpenTabAsync(string href, CancellationToken cancellationToken)
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, "./_content/Coworkee.Client.Blazor/coworkee.js");
        return await module.InvokeAsync<bool>("openTab", cancellationToken, href);
    }

    // only addresses of this app: no other sites, no protocol relative or backslash tricks
    private static bool IsLocal(string href) =>
        href.StartsWith('/') && !href.StartsWith("//", StringComparison.Ordinal) && !href.Contains('\\') && Uri.IsWellFormedUriString(href, UriKind.Relative);
}
