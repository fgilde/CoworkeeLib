using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.OData.Tests;

/// <summary>The user import through the import wizard: create, update by e-mail address or user name, groups and roles, invitations, the rules of the users page.</summary>
public sealed class UserImportTests(ODataApp app) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task New_users_get_no_password_their_groups_and_roles_and_an_invitation()
    {
        var customer = await GroupAsync("Customer A");
        var hamburg = await GroupAsync("Hamburg", customer);
        var sales = await GroupAsync("Sales");
        var editors = await RoleAsync("Editors");

        var job = await ImportAsync("Email;FirstName;LastName;City;Groups;Roles\r\nann@acme.test;Ann;Lee;Bremen;Customer A/Hamburg, Sales;editors\r\n",
            new ImportSettings(["Email", "FirstName", "LastName", "City", "Groups", "Roles"]));

        (job.Created, job.Failed).ShouldBe((1, 0));
        var ann = await UserAsync("ann@acme.test");
        (ann.UserName, ann.FirstName, ann.LastName, ann.City, ann.IsActive, ann.TenantId).ShouldBe(("ann@acme.test", "Ann", "Lee", "Bremen", true, _setup.TenantId));
        ann.PasswordHash.ShouldBeNull();
        (await GroupsOfAsync(ann.Id)).ShouldBe([hamburg, sales], ignoreOrder: true);
        (await RolesOfAsync(ann.Id)).ShouldContain(editors);
        app.Invitations.Sent.ShouldBe(["ann@acme.test"]);
    }

    [Fact]
    public async Task Without_a_mail_server_nobody_is_invited_and_the_wizard_says_so()
    {
        (await TargetAsync()).Hint.ShouldBe("Passwords are not imported. New active users get an invitation mail to choose their password.");
        app.Invitations.CanSend = false;

        (await TargetAsync()).Hint!.ShouldContain("no mail server");
        var job = await ImportAsync("Email;IsActive\r\nbea@acme.test;yes\r\n", new ImportSettings(["Email", "IsActive"]));

        job.Created.ShouldBe(1);
        (await UserAsync("bea@acme.test")).PasswordHash.ShouldBeNull();
        app.Invitations.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Inactive_users_and_dry_runs_send_no_invitation()
    {
        await ImportAsync("Email\r\ndry@acme.test\r\n", new ImportSettings(["Email"], DryRun: true));
        await ImportAsync("Email;IsActive\r\noff@acme.test;no\r\n", new ImportSettings(["Email", "IsActive"]));

        (await UserAsync("off@acme.test")).IsActive.ShouldBeFalse();
        (await app.InDbAsync(_setup.TenantId, db => db.Set<User>().AnyAsync(u => u.Email == "dry@acme.test", Ct))).ShouldBeFalse();
        app.Invitations.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Upsert_by_email_matches_whatever_the_case_keeps_unmapped_values_and_adds_roles()
    {
        var bob = await CreateUserAsync("bob@acme.test", "Bob", "Brown");
        var editors = await RoleAsync("Editors");
        var before = await RolesOfAsync(bob);

        var job = await ImportAsync("Email;FirstName;Roles\r\nBOB@Acme.test;Robert;Editors\r\nnew@acme.test;New;\r\n",
            new ImportSettings(["Email", "FirstName", "Roles"], ImportMode.Upsert, "Email"));

        (job.Created, job.Updated, job.Failed).ShouldBe((1, 1, 0));
        var updated = await UserAsync("bob@acme.test");
        (updated.FirstName, updated.LastName).ShouldBe(("Robert", "Brown"));
        (await RolesOfAsync(bob)).ShouldBe([.. before, editors], ignoreOrder: true);
        app.Invitations.Sent.ShouldBe(["new@acme.test"]);
    }

    [Fact]
    public async Task Update_by_user_name_changes_the_user_but_never_the_email_address()
    {
        var carl = await CreateUserAsync("carl@acme.test", "Carl", null);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{carl}", new UpdateUserRequest("Carl", null, true, UserName: "carl.k"), Ct)).EnsureSuccessStatusCode();

        var job = await ImportAsync("UserName;Email;City;PhoneNumber\r\ncarl.k;carl@acme.test;Hamburg;+49 40 1\r\ncarl.k;other@acme.test;Berlin;\r\n",
            new ImportSettings(["UserName", "Email", "City", "PhoneNumber"], ImportMode.Update, "UserName"));

        (job.Updated, job.Failed).ShouldBe((1, 1));
        var user = await UserAsync("carl@acme.test");
        (user.City, user.PhoneNumber, user.UserName).ShouldBe(("Hamburg", "+49 40 1", "carl.k"));
        (await ErrorsAsync(job)).ShouldContain("e-mail address");
    }

    [Fact]
    public async Task Unknown_and_ambiguous_groups_and_unknown_roles_are_error_rows()
    {
        await GroupAsync("Team", await GroupAsync("North"));
        await GroupAsync("Team", await GroupAsync("South"));

        var job = await ImportAsync("Email;Groups;Roles\r\na@acme.test;Team;\r\nb@acme.test;Nowhere;\r\nc@acme.test;;Ghost\r\nd@acme.test;North/Team;\r\n",
            new ImportSettings(["Email", "Groups", "Roles"]));

        (job.Created, job.Failed).ShouldBe((1, 3));
        var errors = await ErrorsAsync(job);
        errors.ShouldContain("More than one group is named");
        errors.ShouldContain("No group \"\"Nowhere\"\"");
        errors.ShouldContain("No role is named \"\"Ghost\"\"");
        (await app.InDbAsync(_setup.TenantId, db => db.Set<User>().Where(u => u.Email!.Length == 11).Select(u => u.Email).ToListAsync(Ct))).ShouldBe(["d@acme.test"]);
    }

    [Fact]
    public async Task A_user_manager_cannot_hand_out_roles_or_groups_beyond_his_own_permissions()
    {
        var manager = await ManagerAsync();
        await RoleAsync("Auditors", ODataApp.ViewGadgets);
        var admins = await GroupAsync("Admins");
        await GrantGroupAsync(admins, ODataApp.ViewGadgets);

        var job = await ImportAsync("Email;Roles;Groups\r\nx@acme.test;Admin;\r\ny@acme.test;Auditors;\r\nz@acme.test;;Admins\r\nok@acme.test;;\r\n",
            new ImportSettings(["Email", "Roles", "Groups"]), manager);

        (job.Created, job.Failed).ShouldBe((1, 3));
        (await app.InDbAsync(_setup.TenantId, db => db.Set<User>().Where(u => new[] { "x@acme.test", "y@acme.test", "z@acme.test" }.Contains(u.Email!)).CountAsync(Ct))).ShouldBe(0);
        var errors = await ErrorsAsync(job, manager);
        errors.ShouldContain("Only administrators");
        errors.ShouldContain("permissions you hold");
    }

    [Fact]
    public async Task Without_manage_permission_the_import_is_not_offered_and_rows_fail()
    {
        var viewer = await UserWithAsync("viewer@acme.test", IdentityPermissions.Users.View);

        (await viewer.GetFromJsonAsync<List<ImportTargetDto>>("/api/v1/data/imports", Json, Ct))!.ShouldNotContain(t => t.EntitySet == "Users");
        (await viewer.GetFromJsonAsync<List<DataTransferSetDto>>("/api/v1/data/sets", Json, Ct))!.Single(s => s.EntitySet == "Users").CanImport.ShouldBeFalse();
        var job = await ImportAsync("Email\r\nsneak@acme.test\r\n", new ImportSettings(["Email"]), viewer);

        (job.Created, job.Failed).ShouldBe((0, 1));
        (await ErrorsAsync(job, viewer)).ShouldContain(IdentityPermissions.Users.Manage);
    }

    [Fact]
    public async Task A_user_of_another_tenant_is_never_matched_or_changed()
    {
        var other = await app.InDbAsync(null, async db =>
        {
            var tenant = new Tenant { Name = "Other", Identifier = "other" };
            db.Add(tenant);
            db.Add(new User { UserName = "same@x.test", NormalizedUserName = "SAME@X.TEST", Email = "same@x.test", NormalizedEmail = "SAME@X.TEST", FirstName = "Theirs", TenantId = tenant.Id });
            await db.SaveChangesAsync(Ct);
            return tenant.Id;
        });

        var job = await ImportAsync("Email;FirstName\r\nsame@x.test;Mine\r\n", new ImportSettings(["Email", "FirstName"], ImportMode.Upsert, "Email"));

        // not found in this tenant, so a new user, which the address taken in the installation refuses (as the users page does)
        (job.Created, job.Updated, job.Failed).ShouldBe((0, 0, 1));
        var theirs = await app.InDbAsync(other, db => db.Set<User>().SingleAsync(u => u.Email == "same@x.test", Ct));
        (theirs.FirstName, theirs.TenantId).ShouldBe(("Theirs", other));
    }

    [Fact]
    public async Task Undo_deletes_the_users_the_import_created_and_keeps_the_updated_ones()
    {
        await CreateUserAsync("kept@acme.test", "Kept", null);

        var job = await ImportAsync("Email;City\r\nkept@acme.test;Kiel\r\ngone@acme.test;Kiel\r\n", new ImportSettings(["Email", "City"], ImportMode.Upsert, "Email"));
        job.CanUndo.ShouldBeTrue();
        var undone = await (await Admin.PostAsJsonAsync($"/api/v1/data/imports/{job.Id}/undo", new { }, Ct)).Content.ReadFromJsonAsync<DataTransferJobDto>(Json, Ct);

        undone!.Status.ShouldBe(DataTransferStatus.Undone);
        (await app.InDbAsync(_setup.TenantId, db => db.Set<User>().AnyAsync(u => u.Email == "gone@acme.test", Ct))).ShouldBeFalse();
        (await UserAsync("kept@acme.test")).City.ShouldBe("Kiel");
    }

    [Fact]
    public async Task The_sets_list_every_readable_set_with_import_where_allowed()
    {
        var sets = await Admin.GetFromJsonAsync<List<DataTransferSetDto>>("/api/v1/data/sets", Json, Ct);

        var users = sets!.Single(s => s.EntitySet == "Users");
        (users.System, users.CanImport).ShouldBe((true, true));
        users.Fields.ShouldContain("Email");
        users.Fields.ShouldNotContain("PasswordHash");
        sets.Single(s => s.EntitySet == "Roles").CanImport.ShouldBeFalse();
        sets.Single(s => s.EntitySet == "Groups").CanImport.ShouldBeTrue();
        // each with its title: the display name of the registration, else the name in words
        users.Title.ShouldBe("Users");
        sets.Single(s => s.EntitySet == "ApiKeys").Title.ShouldBe("API keys");
    }

    private async Task<ImportTargetDto> TargetAsync() => (await Admin.GetFromJsonAsync<ImportTargetDto>("/api/v1/data/Users/import", Json, Ct))!;

    private async Task<DataTransferJobDto> ImportAsync(string csv, ImportSettings settings, HttpClient? client = null)
    {
        client ??= Admin;
        using var form = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "users.csv" } };
        var upload = await client.PostAsync("/api/v1/data/Users/import/file", form, Ct);
        upload.EnsureSuccessStatusCode();
        var sheet = (await upload.Content.ReadFromJsonAsync<ImportSheetDto>(Json, Ct))!;
        var started = await client.PostAsJsonAsync($"/api/v1/data/imports/{sheet.JobId}/start", settings, Json, Ct);
        started.EnsureSuccessStatusCode();
        return (await started.Content.ReadFromJsonAsync<DataTransferJobDto>(Json, Ct))!;
    }

    private async Task<string> ErrorsAsync(DataTransferJobDto job, HttpClient? client = null) =>
        Encoding.UTF8.GetString(await (client ?? Admin).GetByteArrayAsync($"/api/v1/data/jobs/{job.Id}/file", Ct));

    private Task<User> UserAsync(string email) =>
        app.InDbAsync(_setup.TenantId, db => db.Set<User>().SingleAsync(u => u.Email == email, Ct));

    private Task<List<Guid>> GroupsOfAsync(Guid userId) =>
        app.InDbAsync(_setup.TenantId, db => db.Set<UserGroupMember>().Where(m => m.UserId == userId).Select(m => m.GroupId).ToListAsync(Ct));

    private Task<List<Guid>> RolesOfAsync(Guid userId) =>
        app.InDbAsync(_setup.TenantId, db => db.Set<IdentityUserRole<Guid>>().Where(r => r.UserId == userId).Select(r => r.RoleId).ToListAsync(Ct));

    private async Task<Guid> GroupAsync(string name, Guid? parent = null)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest(name, null, parent), Ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private async Task<Guid> RoleAsync(string name, params string[] permissions)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest(name, null), Ct);
        response.EnsureSuccessStatusCode();
        var role = await response.Content.ReadFromJsonAsync<Guid>(Ct);
        if (permissions.Length > 0)
        {
            (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();
        }

        return role;
    }

    private async Task GrantGroupAsync(Guid group, params string[] permissions) =>
        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Group/{group}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();

    private async Task<Guid> CreateUserAsync(string email, string? firstName, string? lastName)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", firstName, lastName), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!.Id;
    }

    private async Task<HttpClient> UserWithAsync(string email, params string[] permissions)
    {
        var role = await RoleAsync($"Role of {email}", permissions);
        var user = await CreateUserAsync(email, null, null);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{user}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        return app.As(user, _setup.TenantId);
    }

    // may manage users and their groups, but holds no audit permission and is no administrator
    private Task<HttpClient> ManagerAsync() => UserWithAsync("manager@acme.test",
        IdentityPermissions.Users.View, IdentityPermissions.Users.Manage, IdentityPermissions.Groups.View, IdentityPermissions.Groups.ManageMembers, IdentityPermissions.Roles.View);
}
