using System.ComponentModel;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.Contracts.Theming;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Coworkee.Widgets.Tests;

public sealed record ShipmentSelected(string Number, [property: Description("When the user picked it")] DateTime? At = null);

[WidgetEvent("picked")]
public sealed record ItemPicked(int Id);

public sealed record PortSelected(string Code);

public sealed record RowSelected(int Id);

public sealed record Columns(int X);

public enum ListMode { Normal, Compact = 5 }

[JsonSerializable(typeof(PortSelected))]
[JsonSerializable(typeof(ShipmentSelected))]
[JsonSerializable(typeof(ItemPicked))]
[JsonSerializable(typeof(RowSelected))]
public sealed partial class AppJson : JsonSerializerContext;

/// <summary>Emits a <see cref="ShipmentSelected"/> and an <see cref="ItemPicked"/> on click.</summary>
public sealed class EmitWidget : CoworkeeWidget
{
    protected override void BuildRenderTree(RenderTreeBuilder b)
    {
        b.OpenElement(0, "div");
        b.AddAttribute(1, "class", "cw-root");
        b.AddElementReferenceCapture(2, r => Root = r);
        b.OpenElement(3, "button");
        b.AddAttribute(4, "id", "ship");
        b.AddAttribute(5, "onclick", EventCallback.Factory.Create(this, () => Emit(new ShipmentSelected("S1")).AsTask()));
        b.CloseElement();
        b.OpenElement(6, "button");
        b.AddAttribute(7, "id", "pick");
        b.AddAttribute(8, "onclick", EventCallback.Factory.Create(this, () => Emit(new ItemPicked(7)).AsTask()));
        b.CloseElement();
        b.CloseElement();
    }
}

/// <summary>Shows the port of the last <see cref="PortSelected"/>, the sign-in state and two texts.</summary>
public sealed class PortWidget : CoworkeeWidget
{
    private string? _port;

    [Inject] private IWidgetSession Session { get; set; } = default!;

    protected override void OnInitialized() => On<PortSelected>(e =>
    {
        _port = e.Code;
        return Task.CompletedTask;
    });

    protected override void BuildRenderTree(RenderTreeBuilder b)
    {
        b.OpenElement(0, "div");
        b.AddAttribute(1, "class", "cw-root");
        b.AddElementReferenceCapture(2, r => Root = r);
        b.OpenElement(3, "span");
        b.AddAttribute(4, "id", "port");
        b.AddContent(5, _port);
        b.CloseElement();
        b.OpenElement(6, "span");
        b.AddAttribute(7, "id", "view");
        b.AddContent(8, IsAnonymous ? "anonymous" : "full");
        b.CloseElement();
        b.OpenElement(9, "span");
        b.AddAttribute(10, "id", "user");
        b.AddContent(11, Session.UserName);
        b.CloseElement();
        b.OpenElement(12, "span");
        b.AddAttribute(13, "id", "texts");
        b.AddContent(14, L["Sign in"] + "|" + L["Other"]);
        b.CloseElement();
        b.OpenElement(15, "button");
        b.AddAttribute(16, "id", "select");
        b.AddAttribute(17, "onclick", EventCallback.Factory.Create(this, SelectAsync));
        b.CloseElement();
        b.CloseElement();
    }

    private async Task SelectAsync()
    {
        await Emit(new RowSelected(1));
        await RequireLoginAsync();
    }
}

[WidgetCssPart("cw-list__title")]
[WidgetCssPart("cw-list__row")]
public sealed class ListWidget : CoworkeeWidget
{
    [Parameter, Description("Rows per page")] public int PageSize { get; set; } = 10;
    [Parameter] public bool Dense { get; set; }
    [Parameter] public bool? Striped { get; set; }
    [Parameter] public ListMode Mode { get; set; }
    [Parameter] public Columns? Columns { get; set; }
    [Parameter] public string Title { get; set; } = "Orders";
    [Parameter] public EventCallback<int> Clicked { get; set; }
    public string NotAParameter { get; set; } = "";
}

internal static class Eventually
{
    /// <summary>Retries <paramref name="assertion"/> for up to five seconds: for JS calls that follow no render (bUnit's WaitFor checks after renders).</summary>
    public static async Task AssertAsync(Action assertion)
    {
        for (var tries = 0; ; tries++)
        {
            try
            {
                assertion();
                return;
            }
            catch (Exception) when (tries < 500)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }
    }
}

/// <summary>Asks for the captcha token on click and shows it.</summary>
public sealed class CaptchaWidget : CoworkeeWidget
{
    private string? _token = "unasked";

    protected override void BuildRenderTree(RenderTreeBuilder b)
    {
        b.OpenElement(0, "button");
        b.AddAttribute(1, "id", "send");
        b.AddAttribute(2, "onclick", EventCallback.Factory.Create(this, async () => _token = await CaptchaTokenAsync() ?? "none"));
        b.AddContent(3, _token);
        b.CloseElement();
    }
}

internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(answer(request));
    }

    public static HttpClient Boot(ThemeDto? theme, Dictionary<string, string> texts, out StubHandler handler)
    {
        var json = JsonSerializer.Serialize(new WidgetBootDto(theme, texts), JsonSerializerOptions.Web);
        handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        return new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
    }

    public static ThemeDto Theme(string paletteLight, string? typography = null, string? layout = null) =>
        new(Guid.Empty, "Test", true, true, Json(paletteLight), Json("{}"), typography is null ? null : Json(typography), layout is null ? null : Json(layout),
            null, null, 1);

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();
}

/// <summary>Overrides <c>OnAfterRenderAsync</c> without calling the base.</summary>
public sealed class ForgetfulWidget : CoworkeeWidget
{
    public List<bool> AfterRenders { get; } = [];

    protected override void OnInitialized() => On<PortSelected>(_ => Task.CompletedTask);

    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        AfterRenders.Add(firstRender);
        return Task.CompletedTask;
    }

    public void ListenLate() => On<RowSelected>(_ => Task.CompletedTask);

    protected override void BuildRenderTree(RenderTreeBuilder b)
    {
        b.OpenElement(0, "div");
        b.AddAttribute(1, "class", "cw-root");
        b.AddElementReferenceCapture(2, r => Root = r);
        b.CloseElement();
    }
}

/// <summary>A key as parameter: a Guid is written as plain text in the attribute.</summary>
public sealed class KeyWidget : CoworkeeWidget
{
    [Parameter] public Guid? ProductId { get; set; }
}
