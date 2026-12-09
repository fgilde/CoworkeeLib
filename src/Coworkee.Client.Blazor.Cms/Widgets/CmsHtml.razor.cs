using Coworkee.Widgets;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Cms.Widgets;

/// <summary>
/// The sanitized HTML of a page. With web components registered (<see cref="CmsWidgetExtensions.AddCoworkeeCmsWidgets"/>) each of their elements
/// renders as its component in the app, after the event bus <c>cw-bus.js</c> is loaded (widgets of a group talk through it); without, the HTML renders
/// as one piece.
/// </summary>
public partial class CmsHtml
{
    /// <summary>The bus of widgets the app renders itself; the loader's own on other sites.</summary>
    internal const string Bus = "./_content/Coworkee.Widgets/cw-bus.js";

    private WidgetRegistry? _registry;
    private IReadOnlyList<CmsNode>? _nodes;
    private string? _split;
    private bool _busReady;

    /// <summary>HTML the server sanitized (a page's or a preview's).</summary>
    [Parameter, EditorRequired] public string Html { get; set; } = string.Empty;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    protected override void OnInitialized() => _registry = Services.GetService<WidgetRegistry>();

    protected override async Task OnParametersSetAsync()
    {
        if (_registry is null || Html == _split)
        {
            return;
        }

        _split = Html;
        _nodes = CmsWidgetSegments.Parse(Html, _registry);
        if (!HasWidget(_nodes))
        {
            _nodes = null;
            return;
        }

        if (!_busReady)
        {
            try
            {
                await JS.InvokeVoidAsync("import", Bus);
            }
            catch (JSException)
            {
                // the widgets call the bus when they render: without it each one fails into its CmsWidgetHost boundary, the page stays
            }

            _busReady = true;
        }
    }

    private static bool HasWidget(IReadOnlyList<CmsNode> nodes) => nodes.Any(n => n is not CmsMarkup);

    // the tree of the page: elements that hold a component as elements, the component in its place, all else as markup
    private static RenderFragment Nodes(IReadOnlyList<CmsNode> nodes) => builder => Build(builder, nodes);

    private static void Build(RenderTreeBuilder builder, IReadOnlyList<CmsNode> nodes)
    {
        foreach (var node in nodes)
        {
            switch (node)
            {
                case CmsMarkup markup:
                    builder.AddMarkupContent(0, markup.Html);
                    break;
                case CmsElement element:
                    builder.OpenElement(1, element.Name);
                    foreach (var (name, value) in element.Attributes)
                    {
                        builder.AddAttribute(2, name, value);
                    }

                    builder.OpenRegion(3);
                    Build(builder, element.Children);
                    builder.CloseRegion();
                    builder.CloseElement();
                    break;
                case CmsWidgetTag widget:
                    builder.OpenComponent<CmsWidgetHost>(4);
                    builder.AddComponentParameter(5, nameof(CmsWidgetHost.Tag), widget);
                    builder.CloseComponent();
                    break;
            }
        }
    }
}
