using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Coworkee.Application.Messaging;
using Coworkee.Contracts;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users;
using Coworkee.Identity.Users.Fields;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.Tests;

/// <summary>User field values in the admin requests, the own profile, the import and the personal data.</summary>
public sealed class UserFieldValueTests(IdentityApp app) : IAsyncLifetime
{
    private const string Users = "/api/v1/identity/users";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        await app.ResetAllAsync();
        Code.Fields.Clear();
        Code.BuiltIns.Clear();
        new UserFieldsBuilder(Code)
            .Text("company", "Company").MaxLength(20).Required()
            .Text("badge", "Badge").Profile(UserFieldProfile.ReadOnly)
            .Text("secret", "Secret").Profile(UserFieldProfile.Hidden)
            .Consent("terms", "Terms", version: 2).Required()
            .Consent("news", "News");
        await ClearCacheAsync();
        _setup = await app.SetupAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Code.Fields.Clear();
        Code.BuiltIns.Clear();
        await ClearCacheAsync();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private UserFieldOptions Code => app.App.Services.GetRequiredService<IOptionsMonitor<UserFieldOptions>>().CurrentValue;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private Task ClearCacheAsync() => app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct).AsTask();

    private async Task<Guid> CreateAsync(string email, JsonObject? properties = null)
    {
        var response = await Admin.PostAsJsonAsync(Users, new CreateUserRequest(email, null, "Eve", "Smith", Properties: properties), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!.Id;
    }

    private Task<HttpResponseMessage> UpdateAsync(Guid id, JsonObject? properties) =>
        Admin.PutAsJsonAsync($"{Users}/{id}", new UpdateUserRequest("Eve", "Smith", true, Properties: properties), Ct);

    private Task<HttpResponseMessage> SaveProfileAsync(Guid id, JsonObject? properties, string? phone = null) =>
        app.As(id, _setup.TenantId).PutAsJsonAsync("/api/v1/identity/me", new UpdateProfileRequest("Eve", "Smith", phone, Properties: properties), Ct);

    private Task<string?> StoredAsync(Guid id) =>
        app.InDbAsync(null, db => db.Set<User>().IgnoreQueryFilters().Where(u => u.Id == id).Select(u => u.Properties).SingleAsync(Ct));

    private Task SetStoredAsync(Guid id, string json) => app.InDbAsync(null, async db =>
    {
        var user = await db.Set<User>().IgnoreQueryFilters().SingleAsync(u => u.Id == id, Ct);
        user.Properties = json;
        return 0;
    });

    private async Task<Result<Guid>> ImportAsync(ImportUser command)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(command, Ct);
    }

    private static JsonObject Values(string json) => JsonNode.Parse(json)!.AsObject();

    // the validation answer: field name to messages
    private static async Task<Dictionary<string, string[]>> ErrorsAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors").Deserialize<Dictionary<string, string[]>>()!;
    }

    [Fact]
    public async Task Admins_set_values_and_see_them_in_the_dto()
    {
        var id = await CreateAsync("eve@acme.test");

        (await UpdateAsync(id, Values("""{"company":"Acme"}"""))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var detail = (await Admin.GetFromJsonAsync<UserDetailDto>($"{Users}/{id}", Ct))!;
        detail.Properties!["company"]!.GetValue<string>().ShouldBe("Acme");
        var list = (await Admin.GetFromJsonAsync<PagedResult<UserDto>>($"{Users}?page=1&pageSize=50", Ct))!;
        list.Items.Single(u => u.Id == id).Properties!["company"]!.GetValue<string>().ShouldBe("Acme");
        (await StoredAsync(id)).ShouldBe("""{"company":"Acme"}""");
    }

    [Fact]
    public async Task Saving_without_fields_leaves_properties_null()
    {
        var id = await CreateAsync("eve@acme.test");
        (await StoredAsync(id)).ShouldBeNull();

        (await UpdateAsync(id, null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await StoredAsync(id)).ShouldBeNull();

        (await SaveProfileAsync(id, null, "+49 1")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await StoredAsync(id)).ShouldBeNull();

        (await ImportAsync(new ImportUser(id, new UserImportRow("eve@acme.test", FirstName: "Eve")))).IsSuccess.ShouldBeTrue();
        (await StoredAsync(id)).ShouldBeNull();
        var imported = await ImportAsync(new ImportUser(null, new UserImportRow("zoe@acme.test", FirstName: "Zoe")));
        (await StoredAsync(imported.Value)).ShouldBeNull();

        // an empty object stores nothing either
        (await UpdateAsync(id, [])).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await StoredAsync(id)).ShouldBeNull();
    }

    [Fact]
    public async Task Consents_come_only_from_the_user_and_are_stamped_by_the_server()
    {
        var id = await CreateAsync("eve@acme.test");

        (await ErrorsAsync(await UpdateAsync(id, Values("""{"terms":true}""")))).Keys.ShouldBe(["Properties.terms"]);
        var imported = await ImportAsync(new ImportUser(id, new UserImportRow("eve@acme.test", Properties: Values("""{"terms":true}"""))));
        imported.Error!.Kind.ShouldBe(ErrorKind.Validation);
        (await StoredAsync(id)).ShouldBeNull();

        // the date and the version are the server's
        var invented = await SaveProfileAsync(id, Values("""{"terms":{"accepted":true,"at":"2000-01-01T00:00:00Z","version":99}}"""));
        (await ErrorsAsync(invented)).Keys.ShouldBe(["Properties.terms"]);

        (await SaveProfileAsync(id, Values("""{"terms":true}"""))).StatusCode.ShouldBe(HttpStatusCode.OK);
        var consent = UserFieldValues.Consent(UserFieldValues.Parse(await StoredAsync(id))["terms"])!;
        (consent.Accepted, consent.Version).ShouldBe((true, 2));
        consent.At.ShouldBe(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));

        // saving again keeps the date
        (await SaveProfileAsync(id, Values("""{"terms":true}"""))).StatusCode.ShouldBe(HttpStatusCode.OK);
        UserFieldValues.Consent(UserFieldValues.Parse(await StoredAsync(id))["terms"])!.At.ShouldBe(consent.At);

        var refused = await ErrorsAsync(await SaveProfileAsync(id, Values("""{"terms":false}""")));
        refused["Properties.terms"].ShouldBe(["Accept \"Terms\" to continue."]);

        (await SaveProfileAsync(id, Values("""{"news":false}"""))).StatusCode.ShouldBe(HttpStatusCode.OK);
        UserFieldValues.Consent(UserFieldValues.Parse(await StoredAsync(id))["news"])!.Accepted.ShouldBeFalse();
    }

    [Fact]
    public async Task The_own_profile_hides_and_locks_what_the_definition_says()
    {
        var id = await CreateAsync("eve@acme.test", Values("""{"company":"Acme","badge":"B-1","secret":"s"}"""));

        var profile = (await app.As(id, _setup.TenantId).GetFromJsonAsync<ProfileDto>("/api/v1/identity/me", Ct))!;
        profile.Properties!.Select(p => p.Key).Order().ShouldBe(["badge", "company"]);

        (await SaveProfileAsync(id, Values("""{"badge":"B-2"}"""))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await SaveProfileAsync(id, Values("""{"badge":"B-1"}"""))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SaveProfileAsync(id, Values("""{"secret":"t"}"""))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ErrorsAsync(await SaveProfileAsync(id, Values("""{"company":null}""")))).Keys.ShouldBe(["Properties.company"]);
        (await StoredAsync(id)).ShouldBe("""{"company":"Acme","badge":"B-1","secret":"s"}""");
    }

    [Fact]
    public async Task Case_variants_of_a_key_never_reach_the_field()
    {
        var id = await CreateAsync("eve@acme.test", Values("""{"badge":"B-1","secret":"s"}"""));

        var forged = await SaveProfileAsync(id, Values("""{"TERMS":{"accepted":true,"at":"2000-01-01T00:00:00Z","version":99}}"""));
        (await ErrorsAsync(forged)).Keys.ShouldBe(["Properties.TERMS"]);
        (await ErrorsAsync(await SaveProfileAsync(id, Values("""{"BADGE":"B-2"}""")))).Keys.ShouldBe(["Properties.BADGE"]);
        (await ErrorsAsync(await SaveProfileAsync(id, Values("""{"Secret":"t"}""")))).Keys.ShouldBe(["Properties.Secret"]);
        (await ErrorsAsync(await UpdateAsync(id, Values("""{"Terms":true}""")))).Keys.ShouldBe(["Properties.Terms"]);
        (await ErrorsAsync(await UpdateAsync(id, Values("""{"COMPANY":"way too long for twenty"}""")))).Keys.ShouldBe(["Properties.COMPANY"]);

        (await StoredAsync(id)).ShouldBe("""{"badge":"B-1","secret":"s"}""");
    }

    [Fact]
    public async Task A_read_only_built_in_keeps_its_value_on_the_own_profile()
    {
        new UserFieldsBuilder(Code).BuiltIn(BuiltInUserFields.LastName).Profile(UserFieldProfile.ReadOnly);
        await ClearCacheAsync();
        var id = await CreateAsync("eve@acme.test");

        // named after the request property, like the length rules
        (await ErrorsAsync(await app.As(id, _setup.TenantId).PutAsJsonAsync("/api/v1/identity/me", new UpdateProfileRequest("Eva", "Other", null), Ct)))
            .Keys.ShouldBe(["Profile.LastName"]);
        (await app.As(id, _setup.TenantId).PutAsJsonAsync("/api/v1/identity/me", new UpdateProfileRequest("Eva", "Smith", null), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var names = await app.InDbAsync(null, db => db.Set<User>().IgnoreQueryFilters().Where(u => u.Id == id).Select(u => new { u.FirstName, u.LastName }).SingleAsync(Ct));
        (names.FirstName, names.LastName).ShouldBe(("Eva", "Smith"));
    }

    [Fact]
    public async Task A_country_typed_as_country_takes_a_code_from_admins_and_imports_once_changed()
    {
        new UserFieldsBuilder(Code).BuiltIn(BuiltInUserFields.Country).Type(UserFieldType.Country);
        await ClearCacheAsync();
        var id = await CreateAsync("eve@acme.test");
        await app.InDbAsync(null, async db =>
        {
            (await db.Set<User>().IgnoreQueryFilters().SingleAsync(u => u.Id == id, Ct)).Country = "Germany";
            return 0;
        });
        Task<HttpResponseMessage> UpdateCountryAsync(string country) =>
            Admin.PutAsJsonAsync($"{Users}/{id}", new UpdateUserRequest("Eve", "Smith", true, Address: new PostalAddress(null, null, null, country)), Ct);
        Task<Result<Guid>> ImportCountryAsync(string country) => ImportAsync(new ImportUser(id, new UserImportRow("eve@acme.test", FirstName: "Eve", LastName: "Smith", Country: country)));

        // a stored value that no longer fits stays as long as it is not changed
        (await UpdateCountryAsync("Germany")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ImportCountryAsync("Germany")).IsSuccess.ShouldBeTrue();

        (await ErrorsAsync(await UpdateCountryAsync("France"))).Keys.ShouldBe(["User.Address.Country"]);
        (await ImportCountryAsync("France")).Error!.Details!.Keys.ShouldBe(["Row.Country"]);
        (await UpdateCountryAsync("FR")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ImportCountryAsync("DE")).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Unknown_and_outdated_values_survive_a_save()
    {
        var id = await CreateAsync("eve@acme.test");
        await SetStoredAsync(id, """{"old":"x","company":"way too long for twenty"}""");

        (await SaveProfileAsync(id, null, "+49 2")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await StoredAsync(id)).ShouldBe("""{"old":"x","company":"way too long for twenty"}""");

        // the profile page sends back what it got
        var profile = (await app.As(id, _setup.TenantId).GetFromJsonAsync<ProfileDto>("/api/v1/identity/me", Ct))!;
        profile.Properties!.ContainsKey("old").ShouldBeFalse();
        (await SaveProfileAsync(id, profile.Properties, "+49 3")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await UpdateAsync(id, Values("""{"old":"x"}"""))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await StoredAsync(id)).ShouldBe("""{"old":"x","company":"way too long for twenty"}""");
    }

    [Fact]
    public async Task The_personal_data_export_contains_the_values()
    {
        var id = await CreateAsync("eve@acme.test", Values("""{"company":"Acme"}"""));

        var export = await app.As(id, _setup.TenantId).GetFromJsonAsync<JsonElement>("/api/v1/identity/me/personal-data", Ct);

        export.GetProperty("profile").GetProperty("properties").GetProperty("company").GetString().ShouldBe("Acme");
    }

    [Fact]
    public async Task Admin_values_are_checked_by_type()
    {
        var id = await CreateAsync("eve@acme.test");

        foreach (var json in new[] { """{"company":5}""", """{"company":"way too long for twenty"}""", """{"nope":"x"}""" })
        {
            (await UpdateAsync(id, Values(json))).StatusCode.ShouldBe(HttpStatusCode.BadRequest, json);
        }

        (await Admin.PostAsJsonAsync(Users, new CreateUserRequest("zoe@acme.test", null, null, null, Properties: Values("""{"company":5}""")), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await StoredAsync(id)).ShouldBeNull();
    }

    [Fact]
    public async Task An_over_long_built_in_gets_its_length_message_once()
    {
        var id = await CreateAsync("eve@acme.test");
        var name = new string('x', 101);

        var admin = await ErrorsAsync(await Admin.PutAsJsonAsync($"{Users}/{id}", new UpdateUserRequest(name, "Smith", true), Ct));
        admin["User.FirstName"].ShouldBe(["First name has at most 100 characters."]);

        var profile = await ErrorsAsync(await app.As(id, _setup.TenantId).PutAsJsonAsync("/api/v1/identity/me", new UpdateProfileRequest(name, "Smith", null), Ct));
        profile["Profile.FirstName"].ShouldBe(["First name has at most 100 characters."]);

        var imported = await ImportAsync(new ImportUser(id, new UserImportRow("eve@acme.test", FirstName: name, LastName: "Smith")));
        imported.Error!.Details!["Row.FirstName"].ShouldBe(["First name has at most 100 characters."]);

        // the column still guards a value the rules let pass: here the code allows more than the column holds
        new UserFieldsBuilder(Code).BuiltIn(BuiltInUserFields.LastName).MaxLength(500);
        await ClearCacheAsync();
        (await ErrorsAsync(await Admin.PutAsJsonAsync($"{Users}/{id}", new UpdateUserRequest("Eve", name, true), Ct)))["User.LastName"].Length.ShouldBe(1);
    }
}
