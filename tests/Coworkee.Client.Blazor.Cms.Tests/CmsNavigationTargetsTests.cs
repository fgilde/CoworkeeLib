using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Coworkee.Client.Blazor.Cms.Tests;

public sealed class CmsNavigationTargetsTests : CmsTestBase
{
    private INavigationTargetProvider Targets() => Services.GetRequiredService<INavigationTargetProvider>();

    private IFooterContributor Footer() => Services.GetRequiredService<IFooterContributor>();

    [Fact]
    public async Task Targets_are_the_visible_pages_and_href_uses_the_slug()
    {
        var help = Visible("Getting started", "help/getting-started");
        Api.GetVisiblePagesAsync(Arg.Any<CancellationToken>()).Returns([help]);
        var targets = Targets();

        var openable = await targets.OpenableAsync([help.Id.ToString(), Guid.CreateVersion7().ToString()], TestContext.Current.CancellationToken);

        targets.Kind.ShouldBe("page");
        openable.ShouldBe([help.Id.ToString()]);
        targets.Href(help.Id.ToString()).ShouldBe("/pages/help/getting-started");
    }

    [Fact]
    public async Task A_page_without_the_layout_opens_in_a_new_tab_and_follows_the_page()
    {
        var landing = Visible("Landing", "landing") with { WithLayout = false };
        var help = Visible("Help", "help");
        Api.GetVisiblePagesAsync(Arg.Any<CancellationToken>()).Returns([landing, help]);
        var targets = Targets();

        await targets.OpenableAsync([landing.Id.ToString(), help.Id.ToString()], TestContext.Current.CancellationToken);

        targets.OpenMode(landing.Id.ToString()).ShouldBe(NavOpenMode.Standalone);
        targets.OpenMode(help.Id.ToString()).ShouldBe(NavOpenMode.InLayout);

        // the page gets the layout back: the next load (after its realtime signal) says so
        Api.GetVisiblePagesAsync(Arg.Any<CancellationToken>()).Returns([landing with { WithLayout = true }, help]);
        await targets.OpenableAsync([landing.Id.ToString()], TestContext.Current.CancellationToken);
        targets.OpenMode(landing.Id.ToString()).ShouldBe(NavOpenMode.InLayout);
    }

    [Fact]
    public async Task Targets_name_the_access()
    {
        Api.GetVisiblePagesAsync(Arg.Any<CancellationToken>()).Returns(
            [Visible("A", "a", CmsAccess.Anonymous), Visible("B", "b"), Visible("C", "c", CmsAccess.Roles), Visible("D", "d", CmsAccess.Groups)]);

        var targets = await Targets().PickableAsync(TestContext.Current.CancellationToken);

        targets.Select(t => (t.Title, t.Access)).ShouldBe(
            [("A", "Everyone, also signed out"), ("B", "Everyone signed in"), ("C", "Selected roles"), ("D", "Selected groups")]);
    }

    [Fact]
    public async Task Footer_lists_visible_footer_pages_in_order()
    {
        Api.GetVisiblePagesAsync(Arg.Any<CancellationToken>()).Returns(
            [Visible("Privacy", "privacy", inFooter: true, footerOrder: 2), Visible("Help", "help"), Visible("Imprint", "imprint", inFooter: true, footerOrder: 1),
             Visible("Terms", "terms", inFooter: true, footerOrder: 3) with { WithLayout = false }]);

        var links = await Footer().LinksAsync(TestContext.Current.CancellationToken);

        // a page without the app's layout opens in a new tab, as its navigation entry
        links.ShouldBe([new FooterLink("Imprint", "/pages/imprint", 1, NavOpenMode.InLayout), new FooterLink("Privacy", "/pages/privacy", 2, NavOpenMode.InLayout),
            new FooterLink("Terms", "/pages/terms", 3, NavOpenMode.Standalone)]);
    }

    [Theory]
    [InlineData(CmsTopics.Changed)]
    [InlineData(RealtimeTopics.TenantPermissions)]
    [InlineData(RealtimeTopics.GlobalPermissions)]
    public async Task Targets_and_footer_change_on_permission_and_page_topics(string topic)
    {
        var targets = 0;
        var footer = 0;
        Targets().Changed += () => targets++;
        Footer().Changed += () => footer++;

        await Footer().LinksAsync(TestContext.Current.CancellationToken);
        await SubscribedAsync(topic);
        Signal(topic);

        (targets, footer).ShouldBe((1, 1));
    }

    [Fact]
    public async Task Signed_out_visitors_follow_no_topic()
    {
        Auth.SetNotAuthorized();

        await Footer().LinksAsync(TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Connection.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Disposed_while_subscribing_it_drops_the_late_subscription_and_raises_nothing()
    {
        var hub = new TaskCompletionSource();
        Connection.InvokeAsync(RealtimeHubMethods.Subscribe, CmsTopics.Changed).Returns(hub.Task);
        var targets = Services.GetRequiredService<CmsNavigationTargets>();
        var changed = 0;
        targets.Changed += () => changed++;

        targets.Follow();
        await SubscribedAsync(CmsTopics.Changed);
        await targets.DisposeAsync();
        hub.SetResult();

        // the subscription that arrives after the disposal goes again at once
        for (var waited = 0; !Connection.ReceivedCalls().Any(c => c.GetArguments().SequenceEqual([RealtimeHubMethods.Unsubscribe, CmsTopics.Changed])); waited += 50)
        {
            waited.ShouldBeLessThan(5000, "the late subscription is never dropped");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Signal(CmsTopics.Changed);
        changed.ShouldBe(0);
    }

    [Fact]
    public async Task A_failed_realtime_subscription_is_tried_again_by_the_next_use()
    {
        var log = Substitute.For<ILogger<CmsNavigationTargets>>();
        Services.AddSingleton(log);
        Connection.When(c => c.OnEvent(Arg.Any<Action<RealtimeEnvelope>>())).Throw(new InvalidOperationException("down"));
        var targets = Targets();

        await targets.PickableAsync(TestContext.Current.CancellationToken);
        await LoggedAsync(log, 1);
        await targets.PickableAsync(TestContext.Current.CancellationToken);

        await LoggedAsync(log, 2);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        log.ReceivedCalls().Count(c => c.GetMethodInfo().Name == "Log").ShouldBe(2);
    }

    // waits for the background subscription instead of a fixed delay: on a busy build agent it takes longer than 200 ms
    private static async Task LoggedAsync(ILogger<CmsNavigationTargets> log, int count)
    {
        for (var waited = 0; log.ReceivedCalls().Count(c => c.GetMethodInfo().Name == "Log") < count; waited += 50)
        {
            waited.ShouldBeLessThan(5000, $"the failed subscription is never logged {count} time(s)");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }
}
