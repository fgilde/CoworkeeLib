using Bunit;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Pages;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Identity;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class ApiKeyPagesTests : ClientTestBase
{
    private static readonly Guid AdaId = Guid.CreateVersion7();
    private readonly IApiKeysApi _keys = Substitute.For<IApiKeysApi>();
    private readonly FakeODataClient _odata = new();
    private readonly Bunit.TestDoubles.BunitAuthorizationContext _authorization;

    public ApiKeyPagesTests()
    {
        Services.AddSingleton(_keys);
        Services.AddSingleton<IODataClient>(_odata);
        _authorization = AddAuthorization().SetAuthorized("Ada").SetClaims(new System.Security.Claims.Claim("sub", AdaId.ToString()))
            .SetPolicies(PermissionPolicy.For(ApiKeyPermissions.Create), PermissionPolicy.For(ApiKeyPermissions.Manage));
        Render<MudPopoverProvider>();
    }

    [Fact]
    public async Task A_new_key_offers_only_the_users_permissions_and_shows_its_secret_once_with_the_mcp_setup()
    {
        _keys.GetMineAsync(default).ReturnsForAnyArgs([]);
        _keys.GetScopesAsync(default).ReturnsForAnyArgs([new PermissionGroupDto("Ai", "AI", [new PermissionDto(AiPermissions.Chat, "Use the assistant and the MCP server", [])]),
            new PermissionGroupDto("Notes", "Notes", [new PermissionDto("Notes.Read", "Read notes", []), new PermissionDto("Notes.Write", "Write notes", [])])]);
        _keys.CreateAsync(default!, default).ReturnsForAnyArgs(call => new CreatedApiKeyDto(Key("Claude Desktop") with { Scopes = call.Arg<CreateApiKeyRequest>().Scopes }, "cwk_" + new string('a', 64)));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));

        var creating = page.Find("[data-testid='api-key-new']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(3));
        dialogs.Find("input[data-testid='api-key-name'], [data-testid='api-key-name'] input").Change("Claude Desktop");
        await dialogs.Find($"[data-permission='{AiPermissions.Chat}'] input").ChangeAsync(new() { Value = true });
        await dialogs.Find("[data-permission='Notes.Write'] input").ChangeAsync(new() { Value = true });
        _keys.GetMineAsync(default).ReturnsForAnyArgs([Key("Claude Desktop")]);
        await dialogs.Find("[data-testid='api-key-create']").ClickAsync(new());
        await creating;

        page.WaitForAssertion(() => page.Find("[data-testid='api-key-secret']").TextContent.ShouldBe("cwk_" + new string('a', 64)));
        // the MCP block below the keys has an anchor of its own (navigation entry MCP) and holds the new key while it shows
        page.Find("#mcp [data-testid='mcp-url']").TextContent.ShouldEndWith("/mcp");
        page.Find("[data-testid='mcp-config']").TextContent.ShouldContain("\"Authorization\": \"Bearer cwk_");
        await _keys.Received(1).CreateAsync(Arg.Is<CreateApiKeyRequest>(r => r.Name == "Claude Desktop" && r.Scopes.SequenceEqual(new[] { AiPermissions.Chat, "Notes.Write" })
            && r.ExpiresAt > DateTimeOffset.UtcNow.AddDays(89)), Arg.Any<CancellationToken>());
        page.Find("[data-key='Claude Desktop'] [data-status='active']").ShouldNotBeNull();

        // once closed, the secret is gone for good
        page.Find("[data-testid='api-key-created'] .mud-alert-close button, [data-testid='api-key-created'] button.mud-alert-close").Click();
        page.FindAll("[data-testid='api-key-secret']").ShouldBeEmpty();
        page.Find("[data-testid='mcp-config']").TextContent.ShouldNotContain("cwk_aaaa");
    }

    [Fact]
    public async Task A_publishable_key_needs_origins_and_offers_only_publishable_scopes()
    {
        _authorization.SetPolicies(PermissionPolicy.For(ApiKeyPermissions.Create), PermissionPolicy.For(ApiKeyPermissions.CreatePublishable));
        _keys.GetMineAsync(default).ReturnsForAnyArgs([]);
        _keys.GetScopesAsync(ApiKeyKind.Personal, Arg.Any<CancellationToken>()).Returns([Notes(new PermissionDto("Notes.View", "See notes", []), new PermissionDto("Notes.Write", "Write notes", []))]);
        _keys.GetScopesAsync(ApiKeyKind.Publishable, Arg.Any<CancellationToken>()).Returns([Notes(new PermissionDto("Notes.View", "See notes", []))]);
        _keys.CreateAsync(default!, default).ReturnsForAnyArgs(call => new CreatedApiKeyDto(Key("Shop") with { Kind = ApiKeyKind.Publishable }, "pk_" + new string('b', 64)));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));

        var creating = page.Find("[data-testid='api-key-new']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(2));
        await dialogs.FindAll("[data-testid='api-key-kind'] .mud-toggle-item")[1].ClickAsync(new());

        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(1));
        await _keys.Received(1).GetScopesAsync(ApiKeyKind.Publishable, Arg.Any<CancellationToken>());
        dialogs.Find("input[data-testid='api-key-name'], [data-testid='api-key-name'] input").Change("Shop");
        await dialogs.Find("[data-permission='Notes.View'] input").ChangeAsync(new() { Value = true });
        // a publishable key works only on its sites: none yet, Save waits
        dialogs.Find("[data-testid='api-key-create']").HasAttribute("disabled").ShouldBeTrue();

        Origins(dialogs).Change("null");
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("null is not a site address like https://shop.example.com."));
        dialogs.Find("[data-testid='api-key-create']").HasAttribute("disabled").ShouldBeTrue();

        Origins(dialogs).Change("https://Shop.Example.com/products\n");
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='api-key-create']").HasAttribute("disabled").ShouldBeFalse());
        dialogs.Markup.ShouldNotContain("is not a site address");
        await dialogs.Find("[data-testid='api-key-create']").ClickAsync(new());
        await creating;

        await _keys.Received(1).CreateAsync(Arg.Is<CreateApiKeyRequest>(r => r.Kind == ApiKeyKind.Publishable && r.Scopes.SequenceEqual(new[] { "Notes.View" })
            && r.Origins!.SequenceEqual(new[] { "https://shop.example.com" })), Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find("[data-testid='api-key-secret']").TextContent.ShouldStartWith("pk_"));
    }

    [Fact]
    public async Task The_publishable_switch_needs_its_permission()
    {
        _keys.GetMineAsync(default).ReturnsForAnyArgs([]);
        _keys.GetScopesAsync(default, default).ReturnsForAnyArgs([Notes(new PermissionDto("Notes.View", "See notes", []))]);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));

        var creating = page.Find("[data-testid='api-key-new']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(1));

        dialogs.FindAll("[data-testid='api-key-kind']").ShouldBeEmpty();
        dialogs.FindAll("[data-testid='api-key-origins']").ShouldBeEmpty();
        await _keys.DidNotReceive().GetScopesAsync(ApiKeyKind.Publishable, Arg.Any<CancellationToken>());
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Cancel").ClickAsync(new());
        await creating;
    }

    [Fact]
    public async Task Ip_ranges_are_validated_and_sent()
    {
        _keys.GetMineAsync(default).ReturnsForAnyArgs([]);
        _keys.GetScopesAsync(default, default).ReturnsForAnyArgs([Notes(new PermissionDto("Notes.View", "See notes", []))]);
        _keys.CreateAsync(default!, default).ReturnsForAnyArgs(call => new CreatedApiKeyDto(Key("Nightly import"), "cwk_" + new string('c', 64)));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));

        var creating = page.Find("[data-testid='api-key-new']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(1));
        dialogs.Find("input[data-testid='api-key-name'], [data-testid='api-key-name'] input").Change("Nightly import");
        await dialogs.Find("[data-permission='Notes.View'] input").ChangeAsync(new() { Value = true });

        Ranges(dialogs).Change("10.0.0.0/33");
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("10.0.0.0/33 is not an IP address or range like 203.0.113.0/24."));
        dialogs.Find("[data-testid='api-key-create']").HasAttribute("disabled").ShouldBeTrue();

        Ranges(dialogs).Change("2001:DB8::/32");
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='api-key-create']").HasAttribute("disabled").ShouldBeFalse());
        _keys.GetMineAsync(default).ReturnsForAnyArgs([Key("Nightly import") with { AllowedIpRanges = ["2001:db8::/32"] }]);
        await dialogs.Find("[data-testid='api-key-create']").ClickAsync(new());
        await creating;

        // saved in canonical form
        await _keys.Received(1).CreateAsync(Arg.Is<CreateApiKeyRequest>(r => r.Kind == ApiKeyKind.Personal && r.Origins == null
            && r.AllowedIpRanges!.SequenceEqual(new[] { "2001:db8::/32" })), Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find("[data-key='Nightly import'] [data-testid='api-key-ranges']").TextContent.ShouldContain("2001:db8::/32"));
    }

    [Fact]
    public void The_navigation_entry_mcp_scrolls_to_the_mcp_block()
    {
        _keys.GetMineAsync(default).ReturnsForAnyArgs([]);
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/profile/api-keys#mcp");

        var page = Render<ProfileApiKeys>();

        page.Find("#mcp [data-testid='mcp-config']").TextContent.ShouldContain("Bearer cwk_…");
        JSInterop.Invocations.ShouldContain(i => i.Identifier.EndsWith("scrollIntoView", StringComparison.Ordinal) && Equals(i.Arguments[0], "#mcp"));
    }

    [Fact]
    public async Task Revoking_asks_first_and_stops_the_key()
    {
        var key = Key("Script");
        _keys.GetMineAsync(default).ReturnsForAnyArgs([key]);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Find("[data-testid='api-key-revoke']"));

        _keys.GetMineAsync(default).ReturnsForAnyArgs([key with { RevokedAt = DateTimeOffset.UtcNow }]);
        var revoking = page.Find("[data-testid='api-key-revoke']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Revoke").ShouldBeTrue());
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Revoke").ClickAsync(new());
        await revoking;

        await _keys.Received(1).RevokeAsync(key.Id, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find("[data-status='revoked']"));
        page.FindAll("[data-testid='api-key-revoke']").ShouldBeEmpty();
    }

    [Fact]
    public async Task Administrators_see_the_keys_of_everyone_with_their_owners_and_revoke_them()
    {
        var bob = Guid.CreateVersion7();
        _odata.With("ApiKeys", Key("Claude Desktop"), Key("Nightly import") with { UserId = bob, ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1) });
        Api.GetUserNamesAsync(Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, string> { [AdaId] = "Ada Lovelace", [bob] = "Bob Builder" });
        var dialogs = Render<MudDialogProvider>();

        var page = Render<Pages.Admin.ApiKeys>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("Bob Builder"));
        page.FindAll("[data-status='expired']").Count.ShouldBe(1);
        page.FindAll("[data-kind='Personal']").Count.ShouldBe(2);
        var revoking = page.Find("[data-testid='revoke-Nightly import']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Bob Builder"));
        await dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Revoke").ClickAsync(new());
        await revoking;
        await _keys.ReceivedWithAnyArgs(1).RevokeAsync(default);
    }

    private static PermissionGroupDto Notes(params PermissionDto[] permissions) => new("Notes", "Notes", permissions);

    private static AngleSharp.Dom.IElement Origins(IRenderedComponent<MudDialogProvider> dialogs) =>
        dialogs.Find("textarea[data-testid='api-key-origins'], [data-testid='api-key-origins'] textarea");

    private static AngleSharp.Dom.IElement Ranges(IRenderedComponent<MudDialogProvider> dialogs) =>
        dialogs.Find("textarea[data-testid='api-key-ranges'], [data-testid='api-key-ranges'] textarea");

    private static ApiKeyDto Key(string name) =>
        new(Guid.CreateVersion7(), AdaId, name, null, "cwk_abc123", [AiPermissions.Chat], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), null, null, null);
}
