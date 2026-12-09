using Bunit;
using Coworkee.Widgets.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Widgets.Tests;

public sealed class WidgetTestContextTests
{
    private static readonly Action<WidgetRegistry> Widgets = w => w.UseJson(AppJson.Default);

    [Fact]
    public async Task Emits_and_logins_are_recorded()
    {
        await using var ctx = new WidgetTestContext(w => w.Add<PortWidget>("cw-port").UseJson(AppJson.Default));
        var cut = ctx.Render<PortWidget>(p => p.Add(w => w.Group, "g"));
        ctx.Emitted.ShouldBeEmpty();

        cut.Find("#select").Click();

        ctx.Emitted.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            e => e.Name.ShouldBe("row-selected"),
            e => e.Group.ShouldBe("g"),
            e => e.Detail.GetProperty("id").GetInt32().ShouldBe(1));
        ctx.LoginRequests.ShouldBe(1);
        ctx.CompleteLogin("Ann", "t");
        cut.WaitForAssertion(() => cut.Find("#user").TextContent.ShouldBe("Ann"));

        cut.Find("#select").Click();
        ctx.LoginRequests.ShouldBe(1); // signed in: no second popup
    }

    [Fact]
    public async Task Published_events_reach_the_widgets_of_the_group()
    {
        await using var ctx = new WidgetTestContext(Widgets);
        var inGroup = ctx.Render<PortWidget>(p => p.Add(w => w.Group, "g"));
        var other = ctx.Render<PortWidget>();

        await ctx.PublishAsync(new PortSelected("DEHAM"), "g");

        inGroup.Find("#port").TextContent.ShouldBe("DEHAM");
        other.Find("#port").TextContent.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_login_stays_signed_out_and_logouts_are_counted()
    {
        await using var ctx = new WidgetTestContext(Widgets);
        var cut = ctx.Render<PortWidget>();
        var session = ctx.Services.GetService(typeof(IWidgetSession)) as IWidgetSession;

        var login = session!.LoginAsync();
        ctx.RefuseLogin();
        (await login).ShouldBeFalse();
        await session.LogoutAsync();

        ctx.LogoutRequests.ShouldBe(1);
        cut.Find("#view").TextContent.ShouldBe("anonymous");
    }

    [Fact]
    public async Task Culture_and_theme_reach_the_widgets_config()
    {
        await using var ctx = new WidgetTestContext(Widgets) { Culture = "de", Theme = "dark" };

        var config = ctx.Services.GetRequiredService<WidgetConfig>();

        (config.Culture, config.Theme).ShouldBe(("de", "dark"));
    }
}
