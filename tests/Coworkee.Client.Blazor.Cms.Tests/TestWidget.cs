using Coworkee.Widgets;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Coworkee.Client.Blazor.Cms.Tests;

public sealed record TestPicked(int Id);

/// <summary>A widget of a CMS page in the tests: its parameters, the sign-in state, a realtime topic and the bus of its group.</summary>
public sealed class TestWidget : CoworkeeWidget
{
    [Parameter] public int PageSize { get; set; } = 10;

    [Parameter] public bool Dense { get; set; }

    [Parameter] public List<string>? Columns { get; set; }

    public int Reloads { get; private set; }

    public int? Picked { get; private set; }

    public new bool IsAnonymous => base.IsAnonymous;

    public Task<bool> LoginAsync() => RequireLoginAsync();

    public Task PickAsync(int id) => Emit(new TestPicked(id)).AsTask();

    public Task<string?> CaptchaAsync() => CaptchaTokenAsync();

    public Task<IAsyncDisposable?> FollowProductsAsync() => SubscribeAsync("type:Product", () =>
    {
        Reloads++;
        return Task.CompletedTask;
    });

    protected override void OnInitialized() => On<TestPicked>(e =>
    {
        Picked = e.Id;
        return Task.CompletedTask;
    });

    protected override void BuildRenderTree(RenderTreeBuilder b)
    {
        b.OpenElement(0, "span");
        b.AddAttribute(1, "class", "cw-root");
        b.AddAttribute(2, "data-testid", "test-widget");
        b.AddElementReferenceCapture(3, r => Root = r);
        b.AddContent(4, $"{PageSize}|{Dense}|{Columns?.Count}");
        b.CloseElement();
    }
}
