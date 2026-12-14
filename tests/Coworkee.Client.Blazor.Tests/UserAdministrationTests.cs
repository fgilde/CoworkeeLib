using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Data.Admin;
using Coworkee.Client.Blazor.Pages;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class UserAdministrationTests : ClientTestBase
{
    private static readonly RoleDto Editors = new(Guid.CreateVersion7(), "Editors", null, false);
    private readonly Guid _bob = Guid.CreateVersion7();
    private readonly IRenderedComponent<MudPopoverProvider> _popovers;
    private readonly FakeODataClient _odata = new();

    public UserAdministrationTests()
    {
        Services.AddSingleton<IODataClient>(_odata);
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("manage_url", "https://auth.test/Account/Manage")).SetPolicies(
            Security.PermissionPolicy.For(IdentityPermissions.Users.View), Security.PermissionPolicy.For(IdentityPermissions.Users.Manage));
        Api.GetRolesAsync(Arg.Any<CancellationToken>()).Returns([Editors]);
        _popovers = Render<MudPopoverProvider>();
    }

    [Fact]
    public async Task The_user_table_exports_every_user_field_under_its_label()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        UserFields.GetAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<UserFieldDefinition>>(
            [.. BuiltInUserFields.Defaults(false), new UserFieldDefinition("company", "Company", UserFieldType.Text) { Source = UserFieldSource.Code }]));
        Transfer.StreamExportAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(AsyncEnumerable.Empty<Contracts.Data.DataExportProgress>());
        Render<MudDialogProvider>();
        var page = Render<Users>();
        await page.WaitForElement("[data-testid='export'] button").ClickAsync(new());
        _popovers.WaitForElement("[data-testid='export-excel']");
        await _popovers.InvokeAsync(() => _popovers.Find("[data-testid='export-excel']").ClickAsync(new()));

        // the built-ins have columns of their own; the app's fields follow the visible columns under their labels
        page.WaitForAssertion(() => Transfer.Received(1).StreamExportAsync("Users",
            Arg.Is<string>(q => EndsWithTheCompany(q)), Arg.Any<CancellationToken>()));
    }

    private static bool EndsWithTheCompany(string query) =>
        Contracts.Data.ExportColumns.Parse(System.Web.HttpUtility.ParseQueryString(query)["columns"]) is { Count: > 1 } columns
        && columns[^1] == ("company", "Company") && !columns.Any(c => c.Field == BuiltInUserFields.FirstName);

    [Fact]
    public async Task New_users_are_created_in_a_dialog_and_invited_by_mail()
    {
        Api.CreateUserAsync(Arg.Any<CreateUserRequest>(), Arg.Any<CancellationToken>()).Returns(new UserDto(_bob, "bob@acme.test", "bob@acme.test", null, null, true, []));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Users>();

        var create = page.WaitForElement("[data-testid='create']");
        var creating = create.ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find("input[type='email']"));
        dialogs.Markup.ShouldContain("First sign-in");
        dialogs.Markup.ShouldContain("Send invitation");
        // no group field without Groups.ManageMembers
        dialogs.Markup.ShouldNotContain("Groups");
        // the dialog applies the SendInvitation condition a moment after its first render (debounced), so wait for it
        dialogs.WaitForAssertion(() => dialogs.FindAll("input[type='password']").ShouldBeEmpty());
        dialogs.Find("input[type='email']").Change("bob@acme.test");
        await dialogs.Find("form").SubmitAsync();
        await creating;

        await Api.Received(1).CreateUserAsync(Arg.Is<CreateUserRequest>(r => r.Email == "bob@acme.test" && r.Password == null && r.IsActive), Arg.Any<CancellationToken>());
        await Api.Received(1).SendInvitationAsync(_bob, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Who_manages_members_puts_new_users_into_groups()
    {
        var hamburg = new GroupDto(Guid.CreateVersion7(), "Hamburg", null, [], [], Code: "0001.0001");
        Api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns([IdentityPermissions.Users.Manage, IdentityPermissions.Groups.ManageMembers]);
        Api.GetGroupsAsync(Arg.Any<Coworkee.Contracts.PageRequest>(), Arg.Any<CancellationToken>()).Returns(new Coworkee.Contracts.PagedResult<GroupDto>([hamburg], 1, 1, 200));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Users>();

        _ = page.WaitForElement("[data-testid='create']").ClickAsync(new());

        dialogs.WaitForAssertion(() => dialogs.Find("input[type='email']"));
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Groups"));
        // the searchable tree loads lazily; no page of at most 200 groups is preloaded
        dialogs.Find("[data-testid='group-picker-groups'] input.mud-input-root");
        Api.DidNotReceive().GetGroupsAsync(Arg.Any<Coworkee.Contracts.PageRequest>(), Arg.Any<CancellationToken>());
        new NewUserForm { Email = " bob@acme.test ", Groups = [hamburg.Id] }.ToRequest().GroupIds.ShouldBe([hamburg.Id]);
    }

    [Fact]
    public async Task The_own_address_changes_after_the_current_password()
    {
        Api.GetMyProfileAsync(Arg.Any<CancellationToken>()).Returns(new ProfileDto("ada@acme.test", "Ada", null, null));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileSecurity>();

        page.WaitForAssertion(() => page.Find("[data-testid='profile-email']").TextContent.ShouldContain("ada@acme.test"));
        var changing = page.Find("[data-testid='change-email']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find("input[type='password']"));
        dialogs.Find("input[type='email']").Change("ada@new.test");
        dialogs.Find("input[type='password']").Change("secret");
        await dialogs.Find("form").SubmitAsync();
        await changing;

        await Api.Received(1).ChangeMyEmailAsync(new ChangeEmailRequest("ada@new.test", "secret"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Accounts_without_password_are_not_asked_for_one()
    {
        Api.GetMyProfileAsync(Arg.Any<CancellationToken>()).Returns(new ProfileDto("ada@acme.test", "Ada", null, null, HasPassword: false));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ProfileSecurity>();

        page.WaitForAssertion(() => page.Find("[data-testid='change-email']").HasAttribute("disabled").ShouldBeFalse());
        _ = page.Find("[data-testid='change-email']").ClickAsync(new());

        dialogs.WaitForAssertion(() => dialogs.Find("input[type='email']"));
        dialogs.FindAll("input[type='password']").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_sign_in_panel_resets_two_step_verification_and_removes_external_sign_ins_after_asking()
    {
        var google = new UserLoginDto("Google", "g-1", "Google");
        var user = new UserDetailDto(_bob, "bob@acme.test", "bob@acme.test", null, null, true, true, true, null, null, [], [], Logins: [google]);
        var dialogs = Render<MudDialogProvider>();
        var panel = Render<UserSignIn>(p => p.Add(s => s.User, user).Add(s => s.CanManage, true));

        panel.Markup.ShouldContain("Password set");
        var resetting = panel.Find("[data-testid='reset-two-factor']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Turn two-step verification of bob@acme.test off?"));
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").Single(b => b.TextContent.Trim() == "Reset").ClickAsync(new()));
        await resetting;

        var removing = panel.Find("[data-login='Google'] button").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Remove the sign-in with Google from bob@acme.test?"));
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").Single(b => b.TextContent.Trim() == "Remove").ClickAsync(new()));
        await removing;

        await Api.Received(1).ResetUserTwoFactorAsync(_bob, Arg.Any<CancellationToken>());
        await Api.Received(1).RemoveUserLoginAsync(_bob, google, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_sign_in_panel_counts_the_passkeys_and_removes_them_all_after_asking()
    {
        var user = new UserDetailDto(_bob, "bob@acme.test", "bob@acme.test", null, null, true, true, false, null, null, [], [], PasskeyCount: 2);
        var dialogs = Render<MudDialogProvider>();
        var panel = Render<UserSignIn>(p => p.Add(s => s.User, user).Add(s => s.CanManage, true));

        panel.Find("[data-testid='user-passkeys']").TextContent.ShouldContain("Passkeys: 2");
        var resetting = panel.Find("[data-testid='reset-passkeys']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("Remove every passkey of bob@acme.test?"));
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").Single(b => b.TextContent.Trim() == "Remove all").ClickAsync(new()));
        await resetting;

        await Api.Received(1).ResetUserPasskeysAsync(_bob, Arg.Any<CancellationToken>());
        Render<UserSignIn>(p => p.Add(s => s.User, user with { PasskeyCount = 0 }).Add(s => s.CanManage, true))
            .FindAll("[data-testid='reset-passkeys']").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_security_tab_links_to_the_passkeys_unless_they_are_off()
    {
        Api.GetMyProfileAsync(Arg.Any<CancellationToken>()).Returns(new ProfileDto("ada@acme.test", "Ada", null, null, PasskeyCount: 3));

        var page = Render<ProfileSecurity>();

        page.WaitForAssertion(() => page.Find("[data-testid='manage-passkeys']").TextContent.ShouldContain("Passkeys (3)"));
        page.Find("[data-testid='manage-passkeys']").GetAttribute("href").ShouldBe("https://auth.test/Account/Manage/Passkeys");

        Api.GetClientSettingsAsync(Arg.Any<CancellationToken>()).Returns(new Dictionary<string, string?> { [AuthSettings.PasskeysEnabled] = "false" });
        await Services.GetRequiredService<ThemeService>().LoadAsync();
        var off = Render<ProfileSecurity>();
        off.WaitForAssertion(() => off.Find("[data-testid='change-email']").HasAttribute("disabled").ShouldBeFalse());
        off.FindAll("[data-testid='manage-passkeys']").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_password_dialog_shows_the_rules_that_apply()
    {
        Api.GetClientSettingsAsync(Arg.Any<CancellationToken>()).Returns(new Dictionary<string, string?>
        {
            [PasswordSettings.RequiredLength] = "12", [PasswordSettings.RequiredUniqueChars] = "1", [PasswordSettings.RequireDigit] = "true",
            [PasswordSettings.RequireLowercase] = "false", [PasswordSettings.RequireUppercase] = "true", [PasswordSettings.RequireNonAlphanumeric] = "false",
        });
        await Services.GetRequiredService<ThemeService>().LoadAsync();
        var user = new UserDetailDto(_bob, "bob@acme.test", "bob@acme.test", null, null, true, true, true, null, null, [], []);
        var dialogs = Render<MudDialogProvider>();
        var panel = Render<UserSignIn>(p => p.Add(s => s.User, user).Add(s => s.CanManage, true));

        _ = panel.Find("[data-testid='set-password']").ClickAsync(new());

        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("At least 12 characters, a digit, an uppercase letter."));
    }

    [Fact]
    public async Task Rules_changed_in_the_settings_show_in_the_password_dialog_at_once()
    {
        var length = "8";
        Api.GetClientSettingsAsync(Arg.Any<CancellationToken>()).Returns(_ => new Dictionary<string, string?> { [PasswordSettings.RequiredLength] = length });
        Api.When(a => a.SetSettingsAsync(SettingScope.Global, Arg.Any<IReadOnlyDictionary<string, string?>>(), Arg.Any<CancellationToken>())).Do(_ => length = "12");
        Api.GetSettingDefinitionsAsync(false, Arg.Any<CancellationToken>()).Returns(
        [
            new SettingGroupDto("Security", "Security", [new SettingDefinitionDto(PasswordSettings.RequiredLength, "Minimum password length", null, SettingType.Int, "8", [SettingScope.Global], null)]),
        ]);
        Api.GetSettingsAsync(SettingScope.Global, Arg.Any<CancellationToken>()).Returns([new SettingValueDto(PasswordSettings.RequiredLength, "8", true)]);
        await Services.GetRequiredService<ThemeService>().LoadAsync();
        var settings = Render<SettingsForm>(p => p.Add(f => f.Scope, SettingScope.Global));
        settings.WaitForAssertion(() => SettingsFormTests.Input(settings, "Minimum password length"));
        SettingsFormTests.Input(settings, "Minimum password length").Change("12");
        await settings.InvokeAsync(() => settings.Instance.SaveAsync());
        var user = new UserDetailDto(_bob, "bob@acme.test", "bob@acme.test", null, null, true, true, true, null, null, [], []);
        var dialogs = Render<MudDialogProvider>();
        var panel = Render<UserSignIn>(p => p.Add(s => s.User, user).Add(s => s.CanManage, true));

        _ = panel.Find("[data-testid='set-password']").ClickAsync(new());

        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("At least 12 characters"));
    }

    [Fact]
    public void Users_without_password_get_an_invitation_instead_of_a_reset()
    {
        var user = new UserDetailDto(_bob, "bob@acme.test", "bob@acme.test", null, null, true, true, false, null, null, [], [], HasPassword: false);

        var panel = Render<UserSignIn>(p => p.Add(s => s.User, user).Add(s => s.CanManage, true));

        panel.Find("[data-testid='send-invitation']");
        panel.FindAll("[data-testid='send-reset']").ShouldBeEmpty();
        panel.FindAll("[data-testid='reset-two-factor']").ShouldBeEmpty();
    }

    [Fact]
    public void Admin_columns_show_field_values()
    {
        UserFields.GetAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<UserFieldDefinition>>(
        [
            .. BuiltInUserFields.Defaults(false).Select(f => f.Key == BuiltInUserFields.City ? f with { AdminColumn = true } : f),
            new UserFieldDefinition("company", "Company", UserFieldType.Text) { Source = UserFieldSource.Code, AdminColumn = true },
            new UserFieldDefinition("size", "Size", UserFieldType.Choice) { Source = UserFieldSource.Ui, AdminColumn = true, Choices = [new("l", "Large")] },
        ]));
        _odata.With("Users",
            new UserRow(_bob, "bob@acme.test", "Bob", "Builder", true, null, DateTimeOffset.UtcNow, City: "Hamburg", Properties: """{"company":"Acme","size":"l"}"""));

        var page = Render<Users>();

        page.WaitForAssertion(() => page.Find("[data-column='company']").TextContent.ShouldBe("Acme"));
        page.Find("[data-column='size']").TextContent.ShouldBe("Large");
        page.FindAll("th").Select(h => h.TextContent.Trim()).ShouldContain(h => h.StartsWith("Company", StringComparison.Ordinal));
        page.Markup.ShouldContain("Hamburg");
    }

    [Fact]
    public async Task New_user_dialog_takes_user_fields()
    {
        UserFields.GetAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<UserFieldDefinition>>(
            [.. BuiltInUserFields.Defaults(false), new UserFieldDefinition("company", "Company", UserFieldType.Text) { Source = UserFieldSource.Code }]));
        Api.CreateUserAsync(Arg.Any<CreateUserRequest>(), Arg.Any<CancellationToken>()).Returns(new UserDto(_bob, "bob@acme.test", "bob@acme.test", null, null, true, []));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Users>();

        var creating = page.WaitForElement("[data-testid='create']").ClickAsync(new());
        var company = dialogs.WaitForElement("[data-field='company'] input");
        dialogs.Find("input[type='email']").Change("bob@acme.test");
        await company.InputAsync(new() { Value = "Acme" });
        await dialogs.Find("form").SubmitAsync();
        await creating;

        await Api.Received(1).CreateUserAsync(
            Arg.Is<CreateUserRequest>(r => r.Properties != null && r.Properties["company"]!.GetValue<string>() == "Acme"), Arg.Any<CancellationToken>());
    }
}
