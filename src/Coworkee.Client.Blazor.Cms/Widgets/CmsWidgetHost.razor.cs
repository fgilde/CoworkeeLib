using Coworkee.Client.Blazor.Localization;
using Coworkee.Widgets;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Coworkee.Client.Blazor.Cms.Widgets;

/// <summary>
/// One web component of a page as its real component (<see cref="DynamicComponent"/>), its attributes read by the loader's rules. An attribute that
/// cannot be read is left out and named to editors (<c>Cms.Manage</c>), visitors see nothing of it; a component that fails shows nothing to
/// visitors either. The rest of the page stays.
/// </summary>
public partial class CmsWidgetHost
{
    private CmsWidgetTag? _shown;
    private Dictionary<string, object> _parameters = [];
    private string? _error;
    private ErrorBoundary? _boundary;

    [Parameter, EditorRequired] public CmsWidgetTag Tag { get; set; } = null!;

    [Inject] private WidgetRegistry Registry { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    protected override void OnParametersSet()
    {
        if (Equals(_shown, Tag))
        {
            return;
        }

        _shown = Tag;
        var (parameters, error) = WidgetAttributeMapper.ToParameters(Tag.Widget, Tag.Attributes, Registry.JsonOptions);
        _parameters = parameters.ToDictionary(p => p.Key, p => p.Value!);
        _error = error;
        // another element (the page changed): a failure of the last one does not stay
        _boundary?.Recover();
    }
}
