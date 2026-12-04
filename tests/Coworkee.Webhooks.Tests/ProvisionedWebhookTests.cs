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

    private ProvisionedWebhook Webhook(string secret = Secret, params string[] events) =>
        new() { Url = Url, Events = events.Length == 0 ? ["gadgets.created"] : [.. events], Secret = secret, OwnerEmail = "admin@acme.test" };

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

    [Theory]
    [InlineData("nobody@acme.test", Secret, "gadgets.created")]
    [InlineData("admin@acme.test", "short", "gadgets.created")]
    [InlineData("admin@acme.test", Secret, null)]
    public async Task Without_owner_secret_or_events_nothing_is_provisioned(string owner, string secret, string? events)
    {
        await SeedAsync(new ProvisionedWebhook { Url = Url, OwnerEmail = owner, Secret = secret, Events = events is null ? [] : [events] });

        (await WebhooksAsync()).ShouldBeEmpty();
    }

}
