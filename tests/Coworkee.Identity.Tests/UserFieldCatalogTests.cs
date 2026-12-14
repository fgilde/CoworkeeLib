using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Domain;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.Tests;

/// <summary>The table <c>cw.UserFields</c>, <c>User.Properties</c> and the catalog that merges the fields with a 15-second cache.</summary>
public sealed class UserFieldCatalogTests(IdentityApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        await app.ResetAllAsync();
        await Cache.RemoveByTagAsync(UserFieldCatalog.CacheTag);
        _setup = await app.SetupAsync();
    }

    public async ValueTask DisposeAsync() => await Cache.RemoveByTagAsync(UserFieldCatalog.CacheTag);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HybridCache Cache => app.App.Services.GetRequiredService<HybridCache>();

    private UserFieldCatalog Catalog => app.App.Services.GetRequiredService<UserFieldCatalog>();

    private static UserField Company(string label = "Company") => new()
    {
        Key = "company", Source = UserFieldSource.Ui, Type = UserFieldType.Text, Label = label, Registration = UserFieldRegistration.Optional,
        Choices = [new("a", "A")],
    };

    [Fact]
    public async Task Storing_keeps_only_the_exact_keys_of_fields()
    {
        await app.InDbAsync(null, async db =>
        {
            db.Add(Company());
            return await db.SaveChangesAsync(Ct);
        });
        await Cache.RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct);
        await using var scope = app.App.Services.CreateAsyncScope();
        var validation = scope.ServiceProvider.GetRequiredService<UserFieldValidation>();
        var incoming = new System.Text.Json.Nodes.JsonObject { ["company"] = "a", ["Company"] = "b", ["unknown"] = "c", ["legacy"] = "new" };

        var stored = await validation.ApplyAsync("""{"legacy":"old"}""", incoming, UserFieldEditor.Admin, Ct);

        System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(stored!), System.Text.Json.Nodes.JsonNode.Parse("""{"legacy":"old","company":"a"}"""))
            .ShouldBeTrue(stored);
    }

    [Fact]
    public async Task A_saved_row_reaches_the_catalog_at_once()
    {
        (await Catalog.GetAsync(Ct)).Find("company").ShouldBeNull();

        await app.InDbAsync(null, async db =>
        {
            db.Add(Company());
            return await db.SaveChangesAsync(Ct);
        });

        var company = (await Catalog.GetAsync(Ct)).Find("company").ShouldNotBeNull();
        company.Label.ShouldBe("Company");
        company.Choices.ShouldBe([new UserFieldChoice("a", "A")]);
    }

    [Fact]
    public async Task A_row_written_elsewhere_shows_after_the_cache_drops()
    {
        await app.InDbAsync(null, async db =>
        {
            db.Add(Company());
            return await db.SaveChangesAsync(Ct);
        });
        (await Catalog.GetAsync(Ct)).Find("company")!.Label.ShouldBe("Company");

        // past the change tracker, like another instance without Redis
        await app.InDbAsync(null, db => db.Set<UserField>().Where(f => f.Key == "company").ExecuteUpdateAsync(s => s.SetProperty(f => f.Label, "Firm"), Ct));

        (await Catalog.GetAsync(Ct)).Find("company")!.Label.ShouldBe("Company");
        await Cache.RemoveByTagAsync(UserFieldCatalog.CacheTag, Ct);
        (await Catalog.GetAsync(Ct)).Find("company")!.Label.ShouldBe("Firm");
    }

    [Fact]
    public async Task Require_address_is_read_on_every_call()
    {
        var registration = app.App.Services.GetRequiredService<IOptionsMonitor<RegistrationOptions>>().CurrentValue;
        var before = registration.RequireAddress;
        try
        {
            registration.RequireAddress = false;
            (await Catalog.GetAsync(Ct)).Find("street")!.Registration.ShouldBe(UserFieldRegistration.Hidden);
            registration.RequireAddress = true;
            (await Catalog.GetAsync(Ct)).Find("street")!.Registration.ShouldBe(UserFieldRegistration.Required);
        }
        finally
        {
            registration.RequireAddress = before;
        }
    }

    [Fact]
    public void A_change_publishes_to_every_client()
    {
        new UserFieldTopics().TopicsFor(new UserField()).ShouldBe([SettingTopics.Global]);
        new UserFieldTopics().TopicsFor(new User()).ShouldBeEmpty();
        app.App.Services.GetServices<IRealtimeTopicMapper>().ShouldContain(m => m is UserFieldTopics);
        typeof(UserField).GetCustomAttributes(typeof(RealtimeAttribute), false).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task User_properties_round_trip_and_stay_null_by_default()
    {
        (await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest("eve@acme.test", "Passw0rd!x", "Eve", null), Ct)).EnsureSuccessStatusCode();

        (await PropertiesAsync("eve@acme.test")).ShouldBeNull();
        await app.InDbAsync(_setup.TenantId, async db =>
        {
            (await db.Set<User>().SingleAsync(u => u.Email == "eve@acme.test", Ct)).Properties = """{"company":"Acme"}""";
            return await db.SaveChangesAsync(Ct);
        });
        (await PropertiesAsync("eve@acme.test")).ShouldBe("""{"company":"Acme"}""");
    }

    [Fact]
    public async Task The_users_set_exposes_the_properties()
    {
        var response = await Admin.GetAsync("/odata/Users?$select=Email,Properties", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var users = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("value");
        users.EnumerateArray().Select(u => u.TryGetProperty("Properties", out var _)).ShouldAllBe(found => found);
    }

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private Task<string?> PropertiesAsync(string email) =>
        app.InDbAsync(_setup.TenantId, db => db.Set<User>().Where(u => u.Email == email).Select(u => u.Properties).SingleAsync(Ct));
}
