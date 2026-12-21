using Bunit;
using Bunit.TestDoubles;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Pages;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.ApiDocs;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The developer portal (/developer): the API's address, authentication, the reference UIs, SDKs and the OpenAPI documents.</summary>
public sealed class DeveloperPortalTests : ClientTestBase
{
    private static readonly ApiDocsDto Portal = new("/scalar", ["scalar", "swagger"], [1, 2], Portal: true);

    public DeveloperPortalTests()
    {
        Services.AddSingleton(new CoworkeeClientOptions { AppTitle = "Shop" });
        Api.GetDeveloperSdksAsync(default).ReturnsForAnyArgs(call => new DeveloperSdksDto(
        [
            new SdkLanguageDto("typescript", "TypeScript", "npm install && npm run build", $"const result = await client.api.v{call.Arg<int>()}.things.get();"),
            new SdkLanguageDto("csharp", "C#", "dotnet add YourApp.csproj reference Shop.Sdk.csproj", $"var result = await client.Api.V{call.Arg<int>()}.Things.GetAsync();",
                $"shop-sdk-csharp-v{call.Arg<int>()}.zip"),
        ], [1, 2]));
    }

    [Fact]
    public void The_portal_shows_the_address_authentication_reference_sdks_and_documents()
    {
        AddAuthorization().SetAuthorized("Ada").SetPolicies(PermissionPolicy.For(ApiKeyPermissions.Create));
        Api.GetApiDocsAsync(default).ReturnsForAnyArgs(Portal);

        var page = RenderPortal();

        page.WaitForAssertion(() => page.Find("[data-testid='dev-hero']").TextContent.ShouldContain("Shop API"));
        page.Find("[data-testid='dev-base-url'] code").TextContent.ShouldBe("http://localhost");
        page.FindAll("[data-testid='dev-hero'] [data-version]").Select(v => v.TextContent.Trim()).ShouldBe(["v1", "v2"]);
        var auth = page.Find("[data-testid='dev-auth']");
        auth.TextContent.ShouldContain("X-Api-Key: cwk_");
        auth.TextContent.ShouldContain("Authorization: Bearer cwk_");
        page.Find("[data-testid='dev-api-keys']").GetAttribute("href").ShouldBe("/profile/api-keys");
        page.FindAll("[data-testid='dev-reference'] [data-ui]").Select(c => c.GetAttribute("data-ui")).ShouldBe(["scalar", "swagger"]);
        page.Find("[data-ui='swagger'] a").GetAttribute("href").ShouldBe("swagger/index.html");
        // the default reference lives in the page
        page.Find("iframe[data-testid='dev-frame']").GetAttribute("src").ShouldBe("scalar/");
        page.FindAll("[data-testid='dev-openapi'] a[download]").Select(a => a.GetAttribute("href")).ShouldBe(["openapi/v1.json", "openapi/v2.json"]);
    }

    [Fact]
    public async Task Sdk_cards_come_from_the_api_and_download_the_chosen_version()
    {
        AddAuthorization().SetAuthorized("Ada");
        Api.GetApiDocsAsync(default).ReturnsForAnyArgs(Portal);
        Api.GetSdkAsync(default!, default).ReturnsForAnyArgs([1, 2, 3]);

        var page = RenderPortal();

        // the latest version first
        page.WaitForAssertion(() => page.FindAll("[data-sdk]").Count.ShouldBe(2));
        var csharp = page.Find("[data-sdk='csharp']");
        csharp.TextContent.ShouldContain("C#");
        csharp.QuerySelector("[data-testid='sdk-install']")!.TextContent.ShouldContain("dotnet add YourApp.csproj reference Shop.Sdk.csproj");
        csharp.QuerySelector("[data-testid='sdk-first-call']")!.TextContent.ShouldContain("client.Api.V2.Things.GetAsync()");

        await page.Find("[data-sdk='csharp'] [data-testid='sdk-download']").ClickAsync(new());

        await Api.Received(1).GetSdkAsync("csharp", 2, Arg.Any<CancellationToken>());
        JSInterop.Invocations.ShouldContain(i => i.Identifier == "download" && Equals(i.Arguments[0], "shop-sdk-csharp-v2.zip"));

        await page.InvokeAsync(() => page.FindComponent<MudSelect<int>>().Instance.ValueChanged.InvokeAsync(1));
        page.WaitForAssertion(() => page.Find("[data-sdk='csharp'] [data-testid='sdk-first-call']").TextContent.ShouldContain("client.Api.V1.Things.GetAsync()"));
        await page.Find("[data-sdk='typescript'] [data-testid='sdk-download']").ClickAsync(new());
        await Api.Received(1).GetSdkAsync("typescript", 1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void A_failed_generation_is_reported_without_leaving_the_page()
    {
        AddAuthorization().SetAuthorized("Ada");
        Api.GetApiDocsAsync(default).ReturnsForAnyArgs(Portal);
        Api.GetSdkAsync(default!, default).ThrowsAsyncForAnyArgs(new ApiException(503, null, null, "The SDK could not be generated"));
        var page = RenderPortal();
        var snackbars = Render<MudSnackbarProvider>();
        page.WaitForAssertion(() => page.Find("[data-sdk='csharp'] [data-testid='sdk-download']").Click());

        snackbars.WaitForAssertion(() => snackbars.Markup.ShouldContain("The SDK could not be generated"));
        page.Find("[data-sdk='csharp'] [data-testid='sdk-download']").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void Long_code_scrolls_inside_its_block_and_the_copy_button_keeps_a_column_of_its_own()
    {
        AddAuthorization().SetAuthorized("Ada");
        Api.GetApiDocsAsync(default).ReturnsForAnyArgs(Portal);

        var page = RenderPortal();

        page.WaitForAssertion(() => page.FindAll("[data-testid='sdk-first-call']").Count.ShouldBe(2));
        foreach (var snippet in page.FindAll("[data-testid='sdk-first-call'], [data-testid='dev-curl']"))
        {
            var row = snippet.QuerySelector(".cw-code-snippet")!;
            row.GetAttribute("style").ShouldContain("display:flex");
            // the code may shrink and scrolls sideways; the button is its sibling, not laid over the code
            row.QuerySelector("pre")!.GetAttribute("style").ShouldContain("min-width:0");
            row.QuerySelector("pre")!.GetAttribute("style").ShouldContain("overflow-x:auto");
            var copy = row.QuerySelector("[data-testid='copy']")!;
            copy.ParentElement.ShouldBe(row);
            (copy.GetAttribute("style") ?? string.Empty).ShouldNotContain("absolute");
        }
    }

    [Fact]
    public void A_user_who_may_not_create_api_keys_is_not_offered_to_create_one()
    {
        AddAuthorization().SetAuthorized("Ada");
        Api.GetApiDocsAsync(default).ReturnsForAnyArgs(Portal);

        var page = RenderPortal();

        page.WaitForAssertion(() => page.Find("[data-testid='dev-auth']"));
        page.FindAll("[data-testid='dev-api-keys']").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(0)]
    public async Task A_failing_api_shows_an_error_with_a_retry_instead_of_not_found(int status)
    {
        AddAuthorization().SetAuthorized("Ada");
        Exception failure = status == 0 ? new HttpRequestException("connection refused") : new ApiException(status, null, null);
        Api.GetApiDocsAsync(default).ReturnsForAnyArgs(_ => throw failure, _ => Portal);

        var page = RenderPortal();

        page.WaitForAssertion(() => page.Find("[data-testid='dev-failed']"));
        page.FindAll("[data-testid='not-found']").ShouldBeEmpty();
        await page.Find("[data-testid='dev-retry']").ClickAsync(new());
        page.WaitForAssertion(() => page.Find("[data-testid='dev-hero']"));
        page.FindAll("[data-testid='dev-failed']").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_sdk_list_can_be_tried_again()
    {
        AddAuthorization().SetAuthorized("Ada");
        Api.GetApiDocsAsync(default).ReturnsForAnyArgs(Portal);
        var listed = await Api.GetDeveloperSdksAsync(2);
        Api.GetDeveloperSdksAsync(default).ReturnsForAnyArgs(_ => throw new ApiException(502, null, null), _ => listed);

        var page = RenderPortal();

        page.WaitForAssertion(() => page.Find("[data-testid='sdks-failed']"));
        await page.Find("[data-testid='sdks-retry']").ClickAsync(new());
        page.WaitForAssertion(() => page.FindAll("[data-sdk]").Count.ShouldBe(2));
    }

    [Fact]
    public void In_public_mode_a_visitor_who_is_not_signed_in_reads_the_portal_and_is_offered_the_sign_in_for_a_key()
    {
        AddAuthorization();
        Api.GetApiDocsAsync(default).ReturnsForAnyArgs(Portal);

        var page = RenderPortal();

        page.WaitForAssertion(() => page.Find("[data-testid='dev-hero']"));
        page.FindAll("[data-testid='not-allowed']").ShouldBeEmpty();
        page.Find("[data-testid='dev-api-keys']").GetAttribute("href").ShouldBe("/bff/login?returnUrl=%2Fprofile%2Fapi-keys");
        page.FindAll("[data-sdk]").Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(false, 401)]
    [InlineData(true, 403)]
    public void In_signed_in_mode_a_visitor_the_api_refuses_sees_why_instead_of_the_portal(bool signedIn, int status)
    {
        var authorization = AddAuthorization();
        if (signedIn)
        {
            authorization.SetAuthorized("Ada");
        }

        Api.GetApiDocsAsync(default).ThrowsAsyncForAnyArgs(new ApiException(status, null, null));

        var page = RenderPortal();

        page.WaitForAssertion(() => page.Find("[data-testid='not-allowed']"));
        page.FindAll("[data-testid='dev-hero']").ShouldBeEmpty();
        page.FindAll("a[href^='/bff/login']").Count.ShouldBe(signedIn ? 0 : 1);
        Api.DidNotReceiveWithAnyArgs().GetDeveloperSdksAsync(default);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_the_portal_or_the_docs_its_address_finds_nothing(bool docsOn)
    {
        AddAuthorization().SetAuthorized("Ada");
        if (docsOn)
        {
            Api.GetApiDocsAsync(default).ReturnsForAnyArgs(Portal with { Portal = false });
        }
        else
        {
            Api.GetApiDocsAsync(default).ThrowsAsyncForAnyArgs(new ApiException(404, null, null));
        }

        var page = RenderPortal();

        page.WaitForAssertion(() => page.Find("[data-testid='not-found']"));
        page.FindAll("[data-testid='dev-hero']").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("/api-docs", true, "developer", false)]
    [InlineData("/api-docs", false, "scalar", true)]
    // the navigation entry Reference: the default reference UI also while the portal is on
    [InlineData("/api-docs?reference", true, "scalar", true)]
    public void The_api_entry_opens_the_portal_while_it_is_on_else_the_default_reference(string address, bool portal, string target, bool forceLoad)
    {
        AddAuthorization().SetAuthorized("Ada");
        Api.GetApiDocsAsync(Arg.Any<CancellationToken>()).Returns(Portal with { Portal = portal });
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(address);

        RenderPortal();

        // relative to the app's base address: under a path base as well
        var navigation = (BunitNavigationManager)nav;
        navigation.History.First().Uri.ShouldBe(target);
        navigation.History.First().Options.ForceLoad.ShouldBe(forceLoad);
        navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeTrue();
    }

    [Theory]
    [InlineData("sdks", "sdks")]
    [InlineData("authentication", "authentication")]
    // a fragment the page does not own, or no valid selector at all, leaves the page where it is
    [InlineData("1", null)]
    [InlineData("nothing-here", null)]
    [InlineData("a%22%5D,body", null)]
    public void A_link_to_a_section_scrolls_only_to_the_sections_of_the_page(string fragment, string? section)
    {
        AddAuthorization().SetAuthorized("Ada");
        Api.GetApiDocsAsync(Arg.Any<CancellationToken>()).Returns(Portal);
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/coworkee.js");
        module.SetupVoid("scrollToSection", _ => true);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/developer#" + fragment);

        var page = RenderPortal();

        page.WaitForAssertion(() => page.Find("[data-testid='dev-sdks'] [data-sdk]"));
        var scrolls = module.Invocations.Where(i => i.Identifier == "scrollToSection").Select(i => i.Arguments[0]).ToList();
        if (section is null)
        {
            scrolls.ShouldBeEmpty();
        }
        else
        {
            page.WaitForAssertion(() => module.Invocations.Where(i => i.Identifier == "scrollToSection").Select(i => i.Arguments[0]).ShouldBe([section]));
        }

        // MudBlazor's scroll took any fragment as a CSS selector: "#1" threw a SyntaxError
        JSInterop.Invocations.ShouldNotContain(i => i.Identifier.EndsWith("scrollIntoView", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("dark", "scalar/?theme=dark")]
    [InlineData("light", "scalar/?theme=light")]
    [InlineData("system", "scalar/")]
    public void Every_framed_reference_follows_the_apps_colour_mode_scalar_too(string mode, string frame)
    {
        AddAuthorization().SetAuthorized("Ada");
        Api.GetApiDocsAsync(default).ReturnsForAnyArgs(Portal);
        Services.GetRequiredService<Theming.ThemeService>().SetMode(mode);

        var page = RenderPortal();

        page.WaitForAssertion(() => page.Find("iframe[data-testid='dev-frame']").GetAttribute("src").ShouldBe(frame));
    }

    private IRenderedComponent<DeveloperPortal> RenderPortal()
    {
        Render<MudPopoverProvider>();
        return Render<DeveloperPortal>();
    }

    [Fact]
    public void The_navigation_entry_and_the_api_docs_address_lead_into_the_client_page()
    {
        var entry = new ApiDocsNavigation().Items.First();
        entry.Href.ShouldBe("/developer");
        // no reload of the app on the way to the portal; /api-docs (the former entry) still decides between portal and default reference
        entry.ForceLoad.ShouldBeFalse();
        entry.FormerHrefs.ShouldNotBeNull().ShouldContain("/api-docs");
        var pages = new CoworkeePages(LibraryPages.All, new CoworkeeClientOptions());
        pages.Match("api-docs")!.Component.ShouldBe(typeof(DeveloperPortal));
        pages.Match("developer")!.Component.ShouldBe(typeof(DeveloperPortal));
    }

    [Fact]
    public void Without_anonymous_access_the_shell_still_lets_signed_out_visitors_reach_the_portal()
    {
        Services.AddSingleton(new CoworkeeClientOptions { AllowAnonymous = false });
        foreach (var page in LibraryPages.All)
        {
            Services.AddSingleton(page);
        }

        Api.GetSetupStatusAsync(Arg.Any<CancellationToken>()).Returns(new SetupStatusDto(true));
        AddAuthorization();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/developer");

        var shell = Render<CoworkeeAppShell>(p => p.Add(s => s.ChildContent, _ => b => b.AddMarkupContent(0, "<main id='own'></main>")));

        // the page asks the API itself whether the portal is public
        shell.WaitForAssertion(() => shell.Find("#own"));
        nav.Uri.ShouldBe("http://localhost/developer");
    }
}
