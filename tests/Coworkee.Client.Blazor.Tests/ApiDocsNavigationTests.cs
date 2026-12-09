using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.ApiDocs;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Webhooks;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>
/// The navigation group "API": Overview, Reference and SDKs while the API says this visitor may read its docs (on, and with the permission or public,
/// then also signed out); API keys, Webhooks and MCP by their permissions; Web components while the API serves widgets.
/// </summary>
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
    public async Task The_docs_entries_show_while_the_api_lets_the_visitor_read_them(bool signedIn, bool readable)
    {
        var authorization = AddAuthorization();
        if (signedIn)
        {
            authorization.SetAuthorized("Ada");
        }

        if (readable)
        {
            Readable();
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
        layout.FindAll("[data-nav='/developer']").Count.ShouldBe(readable ? 1 : 0);
        layout.FindAll("[data-nav='/scalar']").Count.ShouldBe(readable ? 1 : 0);
        layout.FindAll("[data-nav='/developer#sdks']").Count.ShouldBe(readable ? 1 : 0);
    }

    [Fact]
    public async Task The_api_group_holds_docs_sdks_keys_webhooks_mcp_and_web_components()
    {
        Readable();
        Api.GetWidgetsAsync(default).ReturnsForAnyArgs(Widgets());
        AddAuthorization().SetAuthorized("Ada").SetPolicies(PermissionPolicy.For(ApiKeyPermissions.Create), PermissionPolicy.For(WebhookPermissions.Manage));

        (await ApiItemsAsync()).Select(i => i.Title).ShouldBe(["Overview", "Reference", "SDKs", "API keys", "Webhooks", "MCP", "Web components"]);
    }

    [Fact]
    public async Task Webhooks_need_their_permission_and_web_components_the_widgets()
    {
        Readable();
        // without the widgets server module the API answers 404
        Api.GetWidgetsAsync(default).ReturnsForAnyArgs((WidgetsInfoDto?)null);
        AddAuthorization().SetAuthorized("Ada").SetPolicies(PermissionPolicy.For(ApiKeyPermissions.Create));

        (await ApiItemsAsync()).Select(i => i.Title).ShouldBe(["Overview", "Reference", "SDKs", "API keys", "MCP"]);
    }

    [Fact]
    public async Task Turning_off_the_developer_page_takes_the_docs_entries_away()
    {
        var options = new CoworkeeClientOptions();
        options.Pages.Disable("developer");
        Services.AddSingleton(new CoworkeePages(LibraryPages.All, options));
        Readable();
        Api.GetWidgetsAsync(default).ReturnsForAnyArgs(Widgets());
        AddAuthorization().SetAuthorized("Ada").SetPolicies(PermissionPolicy.For(ApiKeyPermissions.Create), PermissionPolicy.For(WebhookPermissions.Manage));

        // API keys, Webhooks and MCP follow their own pages and permissions, Web components the widgets
        (await ApiItemsAsync()).Select(i => i.Title).ShouldBe(["API keys", "Webhooks", "MCP", "Web components"]);
    }

    [Fact]
    public async Task Without_the_portal_the_reference_is_the_only_docs_entry()
    {
        // /developer answers "Not found." while the portal is off
        Api.GetApiDocsAsync(default).ReturnsForAnyArgs(new ApiDocsDto("/swagger"));
        AddAuthorization().SetAuthorized("Ada");

        (await ApiItemsAsync()).Select(i => i.Title).ShouldBe(["Reference"]);
    }

    [Fact]
    public async Task Reference_opens_the_reference_ui_not_a_second_portal_entry()
    {
        Readable();
        AddAuthorization().SetAuthorized("Ada");

        var reference = (await ApiItemsAsync()).Single(i => i.Title == "Reference");

        reference.Href.ShouldBe("/scalar");
        // a page of the server, not of the client
        reference.ForceLoad.ShouldBeTrue();
        reference.FormerHrefs.ShouldNotBeNull().ShouldContain("/swagger");
    }

    private void Readable() => Api.GetApiDocsAsync(default).ReturnsForAnyArgs(new ApiDocsDto("/scalar", ["scalar", "swagger"], [1], Portal: true));

    private static WidgetsInfoDto Widgets() => new("https://api.example.com/widgets", new WidgetManifestDto([], [], "cw-overlay", []), new Dictionary<string, string>());

    // as the menu builds them: permissions and visibility, then the addresses of the pages
    private async Task<IReadOnlyList<CoworkeeNavItem>> ApiItemsAsync()
    {
        var user = (await Services.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync()).User;
        var allowed = await NavigationAccess.AllowedAsync(Services.GetServices<INavigationContributor>().SelectMany(c => c.Items), user,
            Services.GetRequiredService<IAuthorizationService>(), Services.GetRequiredService<Features.FeatureStore>(), Services);
        return [.. NavigationAccess.Linked(allowed, Services.GetRequiredService<CoworkeePages>(), new NavigationMenuOptions()).Where(i => i.Group == NavigationGroups.Api)];
    }
}
