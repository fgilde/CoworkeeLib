using System.Text.RegularExpressions;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// The keys of the places the assistant can show (<c>data-guide</c>, <see cref="Components.GuideAnchor"/>): <c>nav:&lt;href&gt;</c> and
/// <c>navgroup:&lt;text&gt;</c> (the menu's <c>data-nav</c> / <c>data-nav-group</c>), <c>appbar:&lt;item&gt;</c>, <c>action:&lt;page&gt;:new</c>,
/// <c>table:&lt;key&gt;:search|new|export|views|columns</c>, <c>facet:&lt;key&gt;:&lt;group&gt;</c>, <c>row:&lt;key&gt;:&lt;id&gt;</c>,
/// <c>record:&lt;key&gt;:&lt;id&gt;</c> (the header of a detail page),
/// <c>tab:&lt;host&gt;:&lt;tab&gt;</c> (the tab button with the class <c>cw-guide-tab-&lt;tab&gt;</c> under <c>[data-guide-tabs="&lt;host&gt;"]</c>: MudTabPanel puts
/// only its Class on the button) and <c>setting:&lt;tab&gt;:&lt;name&gt;</c>.
/// </summary>
public static partial class GuideKeys
{
    /// <summary>An id as part of a CSS class: characters outside [A-Za-z0-9_-] become "-".</summary>
    public static string ClassPart(string id) => Unsafe().Replace(id, "-");

    [GeneratedRegex("[^A-Za-z0-9_-]")]
    private static partial Regex Unsafe();
}
