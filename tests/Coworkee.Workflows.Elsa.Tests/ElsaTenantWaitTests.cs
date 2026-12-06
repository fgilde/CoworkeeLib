using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Workflows;
using Elsa.Common.Models;
using Elsa.Workflows;
using Elsa.Workflows.Helpers;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Filters;
using Elsa.Workflows.Runtime;
using Elsa.Workflows.Runtime.Entities;
using Elsa.Workflows.Runtime.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Workflows.Elsa.Tests;

/// <summary>A running instance that waits for a state or a change goes on only for its own tenant; waits from before are moved to their tenant at start.</summary>
public sealed class ElsaTenantWaitTests(ElsaApp app) : IAsyncLifetime
{
    private static readonly string StateReached = ActivityTypeNameHelper.GenerateTypeName<Activities.WorkflowStateReached>();

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_wait_for_a_state_goes_on_only_for_a_transition_of_its_own_tenant()
    {
        var reviewer = await ReviewerAsync();
        var wait = await StartWaitAsync();

        await SubmitInOtherTenantAsync();
        (await InstanceStatusAsync(wait)).ShouldBe(WorkflowStatus.Running);
        (await TitlesAsync(reviewer, StateWaitWorkflow.Title)).ShouldBeEmpty();

        // the instance, not the number of notifications: a wait another test leaves in the tenant goes on with this transition as well
        await SubmitAsync(_setup.AdminUserId, _setup.TenantId);
        (await InstanceStatusAsync(wait)).ShouldBe(WorkflowStatus.Finished);
        (await TitlesAsync(reviewer, StateWaitWorkflow.Title)).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_wait_for_a_change_goes_on_only_for_a_change_of_its_own_tenant()
    {
        var reviewer = await ReviewerAsync();
        var (otherTenant, _) = await app.OtherTenantAsync();
        await app.SignalAsync(_setup.AdminUserId, _setup.TenantId, "change.wait");

        await app.AddDocumentAsync(otherTenant);
        await app.DrainOutboxAsync();
        (await TitlesAsync(reviewer, ChangeWaitWorkflow.Title)).ShouldBeEmpty();

        await app.AddDocumentAsync(_setup.TenantId);
        await app.DrainOutboxAsync();
        (await TitlesAsync(reviewer, ChangeWaitWorkflow.Title)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_wait_goes_on_only_for_a_transition_after_it_began_not_for_one_from_before()
    {
        // nobody waits yet: Elsa would keep the stimulus in its bookmark queue for ten minutes and resume a wait stored later with it
        await SubmitAsync(_setup.AdminUserId, _setup.TenantId);
        var reviewer = await ReviewerAsync();
        var wait = await StartWaitAsync();

        await ProcessQueueAsync();

        (await InstanceStatusAsync(wait)).ShouldBe(WorkflowStatus.Running);
        (await TitlesAsync(reviewer, StateWaitWorkflow.Title)).ShouldBeEmpty();

        // a transition after it began moves it on (and leaves no wait behind for the other tests)
        await SubmitAsync(_setup.AdminUserId, _setup.TenantId);
        (await InstanceStatusAsync(wait)).ShouldBe(WorkflowStatus.Finished);
    }

    [Fact]
    public async Task A_transition_while_the_wait_is_being_stored_still_moves_it_on()
    {
        var reviewer = await ReviewerAsync();
        var wait = await StartWaitAsync();
        // the run that began to wait has not committed yet: its wait is not in the store when the transition comes
        var bookmark = await StoredWaitAsync(wait);
        await InScopeAsync(async services => await services.GetRequiredService<IBookmarkStore>().DeleteAsync(new BookmarkFilter { BookmarkId = bookmark.Id }, Ct));

        await SubmitAsync(_setup.AdminUserId, _setup.TenantId);
        await InScopeAsync(async services => await services.GetRequiredService<IBookmarkStore>().SaveAsync(bookmark, Ct));
        await ProcessQueueAsync();

        // Elsa's own queue worker may take the stimulus first: then the run goes on in the background
        (await FinishedAsync(wait)).ShouldBe(WorkflowStatus.Finished);
        (await TitlesAsync(reviewer, StateWaitWorkflow.Title)).ShouldNotBeEmpty();
    }

    private async Task<WorkflowStatus> FinishedAsync(string instanceId)
    {
        for (var tries = 0; ; tries++)
        {
            var status = await InstanceStatusAsync(instanceId);
            if (status == WorkflowStatus.Finished || tries == 100)
            {
                return status;
            }

            await Task.Delay(100, Ct);
        }
    }

    [Fact]
    public async Task A_queued_transition_is_dropped_after_its_lifetime()
    {
        // nobody waits: the transition is queued for a wait that may still be being stored
        await SubmitAsync(_setup.AdminUserId, _setup.TenantId);
        List<string> queued = null!;
        await InScopeAsync(async services =>
        {
            var store = services.GetRequiredService<IBookmarkQueueStore>();
            var items = (await store.FindManyAsync(new BookmarkQueueFilter(), Ct)).Where(i => ElsaBookmarkQueue.SentAt(i.Options) is not null).ToList();
            items.ShouldNotBeEmpty();
            queued = [.. items.Select(i => i.Id)];
            foreach (var item in items)
            {
                item.CreatedAt -= ElsaBookmarkQueue.Lifetime + TimeSpan.FromSeconds(1);
                await store.SaveAsync(item, Ct);
            }
        });

        await ProcessQueueAsync();

        await InScopeAsync(async services =>
            (await services.GetRequiredService<IBookmarkQueueStore>().FindManyAsync(new BookmarkQueueFilter { Ids = queued }, Ct)).ShouldBeEmpty());
    }

    [Fact]
    public async Task A_wait_from_before_moves_to_its_tenant_at_start_and_still_goes_on_there()
    {
        var reviewer = await ReviewerAsync();
        var known = await LegacyWaitAsync(keepTenant: true);
        var unknown = await LegacyWaitAsync(keepTenant: false);

        await InScopeAsync(services => ActivatorUtilities.CreateInstance<ElsaTenantWaits>(services).ExecuteAsync(Ct));
        await InScopeAsync(services => ActivatorUtilities.CreateInstance<ElsaTenantWaits>(services).ExecuteAsync(Ct));

        (await HashAsync(known.Id)).ShouldBe(Hash(new TenantStateStimulus("Documents", "Review", _setup.TenantId)));
        (await HashAsync(unknown.Id)).ShouldBe(Hash(new StateStimulus("Documents", "Review")));

        await SubmitInOtherTenantAsync();
        (await InstanceStatusAsync(known.WorkflowInstanceId)).ShouldBe(WorkflowStatus.Running);

        await SubmitAsync(_setup.AdminUserId, _setup.TenantId);
        (await InstanceStatusAsync(known.WorkflowInstanceId)).ShouldBe(WorkflowStatus.Finished);
        (await TitlesAsync(reviewer, StateWaitWorkflow.Title)).ShouldNotBeEmpty();
    }

    // a wait of a new instance, set back to what waits looked like before: the trigger's stimulus (and, for keepTenant false, no stamped tenant)
    private async Task<StoredBookmark> LegacyWaitAsync(bool keepTenant)
    {
        var waitId = await StartWaitAsync();
        var bookmark = await StoredWaitAsync(waitId);
        await InScopeAsync(async services =>
        {
            var store = services.GetRequiredService<IBookmarkStore>();
            var instances = services.GetRequiredService<IWorkflowInstanceStore>();
            var waiting = (await instances.FindAsync(new WorkflowInstanceFilter { Id = waitId }, Ct))!;
            var legacy = new StateStimulus("Documents", "Review");
            var hash = Hash(legacy);
            foreach (var kept in waiting.WorkflowState.Bookmarks.Where(b => b.Id == bookmark.Id))
            {
                (kept.Payload, kept.Hash) = (legacy, hash);
            }

            if (!keepTenant)
            {
                waiting.WorkflowState.Properties.Remove(Activities.ElsaValues.PropertyPrefix + ElsaInputs.TenantId);
            }

            (bookmark.Payload, bookmark.Hash) = (legacy, hash);
            await instances.SaveAsync(waiting, Ct);
            await store.SaveAsync(bookmark, Ct);
        });
        return bookmark;
    }

    // the instance this signal starts, not the newest by time: other tests leave waits of the same workflow, and two can share a timestamp
    private async Task<string> StartWaitAsync()
    {
        var before = (await RunningWaitsAsync()).Select(i => i.Id).ToHashSet();
        await app.SignalAsync(_setup.AdminUserId, _setup.TenantId, "state.wait");
        return (await RunningWaitsAsync()).Single(i => !before.Contains(i.Id)).Id;
    }

    private async Task<StoredBookmark> StoredWaitAsync(string instanceId)
    {
        StoredBookmark bookmark = null!;
        await InScopeAsync(async services => bookmark = (await services.GetRequiredService<IBookmarkStore>()
            .FindManyAsync(new BookmarkFilter { WorkflowInstanceId = instanceId, Name = StateReached }, Ct)).Single());
        return bookmark;
    }

    // what Elsa's queue worker does after every saved bookmark or instance and every ten seconds
    private Task ProcessQueueAsync() => InScopeAsync(services => services.GetRequiredService<IBookmarkQueueProcessor>().ProcessAsync(Ct));

    private async Task<List<global::Elsa.Workflows.Management.Entities.WorkflowInstance>> RunningWaitsAsync()
    {
        List<global::Elsa.Workflows.Management.Entities.WorkflowInstance> running = null!;
        await InScopeAsync(async services => running = [.. await services.GetRequiredService<IWorkflowInstanceStore>()
            .FindManyAsync(new WorkflowInstanceFilter { DefinitionId = nameof(StateWaitWorkflow), WorkflowStatus = WorkflowStatus.Running }, Ct)]);
        return running;
    }

    private async Task SubmitInOtherTenantAsync()
    {
        var (otherTenant, otherUser) = await app.OtherTenantAsync();
        await SubmitAsync(otherUser, otherTenant);
    }

    private async Task SubmitAsync(Guid userId, Guid tenantId)
    {
        var document = await app.AddDocumentAsync(tenantId);
        await app.DrainOutboxAsync();
        (await app.As(userId, tenantId).PostAsync($"/api/v1/workflows/Documents/{document}/Submit", null, Ct)).EnsureSuccessStatusCode();
        await app.DrainOutboxAsync();
    }

    private string Hash(object payload) => app.App.Services.GetRequiredService<IStimulusHasher>().Hash(StateReached, payload);

    private async Task<string> HashAsync(string bookmarkId)
    {
        string hash = null!;
        await InScopeAsync(async services => hash = (await services.GetRequiredService<IBookmarkStore>().FindAsync(new BookmarkFilter { BookmarkId = bookmarkId }, Ct))!.Hash);
        return hash;
    }

    private async Task<WorkflowStatus> InstanceStatusAsync(string instanceId)
    {
        WorkflowStatus status = default;
        await InScopeAsync(async services => status = (await services.GetRequiredService<IWorkflowInstanceStore>().FindAsync(new WorkflowInstanceFilter { Id = instanceId }, Ct))!.Status);
        return status;
    }

    private async Task InScopeAsync(Func<IServiceProvider, Task> action)
    {
        await using var scope = app.App.Services.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    private Task<Guid> ReviewerAsync() => new ElsaUsers(app, _setup).CreateAsync($"waits-{Guid.NewGuid():N}@acme.test", "Reviewer", WorkflowPermissions.View);

    private async Task<List<string>> TitlesAsync(Guid userId, string title) => [.. (await app.NotificationsAsync()).Where(n => n.UserId == userId && n.Title == title).Select(n => n.Title)];
}
