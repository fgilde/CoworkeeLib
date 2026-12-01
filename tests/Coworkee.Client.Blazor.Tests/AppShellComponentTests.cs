using Bunit;
using Coworkee.Client.Blazor.Components;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>CoworkeeAppShell: Coworkee's startup and providers around a layout of the app's own, without the admin chrome.</summary>
public sealed class AppShellComponentTests : ClientTestBase
{
    public AppShellComponentTests() => Api.GetSetupStatusAsync(Arg.Any<CancellationToken>()).Returns(new SetupStatusDto(true));

    private IRenderedComponent<CoworkeeAppShell> RenderShell(Action<ComponentParameterCollectionBuilder<CoworkeeAppShell>>? configure = null) =>
        Render<CoworkeeAppShell>(p =>
        {
            p.Add(s => s.ChildContent, shell => b => b.AddMarkupContent(0, $"<main id='own'>own layout, dark={shell.Dark}</main>"));
            configure?.Invoke(p);
        });

    [Fact]
    public void An_own_layout_renders_inside_the_providers_without_the_admin_chrome()
    {
        AddAuthorization().SetAuthorized("Ada");

        var shell = RenderShell();

        shell.WaitForAssertion(() => shell.Find("#own").TextContent.ShouldContain("own layout"));
        shell.FindComponents<MudThemeProvider>().ShouldHaveSingleItem();
        shell.FindComponents<MudDialogProvider>().ShouldHaveSingleItem();
        shell.FindComponents<MudPopoverProvider>().ShouldHaveSingleItem();
        shell.FindComponents<MudSnackbarProvider>().ShouldHaveSingleItem();
        shell.FindComponents<CoworkeeAppBar>().ShouldBeEmpty();
        shell.FindComponents<CoworkeeNavMenu>().ShouldBeEmpty();
        shell.FindComponents<SettingsLiveUpdates>().ShouldHaveSingleItem();
    }

    [Fact]
    public void The_shell_shows_toasts_of_signed_in_users()
    {
        AddAuthorization().SetAuthorized("Ada");

        var shell = RenderShell();

        shell.WaitForAssertion(() => shell.FindComponents<ToastNotifier>().ShouldHaveSingleItem());
    }

    [Fact]
    public void The_app_can_turn_the_toasts_of_the_shell_off()
    {
        Services.AddSingleton(new CoworkeeClientOptions { ShowToasts = false });
        AddAuthorization().SetAuthorized("Ada");

        var shell = RenderShell();

        shell.WaitForAssertion(() => shell.Find("#own"));
        shell.FindComponents<ToastNotifier>().ShouldBeEmpty();
    }

    [Fact]
    public void A_fixed_theme_and_colour_mode_win_over_the_users_choice()
    {
        Api.GetClientSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, string?> { [Contracts.Theming.ThemeSettings.Mode] = "dark" });
        AddAuthorization().SetAuthorized("Ada");
        var theme = new MudTheme { PaletteLight = new PaletteLight { Primary = "#002c61" } };

        var shell = RenderShell(p => p.Add(s => s.Theme, theme).Add(s => s.DarkMode, false));

        shell.WaitForAssertion(() => shell.Find("#own").TextContent.ShouldContain("dark=False"));
        var provider = shell.FindComponent<MudThemeProvider>().Instance;
        provider.Theme.ShouldBeSameAs(theme);
        provider.IsDarkMode.ShouldBeFalse();
    }

    [Fact]
    public void Without_anonymous_access_visitors_go_to_the_sign_in_before_the_layout_renders()
    {
        Services.AddSingleton(new CoworkeeClientOptions { AllowAnonymous = false });
        AddAuthorization();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/shipments");

        var shell = RenderShell();

        shell.WaitForAssertion(() => nav.Uri.ShouldBe("http://localhost/bff/login?returnUrl=%2Fshipments"));
        shell.Markup.ShouldNotContain("own layout");
    }

    [Fact]
    public void A_signed_out_visitor_on_an_AllowAnonymous_page_is_not_sent_to_sign_in()
    {
        Services.AddSingleton(new CoworkeeClientOptions { AllowAnonymous = false });
        Services.AddSingleton(new Navigation.CoworkeePage("public-page", typeof(PublicPage), "pages/{*Slug}"));
        AddAuthorization();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/pages/imprint");

        var shell = RenderShell();

        shell.WaitForAssertion(() => shell.Find("#own"));
        nav.Uri.ShouldBe("http://localhost/pages/imprint");

        // leaving the public page for one without [AllowAnonymous] still asks for the sign-in
        nav.NavigateTo("/shipments");
        shell.WaitForAssertion(() => nav.Uri.ShouldBe("http://localhost/bff/login?returnUrl=%2Fshipments"));
    }

    [Fact]
    public void Without_anonymous_access_a_fresh_install_still_reaches_the_setup()
    {
        Api.GetSetupStatusAsync(Arg.Any<CancellationToken>()).Returns(new SetupStatusDto(false));
        Services.AddSingleton(new CoworkeeClientOptions { AllowAnonymous = false });
        AddAuthorization();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/shipments");

        RenderShell();

        nav.Uri.ShouldBe("http://localhost/setup");
    }

    [Theory]
    [InlineData("/setupguide")]
    [InlineData("/setup-something")]
    [InlineData("/setups/x")]
    [InlineData("/pages/setup")]
    public void Only_the_setup_itself_is_exempt_from_the_sign_in(string address)
    {
        Services.AddSingleton(new CoworkeeClientOptions { AllowAnonymous = false });
        Services.AddSingleton(new Navigation.CoworkeePage("public-page", typeof(PublicPage), "imprint"));
        AddAuthorization();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/imprint");
        var shell = RenderShell();
        shell.WaitForAssertion(() => shell.Find("#own"));

        // moving on from a public page
        nav.NavigateTo(address);

        shell.WaitForAssertion(() => nav.Uri.ShouldBe("http://localhost/bff/login?returnUrl=" + Uri.EscapeDataString(address)));
    }

    [Theory]
    [InlineData("/setupguide")]
    [InlineData("/pages/setup-help")]
    public void An_address_that_only_looks_like_the_setup_still_asks_for_the_sign_in(string address)
    {
        Services.AddSingleton(new CoworkeeClientOptions { AllowAnonymous = false });
        AddAuthorization();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(address);

        var shell = RenderShell();

        shell.WaitForAssertion(() => nav.Uri.ShouldBe("http://localhost/bff/login?returnUrl=" + Uri.EscapeDataString(address)));
    }

    [Theory]
    [InlineData("/setup?step=2")]
    [InlineData("/setup/checks")]
    public void The_setup_is_reached_signed_out(string address)
    {
        Services.AddSingleton(new CoworkeeClientOptions { AllowAnonymous = false });
        AddAuthorization();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/setup");
        RenderShell();

        nav.NavigateTo(address);

        nav.Uri.ShouldBe("http://localhost" + address);
    }

    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    private sealed class PublicPage : ComponentBase;
}
