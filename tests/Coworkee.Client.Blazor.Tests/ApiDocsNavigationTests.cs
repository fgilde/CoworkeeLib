using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Ai;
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
            Api.GetApiDocsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(signedIn ? 403 : 404, null, null));
        }

        var layout = Render<CoworkeeLayout>(p => p.Add(l => l.Body, (RenderFragment)(b => b.AddContent(0, "body"))));
        await OpenNavigationAsync(layout);

        // the menu is built once the other entry shows
        layout.WaitForAssertion(() => layout.FindAll("[data-nav='/notes']").ShouldNotBeEmpty());
        layout.FindAll("[data-nav='/developer']").Count.ShouldBe(readable ? 1 : 0);
        layout.FindAll("[data-nav='/api-docs?reference']").Count.ShouldBe(readable ? 1 : 0);
        layout.FindAll("[data-nav='/developer#sdks']").Count.ShouldBe(readable ? 1 : 0);
    }

    [Fact]
    public async Task The_api_group_holds_docs_sdks_keys_webhooks_mcp_and_web_components()
    {
        Readable();
        Api.GetWidgetsAsync(Arg.Any<CancellationToken>()).Returns(Widgets());
        AddAuthorization().SetAuthorized("Ada").SetPolicies(Policies(ApiKeyPermissions.Create, WebhookPermissions.Manage, AiPermissions.Chat));

        (await ApiItemsAsync()).Select(i => i.Title).ShouldBe(["Overview", "Reference", "SDKs", "API keys", "Webhooks", "MCP", "Web components"]);
        // Overview, Reference and SDKs share one read
        await Api.Received(1).GetApiDocsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Webhooks_need_their_permission_and_web_components_the_widgets()
    {
        Readable();
        // without the widgets server module the API answers 404
        Api.GetWidgetsAsync(Arg.Any<CancellationToken>()).Returns((WidgetsInfoDto?)null);
        AddAuthorization().SetAuthorized("Ada").SetPolicies(Policies(ApiKeyPermissions.Create, AiPermissions.Chat));

        (await ApiItemsAsync()).Select(i => i.Title).ShouldBe(["Overview", "Reference", "SDKs", "API keys", "MCP"]);
    }

    [Fact]
    public async Task Mcp_needs_the_assistant_permission_too()
    {
        Readable();
        AddAuthorization().SetAuthorized("Ada").SetPolicies(Policies(ApiKeyPermissions.Create));

        (await ApiItemsAsync()).Select(i => i.Title).ShouldBe(["Overview", "Reference", "SDKs", "API keys"]);
    }

    [Fact]
    public async Task Turning_off_the_developer_page_takes_the_docs_entries_away()
    {
        var options = new CoworkeeClientOptions();
        options.Pages.Disable("developer");
        Services.AddSingleton(new CoworkeePages(LibraryPages.All, options));
        Readable();
        Api.GetWidgetsAsync(Arg.Any<CancellationToken>()).Returns(Widgets());
        AddAuthorization().SetAuthorized("Ada").SetPolicies(Policies(ApiKeyPermissions.Create, WebhookPermissions.Manage, AiPermissions.Chat));

        // API keys, Webhooks and MCP follow their own pages and permissions, Web components the widgets
        (await ApiItemsAsync()).Select(i => i.Title).ShouldBe(["API keys", "Webhooks", "MCP", "Web components"]);
    }

    [Fact]
    public async Task Without_the_portal_the_reference_is_the_only_docs_entry()
    {
        // /developer answers "Not found." while the portal is off
        Api.GetApiDocsAsync(Arg.Any<CancellationToken>()).Returns(new ApiDocsDto("/swagger"));
        AddAuthorization().SetAuthorized("Ada");

        (await ApiItemsAsync()).Select(i => i.Title).ShouldBe(["Reference"]);
    }

    [Fact]
    public async Task Reference_opens_the_reference_ui_not_a_second_portal_entry()
    {
        Readable();
        AddAuthorization().SetAuthorized("Ada");

        var reference = (await ApiItemsAsync()).Single(i => i.Title == "Reference");

        // the API redirects to its default reference UI, a page of the server: one fixed address, whatever UI is the default
        reference.Href.ShouldBe("/api-docs?reference");
        reference.ForceLoad.ShouldBeTrue();
        // arrangements saved under the old entry or a reference UI's own address still apply
        reference.FormerHrefs.ShouldBe(["/swagger", "/scalar", "/redoc"]);
    }

    [Fact]
    public async Task Every_entry_is_there_without_asking_the_api()
    {
        // the navigation editor, the import page and the assistant read the entries without their visibility
        new ApiDocsNavigation().Items.Select(i => i.Title).ShouldBe(["Overview", "Reference", "SDKs", "API keys", "Webhooks", "MCP", "Web components"]);
        await Api.DidNotReceive().GetApiDocsAsync(Arg.Any<CancellationToken>());
        await Api.DidNotReceive().GetWidgetsAsync(Arg.Any<CancellationToken>());
    }

    private void Readable() => Api.GetApiDocsAsync(Arg.Any<CancellationToken>()).Returns(new ApiDocsDto("/scalar", ["scalar", "swagger"], [1], Portal: true));

    private static string[] Policies(params string[] permissions) => [.. permissions.Select(PermissionPolicy.For)];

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
