using Bunit;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Pages;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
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
            .SetPolicies(PermissionPolicy.For(ApiKeyPermissions.Create), PermissionPolicy.For(ApiKeyPermissions.Manage), PermissionPolicy.For(AiPermissions.Chat));
        Render<MudPopoverProvider>();
    }

    [Fact]
    public async Task A_new_key_offers_only_the_users_permissions_and_shows_its_secret_once_with_the_mcp_setup()
    {
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([]);
        _keys.GetScopesAsync(Arg.Any<ApiKeyKind>(), Arg.Any<CancellationToken>()).Returns([new PermissionGroupDto("Ai", "AI", [new PermissionDto(AiPermissions.Chat, "Use the assistant and the MCP server", [])]),
            new PermissionGroupDto("Notes", "Notes", [new PermissionDto("Notes.Read", "Read notes", []), new PermissionDto("Notes.Write", "Write notes", [])])]);
        _keys.CreateAsync(Arg.Any<CreateApiKeyRequest>(), Arg.Any<CancellationToken>()).Returns(call => new CreatedApiKeyDto(Key("Claude Desktop") with { Scopes = call.Arg<CreateApiKeyRequest>().Scopes }, "cwk_" + new string('a', 64)));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));

        var creating = page.Find("[data-testid='api-key-new']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(3));
        dialogs.Find("input[data-testid='api-key-name'], [data-testid='api-key-name'] input").Change("Claude Desktop");
        await dialogs.Find($"[data-permission='{AiPermissions.Chat}'] input").ChangeAsync(new() { Value = true });
        await dialogs.Find("[data-permission='Notes.Write'] input").ChangeAsync(new() { Value = true });
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([Key("Claude Desktop")]);
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='api-key-create']").ClickAsync(new()));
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
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([]);
        _keys.GetScopesAsync(ApiKeyKind.Personal, Arg.Any<CancellationToken>()).Returns([Notes(new PermissionDto("Notes.View", "See notes", []), new PermissionDto("Notes.Write", "Write notes", []))]);
        _keys.GetScopesAsync(ApiKeyKind.Publishable, Arg.Any<CancellationToken>()).Returns([Notes(new PermissionDto("Notes.View", "See notes", []))]);
        _keys.CreateAsync(Arg.Any<CreateApiKeyRequest>(), Arg.Any<CancellationToken>()).Returns(call => new CreatedApiKeyDto(Key("Shop") with { Kind = ApiKeyKind.Publishable }, "pk_" + new string('b', 64)));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));

        var creating = page.Find("[data-testid='api-key-new']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(2));
        await dialogs.InvokeAsync(() => dialogs.FindAll("[data-testid='api-key-kind'] .mud-toggle-item")[1].ClickAsync(new()));

        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(1));
        await _keys.Received(1).GetScopesAsync(ApiKeyKind.Publishable, Arg.Any<CancellationToken>());
        dialogs.Find("input[data-testid='api-key-name'], [data-testid='api-key-name'] input").Change("Shop");
        await dialogs.Find("[data-permission='Notes.View'] input").ChangeAsync(new() { Value = true });
        // a publishable key works only on its sites: none yet, Save waits
        dialogs.Find("[data-testid='api-key-create']").HasAttribute("disabled").ShouldBeTrue();

        Type(dialogs, Origins, "null");
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("null is not a site address like https://shop.example.com."));
        dialogs.Find("[data-testid='api-key-create']").HasAttribute("disabled").ShouldBeTrue();

        Type(dialogs, Origins, "https://Shop.Example.com/products\n");
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='api-key-create']").HasAttribute("disabled").ShouldBeFalse());
        dialogs.Markup.ShouldNotContain("is not a site address");
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='api-key-create']").ClickAsync(new()));
        await creating;

        await _keys.Received(1).CreateAsync(Arg.Is<CreateApiKeyRequest>(r => r.Kind == ApiKeyKind.Publishable && r.Scopes.SequenceEqual(new[] { "Notes.View" })
            && r.Origins!.SequenceEqual(new[] { "https://shop.example.com" })), Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find("[data-testid='api-key-secret']").TextContent.ShouldStartWith("pk_"));
    }

    [Fact]
    public async Task The_publishable_switch_needs_its_permission()
    {
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([]);
        _keys.GetScopesAsync(Arg.Any<ApiKeyKind>(), Arg.Any<CancellationToken>()).Returns([Notes(new PermissionDto("Notes.View", "See notes", []))]);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));

        var creating = page.Find("[data-testid='api-key-new']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(1));

        dialogs.FindAll("[data-testid='api-key-kind']").ShouldBeEmpty();
        dialogs.FindAll("[data-testid='api-key-origins']").ShouldBeEmpty();
        await _keys.DidNotReceive().GetScopesAsync(ApiKeyKind.Publishable, Arg.Any<CancellationToken>());
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Cancel").ClickAsync(new()));
        await creating;
    }

    [Fact]
    public async Task Ip_ranges_are_validated_and_sent()
    {
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([]);
        _keys.GetScopesAsync(Arg.Any<ApiKeyKind>(), Arg.Any<CancellationToken>()).Returns([Notes(new PermissionDto("Notes.View", "See notes", []))]);
        _keys.CreateAsync(Arg.Any<CreateApiKeyRequest>(), Arg.Any<CancellationToken>()).Returns(call => new CreatedApiKeyDto(Key("Nightly import"), "cwk_" + new string('c', 64)));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));

        var creating = page.Find("[data-testid='api-key-new']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(1));
        dialogs.Find("input[data-testid='api-key-name'], [data-testid='api-key-name'] input").Change("Nightly import");
        await dialogs.Find("[data-permission='Notes.View'] input").ChangeAsync(new() { Value = true });

        // checked while typing, after a short pause
        dialogs.FindComponents<MudTextField<string>>().Single(f => Equals(f.Instance.UserAttributes.GetValueOrDefault("data-testid"), "api-key-ranges"))
            .Instance.ShouldSatisfyAllConditions(f => f.Immediate.ShouldBeTrue(), f => f.DebounceInterval.ShouldBeGreaterThan(0));
        Type(dialogs, Ranges, "10.0.0.0/33");
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("10.0.0.0/33 is not an IP address or range like 203.0.113.0/24."));
        dialogs.Find("[data-testid='api-key-create']").HasAttribute("disabled").ShouldBeTrue();

        Type(dialogs, Ranges, "2001:DB8::/32");
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='api-key-create']").HasAttribute("disabled").ShouldBeFalse());
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([Key("Nightly import") with { AllowedIpRanges = ["2001:db8::/32"] }]);
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='api-key-create']").ClickAsync(new()));
        await creating;

        // saved in canonical form
        await _keys.Received(1).CreateAsync(Arg.Is<CreateApiKeyRequest>(r => r.Kind == ApiKeyKind.Personal && r.Origins == null
            && r.AllowedIpRanges!.SequenceEqual(new[] { "2001:db8::/32" })), Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Find("[data-key='Nightly import'] [data-testid='api-key-ranges']").TextContent.ShouldContain("2001:db8::/32"));
    }

    [Theory]
    [InlineData("mcp", true)]
    // a fragment the page does not own, or no valid selector at all, leaves the page where it is
    [InlineData("1", false)]
    [InlineData("keys", false)]
    public void The_navigation_entry_mcp_scrolls_to_the_mcp_block_once_the_keys_are_listed(string fragment, bool scrolls)
    {
        var listed = new TaskCompletionSource<IReadOnlyList<ApiKeyDto>>();
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns(listed.Task);
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/coworkee.js");
        module.SetupVoid("scrollToSection", _ => true);
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/profile/api-keys#" + fragment);

        var page = Render<ProfileApiKeys>();
        // the list above the block is still loading: scrolling now would land too high
        module.Invocations.ShouldNotContain(i => i.Identifier == "scrollToSection");

        listed.SetResult([Key("Script")]);

        page.WaitForAssertion(() => page.Find("[data-key='Script']"));
        page.Find("#mcp [data-testid='mcp-config']").TextContent.ShouldContain("Bearer cwk_…");
        if (scrolls)
        {
            page.WaitForAssertion(() => module.Invocations.Where(i => i.Identifier == "scrollToSection").Select(i => i.Arguments[0]).ShouldBe(["mcp"]));
        }
        else
        {
            module.Invocations.ShouldNotContain(i => i.Identifier == "scrollToSection");
        }

        JSInterop.Invocations.ShouldNotContain(i => i.Identifier.EndsWith("scrollIntoView", StringComparison.Ordinal));
    }

    [Fact]
    public void The_columns_of_publishable_keys_and_address_limits_show_only_when_a_key_has_them()
    {
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([Key("Script")]);

        var page = Render<ProfileApiKeys>();

        page.WaitForAssertion(() => page.Find("[data-key='Script']"));
        page.FindAll("th").Select(h => h.TextContent.Trim()).ShouldBe(["Name", "Key", "Permissions", "Created", "Expires", "Last used", "Status", ""]);
        page.FindAll("[data-kind], [data-testid='api-key-origins'], [data-testid='api-key-ranges']").ShouldBeEmpty();

        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([Key("Script") with { AllowedIpRanges = ["203.0.113.0/24"] },
            Key("Shop") with { Kind = ApiKeyKind.Publishable, Origins = ["https://shop.example.com"], PublishableKey = "pk_" + new string('d', 64) }]);
        page = Render<ProfileApiKeys>();

        page.WaitForAssertion(() => page.FindAll("th").Select(h => h.TextContent.Trim()).ShouldBe(
            ["Name", "Kind", "Key", "Permissions", "Origins", "Allowed IP ranges", "Created", "Expires", "Last used", "Status", ""]));
        page.Find("[data-key='Shop'] [data-testid='api-key-origins']").TextContent.ShouldBe("https://shop.example.com");
        page.Find("[data-key='Script'] [data-testid='api-key-origins']").TextContent.ShouldBe("–");
        page.Find("[data-key='Shop'] [data-testid='api-key-ranges']").TextContent.ShouldBe("Any address");
    }

    [Fact]
    public async Task Switching_the_kind_quickly_keeps_the_permissions_of_the_kind_shown()
    {
        _authorization.SetPolicies(PermissionPolicy.For(ApiKeyPermissions.Create), PermissionPolicy.For(ApiKeyPermissions.CreatePublishable));
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([]);
        var personal = new TaskCompletionSource<IReadOnlyList<PermissionGroupDto>>();
        _keys.GetScopesAsync(ApiKeyKind.Personal, Arg.Any<CancellationToken>()).Returns(
            Task.FromResult<IReadOnlyList<PermissionGroupDto>>([Notes(new PermissionDto("Notes.View", "See notes", []))]), personal.Task);
        _keys.GetScopesAsync(ApiKeyKind.Publishable, Arg.Any<CancellationToken>()).Returns([Notes(new PermissionDto("Notes.View", "See notes", []))]);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));
        var creating = page.Find("[data-testid='api-key-new']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(1));

        // personal again: its answer is still on the way when publishable answers
        await dialogs.InvokeAsync(() => dialogs.FindAll("[data-testid='api-key-kind'] .mud-toggle-item")[1].ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(1));
        var back = dialogs.InvokeAsync(() => dialogs.FindAll("[data-testid='api-key-kind'] .mud-toggle-item")[0].ClickAsync(new()));
        await dialogs.InvokeAsync(() => dialogs.FindAll("[data-testid='api-key-kind'] .mud-toggle-item")[1].ClickAsync(new()));
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(1));
        personal.SetResult([Notes(new PermissionDto("Notes.View", "See notes", []), new PermissionDto("Notes.Write", "Write notes", []))]);
        await back;

        // the late personal answer does not replace the publishable permissions
        dialogs.FindAll("[data-permission='Notes.Write']").ShouldBeEmpty();
        dialogs.FindAll("[data-permission='Notes.View']").Count.ShouldBe(1);
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Cancel").ClickAsync(new()));
        await creating;
    }

    [Fact]
    public void Without_the_assistant_permission_the_mcp_block_is_left_out()
    {
        _authorization.SetPolicies(PermissionPolicy.For(ApiKeyPermissions.Create));
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([]);

        var page = Render<ProfileApiKeys>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));
        page.FindAll("#mcp").ShouldBeEmpty();
    }

    [Fact]
    public async Task Revoking_asks_first_and_stops_the_key()
    {
        var key = Key("Script");
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([key]);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Find("[data-testid='api-key-revoke']"));

        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([key with { RevokedAt = DateTimeOffset.UtcNow }]);
        var revoking = page.Find("[data-testid='api-key-revoke']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").Any(b => b.TextContent.Trim() == "Revoke").ShouldBeTrue());
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Revoke").ClickAsync(new()));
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
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Revoke").ClickAsync(new()));
        await revoking;
        await _keys.Received(1).RevokeAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_active_key_changes_its_permissions_and_groups_in_the_dialog()
    {
        var hamburg = new MyGroupDto(Guid.CreateVersion7(), null, "0001", "Hamburg", true, false);
        var bremen = new MyGroupDto(Guid.CreateVersion7(), null, "0002", "Bremen", true, false);
        Api.GetMyGroupsAsync(Arg.Any<CancellationToken>()).Returns([hamburg, bremen]);
        var key = Key("Script") with { GroupIds = [hamburg.Id] };
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([key]);
        _keys.GetScopesAsync(Arg.Any<ApiKeyKind>(), Arg.Any<CancellationToken>()).Returns([new PermissionGroupDto("Ai", "AI", [new PermissionDto(AiPermissions.Chat, "Use the assistant", [])]),
            Notes(new PermissionDto("Notes.Write", "Write notes", []))]);
        _keys.UpdateAsync(key.Id, Arg.Any<UpdateApiKeyRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => key with { Scopes = call.Arg<UpdateApiKeyRequest>().Scopes, GroupIds = call.Arg<UpdateApiKeyRequest>().GroupIds });
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Find("[data-testid='api-key-groups']").InnerHtml.ShouldContain(">1<"));

        var editing = page.Find("[data-testid='api-key-edit']").ClickAsync(new());

        // the dialog starts from the key: its permissions checked, its group chosen, no name or expiry to set again
        dialogs.WaitForAssertion(() => dialogs.FindAll("[data-permission]").Count.ShouldBe(2));
        dialogs.Find("[data-testid='api-key-editing']").TextContent.ShouldContain("Script");
        dialogs.FindAll("[data-testid='api-key-name']").ShouldBeEmpty();
        dialogs.Find($"[data-permission='{AiPermissions.Chat}'] input").HasAttribute("checked").ShouldBeTrue();
        dialogs.Find("[data-testid='api-key-groups-groups']").TextContent.ShouldContain("Hamburg");
        await dialogs.Find("[data-permission='Notes.Write'] input").ChangeAsync(new() { Value = true });
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([key with { Scopes = [AiPermissions.Chat, "Notes.Write"] }]);
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='api-key-create']").ClickAsync(new()));
        await editing;

        await _keys.Received(1).UpdateAsync(key.Id, Arg.Is<UpdateApiKeyRequest>(r => r.Scopes.SequenceEqual(new[] { AiPermissions.Chat, "Notes.Write" })
            && r.GroupIds!.SequenceEqual(new[] { hamburg.Id })), Arg.Any<CancellationToken>());
        await _keys.DidNotReceive().CreateAsync(Arg.Any<CreateApiKeyRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_revoked_key_is_deleted_after_asking_and_cannot_be_edited()
    {
        var key = Key("Old script") with { RevokedAt = DateTimeOffset.UtcNow };
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([key]);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Find("[data-testid='api-key-delete']"));
        page.FindAll("[data-testid='api-key-edit']").ShouldBeEmpty();

        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([]);
        var deleting = page.Find("[data-testid='api-key-delete']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("for good"));
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Delete").ClickAsync(new()));
        await deleting;

        await _keys.Received(1).DeleteAsync(key.Id, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));
    }

    [Fact]
    public async Task Administrators_delete_revoked_keys_of_everyone()
    {
        _odata.With("ApiKeys", Key("Claude Desktop"), Key("Nightly import") with { RevokedAt = DateTimeOffset.UtcNow });
        Api.GetUserNamesAsync(Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, string> { [AdaId] = "Ada Lovelace" });
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Pages.Admin.ApiKeys>();
        page.WaitForAssertion(() => page.Find("[data-testid='delete-Nightly import']"));
        page.FindAll("[data-testid='delete-Claude Desktop']").ShouldBeEmpty();

        var deleting = page.Find("[data-testid='delete-Nightly import']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Ada Lovelace"));
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Delete").ClickAsync(new()));
        await deleting;

        await _keys.Received(1).DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    private static PermissionGroupDto Notes(params PermissionDto[] permissions) => new("Notes", "Notes", permissions);

    // the textareas check while typing: a pause re-renders them, and an input found just before refers to the former render
    private static void Type(IRenderedComponent<MudDialogProvider> dialogs, Func<IRenderedComponent<MudDialogProvider>, AngleSharp.Dom.IElement> field, string text)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                // find and type in one dispatch: a re-render in between drops the handler, and the renderer keeps that error for the next wait
                dialogs.InvokeAsync(() => field(dialogs).Input(text)).GetAwaiter().GetResult();
                return;
            }
            catch (Bunit.Rendering.UnknownEventHandlerIdException) when (attempt < 3)
            {
            }
        }
    }

    [Fact]
    public async Task A_key_created_elsewhere_shows_without_reloading()
    {
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([]);
        var page = Render<ProfileApiKeys>();
        page.WaitForAssertion(() => page.Markup.ShouldContain("no API keys yet"));
        var realtime = Services.GetRequiredService<FakeRealtimeConnection>();
        page.WaitForAssertion(() => realtime.Invocations.ShouldContain((RealtimeHubMethods.Subscribe, RealtimeTopics.User(AdaId))));

        // another tab or the MCP server creates a key: the user's topic says so
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([Key("Elsewhere")]);
        await page.InvokeAsync(() => realtime.Push(RealtimeTopics.User(AdaId), RealtimeEventTypes.EntityChanged,
            new EntityChangedPayload("ApiKey", Guid.NewGuid().ToString(), EntityChangedPayload.Created, [])));
        page.WaitForAssertion(() => page.Find("[data-key='Elsewhere']").ShouldNotBeNull());

        // other changes of the user leave the list alone
        _keys.ClearReceivedCalls();
        await page.InvokeAsync(() => realtime.Push(RealtimeTopics.User(AdaId), RealtimeEventTypes.EntityChanged,
            new EntityChangedPayload("AiChatSession", Guid.NewGuid().ToString(), EntityChangedPayload.Created, [])));
        await _keys.DidNotReceive().GetMineAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_mcp_block_lists_what_chatgpt_and_claude_ask_for_and_follows_changes()
    {
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([]);
        _keys.GetMcpOAuthAsync(Arg.Any<CancellationToken>()).Returns(OAuth("mcp", null));
        var page = Render<ProfileApiKeys>();

        page.WaitForAssertion(() => page.Find("[data-testid='mcp-oauth']").ShouldNotBeNull());
        page.Find("[data-testid='mcp-oauth-url']").TextContent.ShouldEndWith("/mcp");
        page.Find("[data-testid='mcp-oauth-client-id']").TextContent.ShouldBe("mcp");
        page.Find("[data-testid='mcp-oauth-auth-method']").TextContent.ShouldBe("none");
        page.Find("[data-testid='mcp-oauth-authorization']").TextContent.ShouldBe("https://auth.test/connect/authorize");
        page.Find("[data-testid='mcp-oauth-token']").TextContent.ShouldBe("https://auth.test/connect/token");
        page.Find("[data-testid='mcp-oauth-issuer']").TextContent.ShouldBe("https://auth.test/");
        page.Find("[data-testid='mcp-oauth-scopes']").TextContent.ShouldBe("app_api offline_access");
        page.Find("[data-testid='mcp-oauth-discovery']").TextContent.ShouldBe("https://auth.test/.well-known/openid-configuration");
        page.Find("[data-testid='mcp-oauth-userinfo']").TextContent.ShouldBe("https://auth.test/connect/userinfo");
        page.Find("[data-testid='mcp-oauth-oidc-scopes']").TextContent.ShouldBe("openid profile email");
        // no secret, no registration while self-registration is off: the fields stay empty
        page.FindAll("[data-testid='mcp-oauth-client-secret'], [data-testid='mcp-oauth-registration']").ShouldBeEmpty();
        page.Find("[data-field='registration']").TextContent.ShouldContain("leave empty");

        // an administrator switches self-registration on (a global setting): the registration URL shows at once
        var realtime = Services.GetRequiredService<FakeRealtimeConnection>();
        page.WaitForAssertion(() => realtime.Invocations.ShouldContain((RealtimeHubMethods.Subscribe, Coworkee.Contracts.Settings.SettingTopics.Global)));
        _keys.GetMcpOAuthAsync(Arg.Any<CancellationToken>()).Returns(OAuth("mcp", "https://auth.test/connect/register"));
        await page.InvokeAsync(() => realtime.Push(Coworkee.Contracts.Settings.SettingTopics.Global, RealtimeEventTypes.Signal, new { }));
        page.WaitForAssertion(() => page.Find("[data-testid='mcp-oauth-registration']").TextContent.ShouldBe("https://auth.test/connect/register"));

        // the client mcp deleted and registration off: nothing to connect with, the section goes
        _keys.GetMcpOAuthAsync(Arg.Any<CancellationToken>()).Returns(OAuth(null, null));
        await page.InvokeAsync(() => realtime.Push(ClientEvents.Topic, RealtimeEventTypes.Signal, new { }));
        page.WaitForAssertion(() => page.FindAll("[data-testid='mcp-oauth']").ShouldBeEmpty());
    }

    [Fact]
    public void Without_an_auth_server_or_its_administration_the_oauth_section_is_left_out()
    {
        _keys.GetMineAsync(Arg.Any<CancellationToken>()).Returns([]);
        _keys.GetMcpOAuthAsync(Arg.Any<CancellationToken>()).Returns<McpOAuthDto?>(_ => throw new Coworkee.Client.Blazor.Api.ApiException(404, null, null));

        var page = Render<ProfileApiKeys>();

        page.WaitForAssertion(() => page.Find("[data-testid='mcp-config']").ShouldNotBeNull());
        page.FindAll("[data-testid='mcp-oauth']").ShouldBeEmpty();
    }

    private static McpOAuthDto OAuth(string? clientId, string? registration) => new("https://auth.test/", "https://auth.test/connect/authorize", "https://auth.test/connect/token",
        "https://auth.test/connect/userinfo", "https://auth.test/.well-known/openid-configuration", ["app_api", "offline_access"], ["openid", "profile", "email"], clientId, registration);

    private static AngleSharp.Dom.IElement Origins(IRenderedComponent<MudDialogProvider> dialogs) =>
        dialogs.Find("textarea[data-testid='api-key-origins'], [data-testid='api-key-origins'] textarea");

    private static AngleSharp.Dom.IElement Ranges(IRenderedComponent<MudDialogProvider> dialogs) =>
        dialogs.Find("textarea[data-testid='api-key-ranges'], [data-testid='api-key-ranges'] textarea");

    private static ApiKeyDto Key(string name) =>
        new(Guid.CreateVersion7(), AdaId, name, null, "cwk_abc123", [AiPermissions.Chat], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), null, null, null);
}
