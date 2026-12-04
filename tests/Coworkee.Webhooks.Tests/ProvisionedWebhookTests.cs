using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Application.Setup;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Webhooks;
using Coworkee.Core.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks.Tests;

/// <summary>Coworkee:Webhooks:Provisioned: endpoints the app host provisions (its n8n while developing), kept by the migrations for their owner.</summary>
public sealed class ProvisionedWebhookTests(WebhooksApp app) : IAsyncLifetime
{
    private const string Secret = "whsec_MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private string Url => app.ReceiverUrl + "?source=n8n";

    private ProvisionedWebhook Webhook(string secret = Secret, params string[] events) => WebhookTo(Url, secret, events);

    private static ProvisionedWebhook WebhookTo(string url, string secret = Secret, params string[] events) =>
        new() { Url = url, Events = events.Length == 0 ? ["gadgets.created"] : [.. events], Secret = secret, Owner = "admin@acme.test" };

    // the seed with the options of the test, the app's other services as they are, saved like the migrations save it
    private async Task SeedAsync(ProvisionedWebhook webhook)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var scope = app.App.Services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<WebhookOptions>>().Value.Copy();
        options.Provisioned = new() { ["n8n-sample"] = webhook };
        await ActivatorUtilities.CreateInstance<ProvisionedWebhooksSeed>(scope.ServiceProvider, Options.Create(options)).SeedAsync(new SeedContext(null, true, false), Ct);
        await scope.ServiceProvider.GetRequiredService<WebhooksTestDbContext>().SaveChangesAsync(Ct);
    }

    private async Task<WebhookSubscriptionDto[]> WebhooksAsync() => (await Admin.GetFromJsonAsync<WebhookSubscriptionDto[]>("/api/v1/webhooks", Ct))!;

    [Fact]
    public async Task The_endpoint_lands_in_the_tenant_of_its_owner_and_receives_signed_events()
    {
        await SeedAsync(Webhook());

        var endpoint = (await WebhooksAsync()).ShouldHaveSingleItem();
        endpoint.Url.ShouldBe(Url);
        endpoint.Events.ShouldBe(["gadgets.created"]);
        var stored = await app.WithDbAsync(null, _setup.TenantId, db => db.Set<WebhookSubscription>().IgnoreQueryFilters().AsNoTracking().SingleAsync(Ct));
        (stored.TenantId, stored.OwnerId).ShouldBe((_setup.TenantId, _setup.AdminUserId));
        stored.ProtectedSecret.ShouldNotContain(Secret[6..]);

        await app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, db =>
        {
            db.Add(new Gadget { Name = "Lamp", Price = 10, Cost = 3, TenantId = _setup.TenantId });
            return db.SaveChangesAsync(Ct);
        });
        await app.SettleAsync();

        var received = app.Received.ShouldHaveSingleItem();
        WebhookSignature.Verify(Secret, received.Headers["webhook-id"], received.Headers["webhook-timestamp"], received.Body, received.Headers["webhook-signature"],
            app.Clock.GetUtcNow(), TimeSpan.FromMinutes(5)).ShouldBeTrue();
        JsonDocument.Parse(received.Body).RootElement.GetProperty("type").GetString().ShouldBe("gadgets.created");
    }

    [Fact]
    public async Task Every_run_keeps_one_endpoint_with_the_events_and_secret_of_the_configuration_and_leaves_it_off_when_switched_off()
    {
        await SeedAsync(Webhook());
        var id = (await WebhooksAsync()).Single().Id;
        await app.WithDbAsync(null, _setup.TenantId, db =>
            db.Set<WebhookSubscription>().IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(w => w.IsActive, false), Ct));

        const string rotated = "a-new-secret-of-enough-length";
        await SeedAsync(Webhook(rotated, "gadgets.created", "gadgets.updated"));

        var endpoint = (await WebhooksAsync()).ShouldHaveSingleItem();
        endpoint.Id.ShouldBe(id);
        endpoint.Events.ShouldBe(["gadgets.created", "gadgets.updated"]);
        endpoint.IsActive.ShouldBeFalse();
        (await Admin.GetFromJsonAsync<WebhookSecretDto>($"/api/v1/webhooks/{id}/secret", Ct))!.Secret.ShouldBe(rotated);
    }

    [Fact]
    public async Task A_new_port_of_the_receiver_updates_the_endpoint_and_duplicates_of_earlier_starts_go()
    {
        var port = new Uri(app.ReceiverUrl).Port;
        string On(int p) => new UriBuilder(app.ReceiverUrl) { Port = p, Query = "source=n8n" }.Uri.ToString();
        await SeedAsync(WebhookTo(On(port + 1)));
        // an endpoint an earlier version added for another start
        await app.WithDbAsync(null, _setup.TenantId, db =>
        {
            db.Add(new WebhookSubscription { TenantId = _setup.TenantId, Url = On(port + 2), ProtectedSecret = "x", OwnerId = _setup.AdminUserId, Description = "n8n-sample (provisioned)" });
            return db.SaveChangesAsync(Ct);
        });

        // the proxy got the receiver's port on this start
        await SeedAsync(WebhookTo(Url));

        var endpoint = (await WebhooksAsync()).ShouldHaveSingleItem();
        endpoint.Url.ShouldBe(Url);
        endpoint.Description.ShouldBe("n8n-sample (provisioned)");
    }

    [Fact]
    public async Task An_owner_outside_the_system_organisation_is_not_taken()
    {
        await app.WithDbAsync(null, _setup.TenantId, async db =>
        {
            var tenant = new Coworkee.Identity.Domain.Tenant { Name = "Initech", Identifier = "initech" };
            db.Add(tenant);
            db.Add(new Coworkee.Identity.Domain.User { TenantId = tenant.Id, UserName = "boss@initech.test", NormalizedUserName = "BOSS@INITECH.TEST", Email = "admin@acme.test", NormalizedEmail = "ADMIN@ACME.TEST" });
            return await db.SaveChangesAsync(Ct);
        });

        await SeedAsync(new ProvisionedWebhook { Url = Url, Owner = "boss@initech.test", Secret = Secret, Events = ["gadgets.created"] });

        (await app.WithDbAsync(null, _setup.TenantId, db => db.Set<WebhookSubscription>().IgnoreQueryFilters().CountAsync(Ct))).ShouldBe(0);
    }

    [Theory]
    [InlineData("nobody@acme.test", Secret, "gadgets.created")]
    [InlineData("admin@acme.test", "short", "gadgets.created")]
    [InlineData("admin@acme.test", Secret, null)]
    public async Task Without_owner_secret_or_events_nothing_is_provisioned(string owner, string secret, string? events)
    {
        await SeedAsync(new ProvisionedWebhook { Url = Url, Owner = owner, Secret = secret, Events = events is null ? [] : [events] });

        (await WebhooksAsync()).ShouldBeEmpty();
    }

}
