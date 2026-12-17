using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Data.Admin;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.Tests;

public sealed class RoleDetailTests : ClientTestBase
{
    private readonly Guid _role = Guid.CreateVersion7();
    private readonly FakeODataClient _odata = new();
    private readonly Bunit.TestDoubles.BunitAuthorizationContext _auth;

    public RoleDetailTests()
    {
        Api.GetRolesAsync(Arg.Any<CancellationToken>()).Returns([new RoleDto(_role, "Customer", "Buys things", false)]);
        Api.GetPermissionDefinitionsAsync(Arg.Any<CancellationToken>()).Returns([]);
        Api.GetGrantsAsync(PermissionProviderType.Role, _role, Arg.Any<CancellationToken>()).Returns([]);
        Services.AddSingleton<IODataClient>(_odata);
        _auth = AddAuthorization().SetAuthorized("Ada");
    }

    private static IRenderedComponent<MudTextField<string>> Field(IRenderedComponent<RoleDetail> page, string testId) =>
        page.FindComponents<MudTextField<string>>().Single(f => f.Instance.UserAttributes.TryGetValue("data-testid", out var id) && (string?)id == testId);

    // the permission store and the permission views (policies) both
    private void Grant(params string[] permissions)
    {
        Api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns(permissions);
        _auth.SetPolicies([.. permissions.Select(Security.PermissionPolicy.For)]);
    }

    [Fact]
    public void A_back_button_leads_to_the_roles_list_and_the_save_button_sits_in_the_sticky_bar()
    {
        Grant(IdentityPermissions.Roles.Manage, IdentityPermissions.Permissions.Manage);
        var page = Render<RoleDetail>(p => p.Add(r => r.Id, _role));

        var back = page.WaitForElement("[data-testid='back']");
        back.GetAttribute("href").ShouldEndWith("/admin/roles");
        back.TextContent.ShouldContain("Roles");
        page.WaitForElement(".cw-sticky-actions [data-testid='save-permissions']");
    }

    [Fact]
    public void Managers_offer_a_role_in_the_registration()
    {
        Grant(IdentityPermissions.Roles.Manage);
        var page = Render<RoleDetail>(p => p.Add(r => r.Id, _role));

        page.WaitForElement("input[data-testid='role-registration'], [data-testid='role-registration'] input").Change(true);

        Api.Received().UpdateRoleAsync(_role, new RoleRequest("Customer", "Buys things", true, null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Managers_give_a_role_to_every_new_user_and_keep_the_registration_offer()
    {
        Api.GetRolesAsync(Arg.Any<CancellationToken>()).Returns([new RoleDto(_role, "Customer", "Buys things", false, SelectableForRegistration: true)]);
        Grant(IdentityPermissions.Roles.Manage);
        var page = Render<RoleDetail>(p => p.Add(r => r.Id, _role));

        page.WaitForElement("input[data-testid='role-default'], [data-testid='role-default'] input").Change(true);

        Api.Received().UpdateRoleAsync(_role, new RoleRequest("Customer", "Buys things", null, true), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Managers_rename_a_role_and_change_its_description_in_place_and_the_flags_keep_their_values()
    {
        Grant(IdentityPermissions.Roles.Manage);
        var page = Render<RoleDetail>(p => p.Add(r => r.Id, _role));

        var name = page.WaitForComponents<MudTextField<string>>().Single(f => f.Instance.Value == "Customer");
        await page.InvokeAsync(() => name.Instance.ValueChanged.InvokeAsync(" Buyer "));
        var description = page.FindComponents<MudTextField<string>>().Single(f => f.Instance.Value == "Buys things");
        await page.InvokeAsync(() => description.Instance.ValueChanged.InvokeAsync(""));

        await Api.Received(1).UpdateRoleAsync(_role, new RoleRequest("Buyer", "Buys things"), Arg.Any<CancellationToken>());
        await Api.Received(1).UpdateRoleAsync(_role, new RoleRequest("Buyer", null), Arg.Any<CancellationToken>());
        page.FindAll("[data-testid='role-edit']").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_description_left_while_the_rename_still_runs_keeps_the_new_name()
    {
        Grant(IdentityPermissions.Roles.Manage);
        var rename = new TaskCompletionSource();
        var sent = new List<RoleRequest>();
        Api.UpdateRoleAsync(_role, Arg.Any<RoleRequest>(), Arg.Any<CancellationToken>()).Returns(async call =>
        {
            sent.Add(call.Arg<RoleRequest>());
            if (sent.Count == 1)
            {
                await rename.Task;
            }
        });
        var page = Render<RoleDetail>(p => p.Add(r => r.Id, _role));
        var name = page.WaitForComponents<MudTextField<string>>().Single(f => f.Instance.Value == "Customer");
        var description = page.FindComponents<MudTextField<string>>().Single(f => f.Instance.Value == "Buys things");

        var renaming = page.InvokeAsync(() => name.Instance.ValueChanged.InvokeAsync("Buyer"));
        var describing = page.InvokeAsync(() => description.Instance.ValueChanged.InvokeAsync("Buys more"));
        sent.ShouldBe([new RoleRequest("Buyer", "Buys things")], "the second save waits for the first");
        rename.SetResult();
        await renaming;
        await describing;

        sent.ShouldBe([new RoleRequest("Buyer", "Buys things"), new RoleRequest("Buyer", "Buys more")]);
        page.WaitForAssertion(() => (name.Instance.Value, description.Instance.Value).ShouldBe(("Buyer", "Buys more")));
    }

    [Fact]
    public async Task An_empty_or_unchanged_name_is_not_sent_and_a_refused_name_goes_back()
    {
        Grant(IdentityPermissions.Roles.Manage);
        Api.UpdateRoleAsync(_role, new RoleRequest("Office", "Buys things"), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ApiException(409, "identity.role_name_taken", null, "A role with this name already exists."));
        var snackbars = Render<MudSnackbarProvider>();
        var page = Render<RoleDetail>(p => p.Add(r => r.Id, _role));
        var name = page.WaitForComponents<MudTextField<string>>().Single(f => f.Instance.Value == "Customer");

        await page.InvokeAsync(() => name.Instance.ValueChanged.InvokeAsync("  "));
        await page.InvokeAsync(() => name.Instance.ValueChanged.InvokeAsync("Customer"));
        await page.InvokeAsync(() => name.Instance.ValueChanged.InvokeAsync("Office"));

        await Api.Received(1).UpdateRoleAsync(Arg.Any<Guid>(), Arg.Any<RoleRequest>(), Arg.Any<CancellationToken>());
        snackbars.WaitForAssertion(() => snackbars.Markup.ShouldContain("A role with this name already exists."));
        page.WaitForAssertion(() => name.Instance.Value.ShouldBe("Customer"));
    }

    [Fact]
    public void System_roles_stay_as_they_are_and_a_role_code_finds_by_name_keeps_its_name_but_not_its_description()
    {
        var (system, fixedRole) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        Api.GetRolesAsync(Arg.Any<CancellationToken>()).Returns([new RoleDto(system, "admin", "Everything", true), new RoleDto(fixedRole, "Approvers", "Approve", false, FixedBy: "Workflows")]);
        Api.GetGrantsAsync(Arg.Any<PermissionProviderType>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        Grant(IdentityPermissions.Roles.Manage);

        var admin = Render<RoleDetail>(p => p.Add(r => r.Id, system));
        admin.WaitForElement("[data-testid='role-name-text']").TextContent.ShouldBe("admin");
        admin.FindAll("[data-testid='role-name'], [data-testid='role-description'], [data-testid='role-name-fixed']").ShouldBeEmpty();
        admin.Find("[data-testid='role-description-text']").TextContent.ShouldBe("Everything");

        var approvers = Render<RoleDetail>(p => p.Add(r => r.Id, fixedRole));
        approvers.WaitForElement("[data-testid='role-name-fixed']");
        approvers.FindAll("[data-testid='role-name']").ShouldBeEmpty();
        Field(approvers, "role-description").Instance.Value.ShouldBe("Approve");
    }

    [Fact]
    public void Name_and_description_hug_their_text_so_the_pencil_sits_right_behind_it()
    {
        Grant(IdentityPermissions.Roles.Manage);
        var page = Render<RoleDetail>(p => p.Add(r => r.Id, _role));
        page.WaitForElement("[data-testid='role-name']");

        foreach (var id in new[] { "role-name", "role-description" })
        {
            var field = Field(page, id);
            field.Instance.Sizing.ShouldBe(InputSizing.Auto);
            field.Instance.Adornment.ShouldBe(Adornment.End);
            field.Instance.Style.ShouldContain("width:fit-content");

            // no minimum width: a short name keeps the pencil next to it, an empty field is as wide as its placeholder
            field.Instance.Style.ShouldNotContain("min-width");

            // the textarea itself follows the text (a textarea is 20 columns wide otherwise): the rule of the page reaches it through the class
            page.Find($".cw-role-inline textarea[data-testid='{id}']").ShouldNotBeNull();
        }

        var style = page.Find("style").TextContent;
        style.ShouldContain("@supports (field-sizing: content)");
        style.ShouldContain(".cw-role-inline textarea.mud-input-root { field-sizing: content; height: auto !important;");
    }

    [Fact]
    public void Readers_see_name_and_description_as_text()
    {
        var page = Render<RoleDetail>(p => p.Add(r => r.Id, _role));

        page.WaitForElement("[data-testid='role-name-text']").TextContent.ShouldBe("Customer");
        page.FindAll("[data-testid='role-name'], [data-testid='role-description'], [data-testid='role-registration']").ShouldBeEmpty();
        page.Find("[data-testid='role-description-text']").TextContent.ShouldBe("Buys things");
    }

    [Fact]
    public void A_change_in_another_session_shows_the_new_name()
    {
        Grant(IdentityPermissions.Roles.Manage);
        var page = Render<RoleDetail>(p => p.Add(r => r.Id, _role));
        page.WaitForComponents<MudTextField<string>>().ShouldContain(f => f.Instance.Value == "Customer");
        Api.GetRolesAsync(Arg.Any<CancellationToken>()).Returns([new RoleDto(_role, "Buyer", "Buys more", false)]);

        Services.GetRequiredService<FakeRealtimeConnection>().Push(RealtimeTopics.Entity("Role", _role), RealtimeEventTypes.EntityChanged,
            new EntityChangedPayload("Role", _role.ToString(), EntityChangedPayload.Updated, ["Name", "Description"]));

        page.WaitForAssertion(() => (Field(page, "role-name").Instance.Value, Field(page, "role-description").Instance.Value).ShouldBe(("Buyer", "Buys more")));
    }

    [Fact]
    public void A_link_with_tab_data_filters_opens_that_tab()
    {
        Api.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns([DataFilterPermissions.ManageRoles]);
        Api.GetDataFiltersAsync(Arg.Any<string?>(), Arg.Any<DataFilterLayer?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns([]);
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo($"/admin/roles/{_role}?tab=data-filters");

        var page = Render<RoleDetail>(p => p.Add(r => r.Id, _role));

        page.WaitForAssertion(() => page.Find(".mud-tab.mud-tab-active").TextContent.Trim().ShouldBe("Data filters"));
    }

    private readonly Guid _desk = Guid.CreateVersion7();

    private RoleUserRow Bob => new(Guid.Parse("01a2838c-0000-7000-8000-000000000001"), "bob@acme.test", "Bob", "Clerk", true, [new(_role)], []);

    private RoleUserRow Cy => new(Guid.Parse("01a2838c-0000-7000-8000-000000000002"), "cy@acme.test", "Cy", "Member", true, [], [new(_desk)]);

    private IRenderedComponent<RoleDetail> RenderUsersTab(List<string?> filters)
    {
        _odata.Queried += (_, q) => filters.Add(q.Filter);
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo($"/admin/roles/{_role}?tab=users");
        return Render<RoleDetail>(p => p.Add(r => r.Id, _role));
    }

    [Fact]
    public async Task The_users_tab_lists_direct_users_to_remove_and_members_of_groups_with_the_role_as_given_through_their_group()
    {
        Grant(IdentityPermissions.Users.View, IdentityPermissions.Users.Manage, IdentityPermissions.Groups.View);
        _odata.With("Groups", new GroupRow(_desk, "Desk", null, [new GroupRoleRow(_role)])).With("Users", Bob, Cy);
        var filters = new List<string?>();
        var selects = new List<string?>();
        _odata.Queried += (_, q) => selects.Add(q.Select);
        var page = RenderUsersTab(filters);

        page.WaitForElement("[data-role-user='cy@acme.test']");
        // the set returns the roles and memberships of a user only when they are selected
        selects.ShouldContain("Id,Email,FirstName,LastName,IsActive,Roles,Groups");
        page.Find(".mud-tab.mud-tab-active").TextContent.Trim().ShouldBe("Users");
        page.Find("[data-testid='role-user-source-bob@acme.test']").TextContent.Trim().ShouldBe("directly");
        page.Find("[data-testid='role-user-source-cy@acme.test']").TextContent.Trim().ShouldBe("via group Desk");
        page.FindAll("[data-testid='remove-role-user-cy@acme.test']").ShouldBeEmpty();
        page.Find("[data-testid='locked-role-user-cy@acme.test']");
        // the column sits at the right edge of the page: below the icon a tooltip is squeezed against the edge, so both open to the left
        page.FindComponents<MudTooltip>().Where(t => t.Instance.Text is { } text && (text.StartsWith("Remove from role") || text.StartsWith("The user has the role through a group")))
            .Select(t => t.Instance.Placement).ShouldBe([Placement.Left, Placement.Left]);
        filters.ShouldContain($"Roles/any(r: r/RoleId eq {_role}) or Groups/any(m: m/GroupId in ({_desk}))");

        await page.InvokeAsync(() => page.Find("[data-testid='remove-role-user-bob@acme.test']").ClickAsync(new()));

        await Api.Received(1).RemoveUserRoleAsync(Bob.Id, _role, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Users_are_added_one_request_each_and_a_refused_one_does_not_stop_the_others()
    {
        Grant(IdentityPermissions.Users.View, IdentityPermissions.Users.Manage);
        _odata.With("Users", Bob, Cy);
        Api.GetUserNamesAsync(default!, default).ReturnsForAnyArgs(call => call.Arg<IReadOnlyList<Guid>>().ToDictionary(id => id, id => id == Bob.Id ? "Bob Clerk" : "Cy Member"));
        Api.AddUserRoleAsync(Bob.Id, _role, Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(403, "identity.account_restricted", null, "Not this one."));
        Render<MudPopoverProvider>();
        var dialogs = Render<MudDialogProvider>();
        var snackbars = Render<MudSnackbarProvider>();
        var filters = new List<string?>();
        var page = RenderUsersTab(filters);
        page.WaitForElement("[data-role-user='bob@acme.test']");

        var adding = page.Find("[data-testid='create']").ClickAsync(new());
        dialogs.WaitForElement("[data-testid='choose-bob@acme.test']");
        dialogs.Find("input[data-testid='choose-bob@acme.test'], [data-testid='choose-bob@acme.test'] input").Change(true);
        dialogs.Find("input[data-testid='choose-cy@acme.test'], [data-testid='choose-cy@acme.test'] input").Change(true);
        dialogs.WaitForAssertion(() => dialogs.Find("[data-testid='add-users-ok']").TextContent.Trim().ShouldBe("Add (2)"));
        await dialogs.InvokeAsync(() => dialogs.Find("[data-testid='add-users-ok']").ClickAsync(new()));
        await adding;

        await Api.Received(1).AddUserRoleAsync(Bob.Id, _role, Arg.Any<CancellationToken>());
        await Api.Received(1).AddUserRoleAsync(Cy.Id, _role, Arg.Any<CancellationToken>());
        snackbars.WaitForAssertion(() => snackbars.Markup.ShouldContain("Not this one."));
        snackbars.Markup.ShouldContain("Users added: 1");
        filters.ShouldContain($"not Roles/any(r: r/RoleId eq {_role})");
    }

    [Fact]
    public void Without_Users_Manage_the_tab_only_reads_and_without_Groups_View_it_says_that_it_lists_direct_users_only()
    {
        Grant(IdentityPermissions.Users.View);
        _odata.With("Groups", new GroupRow(_desk, "Desk", null, [new GroupRoleRow(_role)])).With("Users", Bob);
        var filters = new List<string?>();
        var page = RenderUsersTab(filters);

        page.WaitForElement("[data-role-user='bob@acme.test']");
        page.Find("[data-testid='role-users-direct-only']");
        page.FindAll("[data-testid='create'], [data-testid^='remove-role-user-'], [data-testid^='locked-role-user-']").ShouldBeEmpty();
        filters.ShouldContain($"Roles/any(r: r/RoleId eq {_role})");
        filters.ShouldNotContain(f => f != null && f.Contains("Groups/any"));
    }

    [Fact]
    public void Without_Users_View_there_is_no_users_tab()
    {
        Grant(IdentityPermissions.Roles.Manage);
        var page = Render<RoleDetail>(p => p.Add(r => r.Id, _role));

        page.WaitForElement("[data-testid='role-tabs']");
        page.FindAll(".mud-tab").Select(t => t.TextContent.Trim()).ShouldBe(["Permissions"]);
    }

    [Fact]
    public void A_group_that_gets_the_role_in_another_session_brings_its_members_into_the_table()
    {
        Grant(IdentityPermissions.Users.View, IdentityPermissions.Groups.View);
        _odata.With("Users", Bob);
        var filters = new List<string?>();
        var page = RenderUsersTab(filters);
        page.WaitForElement("[data-role-user='bob@acme.test']");
        filters.ShouldNotContain(f => f != null && f.Contains("Groups/any"));
        _odata.With("Groups", new GroupRow(_desk, "Desk", null, [new GroupRoleRow(_role)])).With("Users", Bob, Cy);

        Services.GetRequiredService<FakeRealtimeConnection>().Push(RealtimeTopics.TenantPermissions);

        page.WaitForAssertion(() => page.Find("[data-testid='role-user-source-cy@acme.test']").TextContent.Trim().ShouldBe("via group Desk"));
        filters.ShouldContain($"Roles/any(r: r/RoleId eq {_role}) or Groups/any(m: m/GroupId in ({_desk}))");
    }
}
