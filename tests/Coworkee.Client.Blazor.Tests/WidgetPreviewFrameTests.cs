using Bunit;
using Coworkee.Client.Blazor.Pages.Developer;
using Coworkee.Contracts.Widgets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The preview frame's message listener: started in JavaScript after the first render, stopped with the frame, also when it starts late.</summary>
public sealed class WidgetPreviewFrameTests : ClientTestBase
{
    private static readonly WidgetDto Test = new("cw-test", "Test list", null, null, "Anonymous", "None", [], [], []);

    private readonly IJSRuntime _js = Substitute.For<IJSRuntime>();
    private readonly IJSObjectReference _module = Substitute.For<IJSObjectReference>();
    private readonly IJSObjectReference _listener = Substitute.For<IJSObjectReference>();
    private readonly TaskCompletionSource<IJSObjectReference> _listen = new();

    public WidgetPreviewFrameTests()
    {
        _js.InvokeAsync<IJSObjectReference>("import", Arg.Any<object?[]?>()).Returns(new ValueTask<IJSObjectReference>(_module));
        _module.InvokeAsync<IJSObjectReference>("listen", Arg.Any<object?[]?>()).Returns(_ => new ValueTask<IJSObjectReference>(_listen.Task));
        Services.AddSingleton(_js);
    }

    [Fact]
    public async Task A_listener_that_starts_after_the_frame_was_left_is_stopped()
    {
        var frame = Render<WidgetPreviewFrame>(p => p.Add(c => c.BaseUrl, "https://api.example.com/widgets").Add(c => c.Widget, Test));
        await WaitUntilAsync(() => _module.ReceivedCalls().Any());

        await frame.InvokeAsync(() => frame.Instance.DisposeAsync().AsTask());
        _listen.SetResult(_listener);

        await WaitUntilAsync(() => _listener.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(IAsyncDisposable.DisposeAsync)));
        _listener.ReceivedCalls().Select(c => c.GetArguments().FirstOrDefault()).ShouldContain("dispose");
    }

    [Fact]
    public async Task A_started_listener_is_stopped_with_the_frame()
    {
        _listen.SetResult(_listener);
        var frame = Render<WidgetPreviewFrame>(p => p.Add(c => c.BaseUrl, "https://api.example.com/widgets").Add(c => c.Widget, Test));
        await WaitUntilAsync(() => _module.ReceivedCalls().Any());
        _listener.ReceivedCalls().ShouldBeEmpty();

        await frame.InvokeAsync(() => frame.Instance.DisposeAsync().AsTask());

        _listener.ReceivedCalls().Select(c => c.GetArguments().FirstOrDefault()).ShouldContain("dispose");
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(25, Xunit.TestContext.Current.CancellationToken);
        }

        condition().ShouldBeTrue();
    }
}
