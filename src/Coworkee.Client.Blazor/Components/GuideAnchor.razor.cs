using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components;

/// <summary>
/// Marks what it wraps as a place the assistant can show the user (<c>highlight</c>, <c>find_anchor</c>), e.g.
/// <c>&lt;GuideAnchor Key="action:orders:import" Label="Import orders"&gt;…&lt;/GuideAnchor&gt;</c>. Renders a <c>display: contents</c> element, so the
/// layout stays; the plain attributes <c>data-guide</c> and <c>data-guide-label</c> on an element do the same.
/// </summary>
public partial class GuideAnchor
{
    /// <summary>The anchor's key, <c>&lt;kind&gt;:&lt;name&gt;</c>, e.g. <c>action:orders:new</c>.</summary>
    [Parameter, EditorRequired] public string Key { get; set; } = string.Empty;

    /// <summary>What the assistant calls it, in the user's language.</summary>
    [Parameter] public string? Label { get; set; }

    [Parameter] public RenderFragment? ChildContent { get; set; }
}
