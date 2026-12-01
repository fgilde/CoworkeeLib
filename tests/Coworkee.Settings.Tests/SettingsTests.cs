using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Settings.Tests;

public sealed class SettingsTests(SettingsApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task Default_applies_without_values() =>
        (await ClientValuesAsync(Admin))["Test.Text"].ShouldBe("fallback");

    [Fact]
    public async Task Tenant_overrides_global_and_user_overrides_tenant()
    {
        await PutAsync(Admin, "global", "Test.Text", "g");
        await PutAsync(Admin, "tenant", "Test.Text", "t");
        await PutAsync(Admin, "user", "Test.Text", "u");
        (await ClientValuesAsync(Admin))["Test.Text"].ShouldBe("u");

        await PutAsync(Admin, "user", "Test.Text", null);

        (await ClientValuesAsync(Admin))["Test.Text"].ShouldBe("t");
    }

    [Fact]
    public async Task Scope_read_returns_the_value_of_exactly_that_scope_else_the_default()
    {
        await PutAsync(Admin, "global", "Test.Text", "g");

        async Task<string?> ReadAsync(SettingScope scope, bool storedOnly = false) => await app.AsActorAsync(_setup.AdminUserId, _setup.TenantId,
            sp => sp.GetRequiredService<ISettingProvider>().GetForScopeAsync("Test.Text", scope, storedOnly, Ct));

        (await ReadAsync(SettingScope.Tenant)).ShouldBe("fallback");
        (await ReadAsync(SettingScope.Tenant, storedOnly: true)).ShouldBeNull();
        await PutAsync(Admin, "tenant", "Test.Text", "t");
        (await ReadAsync(SettingScope.Tenant)).ShouldBe("t");
        (await ReadAsync(SettingScope.Tenant, storedOnly: true)).ShouldBe("t");
        (await ReadAsync(SettingScope.Global)).ShouldBe("g");
    }

    [Fact]
    public async Task Other_tenant_does_not_see_tenant_value()
    {
        await PutAsync(Admin, "global", "Test.Text", "g");
        await PutAsync(Admin, "tenant", "Test.Text", "t");

        (await ClientValuesAsync(app.As(Guid.CreateVersion7(), Guid.CreateVersion7())))["Test.Text"].ShouldBe("g");
    }

    [Fact]
    public async Task User_cannot_set_global_only_setting() =>
        (await SendAsync(Admin, "user", "Test.GlobalOnly", "1")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

    [Fact]
    public async Task Unknown_setting_is_rejected() =>
        (await SendAsync(Admin, "global", "Nope", "x")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

    [Fact]
    public async Task Int_setting_rejects_non_numbers() =>
        (await SendAsync(Admin, "global", "Test.GlobalOnly", "abc")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

    [Fact]
    public async Task Without_manage_permission_global_is_forbidden()
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest("bob@acme.test", "Passw0rd!x", null, null), Ct);
        var bob = (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!;

        (await SendAsync(app.As(bob.Id, _setup.TenantId), "global", "Test.Text", "x")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_of_another_tenant_cannot_touch_global_settings_but_owns_its_tenant()
    {
        var (user, tenant) = await app.CreateTenantAdminAsync();
        var other = app.As(user, tenant);

        (await SendAsync(other, "global", "Test.Text", "x")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await other.GetAsync("/api/v1/settings/global", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(other, "tenant", "Test.Text", "mine")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Setup_applies_settings_from_the_request()
    {
        var setup = await app.SetupAsync(new Dictionary<string, string?> { ["Test.GlobalOnly"] = "9", ["Test.Secret"] = "smtp-pass" });

        (await app.AsActorAsync(setup.AdminUserId, setup.TenantId, sp => sp.GetRequiredService<ISettingProvider>().GetAsync<int>("Test.GlobalOnly", Ct))).ShouldBe(9);
        (await app.AsActorAsync(setup.AdminUserId, setup.TenantId, sp => sp.GetRequiredService<ISettingProvider>().GetAsync("Test.Secret", Ct))).ShouldBe("smtp-pass");
    }

    [Fact]
    public async Task Invalid_setup_setting_rejects_the_whole_setup()
    {
        await app.ResetAsync();
        app.App.Services.GetRequiredService<Coworkee.Identity.Setup.SystemStateCache>().Reset();

        var response = await app.App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", null, null, new Dictionary<string, string?> { ["Test.GlobalOnly"] = "abc" }), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await app.App.GetTestClient().GetFromJsonAsync<SetupStatusDto>("/api/v1/setup/status", Ct))!.IsInitialized.ShouldBeFalse();
        (await app.InDbAsync(db => db.Set<Coworkee.Identity.Domain.Tenant>().CountAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task Configured_default_overrides_definition_default() =>
        (await app.AsActorAsync(_setup.AdminUserId, _setup.TenantId, sp => sp.GetRequiredService<ISettingProvider>().GetAsync<int>("Test.Configured", Ct))).ShouldBe(7);

    [Fact]
    public async Task Secret_is_never_returned_in_plain_text()
    {
        await PutAsync(Admin, "global", "Test.Secret", "p@ss-word");

        var json = await Admin.GetStringAsync("/api/v1/settings/global", Ct);

        json.ShouldNotContain("p@ss-word");
        var secret = (await Admin.GetFromJsonAsync<SettingValueDto[]>("/api/v1/settings/global", Ct))!.Single(v => v.Name == "Test.Secret");
        secret.HasValue.ShouldBeTrue();
        secret.Value.ShouldBeNull();
    }

    [Fact]
    public async Task Secret_is_stored_encrypted_and_masked_in_audit()
    {
        await PutAsync(Admin, "global", "Test.Secret", "p@ss-word");

        var stored = await app.InDbAsync(db => db.Set<SettingValue>().Where(v => v.Name == "Test.Secret").Select(v => v.Value).SingleAsync(Ct));
        stored.ShouldNotBeNullOrEmpty();
        stored.ShouldNotContain("p@ss-word");
        var audited = await app.InDbAsync(db => db.Set<AuditEntry>().Where(e => e.EntityType == nameof(SettingValue)).ToListAsync(Ct));
        audited.ShouldNotBeEmpty();
        audited.SelectMany(e => e.Changes).ShouldAllBe(c => c.NewValue != "p@ss-word" && c.NewValue != stored);
    }

    [Fact]
    public async Task Provider_decrypts_secret()
    {
        await PutAsync(Admin, "global", "Test.Secret", "p@ss-word");

        (await app.AsActorAsync(_setup.AdminUserId, _setup.TenantId, sp => sp.GetRequiredService<ISettingProvider>().GetAsync("Test.Secret", Ct))).ShouldBe("p@ss-word");
    }

    [Fact]
    public async Task Secret_is_not_exposed_to_client()
    {
        await PutAsync(Admin, "global", "Test.Secret", "p@ss-word");

        (await ClientValuesAsync(Admin)).ShouldNotContainKey("Test.Secret");
    }

    [Fact]
    public async Task Definitions_are_grouped() =>
        (await Admin.GetFromJsonAsync<SettingGroupDto[]>("/api/v1/settings/definitions", Ct))!
            .Single(g => g.Name == "Test").Settings.Select(s => s.Name).ShouldContain("Test.Secret");

    [Fact]
    public async Task Definitions_carry_the_page_a_group_is_edited_on() =>
        (await Admin.GetFromJsonAsync<SettingGroupDto[]>("/api/v1/settings/definitions", Ct))!
            .Single(g => g.Name == "Test").Page.ShouldBe("/admin/test-settings");

    [Fact]
    public async Task Definitions_carry_the_setting_another_one_depends_on()
    {
        var condition = (await Admin.GetFromJsonAsync<SettingGroupDto[]>("/api/v1/settings/definitions", Ct))!
            .SelectMany(g => g.Settings).Single(s => s.Name == FilePickerSettings.GoogleDriveClientId).EnabledWhen!;

        condition.Setting.ShouldBe(FilePickerSettings.GoogleDriveEnabled);
        condition.Values.ShouldBe(["true"]);
    }

    [Fact]
    public async Task User_definitions_list_only_user_scoped_settings() =>
        (await Admin.GetFromJsonAsync<SettingGroupDto[]>("/api/v1/settings/definitions/user", Ct))!
            .SelectMany(g => g.Settings).Select(s => s.Name).ShouldBe(["Test.Text", TableSettings.Views, TableSettings.DefaultPageMode, TableSettings.ClientEntityModes, TableSettings.ReportViews], ignoreOrder: true);

    [Fact]
    public async Task Users_keep_their_table_views_in_a_user_setting()
    {
        await PutAsync(Admin, "user", TableSettings.Views, """{"Products":[]}""");

        (await Admin.GetFromJsonAsync<SettingValueDto[]>("/api/v1/settings/user", Ct))!
            .Single(v => v.Name == TableSettings.Views).Value.ShouldBe("""{"Products":[]}""");
    }

    [Fact]
    public async Task Cloud_file_picker_ids_reach_the_client_from_configuration_and_the_system_settings()
    {
        await PutAsync(Admin, "global", FilePickerSettings.OneDriveClientId, "onedrive-client");

        var values = await ClientValuesAsync(Admin);

        values[FilePickerSettings.GoogleDriveClientId].ShouldBe("google-from-config");
        values[FilePickerSettings.OneDriveClientId].ShouldBe("onedrive-client");
        values[FilePickerSettings.DropboxEnabled].ShouldBe("true");
    }

    [Fact]
    public async Task The_table_page_mode_reaches_the_client_and_a_user_overrides_the_system()
    {
        (await ClientValuesAsync(Admin))[TableSettings.DefaultPageMode].ShouldBe(TableSettings.Pager);

        await PutAsync(Admin, "global", TableSettings.DefaultPageMode, TableSettings.EndlessScroll);
        (await ClientValuesAsync(Admin))[TableSettings.DefaultPageMode].ShouldBe(TableSettings.EndlessScroll);

        await PutAsync(Admin, "user", TableSettings.DefaultPageMode, TableSettings.Pager);
        (await ClientValuesAsync(Admin))[TableSettings.DefaultPageMode].ShouldBe(TableSettings.Pager);
        await PutAsync(Admin, "user", TableSettings.DefaultPageMode, null);
        await PutAsync(Admin, "global", TableSettings.DefaultPageMode, null);
    }

    [Fact]
    public async Task The_header_reaches_the_client_and_only_the_system_sets_it()
    {
        const string header = """[{"id":"rtl","placement":"Hidden"}]""";
        await PutAsync(Admin, "global", HeaderSettings.Items, header);

        (await ClientValuesAsync(Admin))[HeaderSettings.Items].ShouldBe(header);
        var groups = (await Admin.GetFromJsonAsync<List<SettingGroupDto>>("/api/v1/settings/definitions", Ct))!;
        groups.Single(g => g.Settings.Any(s => s.Name == HeaderSettings.Items)).Page.ShouldBe("/admin/header");
        (await SendAsync(Admin, "tenant", HeaderSettings.Items, header)).IsSuccessStatusCode.ShouldBeFalse();
        await PutAsync(Admin, "global", HeaderSettings.Items, null);
    }

    [Fact]
    public async Task The_navigation_reaches_the_client_and_only_the_system_sets_it()
    {
        const string navigation = """[{"key":"/dash","hidden":true}]""";
        await PutAsync(Admin, "global", NavigationSettings.Items, navigation);

        (await ClientValuesAsync(Admin))[NavigationSettings.Items].ShouldBe(navigation);
        var groups = (await Admin.GetFromJsonAsync<List<SettingGroupDto>>("/api/v1/settings/definitions", Ct))!;
        groups.Single(g => g.Settings.Any(s => s.Name == NavigationSettings.Items)).Page.ShouldBe("/admin/navigation");
        (await SendAsync(Admin, "tenant", NavigationSettings.Items, navigation)).IsSuccessStatusCode.ShouldBeFalse();
        await PutAsync(Admin, "global", NavigationSettings.Items, null);
    }

    [Fact]
    public async Task The_dialog_options_reach_the_client_and_only_the_system_sets_them()
    {
        const string dialogs = """{"Small":{"maxWidth":"Large"}}""";
        await PutAsync(Admin, "global", DialogSettings.Options, dialogs);

        (await ClientValuesAsync(Admin))[DialogSettings.Options].ShouldBe(dialogs);
        var groups = (await Admin.GetFromJsonAsync<List<SettingGroupDto>>("/api/v1/settings/definitions", Ct))!;
        groups.Single(g => g.Settings.Any(s => s.Name == DialogSettings.Options)).Page.ShouldBe("/admin/dialog-options");
        (await SendAsync(Admin, "tenant", DialogSettings.Options, dialogs)).IsSuccessStatusCode.ShouldBeFalse();
        await PutAsync(Admin, "global", DialogSettings.Options, null);
    }

    private static async Task<Dictionary<string, string?>> ClientValuesAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<Dictionary<string, string?>>("/api/v1/settings/client", Ct))!;

    private static async Task PutAsync(HttpClient client, string scope, string name, string? value) =>
        (await SendAsync(client, scope, name, value)).EnsureSuccessStatusCode();

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string scope, string name, string? value) =>
        client.PutAsJsonAsync($"/api/v1/settings/{scope}", new SetSettingsRequest(new Dictionary<string, string?> { [name] = value }), Ct);
}
