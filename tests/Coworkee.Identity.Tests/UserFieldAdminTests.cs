using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Coworkee.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.Tests;

/// <summary>The admin API of the user field definitions: system tenant, Settings.Manage, differences only for code fields.</summary>
public sealed class UserFieldAdminTests(IdentityApp app) : IAsyncLifetime
{
    private const string Api = "/api/v1/identity/user-fields";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        await app.ResetAllAsync();
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(UserFieldCatalog.CacheTag);
        Code.Fields.Clear();
        new UserFieldsBuilder(Code).Text("department", "Department").Claim("department");
        _setup = await app.SetupAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Code.Fields.Clear();
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(UserFieldCatalog.CacheTag);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private UserFieldOptions Code => app.App.Services.GetRequiredService<IOptionsMonitor<UserFieldOptions>>().CurrentValue;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private static UserFieldRequest Request(string key, string label = "Company", UserFieldType type = UserFieldType.Text) =>
        new(key, label, type, null, null, false, null, null, null, null, UserFieldRegistration.Optional, UserFieldStep.Profile, UserFieldProfile.Editable, false, null, null);

    private async Task<UserFieldAdminDto> CreateAsync(UserFieldRequest request)
    {
        var response = await Admin.PostAsJsonAsync(Api, request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<UserFieldAdminDto>(CoworkeeJson.Web, Ct))!;
    }

    private async Task<UserFieldAdminDto[]> AdminListAsync() => (await Admin.GetFromJsonAsync<UserFieldAdminDto[]>(Api + "/admin", CoworkeeJson.Web, Ct))!;

    private Task<UserField?> RowAsync(string key) => app.InDbAsync(null, db => db.Set<UserField>().AsNoTracking().SingleOrDefaultAsync(f => f.Key == key, Ct));

    [Fact]
    public async Task Everyone_reads_the_active_fields()
    {
        await CreateAsync(Request("company"));
        var user = await CreateUserAsync(_setup.TenantId, "eve@acme.test");

        var fields = (await app.As(user, _setup.TenantId).GetFromJsonAsync<UserFieldDefinition[]>(Api, CoworkeeJson.Web, Ct))!;

        fields.Select(f => f.Key).ShouldContain("company");
        fields.Select(f => f.Key).ShouldContain("department");
        fields.Select(f => f.Key).ShouldContain(BuiltInUserFields.FirstName);
        (await app.As(user, _setup.TenantId).GetAsync(Api + "/admin", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_new_field_without_an_order_goes_to_the_end()
    {
        await CreateAsync(Request("company"));
        var created = await CreateAsync(Request("seatPreference", "Seat preference"));

        var list = await AdminListAsync();
        created.Field.Order.ShouldBeGreaterThan(list.Where(f => f.Field.Key != "seatPreference").Max(f => f.Field.Order));
        list.OrderBy(f => f.Field.Order).Last().Field.Key.ShouldBe("seatPreference");
    }

    [Fact]
    public async Task A_new_field_is_listed_at_once_and_its_key_is_unique()
    {
        var created = await CreateAsync(Request("company") with { Type = UserFieldType.Choice, Choices = [new("a", "A")], Required = true });

        created.Field.Source.ShouldBe(UserFieldSource.Ui);
        created.Field.Registration.ShouldBe(UserFieldRegistration.Required);
        created.Default.ShouldBeNull();
        (await AdminListAsync()).Select(f => f.Field.Key).ShouldContain("company");
        foreach (var key in new[] { "Company", "firstName", "department" })
        {
            var taken = await Admin.PostAsJsonAsync(Api, Request(key), Ct);
            if (key == "Company")
            {
                // camelCase is the rule, so the clash with another case is refused by the key rule
                taken.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
                continue;
            }

            taken.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await taken.Content.ReadAsStringAsync(Ct)).ShouldContain("user_fields.key_taken");
        }

        (await Admin.PostAsJsonAsync(Api, Request("email"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_consent_asked_only_on_registration_is_stored_and_changed()
    {
        var created = await CreateAsync(Request("terms", "I agree to the terms.", UserFieldType.Consent) with { Required = true, AskExistingUsers = false });
        created.Field.AskExistingUsers.ShouldBeFalse();
        (await RowAsync("terms"))!.AskExistingUsers.ShouldBe(false);

        var changed = await Admin.PutAsJsonAsync($"{Api}/terms", Request("terms", "I agree to the terms.", UserFieldType.Consent) with { Required = true }, Ct);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        (await RowAsync("terms"))!.AskExistingUsers.ShouldBe(true);
    }

    [Fact]
    public async Task Code_fields_store_only_what_differs_and_reset_returns_to_the_code()
    {
        var department = (await AdminListAsync()).Single(f => f.Field.Key == "department");
        department.Default!.Source.ShouldBe(UserFieldSource.Code);

        var changed = await Admin.PutAsJsonAsync($"{Api}/department", Request("department", "Firm") with
        {
            Order = department.Field.Order, Claim = "department", MaxLength = 5,
        }, Ct);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));

        var dto = (await changed.Content.ReadFromJsonAsync<UserFieldAdminDto>(CoworkeeJson.Web, Ct))!;
        (dto.Field.Label, dto.Field.Type, dto.Field.Registration).ShouldBe(("Firm", UserFieldType.Text, UserFieldRegistration.Optional));
        dto.Overridden.ShouldBe(["Label", "Registration"]);
        var row = (await RowAsync("department"))!;
        (row.Label, row.Order, row.Claim, row.Type, row.MaxLength).ShouldBe(("Firm", null, null, null, null));

        (await Admin.DeleteAsync($"{Api}/department/override", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RowAsync("department")).ShouldBeNull();
        (await AdminListAsync()).Single(f => f.Field.Key == "department").Field.Label.ShouldBe("Department");

        // a value equal to the code's again leaves no row behind
        await Admin.PutAsJsonAsync($"{Api}/department", Request("department", "Department") with { Claim = "department", Registration = UserFieldRegistration.Hidden }, Ct);
        (await RowAsync("department")).ShouldBeNull();
        // an empty claim takes the code's claim away
        await Admin.PutAsJsonAsync($"{Api}/department", Request("department", "Department") with { Registration = UserFieldRegistration.Hidden }, Ct);
        (await RowAsync("department"))!.Claim.ShouldBe("");
        (await AdminListAsync()).Single(f => f.Field.Key == "department").Field.Claim.ShouldBeNull();
    }

    [Fact]
    public async Task Key_and_type_of_a_ui_field_cannot_change()
    {
        await CreateAsync(Request("company"));

        (await Admin.PutAsJsonAsync($"{Api}/company", Request("company") with { Type = UserFieldType.Number }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PutAsJsonAsync($"{Api}/company", Request("firm"), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var renamed = await Admin.PutAsJsonAsync($"{Api}/company", Request("company", "Firm") with { Description = "Where you work" }, Ct);
        renamed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RowAsync("company"))!.Description.ShouldBe("Where you work");
    }

    [Fact]
    public async Task Archiving_keeps_values_and_deleting_them_frees_the_key()
    {
        await CreateAsync(Request("company"));
        var user = await CreateUserAsync(_setup.TenantId, "eve@acme.test", """{"company":"Acme","other":"x"}""");
        var unrelated = await CreateUserAsync(_setup.TenantId, "zoe@acme.test", """{"meta":{"company":"nested"}}""");

        (await Admin.DeleteAsync($"{Api}/company/values", Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Admin.PostAsync($"{Api}/company/archive", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Admin.GetFromJsonAsync<UserFieldDefinition[]>(Api, CoworkeeJson.Web, Ct))!.Select(f => f.Key).ShouldNotContain("company");
        (await PropertiesAsync(user)).ShouldBe("""{"company":"Acme","other":"x"}""");
        (await AdminListAsync()).Single(f => f.Field.Key == "company").Archived.ShouldBeTrue();

        (await Admin.PostAsync($"{Api}/company/restore", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Admin.GetFromJsonAsync<UserFieldDefinition[]>(Api, CoworkeeJson.Web, Ct))!.Select(f => f.Key).ShouldContain("company");
        await Admin.PostAsync($"{Api}/company/archive", null, Ct);

        var deleted = await Admin.DeleteAsync($"{Api}/company/values", Ct);
        deleted.StatusCode.ShouldBe(HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync(Ct));
        (await deleted.Content.ReadFromJsonAsync<int>(Ct)).ShouldBe(1);
        (await PropertiesAsync(user)).ShouldBe("""{"other":"x"}""");
        (await PropertiesAsync(unrelated)).ShouldBe("""{"meta":{"company":"nested"}}""");
        (await RowAsync("company")).ShouldBeNull();
        await CreateAsync(Request("company"));
        (await app.InDbAsync(null, db => db.Set<AuditEntry>().CountAsync(a => a.EntityId == user.ToString(), Ct))).ShouldBeGreaterThan(0);
        (await Admin.PostAsync($"{Api}/department/archive", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Reordering_changes_the_order()
    {
        await CreateAsync(Request("company"));

        (await Admin.PutAsJsonAsync($"{Api}/order", new UserFieldOrderRequest(["company", "department", BuiltInUserFields.FirstName]), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var fields = (await AdminListAsync()).ToDictionary(f => f.Field.Key, f => f.Field.Order);
        (fields["company"], fields["department"], fields[BuiltInUserFields.FirstName]).ShouldBe((0, 10, 20));
        (await RowAsync(BuiltInUserFields.FirstName))!.Order.ShouldBe(20);
        (await Admin.PutAsJsonAsync($"{Api}/order", new UserFieldOrderRequest(["nope"]), Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_override_of_a_field_the_code_no_longer_has_never_blocks_its_key()
    {
        Task AddOrphanAsync() => app.InDbAsync(null, db =>
        {
            db.Add(new UserField { Key = "legacy", Source = UserFieldSource.Code, Label = "Old label" });
            return db.SaveChangesAsync(Ct);
        });
        var user = await CreateUserAsync(_setup.TenantId, "eve@acme.test", """{"legacy":"x","company":"Acme"}""");

        await AddOrphanAsync();
        (await Admin.DeleteAsync($"{Api}/legacy/override", Ct)).IsSuccessStatusCode.ShouldBeTrue();
        (await RowAsync("legacy")).ShouldBeNull();

        await AddOrphanAsync();
        var deleted = await Admin.DeleteAsync($"{Api}/legacy/values", Ct);
        deleted.IsSuccessStatusCode.ShouldBeTrue(await deleted.Content.ReadAsStringAsync(Ct));
        (await RowAsync("legacy")).ShouldBeNull();
        (await PropertiesAsync(user)).ShouldBe("""{"company":"Acme"}""");

        await AddOrphanAsync();
        (await CreateAsync(Request("legacy", "Legacy"))).Field.Label.ShouldBe("Legacy");
        (await RowAsync("legacy"))!.Source.ShouldBe(UserFieldSource.Ui);
    }

    [Theory]
    [InlineData("/terms", true)]
    [InlineData("https://acme.test/terms", true)]
    [InlineData("//evil.test", false)]
    [InlineData("/\\evil.test", false)]
    [InlineData("http://acme.test/terms", false)]
    public async Task Links_stay_in_the_app_or_use_https(string link, bool valid) =>
        (await Admin.PostAsJsonAsync(Api, Request("terms", "Terms", UserFieldType.Consent) with { Link = link, Version = 1 }, Ct)).StatusCode
            .ShouldBe(valid ? HttpStatusCode.OK : HttpStatusCode.BadRequest);

    [Fact]
    public async Task Claims_must_be_free_and_not_reserved()
    {
        (await Admin.PostAsJsonAsync(Api, Request("company") with { Claim = "email" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PostAsJsonAsync(Api, Request("company") with { Claim = "department" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CreateAsync(Request("company") with { Claim = "company" })).Field.Claim.ShouldBe("company");
    }

    [Fact]
    public async Task Tenant_admins_and_users_without_the_permission_are_refused()
    {
        var (tenant, tenantAdmin) = await app.InDbAsync(null, db =>
        {
            var tenant = new Tenant { Name = "Other", Identifier = "other" };
            var user = new User { UserName = "manager@other.test", Email = "manager@other.test", TenantId = tenant.Id };
            db.AddRange(tenant, user, new PermissionGrant { Name = SettingsPermissions.Manage, ProviderType = PermissionProviderType.User, ProviderKey = user.Id, TenantId = tenant.Id });
            return Task.FromResult((tenant.Id, user.Id));
        });

        var refused = await app.As(tenantAdmin, tenant).GetAsync(Api + "/admin", Ct);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await refused.Content.ReadAsStringAsync(Ct)).ShouldContain("auth.forbidden");
        (await app.As(tenantAdmin, tenant).PostAsJsonAsync(Api, Request("company"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var plain = await CreateUserAsync(_setup.TenantId, "bob@acme.test");
        (await app.As(plain, _setup.TenantId).PostAsJsonAsync(Api, Request("company"), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await RowAsync("company")).ShouldBeNull();
    }

    private Task<Guid> CreateUserAsync(Guid tenantId, string email, string? properties = null) => app.InDbAsync(tenantId, db =>
    {
        var user = new User { UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email, NormalizedEmail = email.ToUpperInvariant(), TenantId = tenantId, Properties = properties };
        db.Add(user);
        return Task.FromResult(user.Id);
    });

    private Task<string?> PropertiesAsync(Guid userId) =>
        app.InDbAsync(null, db => db.Set<User>().IgnoreQueryFilters().Where(u => u.Id == userId).Select(u => u.Properties).SingleAsync(Ct));
}
