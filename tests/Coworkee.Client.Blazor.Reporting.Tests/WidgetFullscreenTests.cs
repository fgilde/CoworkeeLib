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
        var rule = styles.Split('\n').First(l => l.TrimStart().StartsWith(".cw-widget {"));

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
}
