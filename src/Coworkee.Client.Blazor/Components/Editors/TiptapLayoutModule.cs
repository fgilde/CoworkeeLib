using Microsoft.JSInterop;
using MudExRichTextEditor;
using MudExRichTextEditor.Extensibility;

namespace Coworkee.Client.Blazor.Components.Editors;

/// <summary>
/// TipTap extensions (<c>tiptap-layout.js</c>) that keep layout markup as written: div, section, header, footer, nav, main, article, aside, figure, lists
/// and inline elements stay elements with class, role, aria-* and their other attributes, so their text stays editable; images stay inline. Quill has no
/// nested containers, so an editor with this module runs on TipTap (<see cref="Components.Mail.MailBodyEditor"/> without placeholders, the CMS).
/// </summary>
/// <param name="contentClass">CSS classes of the text area, e.g. the page content's, so its styles apply while writing.</param>
public sealed class TiptapLayoutModule(string? contentClass = null) : ITiptapModule
{
    private IJSObjectReference? _module;
    private IJSObjectReference? _instance;

    public async Task<IJSObjectReference> OnLoadedAsync(IJSRuntime jsRuntime, MudExTiptapEdit editor)
    {
        _module ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/tiptap-layout.js");
        return _instance = await _module.InvokeAsync<IJSObjectReference>("create", new { contentClass });
    }

    // the editor disposes its modules; a new editor (back from the source) loads this one again
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_instance is not null)
            {
                await _instance.DisposeAsync();
            }

            if (_module is not null)
            {
                await _module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
        }

        _instance = _module = null;
    }
}
