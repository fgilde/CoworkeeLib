using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Mailing;
using Coworkee.Contracts.Realtime;
using Coworkee.Mailing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace Coworkee.Notifications.Tests;

/// <summary>The mail log follows live: a retry reaches every open log of the organisation through type:OutgoingMail, which needs Mail.Log.View.</summary>
public sealed class MailLogRealtimeTests(NotificationApp app) : IAsyncLifetime
{
    private static readonly string Topic = RealtimeTopics.Type(nameof(OutgoingMail));
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task A_retry_sends_the_change_of_the_mail_to_the_open_mail_log()
    {
        var id = await app.InDbAsync(_setup.TenantId, async db =>
        {
            var mail = OutgoingMail.Queue("ada@acme.test", new RenderedMail("Hi", "<p>hi</p>"), "Test.Hello", _setup.TenantId, DateTimeOffset.UtcNow);
            mail.ClearDomainEvents();
            (mail.Status, mail.Attempts, mail.LastError) = (OutgoingMailStatus.Failed, 3, "Connection refused");
            db.Add(mail);
            await db.SaveChangesAsync(Ct);
            return mail.Id;
        });
        var (connection, events) = await app.ConnectAsync(_setup.AdminUserId, _setup.TenantId);
        await using var _ = connection;
        await connection.InvokeAsync(RealtimeHubMethods.Subscribe, Topic, Ct);

        (await Admin.PostAsJsonAsync("/api/v1/mail/outgoing/retry", new RetryOutgoingMailsRequest([id]), Ct)).EnsureSuccessStatusCode();

        var change = (await NextAsync(events, e => e.Topic == Topic && e.Type == RealtimeEventTypes.EntityChanged)).Payload.Deserialize<EntityChangedPayload>(JsonSerializerOptions.Web)!;
        (change.EntityType, change.EntityId, change.Action).ShouldBe((nameof(OutgoingMail), id.ToString(), EntityChangedPayload.Updated));
        change.ChangedProperties.ShouldContain(nameof(OutgoingMail.Status));
    }

    [Fact]
    public async Task Users_without_the_log_permission_cannot_follow_it()
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest("bob@acme.test", "Passw0rd!x", null, null), Ct);
        var bob = (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!;
        var (connection, _) = await app.ConnectAsync(bob.Id, _setup.TenantId);
        await using var __ = connection;

        await Should.ThrowAsync<HubException>(() => connection.InvokeAsync(RealtimeHubMethods.Subscribe, Topic, Ct));
    }

    private static async Task<RealtimeEnvelope> NextAsync(ConcurrentQueue<RealtimeEnvelope> events, Func<RealtimeEnvelope, bool> match)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            if (events.FirstOrDefault(match) is { } found)
            {
                return found;
            }

            await Task.Delay(100, Ct);
        }

        throw new TimeoutException("No matching realtime event.");
    }
}
