using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// Links to a section of a page (<c>/developer#sdks</c>, <c>/profile/api-keys#mcp</c>): the browser finds the section only when it is rendered on
/// arrival, so a page that loads first scrolls there itself, and only to sections it owns.
/// </summary>
internal static class PageSections
{
    /// <summary>The fragment of the current address when it names one of <paramref name="sections"/>, else null.</summary>
    public static string? Requested(NavigationManager nav, params string[] sections) =>
        new Uri(nav.Uri).Fragment.TrimStart('#') is { Length: > 0 } id && sections.Contains(id, StringComparer.Ordinal) ? id : null;

    public static async Task ScrollAsync(IJSRuntime js, string id)
    {
        try
        {
            await using var module = await js.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/coworkee.js");
            await module.InvokeVoidAsync("scrollToSection", id);
        }
        catch (JSException)
        {
            // ponytail: a failed scroll leaves the page where it is
        }
    }
}
