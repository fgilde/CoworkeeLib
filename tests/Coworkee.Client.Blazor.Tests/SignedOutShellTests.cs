using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Cms;
using Coworkee.Client.Blazor.Cms.Api;
using Coworkee.Client.Blazor.Cms.Pages;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Components.Groups;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>
/// A visitor without a session (a public CMS page): the layout asks the server nothing that needs a sign-in (client settings, the themes to choose
/// from, permissions, groups, the realtime hub), which only answered 401. A CMS page opened directly keeps the chrome away until it loaded, so a page
/// without layout starts no menus; one that fails to load brings the chrome back with its error. Signed in, all of it loads as before.
/// </summary>
public sealed class SignedOutShellTests : ClientTestBase
{
    public SignedOutShellTests()
    {
        Api.GetSetupStatusAsync(Arg.Any<CancellationToken>()).Returns(new SetupStatusDto(true));
        Services.AddScoped<GroupScopeState>();
        // the CMS as AddCoworkeeCms registers it, on a substitute API
        var cms = new CmsOptions();
        Services.AddSingleton(cms);
        Services.AddSingleton(Cms);
        Services.AddScoped<CmsNavigationTargets>();
        Services.AddSingleton(new CoworkeePage("cms-page", typeof(CmsPageView), cms.Path("{*Slug}")));
    }

    private ICmsApi Cms { get; } = Substitute.For<ICmsApi>();

    private FakeRealtimeConnection Hub => Services.GetRequiredService<FakeRealtimeConnection>();

    // the app places the group picker in its page, like CoShipee in its app bar
    private IRenderedComponent<CoworkeeLayout> RenderLayout(RenderFragment? body = null) =>
        Render<CoworkeeLayout>(p => p.Add(l => l.Body, body ?? (b =>
        {
            b.AddMarkupContent(0, "<p id='page'>public</p>");
            b.OpenComponent<GroupScopePicker>(1);
            b.CloseComponent();
        })));

    [Fact]
    public async Task A_signed_out_visitor_gets_the_layout_without_calls_that_need_a_sign_in()
    {
        AddAuthorization();

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.FindComponents<CoworkeeAppBar>().ShouldNotBeEmpty());
        layout.WaitForAssertion(() => layout.Find("#page"));
        // the organisation's theme is for everyone: the page stays themed
        await Api.Received().GetCurrentThemeAsync(Arg.Any<CancellationToken>());
        await OpenNavigationAsync(layout);
        await Task.Delay(500, Xunit.TestContext.Current.CancellationToken);

        await Api.DidNotReceive().GetClientSettingsAsync(Arg.Any<CancellationToken>());
        await Api.DidNotReceive().GetThemesAsync(Arg.Any<CancellationToken>());
        await Api.DidNotReceive().GetMyPermissionsAsync(Arg.Any<CancellationToken>());
        await Api.DidNotReceive().GetMyGroupsAsync(Arg.Any<CancellationToken>());
        Hub.Starts.ShouldBe(0);
    }

    [Fact]
    public async Task A_signed_in_user_gets_all_of_it()
    {
        AddAuthorization().SetAuthorized("Ada");

        var layout = RenderLayout();

        layout.WaitForAssertion(() => layout.Find("#page"));
        await OpenNavigationAsync(layout);

        layout.WaitForAssertion(() =>
        {
            Api.Received().GetClientSettingsAsync(Arg.Any<CancellationToken>());
            Api.Received().GetThemesAsync(Arg.Any<CancellationToken>());
            Api.Received().GetMyPermissionsAsync(Arg.Any<CancellationToken>());
            Api.Received().GetMyGroupsAsync(Arg.Any<CancellationToken>());
            Hub.Starts.ShouldBeGreaterThan(0);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_cms_page_opened_directly_keeps_the_chrome_away_until_it_loaded(bool withLayout)
    {
        // the BFF answers who is signed in only after a request: the router first renders the layout around its Authorizing content
        var authorization = AddAuthorization();
        authorization.SetAuthorizing();
        var answer = new TaskCompletionSource<CmsPageViewDto?>();
        Cms.GetPageAsync("imprint", Arg.Any<CancellationToken>()).Returns(answer.Task);

        var view = RenderRoute("/pages/imprint", typeof(CoworkeePageHost));
        await Task.Delay(300, Xunit.TestContext.Current.CancellationToken);
        view.FindComponents<CoworkeeAppBar>().ShouldBeEmpty();
        authorization.SetNotAuthorized();
        view.WaitForAssertion(() => view.FindComponents<CmsPageView>().ShouldHaveSingleItem());
        await Task.Delay(300, Xunit.TestContext.Current.CancellationToken);
        view.FindComponents<CoworkeeAppBar>().ShouldBeEmpty();
        view.FindComponents<CoworkeeNavMenu>().ShouldBeEmpty();

        answer.SetResult(new CmsPageViewDto(Guid.CreateVersion7(), "imprint", "Imprint", "<p>Acme</p>", withLayout, 1));

        view.WaitForAssertion(() => view.Find("[data-testid=cms-page] h1").TextContent.ShouldBe("Imprint"));
        if (withLayout)
        {
            view.WaitForAssertion(() => view.FindComponents<CoworkeeAppBar>().ShouldNotBeEmpty());
        }
        else
        {
            await Task.Delay(300, Xunit.TestContext.Current.CancellationToken);
            view.FindComponents<CoworkeeAppBar>().ShouldBeEmpty();
            await Api.DidNotReceive().GetApiDocsAsync(Arg.Any<CancellationToken>());
        }
    }

    [Fact]
    public async Task A_cms_page_that_fails_to_load_shows_the_chrome_and_the_error_and_tries_again()
    {
        AddAuthorization();
        Cms.GetPageAsync("imprint", Arg.Any<CancellationToken>()).Returns(
            _ => throw new ApiException(503, null, null),
            _ => new CmsPageViewDto(Guid.CreateVersion7(), "imprint", "Imprint", "<p>Acme</p>", false, 1));

        var view = RenderRoute("/pages/imprint", typeof(CoworkeePageHost));

        view.WaitForAssertion(() => view.Find("[data-testid=cms-load-failed]").TextContent.ShouldContain("The data could not be loaded."));
        view.WaitForAssertion(() => view.FindComponents<CoworkeeAppBar>().ShouldNotBeEmpty());

        await view.Find("[data-testid=cms-retry]").ClickAsync(new());

        view.WaitForAssertion(() => view.Find("[data-testid=cms-page] h1").TextContent.ShouldBe("Imprint"));
        view.WaitForAssertion(() => view.FindComponents<CoworkeeAppBar>().ShouldBeEmpty());
    }

    [Fact]
    public async Task An_app_page_at_the_address_of_a_cms_page_gets_the_chrome_once_the_router_knows_it()
    {
        var authorization = AddAuthorization();
        authorization.SetAuthorizing();

        var view = RenderRoute("/pages/imprint", typeof(AppPage));
        await Task.Delay(300, Xunit.TestContext.Current.CancellationToken);
        // while authorizing the address alone says CMS page: no chrome yet
        view.FindComponents<CoworkeeAppBar>().ShouldBeEmpty();
        authorization.SetAuthorized("Ada");

        view.WaitForAssertion(() => view.Find("#app-page"));
        view.WaitForAssertion(() => view.FindComponents<CoworkeeAppBar>().ShouldNotBeEmpty());
        Services.GetRequiredService<LayoutState>().Bare.ShouldBeFalse();
    }

    [Fact]
    public async Task A_cms_page_reached_in_the_app_does_not_hide_the_chrome_shown_already()
    {
        AddAuthorization().SetAuthorized("Ada");
        Cms.GetPageAsync("imprint", Arg.Any<CancellationToken>()).Returns(new TaskCompletionSource<CmsPageViewDto?>().Task);
        var layout = RenderLayout();
        layout.WaitForAssertion(() => layout.FindComponents<CoworkeeAppBar>().ShouldNotBeEmpty());

        Services.GetRequiredService<NavigationManager>().NavigateTo("/pages/imprint");
        layout.Render(p => p.Add(l => l.Body, b =>
        {
            b.OpenComponent<CmsPageView>(0);
            b.AddComponentParameter(1, nameof(CmsPageView.Slug), "imprint");
            b.CloseComponent();
        }));
        layout.WaitForAssertion(() => layout.FindComponents<CmsPageView>().ShouldHaveSingleItem());
        await Task.Delay(100, Xunit.TestContext.Current.CancellationToken);

        layout.FindComponents<CoworkeeAppBar>().ShouldNotBeEmpty();
    }

    // as the template's router does (Routes.razor): AuthorizeRouteView in the default layout; the library's pages through CoworkeePageHost
    private IRenderedComponent<AuthorizeRouteView> RenderRoute(string address, Type page)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(address);
        var values = page == typeof(CoworkeePageHost) ? new Dictionary<string, object?> { ["Path"] = address.TrimStart('/') } : [];
        return Render<AuthorizeRouteView>(p => p
            .Add(r => r.RouteData, new RouteData(page, values))
            .Add(r => r.DefaultLayout, typeof(CoworkeeLayout)));
    }

    private sealed class AppPage : ComponentBase
    {
        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder) =>
            builder.AddMarkupContent(0, "<p id='app-page'>app</p>");
    }
}
