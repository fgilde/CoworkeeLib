using Bunit;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary><see cref="LayoutState.Bare"/>: a page asks the layout to show only itself, as with ?embed=1, until the user goes to another page.</summary>
public sealed class LayoutStateTests : ClientTestBase
{
    public LayoutStateTests()
    {
        Api.GetSetupStatusAsync(Arg.Any<CancellationToken>()).Returns(new SetupStatusDto(true));
        Services.AddSingleton<IFooterContributor>(new FooterTests.Links(new FooterLink("Imprint", "/pages/imprint")));
        AddAuthorization().SetAuthorized("Ada");
    }

    private IRenderedComponent<CoworkeeLayout> RenderLayout() =>
        Render<CoworkeeLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddContent(0, "body"))));

    [Fact]
    public void Bare_layout_hides_bar_navigation_and_footer_and_resets_on_navigation()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/pages/landing");
        var layout = RenderLayout();
        layout.WaitForAssertion(() => layout.FindAll("[data-testid='app-footer']").ShouldNotBeEmpty());
        layout.FindAll(".mud-appbar").ShouldNotBeEmpty();

        var state = Services.GetRequiredService<LayoutState>();
        state.SetBare(true);

        layout.WaitForAssertion(() => layout.FindAll(".mud-appbar").ShouldBeEmpty());
        layout.FindAll("[data-testid='nav-drawer']").ShouldBeEmpty();
        layout.FindAll("[data-testid='app-footer']").ShouldBeEmpty();
        layout.Markup.ShouldContain("body");
        // no sticky-footer column around a bare page
        layout.FindAll(".cw-main").ShouldBeEmpty();
        layout.FindAll(".cw-page").ShouldBeEmpty();

        // the same page with another query stays bare, another page gets the chrome back
        nav.NavigateTo("/pages/landing?tab=2");
        state.Bare.ShouldBeTrue();
        nav.NavigateTo("/catalog/products");
        state.Bare.ShouldBeFalse();
        layout.WaitForAssertion(() => layout.FindAll(".mud-appbar").ShouldNotBeEmpty());
        layout.FindAll("[data-testid='app-footer']").ShouldNotBeEmpty();
    }

    [Fact]
    public void A_page_that_asks_for_bare_while_the_address_changes_stays_bare()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/catalog/products");
        LayoutState? state = null;
        // the router renders the new page before the state hears of the new address: this listener runs first
        nav.LocationChanged += (_, _) => state!.SetBare(true);
        state = Services.GetRequiredService<LayoutState>();
        state.SetBare(true);

        nav.NavigateTo("/pages/landing");

        state.Bare.ShouldBeTrue();
    }

    [Fact]
    public void Changed_is_raised_only_when_bare_flips()
    {
        var state = Services.GetRequiredService<LayoutState>();
        var raised = 0;
        state.Changed += () => raised++;

        state.SetBare(false);
        state.SetBare(true);
        state.SetBare(true);
        state.SetBare(false);

        raised.ShouldBe(2);
    }
}
