using System.Security.Claims;
using System.Text.Json;
using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Bunit.TestDoubles;
using MudBlazor;

namespace Coworkee.Client.Blazor.Tests;

public sealed class AssistantPageCatalogTests : ClientTestBase
{
    private const string ProductsView = "Catalog.Products.View";
    private readonly CoworkeeClientOptions _options = new() { PageAssemblies = { typeof(ProductTestPage).Assembly } };
    private readonly BunitAuthorizationContext _auth;
    private readonly List<string> _granted = [ProductsView, ChatPermissions.Use];

    public AssistantPageCatalogTests()
    {
        Services.AddSingleton(_options);
        foreach (var page in LibraryPages.All)
        {
            Services.AddSingleton(page);
        }

        Services.AddScoped<AssistantPageCatalog>();
        Services.AddSingleton<INavigationContributor>(new LayoutCustomizationTests.StaticNavigation(
            new CoworkeeNavItem("Products", "/catalog/products", Icons.Material.Outlined.Inventory, ProductsView, Group: "Catalog"),
            new CoworkeeNavItem("Open slug", "/open/closed", Icons.Material.Outlined.Lock, Visible: _ => Task.FromResult(false))));
        Services.AddOptions<NavigationMenuOptions>();
        _auth = AddAuthorization();
        _auth.SetAuthorized("Ada").SetClaims(new Claim("sub", Guid.NewGuid().ToString()));
    }

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    private Task<AssistantPageResolution> ResolveAsync(string href)
    {
        _auth.SetPolicies([.. _granted.Select(Security.PermissionPolicy.For)]);
        return Services.GetRequiredService<AssistantPageCatalog>().ResolveAsync(href, Ct);
    }

    [Theory]
    [InlineData("/catalog/products/42", AssistantPageStatus.Found, "/catalog/products/42")]
    [InlineData("/catalog/products/abc", AssistantPageStatus.NotFound, null)]
    [InlineData("/open", AssistantPageStatus.Found, "/open")]
    [InlineData("/open/x", AssistantPageStatus.Found, "/open/x")]
    [InlineData("/secret", AssistantPageStatus.NotAllowed, null)]
    [InlineData("/hidden", AssistantPageStatus.NotFound, null)]
    [InlineData("/nope", AssistantPageStatus.NotFound, null)]
    [InlineData("/setup", AssistantPageStatus.NotFound, null)]
    [InlineData("/chat?c=6f9619ff-8b86-d011-b42d-00cf4fc964ff", AssistantPageStatus.Found, "/chat?c=6f9619ff-8b86-d011-b42d-00cf4fc964ff")]
    public async Task Resolve_checks_route_and_authorization(string href, AssistantPageStatus status, string? opened)
    {
        var page = await ResolveAsync(href);

        page.Status.ShouldBe(status);
        if (opened is not null)
        {
            page.Href.ShouldBe(opened);
        }
    }

    [Fact]
    public async Task A_page_is_titled_by_its_menu_entry_its_attribute_or_its_type()
    {
        (await ResolveAsync("/catalog/products")).Title.ShouldBe("Products");
        (await ResolveAsync("/catalog/products/7")).Title.ShouldBe("Product Test");
    }

    [Fact]
    public async Task Navigate_opens_old_library_addresses_at_their_current_address()
    {
        _granted.Add(IdentityPermissions.Users.View);

        (await ResolveAsync("/admin/users?x=1")).ShouldBe(new AssistantPageResolution(AssistantPageStatus.Found, "/cw/admin/users?x=1", "Users"));
        (await Services.GetServices<IAssistantClientAction>().Single(a => a.Name == "navigate")
            .RunAsync(JsonDocument.Parse("""{"href":"/admin/users?x=1"}""").RootElement, Ct)).Succeeded.ShouldBeTrue();
        Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("/cw/admin/users?x=1");
    }

    [Fact]
    public async Task A_disabled_library_page_is_not_found()
    {
        _options.Pages.Disable("chat");

        (await ResolveAsync("/chat")).Status.ShouldBe(AssistantPageStatus.NotFound);
    }

    [Fact]
    public async Task A_library_page_without_the_permission_is_not_allowed() =>
        (await ResolveAsync("/cw/admin/users")).Status.ShouldBe(AssistantPageStatus.NotAllowed);

    [Fact]
    public async Task A_nav_entry_hidden_for_the_user_makes_its_page_not_allowed()
    {
        (await ResolveAsync("/open/closed")).Status.ShouldBe(AssistantPageStatus.NotAllowed);
        (await ResolveAsync("/open/other")).Status.ShouldBe(AssistantPageStatus.Found);
    }
}
