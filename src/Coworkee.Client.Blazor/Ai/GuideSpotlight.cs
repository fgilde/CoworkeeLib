using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>A place on the page the assistant can show: its anchor key (<see cref="GuideKeys"/>) and label.</summary>
public sealed record GuideAnchorInfo(string Key, string Label);

/// <summary>
/// The assistant's coach mark over <c>guide.js</c>: dims the page around an anchor and explains it in a card with a "Got it" button.
/// Leaving the page dismisses it. Scoped: one per user and tab.
/// </summary>
public sealed class GuideSpotlight : IAsyncDisposable
{
    public const string Module = "./_content/Coworkee.Client.Blazor/guide.js";

    private readonly IJSRuntime _js;
    private readonly NavigationManager _nav;
    private readonly CoworkeeLocalizer _l;
    private Task<IJSObjectReference>? _module;

    public GuideSpotlight(IJSRuntime js, NavigationManager nav, CoworkeeLocalizer l)
    {
        _js = js;
        _nav = nav;
        _l = l;
        _nav.LocationChanged += Dismiss;
    }

    /// <summary>Shows the anchor with the text; false when it is not on the page or stays hidden (the script waits up to two seconds for it).</summary>
    public async Task<bool> ShowAsync(string anchor, string text, CancellationToken cancellationToken) =>
        await (await ModuleAsync()).InvokeAsync<bool>("show", cancellationToken, anchor, text, _l["Got it"]);

    public async Task DismissAsync()
    {
        if (_module is not null)
        {
            await (await _module).InvokeVoidAsync("dismiss");
        }
    }

    /// <summary>The visible anchors of the page with their labels.</summary>
    public async Task<IReadOnlyList<GuideAnchorInfo>> AnchorsAsync(CancellationToken cancellationToken) =>
        await (await ModuleAsync()).InvokeAsync<GuideAnchorInfo[]>("anchors", cancellationToken) ?? [];

    private Task<IJSObjectReference> ModuleAsync() => _module ??= _js.InvokeAsync<IJSObjectReference>("import", Module).AsTask();

    private void Dismiss(object? sender, LocationChangedEventArgs args) => _ = DismissQuietlyAsync();

    private async Task DismissQuietlyAsync()
    {
        try
        {
            await DismissAsync();
        }
        catch (JSException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        _nav.LocationChanged -= Dismiss;
        if (_module is { IsCompletedSuccessfully: true })
        {
            try
            {
                await _module.Result.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }
        }
    }
}
