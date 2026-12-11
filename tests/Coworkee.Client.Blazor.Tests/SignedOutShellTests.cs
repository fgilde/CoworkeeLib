using Bunit;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Components.Groups;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>
/// A visitor without a session (a public CMS page): the layout asks the server nothing that needs a sign-in (client settings, the themes to choose
/// from, permissions, groups, the realtime hub), which only answered 401. A page that decides on its layout after a load (a CMS page without layout)
/// keeps the chrome away until it did, so its menus load nothing either. Signed in, all of it loads as before.
/// </summary>
public sealed class SignedOutShellTests : ClientTestBase
{
    public SignedOutShellTests()
    {
        Api.GetSetupStatusAsync(Arg.Any<CancellationToken>()).Returns(new SetupStatusDto(true));
        Services.AddScoped<GroupScopeState>();
        Services.AddSingleton(new Navigation.CoworkeePage("deciding", typeof(DecidingPage), "deciding/{*Slug}"));
    }

    private RenderFragment Deciding(Task loaded, bool bare) => b =>
    {
        b.OpenComponent<DecidingPage>(0);
        b.AddComponentParameter(1, nameof(DecidingPage.Loaded), loaded);
        b.AddComponentParameter(2, nameof(DecidingPage.WithoutLayout), bare);
        b.CloseComponent();
    };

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
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_page_that_decides_on_its_layout_after_a_load_keeps_the_chrome_away_until_then(bool bare)
    {
        AddAuthorization();
        var loaded = new TaskCompletionSource();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/deciding/imprint");

        var layout = RenderLayout(Deciding(loaded.Task, bare));
        layout.WaitForAssertion(() => layout.Find("#deciding"));
        await Task.Delay(300, Xunit.TestContext.Current.CancellationToken);
        layout.FindComponents<CoworkeeAppBar>().ShouldBeEmpty();
        layout.FindComponents<CoworkeeNavMenu>().ShouldBeEmpty();

        loaded.SetResult();

        if (bare)
        {
            layout.WaitForAssertion(() => layout.Find("#decided"));
            await Task.Delay(300, Xunit.TestContext.Current.CancellationToken);
            layout.FindComponents<CoworkeeAppBar>().ShouldBeEmpty();
            await Api.DidNotReceive().GetApiDocsAsync(Arg.Any<CancellationToken>());
        }
        else
        {
            layout.WaitForAssertion(() => layout.FindComponents<CoworkeeAppBar>().ShouldNotBeEmpty());
        }
    }

    [Fact]
    public async Task A_page_reached_in_the_app_does_not_hide_the_chrome_shown_already()
    {
        AddAuthorization().SetAuthorized("Ada");
        var layout = RenderLayout();
        layout.WaitForAssertion(() => layout.FindComponents<CoworkeeAppBar>().ShouldNotBeEmpty());

        Services.GetRequiredService<NavigationManager>().NavigateTo("/deciding/imprint");
        layout.Render(p => p.Add(l => l.Body, Deciding(new TaskCompletionSource().Task, true)));
        layout.WaitForAssertion(() => layout.Find("#deciding"));
        await Task.Delay(100, Xunit.TestContext.Current.CancellationToken);

        layout.FindComponents<CoworkeeAppBar>().ShouldNotBeEmpty();
    }

    [LayoutAfterLoad]
    private sealed class DecidingPage : ComponentBase
    {
        private bool _decided;

        [Parameter] public Task Loaded { get; set; } = Task.CompletedTask;

        [Parameter] public bool WithoutLayout { get; set; }

        [Inject] private LayoutState Layout { get; set; } = null!;

        protected override async Task OnInitializedAsync()
        {
            await Loaded;
            Layout.SetBare(WithoutLayout);
            _decided = true;
        }

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder) =>
            builder.AddMarkupContent(0, _decided ? "<p id='decided'>page</p>" : "<p id='deciding'>loading</p>");
    }
}
