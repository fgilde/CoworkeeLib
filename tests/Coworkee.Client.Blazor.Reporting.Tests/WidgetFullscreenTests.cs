using Bunit;
using Coworkee.Client.Blazor.Reporting.Components;
using Coworkee.Contracts.Reporting;
using NSubstitute;

namespace Coworkee.Client.Blazor.Reporting.Tests;

public sealed class WidgetFullscreenTests : ReportingTestBase
{
    private static ReportWidget Kpi() => new()
    {
        Id = "k",
        Type = WidgetType.Kpi,
        Title = "Orders",
        Query = new WidgetQuery { EntitySet = "SalesOrders" },
    };

    private IRenderedComponent<WidgetFrame> Full()
    {
        var popovers = Render<MudBlazor.MudPopoverProvider>();
        var widget = Kpi();
        Reports.QueryAsync(default!, default).ReturnsForAnyArgs(Rows(("North", null, 3)));
        var frame = Render<WidgetFrame>(p => p.Add(x => x.Widget, widget).Add(x => x.State, State(widget)));
        frame.Find("[data-testid='widget-menu'] button").Click();
        popovers.WaitForElement(".mud-menu-item").Click();
        frame.WaitForAssertion(() => frame.Find("[data-testid='widget-fullscreen-backdrop']"));
        return frame;
    }

    [Fact]
    public void Fullscreen_shows_close_button_and_backdrop()
    {
        var frame = Full();

        frame.Find("[data-testid='widget-fullscreen-close']").GetAttribute("aria-label").ShouldNotBeNullOrEmpty();
        frame.Find(".cw-widget").ClassList.ShouldContain("cw-widget-full");
    }

    [Fact]
    public void Close_button_leaves_fullscreen()
    {
        var frame = Full();

        frame.Find("[data-testid='widget-fullscreen-close']").Click();

        frame.WaitForAssertion(() => frame.FindAll("[data-testid='widget-fullscreen-backdrop']").Count.ShouldBe(0));
        frame.Find(".cw-widget").ClassList.ShouldNotContain("cw-widget-full");
    }

    [Fact]
    public void Backdrop_click_leaves_fullscreen()
    {
        var frame = Full();

        frame.Find("[data-testid='widget-fullscreen-backdrop']").Click();

        frame.WaitForAssertion(() => frame.FindAll("[data-testid='widget-fullscreen-backdrop']").Count.ShouldBe(0));
    }

    [Fact]
    public async Task Escape_leaves_fullscreen()
    {
        var frame = Full();

        await frame.InvokeAsync(() => frame.Instance.CloseFullscreenAsync());

        frame.FindAll("[data-testid='widget-fullscreen-backdrop']").Count.ShouldBe(0);
    }

    [Fact]
    public void Board_widget_is_not_clipped()
    {
        var styles = Render<ReportStyles>().Markup;
        var start = styles.IndexOf(".cw-widget {", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0);
        var rule = styles[start..(styles.IndexOf('}', start) + 1)];

        rule.ShouldNotContain("overflow: hidden");
        rule.ShouldNotContain("overflow:hidden");
    }

    [Fact]
    public async Task Entering_registers_the_listener_leaving_settles_and_dispose_releases()
    {
        var frame = Full();
        Grid.VerifyInvoke("enterFullscreen");

        frame.Find("[data-testid='widget-fullscreen-close']").Click();
        frame.WaitForAssertion(() => frame.FindAll("[data-testid='widget-fullscreen-backdrop']").Count.ShouldBe(0));
        Grid.VerifyInvoke("leaveFullscreen");
        Grid.VerifyInvoke("settleFullscreen");

        await frame.InvokeAsync(() => frame.Instance.DisposeAsync().AsTask());
        Grid.VerifyInvoke("releaseFullscreen");
    }

    [Fact]
    public async Task A_second_close_runs_the_exit_once()
    {
        var leave = Grid.SetupVoid("leaveFullscreen", _ => true);
        var frame = Full();

        // the exit animation is still running when the viewer closes again
        frame.Find("[data-testid='widget-fullscreen-close']").Click();
        await frame.InvokeAsync(() => { _ = frame.Instance.CloseFullscreenAsync(); });

        Grid.Invocations["leaveFullscreen"].Count.ShouldBe(1);
        frame.FindAll("[data-testid='widget-fullscreen-backdrop']").Count.ShouldBe(1);

        leave.SetVoidResult();
        frame.WaitForAssertion(() => frame.FindAll("[data-testid='widget-fullscreen-backdrop']").Count.ShouldBe(0));
    }

    [Fact]
    public void A_failing_exit_animation_still_closes()
    {
        Grid.SetupVoid("leaveFullscreen", _ => true).SetException(new Microsoft.JSInterop.JSException("animation failed"));
        var frame = Full();

        frame.Find("[data-testid='widget-fullscreen-close']").Click();

        frame.WaitForAssertion(() => frame.FindAll("[data-testid='widget-fullscreen-backdrop']").Count.ShouldBe(0));
    }

    [Fact]
    public async Task Closing_after_the_module_arrived_late_settles_without_entering()
    {
        var popovers = Render<MudBlazor.MudPopoverProvider>();
        var widget = Kpi();
        Reports.QueryAsync(default!, default).ReturnsForAnyArgs(Rows(("North", null, 3)));
        var frame = Render<WidgetFrame>(p => p.Add(x => x.Widget, widget).Add(x => x.State, State(widget)));
        // the import has not finished when the viewer opens it: the frame opens without the enter animation
        var module = typeof(WidgetFrame).GetField("_module", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var imported = module.GetValue(frame.Instance);
        module.SetValue(frame.Instance, null);
        frame.Find("[data-testid='widget-menu'] button").Click();
        popovers.WaitForElement(".mud-menu-item");
        await popovers.InvokeAsync(() => popovers.Find(".mud-menu-item").Click());
        frame.WaitForAssertion(() => frame.Find("[data-testid='widget-fullscreen-backdrop']"));

        // the import arrives before the close: leaving animates and the last frame still has to be settled
        module.SetValue(frame.Instance, imported);
        await frame.InvokeAsync(() => frame.Instance.CloseFullscreenAsync());

        frame.FindAll("[data-testid='widget-fullscreen-backdrop']").Count.ShouldBe(0);
        Grid.VerifyInvoke("leaveFullscreen");
        Grid.VerifyInvoke("settleFullscreen");
        Grid.VerifyNotInvoke("enterFullscreen");

        // and it opens again
        frame.Find("[data-testid='widget-menu'] button").Click();
        popovers.WaitForElement(".mud-menu-item");
        await popovers.InvokeAsync(() => popovers.Find(".mud-menu-item").Click());
        frame.WaitForAssertion(() => frame.Find("[data-testid='widget-fullscreen-backdrop']"));
    }
}
