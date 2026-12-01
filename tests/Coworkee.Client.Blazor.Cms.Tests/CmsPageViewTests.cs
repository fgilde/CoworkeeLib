using Bunit;
using Coworkee.Client.Blazor.Cms.Pages;
using Coworkee.Client.Blazor.Components;
using Coworkee.Contracts.Cms;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Cms.Tests;

public sealed class CmsPageViewTests : CmsTestBase
{
    private static CmsPageViewDto Page(string title = "Imprint", string html = "<p>Acme <strong>Ltd</strong></p>", bool withLayout = true) =>
        new(Guid.CreateVersion7(), "imprint", title, html, withLayout, 1);

    private IRenderedComponent<CmsPageView> Open(string slug = "imprint")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/pages/{slug}");
        return Render<CmsPageView>(p => p.Add(c => c.Slug, slug));
    }

    [Fact]
    public void Page_view_shows_title_and_html()
    {
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Page());

        var view = Open();

        view.WaitForAssertion(() => view.Find("[data-testid=cms-page] h1").TextContent.ShouldBe("Imprint"));
        view.Find("[data-testid=cms-content] strong").TextContent.ShouldBe("Ltd");
        _ = Api.Received(1).GetPageAsync("imprint", Arg.Any<CancellationToken>());
        Services.GetRequiredService<LayoutState>().Bare.ShouldBeFalse();
    }

    [Fact]
    public void Page_view_without_layout_sets_bare()
    {
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Page(withLayout: false));

        var view = Open();

        view.WaitForAssertion(() => Services.GetRequiredService<LayoutState>().Bare.ShouldBeTrue());
    }

    [Fact]
    public void Missing_page_shows_not_found()
    {
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((CmsPageViewDto?)null);

        var view = Open("gone");

        view.WaitForAssertion(() => view.Find("[data-testid=not-found]").TextContent.ShouldBe("Not found."));
        view.FindAll("[data-testid=cms-page]").ShouldBeEmpty();
    }

    [Fact]
    public void A_signed_out_visitor_goes_to_the_sign_in_for_a_page_he_does_not_see()
    {
        Auth.SetNotAuthorized();
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((CmsPageViewDto?)null);

        var view = Open("internal");

        view.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("/bff/login?returnUrl=%2Fpages%2Finternal"));
    }

    [Fact]
    public async Task Page_view_reloads_on_realtime_change()
    {
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Page(), Page("Imprint 2"), null);
        var view = Open();
        view.WaitForAssertion(() => view.Find("[data-testid=cms-page] h1").TextContent.ShouldBe("Imprint"));
        await SubscribedAsync(CmsTopics.Changed);
        await SubscribedAsync(Contracts.Realtime.RealtimeTopics.TenantPermissions);

        await view.InvokeAsync(() => Signal(CmsTopics.Changed));
        view.WaitForAssertion(() => view.Find("[data-testid=cms-page] h1").TextContent.ShouldBe("Imprint 2"));

        // access narrowed or the page deleted: the open page goes
        await view.InvokeAsync(() => Signal(Contracts.Realtime.RealtimeTopics.TenantPermissions));
        view.WaitForAssertion(() => view.FindAll("[data-testid=not-found]").ShouldNotBeEmpty());
    }

    [Fact]
    public async Task A_page_left_before_it_loaded_neither_strips_the_layout_nor_redirects()
    {
        Auth.SetNotAuthorized();
        var answer = new TaskCompletionSource<CmsPageViewDto?>();
        CancellationToken token = default;
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            token = call.Arg<CancellationToken>();
            return answer.Task;
        });
        var nav = Services.GetRequiredService<NavigationManager>();
        Open("landing");

        // the user moves on before the answer arrives
        nav.NavigateTo("/cw/admin/users");
        await DisposeComponentsAsync();
        answer.SetResult(Page(withLayout: false));
        await Settled();

        Services.GetRequiredService<LayoutState>().Bare.ShouldBeFalse();
        nav.Uri.ShouldEndWith("/cw/admin/users");
        token.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public async Task A_missing_page_left_before_it_loaded_does_not_send_to_the_sign_in()
    {
        Auth.SetNotAuthorized();
        var answer = new TaskCompletionSource<CmsPageViewDto?>();
        Api.GetPageAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(answer.Task);
        var nav = Services.GetRequiredService<NavigationManager>();
        Open("gone");

        nav.NavigateTo("/elsewhere");
        await DisposeComponentsAsync();
        answer.SetResult(null);
        await Settled();

        nav.Uri.ShouldEndWith("/elsewhere");
    }

    // the answer's continuation and the sign-in check run on the renderer's dispatcher
    private async Task Settled()
    {
        await Task.Delay(200, Xunit.TestContext.Current.CancellationToken);
        await Renderer.Dispatcher.InvokeAsync(() => { });
    }
}
