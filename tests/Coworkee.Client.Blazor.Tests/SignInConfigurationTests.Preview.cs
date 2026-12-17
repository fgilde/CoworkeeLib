using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Theming;
using MudBlazor;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Coworkee.Client.Blazor.Tests;

public sealed partial class SignInConfigurationTests
{
    [Fact]
    public async Task Every_tab_opens_the_sign_in_page_with_the_active_design_as_it_is_now()
    {
        Api.GetAppConfigurationAsync(SignInDesign.Section, Arg.Any<CancellationToken>()).Returns(Design(new SignInDesign
        {
            Layout = SignInLayouts.Card,
            Designs = [new NamedSignInDesign { Key = "night", Name = "Night", Layout = SignInLayouts.Split, Accent = "#002c61" }],
            ActiveDesign = "night",
        }));
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPage();
        page.WaitForAssertion(() => page.Find("[data-testid='sign-in-methods-list']"));

        // the button sits in the bar above the tabs
        foreach (var tab in new[] { "Registration", "Security", "Texts", "Methods" })
        {
            Open(page, tab);
            page.FindAll("[data-testid='sign-in-preview-page-button']").ShouldHaveSingleItem();
        }

        await page.InvokeAsync(() => page.Find("[data-testid='sign-in-preview-page-button']").ClickAsync(new()));

        var design = JsonDocument.Parse(dialogs.WaitForComponent<SignInPreviewDialog>().Instance.Design).RootElement;
        design.GetProperty("layout").GetString().ShouldBe(SignInLayouts.Split);
        design.GetProperty("accent").GetString().ShouldBe("#002c61");
    }

    [Fact]
    public void Appearance_shows_the_live_preview_beside_the_editor()
    {
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Appearance"));
        Open(page, "Appearance");

        var frame = page.Find("[data-testid='sign-in-design'] [data-testid='sign-in-live-preview']");
        frame.GetAttribute("src")!.ShouldStartWith("/bff/sign-in-preview?design=");
        page.Find("[data-testid='sign-in-design'] .cw-signin-editor").Children.Length.ShouldBe(2);
        // self-registration is off in this app: the register page says so
        page.FindAll("[data-testid='sign-in-design'] [data-testid='sign-in-preview-register-closed']").ShouldHaveSingleItem();
    }

    [Fact]
    public void A_change_in_the_editor_reaches_the_live_preview()
    {
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Appearance"));
        Open(page, "Appearance");
        var before = page.Find("[data-testid='sign-in-live-preview']").GetAttribute("src");

        page.Find("[data-testid='sign-in-corners'] [data-value='Square']").Click();

        page.WaitForAssertion(() => page.Find("[data-testid='sign-in-live-preview']").GetAttribute("src").ShouldNotBe(before), TimeSpan.FromSeconds(5));
        Uri.UnescapeDataString(page.Find("[data-testid='sign-in-live-preview']").GetAttribute("src")!).ShouldContain("\"corners\":\"Square\"");
    }

    [Fact]
    public void Texts_show_the_live_preview_too()
    {
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Texts"));
        Open(page, "Texts");

        page.Find("[data-testid='sign-in-texts'] [data-testid='sign-in-live-preview']").GetAttribute("src")!.ShouldStartWith("/bff/sign-in-preview?design=");
    }

    // without an active design For(null) is the default design itself, list of designs included: the address would outgrow the auth server's limit
    [Fact]
    public async Task The_previews_leave_out_the_list_of_designs()
    {
        Api.GetAppConfigurationAsync(SignInDesign.Section, Arg.Any<CancellationToken>()).Returns(Design(new SignInDesign
        {
            Layout = SignInLayouts.Card,
            Designs = [.. Enumerable.Range(0, 5).Select(i => new NamedSignInDesign { Key = $"d{i}", Name = $"Design {i}", Layout = SignInLayouts.Split, Accent = "#002c61" })],
        }));
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Texts"));
        Open(page, "Texts");

        var src = Uri.UnescapeDataString(page.Find("[data-testid='sign-in-texts'] [data-testid='sign-in-live-preview']").GetAttribute("src")!);
        await page.InvokeAsync(() => page.Find("[data-testid='sign-in-preview-page-button']").ClickAsync(new()));
        var design = JsonDocument.Parse(dialogs.WaitForComponent<SignInPreviewDialog>().Instance.Design).RootElement;

        src.ShouldContain("\"layout\":\"Card\"");
        src.ShouldNotContain("Design 0");
        design.GetProperty("layout").GetString().ShouldBe(SignInLayouts.Card);
        (design.TryGetProperty("designs", out var designs) ? designs.GetArrayLength() : 0).ShouldBe(0);
    }
}
