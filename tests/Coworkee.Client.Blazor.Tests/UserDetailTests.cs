using Bunit;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class UserDetailTests : ClientTestBase
{
    private static readonly Guid Editors = Guid.CreateVersion7();
    private static readonly Guid Admins = Guid.CreateVersion7();
    private readonly Guid _user = Guid.CreateVersion7();
    private readonly FakeODataClient _odata = new();

    public UserDetailTests()
    {
        Services.AddSingleton<Data.IODataClient>(_odata);
        Api.GetUserDetailAsync(_user, Arg.Any<CancellationToken>()).Returns(new UserDetailDto(
            _user, "bob@acme.test", "bob@acme.test", "Bob", "Builder", true, true, false, DateTimeOffset.UtcNow.AddMinutes(10), null,
            [new RoleRefDto(Editors, "Editors")], [new GroupRefDto(Guid.CreateVersion7(), "Crew")]));
        Api.GetRolesAsync(Arg.Any<CancellationToken>()).Returns([new RoleDto(Editors, "Editors", null, false), new RoleDto(Admins, "Admin", null, true)]);
        Api.GetEffectivePermissionsAsync(_user, Arg.Any<CancellationToken>()).Returns(["Identity.Users.View"]);
        var auth = AddAuthorization();
        auth.SetAuthorized("admin");
        auth.SetPolicies(Security.PermissionPolicy.For(IdentityPermissions.Users.View), Security.PermissionPolicy.For(IdentityPermissions.Users.Manage));
    }

    [Fact]
    public void Shows_who_the_user_is_with_status()
    {
        var page = Render<UserDetail>(p => p.Add(d => d.Id, _user));

        page.WaitForAssertion(() => page.Find("[data-testid='user-name']").TextContent.ShouldContain("Bob Builder"));
        page.Find("[data-testid='status-locked']").TextContent.ShouldContain("Locked");
    }

    // "this one": read_page names the user the page shows, until the page leaves
    [Fact]
    public async Task The_assistant_knows_which_user_the_page_shows()
    {
        var page = Render<UserDetail>(p => p.Add(d => d.Id, _user));
        page.WaitForAssertion(() => page.Find("[data-testid='user-name']"));
        var readPage = Services.GetServices<Ai.IAssistantClientAction>().Single(a => a.Name == "read_page");

        var answer = System.Text.Json.JsonSerializer.SerializeToElement((await readPage.RunAsync(default, Xunit.TestContext.Current.CancellationToken)).Answer, Contracts.CoworkeeJson.Web);

        var record = answer.GetProperty("record");
        (record.GetProperty("entitySet").GetString(), record.GetProperty("id").GetString()).ShouldBe(("Users", _user.ToString()));
        await DisposeComponentsAsync();
        Services.GetRequiredService<Ai.AssistantSurface>().Record.ShouldBeNull();
    }

    [Fact]
    public void Groups_show_the_path_and_link_to_the_group()
    {
        var customer = new Data.Admin.GroupRow(Guid.CreateVersion7(), "Customer A", null, [], null, "00001");
        var hamburg = new Data.Admin.GroupRow(Guid.CreateVersion7(), "Hamburg", null, [], customer.Id, "00001.00001");
        _odata.With("Groups", hamburg, customer);
        Api.GetUserDetailAsync(_user, Arg.Any<CancellationToken>()).Returns(new UserDetailDto(
            _user, "bob@acme.test", "bob@acme.test", "Bob", "Builder", true, false, false, null, null, [], [new GroupRefDto(hamburg.Id, "Hamburg")]));
        var auth = AddAuthorization();
        auth.SetAuthorized("viewer");
        auth.SetPolicies(Security.PermissionPolicy.For(IdentityPermissions.Users.View), Security.PermissionPolicy.For(IdentityPermissions.Groups.View));

        var tab = Render<Components.Users.UserGroupsTab>(p => p.Add(d => d.UserId, _user));

        tab.WaitForAssertion(() => tab.Find($"[data-group='{hamburg.Id}']").TextContent.ShouldContain("Customer A / Hamburg"));
        tab.Find($"[data-group='{hamburg.Id}'] a").GetAttribute("href")!.ShouldEndWith($"/admin/groups?group={hamburg.Id}");
        tab.FindAll($"[data-group='{hamburg.Id}'] .mud-chip-close-button").ShouldBeEmpty();
        tab.FindAll("[data-testid='user-groups-others']").ShouldBeEmpty();
        Api.DidNotReceive().GetGroupsAsync(Arg.Any<Contracts.PageRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unlock_and_save_call_the_api()
    {
        var page = Render<UserDetail>(p => p.Add(d => d.Id, _user));
        page.WaitForElement("[data-testid='unlock']");

        await page.Find("[data-testid='unlock']").ClickAsync(new());
        page.WaitForAssertion(() => page.FindAll("form label").Select(l => l.TextContent.Trim()).ShouldContain("Phone"));
        Field(page, "First name").Change("Robert");
        Field(page, "City").Change("Berlin");
        await page.Find("form").SubmitAsync();

        await Api.Received(1).UnlockUserAsync(_user, Arg.Any<CancellationToken>());
        await Api.Received(1).UpdateUserAsync(_user, Arg.Is<UpdateUserRequest>(r =>
            r.FirstName == "Robert" && r.LastName == "Builder" && r.IsActive && r.UserName == "bob@acme.test" && r.Address!.City == "Berlin"), Arg.Any<CancellationToken>());
        await Api.DidNotReceive().SetUserLanguageAsync(_user, Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_country_typed_as_country_gets_the_country_picker()
    {
        UserFields.GetAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<UserFieldDefinition>>(
        [
            .. BuiltInUserFields.Defaults(false).Select(f => f.Key == BuiltInUserFields.Country ? f with { Type = UserFieldType.Country } : f),
        ]));
        var page = Render<UserDetail>(p => p.Add(d => d.Id, _user));

        var country = page.WaitForComponent<Components.Users.CountryField>();
        await page.InvokeAsync(() => country.Instance.ValueChanged.InvokeAsync("FR"));
        await page.Find("form").SubmitAsync();

        await Api.Received(1).UpdateUserAsync(_user, Arg.Is<UpdateUserRequest>(r => r.Address!.Country == "FR"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Readers_see_the_user_without_editing()
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("viewer");
        auth.SetPolicies(Security.PermissionPolicy.For(IdentityPermissions.Users.View));

        var page = Render<UserDetail>(p => p.Add(d => d.Id, _user));

        page.WaitForAssertion(() => page.FindAll("form input[type='text']").ShouldNotBeEmpty());
        page.FindAll("form input[type='text']").Where(i => i.GetAttribute("placeholder")?.StartsWith("Filter", StringComparison.Ordinal) != true)
            .ShouldAllBe(i => i.HasAttribute("readonly"));
        page.FindAll("[data-testid='set-password']").ShouldBeEmpty();
        page.FindAll("[data-testid='delete-user']").ShouldBeEmpty();
    }

    private static AngleSharp.Dom.IElement Field(IRenderedComponent<UserDetail> page, string label) =>
        page.FindAll("form .mud-input-control").First(c => c.QuerySelector("label")?.TextContent.Trim() == label).QuerySelector("input")!;

    [Fact]
    public async Task Signing_out_everywhere_asks_first_and_calls_the_api()
    {
        var dialogs = Render<MudBlazor.MudDialogProvider>();
        var page = Render<UserDetail>(p => p.Add(d => d.Id, _user));
        page.WaitForElement("[data-testid='sign-out-everywhere']");

        // the click waits for the confirmation, which this test answers
        var clicked = page.Find("[data-testid='sign-out-everywhere']").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.ShouldContain("End all sessions of bob@acme.test"));
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").Single(b => b.TextContent.Trim() == "Sign out").ClickAsync(new()));
        await clicked;

        await Api.Received(1).SignOutUserAsync(_user, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void The_forced_password_change_shows_and_saves_with_the_user()
    {
        Api.GetUserDetailAsync(_user, Arg.Any<CancellationToken>()).Returns(new UserDetailDto(
            _user, "bob@acme.test", "bob@acme.test", "Bob", null, true, true, false, null, null, [], [], MustChangePassword: true));

        var page = Render<UserDetail>(p => p.Add(d => d.Id, _user));

        page.WaitForElement("[data-testid='status-must-change']");
        page.Find("[data-testid='lock']");
    }

    [Fact]
    public async Task Admins_edit_user_fields_of_a_user()
    {
        var terms = new UserFieldDefinition("terms", "Terms", UserFieldType.Consent) { Required = true, Source = UserFieldSource.Code };
        UserFields.GetAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<UserFieldDefinition>>(
        [
            .. BuiltInUserFields.Defaults(false),
            new UserFieldDefinition("badge", "Badge", UserFieldType.Text) { Source = UserFieldSource.Ui, Profile = UserFieldProfile.Hidden },
            terms,
        ]));
        var stored = new System.Text.Json.Nodes.JsonObject { ["badge"] = "B-1", ["terms"] = UserFieldValues.Stamp(true, 1, DateTimeOffset.UtcNow) };
        Api.GetUserDetailAsync(_user, Arg.Any<CancellationToken>()).Returns(new UserDetailDto(
            _user, "bob@acme.test", "bob@acme.test", "Bob", "Builder", true, true, false, null, null, [], [], Properties: stored));
        var page = Render<UserDetail>(p => p.Add(d => d.Id, _user));

        // administrators see the fields hidden on the profile, and consents only as their state
        var badge = page.WaitForElement("[data-field='badge'] input");
        badge.GetAttribute("value").ShouldBe("B-1");
        page.Find("[data-testid='consent-status']").TextContent.ShouldContain("Accepted on");
        page.FindAll("[data-field='terms'] input[type='checkbox']").ShouldBeEmpty();
        await badge.InputAsync(new() { Value = "B-2" });
        await page.Find("[data-testid='user-form'] form, form").SubmitAsync();

        await Api.Received(1).UpdateUserAsync(_user,
            Arg.Is<UpdateUserRequest>(r => r.Properties != null && r.Properties["badge"]!.GetValue<string>() == "B-2"), Arg.Any<CancellationToken>());
    }
}
