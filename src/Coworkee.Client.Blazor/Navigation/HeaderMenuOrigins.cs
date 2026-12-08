using MudBlazor;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// Where the menu of an app bar item opens: away from the edge the bar sits on, aligned with the end of the bar the item is at (after a spacer: the far
/// end). <see cref="Components.CoworkeeAppBar"/> cascades it to every item; menus of the library and of apps read it as a cascading parameter. In a
/// right-to-left layout MudBlazor mirrors left and right.
/// <para><see cref="Tooltip"/> is where the tooltips of the items open: below on a bar at the top or bottom, beside the icon and away from the edge on a
/// bar at the left or right (Start and End follow the reading direction, as the bar does). Below an icon at the side edge a long tooltip ran past the
/// window: the page grew a scrollbar, the bar moved, the tooltip moved back, and the bar shook.</para>
/// </summary>
public sealed record HeaderMenuOrigins(Origin Anchor, Origin Transform, Placement Tooltip = Placement.Bottom)
{
    /// <summary>An item at the end of a bar at the top: the menus of the library opened so before the bars could move.</summary>
    public static HeaderMenuOrigins Default { get; } = For(HeaderPosition.Top, end: true);

    public static HeaderMenuOrigins For(HeaderPosition position, bool end) => (position, end) switch
    {
        (HeaderPosition.Top, false) => new(Origin.BottomLeft, Origin.TopLeft),
        (HeaderPosition.Top, true) => new(Origin.BottomRight, Origin.TopRight),
        (HeaderPosition.Bottom, false) => new(Origin.TopLeft, Origin.BottomLeft),
        (HeaderPosition.Bottom, true) => new(Origin.TopRight, Origin.BottomRight),
        (HeaderPosition.Left, false) => new(Origin.TopRight, Origin.TopLeft, Placement.End),
        (HeaderPosition.Left, true) => new(Origin.BottomRight, Origin.BottomLeft, Placement.End),
        (HeaderPosition.Right, false) => new(Origin.TopLeft, Origin.TopRight, Placement.Start),
        _ => new(Origin.BottomLeft, Origin.BottomRight, Placement.Start),
    };
}
