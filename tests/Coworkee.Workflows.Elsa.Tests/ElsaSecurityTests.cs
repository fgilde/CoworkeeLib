using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Workflows;
using Coworkee.Core.Security;
using Coworkee.Workflows.Elsa.Activities;

namespace Coworkee.Workflows.Elsa.Tests;

/// <summary>Who workflows act as: never what the input says, only users of the instance's organisation, only the system organisation manages Elsa.</summary>
public sealed class ElsaSecurityTests(ElsaApp app) : IAsyncLifetime
{
    private const string Executed = "The executed workflow ran";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task Identities_in_the_workflow_input_are_ignored()
    {
        var (otherTenant, otherUser) = await app.OtherTenantAsync();
        var before = await ExecutedAsync();

        await ExecuteAsync(new { Notify = new[] { _setup.AdminUserId }, UserId = otherUser, TenantId = otherTenant, ImpersonatorId = otherUser });

        var made = (await ExecutedAsync()).Single(n => before.All(b => b.Id != n.Id));
        (made.UserId, made.TenantId).ShouldBe((_setup.AdminUserId, (Guid?)_setup.TenantId));
    }

    [Fact]
    public async Task Run_as_takes_only_users_of_the_organisation_the_workflow_runs_in()
    {
        var (_, otherUser) = await app.OtherTenantAsync();
        var before = (await ExecutedAsync()).Count;

        // the activity refuses and the instance faults
        await ExecuteAsync(new { Notify = new[] { _setup.AdminUserId }, RunAs = otherUser }, mayFail: true);

        (await ExecutedAsync()).Count.ShouldBe(before);
    }

    [Fact]
    public async Task Administrators_of_another_organisation_cannot_manage_Elsa()
    {
        var (otherTenant, otherUser) = await app.OtherTenantAsync();
        var other = app.As(otherUser, otherTenant);

        (await other.GetAsync("/api/elsa/workflow-definitions", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await other.PostAsJsonAsync($"/api/elsa/workflow-definitions/{nameof(ExecutableWorkflow)}/execute", new { }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await other.GetAsync("/api/v1/workflows/elsa/definitions", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await other.PutAsJsonAsync($"/api/v1/workflows/elsa/definitions/{nameof(SwitchableWorkflow)}/enabled", new ElsaWorkflowSwitchRequest(false), Ct)).StatusCode
            .ShouldBe(HttpStatusCode.Forbidden);
        (await other.GetAsync("/api/v1/workflows/elsa/studio", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Admin.GetAsync("/api/v1/workflows/elsa/definitions", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_instance_acts_as_whoever_moved_it_last()
    {
        var users = new ElsaUsers(app, _setup);
        var (first, second) = (await users.CreateAsync($"first-{Guid.NewGuid():N}@acme.test", "Movers"), await users.CreateAsync($"second-{Guid.NewGuid():N}@acme.test", "Movers"));
        CaptureActor.Seen.Clear();

        await app.SignalAsync(first, _setup.TenantId, "mover.start");
        await app.SignalAsync(second, _setup.TenantId, "mover.next");

        CaptureActor.Seen.Single().UserId.ShouldBe(second);
    }

    [Fact]
    public void The_stamp_sets_all_three_identities_and_a_run_without_anyone_keeps_them()
    {
        var properties = new Dictionary<string, object>();
        var (first, second, impersonator, tenant) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        ElsaIdentity.Stamp(properties, new ImpersonatedUser(first, tenant, impersonator));
        ElsaIdentity.Stamp(properties, new ImpersonatedUser(second, tenant));
        ElsaIdentity.Stamp(properties, new ImpersonatedUser(null, null));

        ElsaValues.Identity(properties, ElsaInputs.UserId).ShouldBe(second);
        ElsaValues.Identity(properties, ElsaInputs.TenantId).ShouldBe(tenant);
        ElsaValues.Identity(properties, ElsaInputs.ImpersonatorId).ShouldBeNull();
    }

    private async Task ExecuteAsync(object input, bool mayFail = false)
    {
        var response = await Admin.PostAsJsonAsync($"/api/elsa/workflow-definitions/{nameof(ExecutableWorkflow)}/execute", new { input }, Ct);
        if (!mayFail)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        }
    }

    private async Task<List<Notifications.Notification>> ExecutedAsync() => [.. (await app.NotificationsAsync()).Where(n => n.Title == Executed)];
}
