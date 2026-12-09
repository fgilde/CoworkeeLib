using System.Text.Json;
using Coworkee.Client.Blazor.Components.Widgets;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Pages.Developer;

/// <summary>
/// A widget on a blank page of the API (<c>{BaseUrl}/frame</c>) with the real loader, like on a foreign site: the frame grows with its content and
/// hands the widget's events to <see cref="Event"/>. Messages count only from the frame itself on the widgets' origin.
/// </summary>
public partial class WidgetPreviewFrame : IAsyncDisposable
{
    private ElementReference _frame;
    private IJSObjectReference? _listener;
    private DotNetObjectReference<WidgetPreviewFrame>? _self;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The widgets' address (<see cref="WidgetsInfoDto.BaseUrl"/>).</summary>
    [Parameter, EditorRequired] public string BaseUrl { get; set; } = string.Empty;

    [Parameter, EditorRequired] public WidgetDto Widget { get; set; } = null!;

    [Parameter] public IReadOnlyDictionary<string, object?> Values { get; set; } = new Dictionary<string, object?>();

    /// <summary>A publishable key (<c>pk_…</c>); none: anonymous.</summary>
    [Parameter] public string? Key { get; set; }

    [Parameter] public string? Culture { get; set; }

    /// <summary><c>light</c>, <c>dark</c> or <c>auto</c>.</summary>
    [Parameter] public string? Theme { get; set; }

    /// <summary>The page around the widget carries aggressive CSS, as some sites do.</summary>
    [Parameter] public bool Hostile { get; set; }

    /// <summary>An event of the widget: its name and its detail as JSON.</summary>
    [Parameter] public EventCallback<(string Name, string Detail)> Event { get; set; }

    private string Source => $"{BaseUrl.TrimEnd('/')}/frame?" + string.Join('&', new (string Name, string? Value)[]
    {
        ("tag", Widget.Tag),
        ("attrs", JsonSerializer.Serialize(WidgetSnippet.Attributes(Widget, Values))),
        ("key", Key),
        ("culture", Culture),
        ("theme", Theme),
        ("hostile", Hostile ? "1" : null),
        ("events", string.Join(',', Widget.Events.Select(e => e.Name))),
    }.Where(p => !string.IsNullOrEmpty(p.Value)).Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value!)}"));

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && Uri.TryCreate(BaseUrl, UriKind.Absolute, out var url))
        {
            _self = DotNetObjectReference.Create(this);
            var module = await JS.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/widget-preview.js");
            _listener = await module.InvokeAsync<IJSObjectReference>("listen", _frame, url.GetLeftPart(UriPartial.Authority), _self);
        }
    }

    /// <summary>An event the widget in the frame emitted.</summary>
    [JSInvokable]
    public Task OnFrameEvent(string name, string detail) => InvokeAsync(() => Event.InvokeAsync((name, detail)));

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_listener is not null)
            {
                await _listener.InvokeVoidAsync("dispose");
                await _listener.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
        }

        _self?.Dispose();
        GC.SuppressFinalize(this);
    }
}
