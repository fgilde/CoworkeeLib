using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Notifications;
using Coworkee.Contracts.Workflows;
using Coworkee.Infrastructure.Outbox;
using Coworkee.Realtime.Watch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Workflows.Elsa.Tests;

/// <summary>Signals of the app start and resume workflows; rows of watched external sets start "Entity changed"; the notification type of workflows.</summary>
public sealed class ElsaSignalTests(ElsaApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_signal_starts_a_workflow_which_then_waits_for_the_signal_of_its_own_entity()
    {
        var reviewer = await ReviewerAsync();
        var (mine, other) = (Guid.NewGuid(), Guid.NewGuid());

        var (otherTenant, otherUser) = await app.OtherTenantAsync();

        await app.SignalAsync(_setup.AdminUserId, _setup.TenantId, "document.sent", mine, new { Pages = 3 });
        await app.SignalAsync(_setup.AdminUserId, _setup.TenantId, "document.reviewed", other);
        // the same entity id from another organisation does not reach this organisation's instance
        await app.SignalAsync(otherUser, otherTenant, "document.reviewed", mine);

        (await TitlesAsync(reviewer)).ShouldBe(["A document was sent"]);

        await app.SignalAsync(_setup.AdminUserId, _setup.TenantId, "document.reviewed", mine);

        (await TitlesAsync(reviewer)).Order().ShouldBe(["A document was sent", "The sent document was reviewed"]);
    }

    [Fact]
    public async Task A_signal_nobody_waits_for_is_handled_without_error()
    {
        await app.SignalAsync(_setup.AdminUserId, _setup.TenantId, "nobody.listens", Guid.NewGuid());

        var failed = await app.InDbAsync(null, null, db => db.Set<OutboxMessage>().AsNoTracking().CountAsync(m => m.Error != null && m.Type.Contains("WorkflowSignal"), Ct));
        failed.ShouldBe(0);
    }

    [Fact]
    public async Task A_signal_goes_out_as_one_outbox_message_per_kind_of_receiver()
    {
        var entityId = Guid.NewGuid();
        using var actor = Core.Security.CurrentUserScope.Begin(new Core.Security.ImpersonatedUser(_setup.AdminUserId, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ElsaTestDbContext>();
        await scope.ServiceProvider.GetRequiredService<Signals.IWorkflowSignals>().SendAsync("parts.counted", "Parts", entityId, cancellationToken: Ct);

        var targets = db.ChangeTracker.Entries<OutboxMessage>().Select(e => System.Text.Json.JsonSerializer.Deserialize<Signals.WorkflowSignal>(e.Entity.Payload)!.Target).ToList();

        targets.Order().ShouldBe([Signals.WorkflowSignalTarget.Start, Signals.WorkflowSignalTarget.Waiting, Signals.WorkflowSignalTarget.WaitingForEntity]);
    }

    [Fact]
    public async Task A_watched_type_of_the_app_starts_workflows_from_its_saves_only_not_from_a_watch_too()
    {
        var listener = app.App.Services.GetServices<IRealtimeWatchListener>().OfType<ElsaWatchListener>().Single();
        var id = Guid.NewGuid();

        (await listener.WantsAsync(typeof(Document), Ct)).ShouldBeFalse();
        await listener.ChangedAsync(typeof(Document), [new RealtimeWatchChange(id.ToString(), _setup.TenantId, "Updated", DateTimeOffset.UtcNow)], Ct);

        (await app.InDbAsync(null, null, db => db.Set<OutboxMessage>().AsNoTracking().CountAsync(m => m.Payload.Contains(id.ToString()), Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task A_changed_row_of_a_watched_external_set_starts_a_workflow_once_however_many_instances_find_it()
    {
        var reviewer = await ReviewerAsync();
        var listener = app.App.Services.GetServices<IRealtimeWatchListener>().OfType<ElsaWatchListener>().Single();
        var change = new RealtimeWatchChange(Guid.NewGuid().ToString(), _setup.TenantId, "Updated", DateTimeOffset.UtcNow);

        (await listener.WantsAsync(typeof(ExternalRow), Ct)).ShouldBeTrue();
        (await listener.WantsAsync(typeof(ElsaSignalTests), Ct)).ShouldBeFalse();
        await listener.ChangedAsync(typeof(ExternalRow), [change], Ct);
        await listener.ChangedAsync(typeof(ExternalRow), [change, change with { Id = "not-a-guid" }], Ct);
        await app.DrainOutboxAsync();

        (await TitlesAsync(reviewer)).ShouldBe(["An external row changed"]);
    }

    [Fact]
    public async Task The_workflow_notification_type_is_registered_so_users_may_get_it_by_mail()
    {
        var reviewer = await ReviewerAsync();

        var preferences = (await app.As(reviewer, _setup.TenantId).GetFromJsonAsync<List<NotificationPreferenceDto>>("/api/v1/notifications/preferences", Ct))!;

        var workflow = preferences.Single(p => p.Type == WorkflowNotifications.Type);
        (workflow.Category, workflow.DefaultInApp, workflow.DefaultEmail).ShouldBe(("Workflows", true, false));
    }

    private Task<Guid> ReviewerAsync() => new ElsaUsers(app, _setup).CreateAsync($"signal-{Guid.NewGuid():N}@acme.test", "Reviewer", WorkflowPermissions.View);

    // other tests leave changes in the outbox that the next drain hands to Elsa: only the titles of these workflows count
    private static readonly string[] Titles = ["A document was sent", "The sent document was reviewed", "An external row changed"];

    private async Task<List<string>> TitlesAsync(Guid userId) => [.. (await app.NotificationsAsync()).Where(n => n.UserId == userId && Titles.Contains(n.Title)).Select(n => n.Title)];
}
