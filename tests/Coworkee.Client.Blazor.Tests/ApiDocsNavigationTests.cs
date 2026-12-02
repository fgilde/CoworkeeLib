using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.ApiDocs;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>"API" shows while the API says this visitor may read its docs: on, and with the permission or public (then also signed out).</summary>
public sealed class ApiDocsNavigationTests : ClientTestBase
{
    public ApiDocsNavigationTests()
    {
        Services.AddSingleton<INavigationContributor, ApiDocsNavigation>();
        Services.AddSingleton<INavigationContributor>(new LayoutCustomizationTests.StaticNavigation(new CoworkeeNavItem("Notes", "/notes", MudBlazor.Icons.Material.Outlined.Notes)));
        Api.GetSetupStatusAsync(Arg.Any<CancellationToken>()).Returns(new SetupStatusDto(true));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task The_entry_leads_to_the_docs_while_the_api_lets_the_visitor_read_them(bool signedIn, bool readable)
    {
        var authorization = AddAuthorization();
        if (signedIn)
        {
            authorization.SetAuthorized("Ada");
        }

        if (readable)
        {
            Api.GetApiDocsAsync(default).ReturnsForAnyArgs(new ApiDocsDto("/scalar"));
        }
        else
        {
            // docs off (404), or signed in without the permission (403)
            Api.GetApiDocsAsync(default).ThrowsAsyncForAnyArgs(new ApiException(signedIn ? 403 : 404, null, null));
        }

        var layout = Render<CoworkeeLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddContent(0, "body"))));
        await OpenNavigationAsync(layout);

        // the menu is built once the other entry shows
        layout.WaitForAssertion(() => layout.FindAll("[data-nav='/notes']").ShouldNotBeEmpty());
        layout.FindAll("[data-nav='/api-docs']").Count.ShouldBe(readable ? 1 : 0);
    }

    [Fact]
    public void Turning_off_the_developer_page_takes_the_entry_away()
    {
        var options = new CoworkeeClientOptions();
        options.Pages.Disable("developer");

        NavigationAccess.Linked(new ApiDocsNavigation().Items, new CoworkeePages(LibraryPages.All, options), new NavigationMenuOptions()).ShouldBeEmpty();
        NavigationAccess.Linked(new ApiDocsNavigation().Items, new CoworkeePages(LibraryPages.All, new CoworkeeClientOptions()), new NavigationMenuOptions()).ShouldHaveSingleItem();
    }
}
