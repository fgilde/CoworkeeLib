using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Workflows;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Workflows.Elsa.Tests;

/// <summary>Switching an Elsa workflow off and on, on the workflows page and in Elsa Studio; a restart keeps a switched-off code workflow off.</summary>
public sealed class ElsaSwitchTests(ElsaApp app) : IAsyncLifetime
{
    private const string Definition = nameof(SwitchableWorkflow);
    private const string Ran = "The switchable workflow ran";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public async ValueTask DisposeAsync() => await SwitchAsync(true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task The_workflows_page_lists_the_definitions_with_their_state_and_the_studio_address()
    {
        var list = (await Admin.GetFromJsonAsync<ElsaWorkflowListDto>("/api/v1/workflows/elsa/definitions", Ct))!;

        list.StudioUrl.ShouldBe("https://studio.example");
        var row = list.Workflows.Single(w => w.DefinitionId == Definition);
        (row.Name, row.CodeFirst, row.Enabled, row.PublishedVersion).ShouldBe((Definition, true, true, (int?)row.Version));
        list.Workflows.ShouldContain(w => w.DefinitionId == nameof(ReviewWorkflow));
    }

    [Fact]
    public async Task A_code_workflow_switched_off_stays_off_after_a_restart_and_starts_again_once_switched_on()
    {
        var reviewer = await ReviewerAsync();

        var off = await SwitchAsync(false);
        await app.SignalAsync(_setup.AdminUserId, _setup.TenantId, "switch.test");
        await app.RestartWorkflowsAsync();
        await app.SignalAsync(_setup.AdminUserId, _setup.TenantId, "switch.test");

        (off.Enabled, off.SwitchedBy).ShouldBe((false, (Guid?)_setup.AdminUserId));
        (await RowAsync()).Enabled.ShouldBeFalse();
        (await CountAsync(reviewer)).ShouldBe(0);
        var stored = await SwitchRowAsync();
        (stored!.Enabled, stored.ModifiedBy ?? stored.CreatedBy).ShouldBe((false, (Guid?)_setup.AdminUserId));

        (await SwitchAsync(true)).Enabled.ShouldBeTrue();
        await app.RestartWorkflowsAsync();
        await app.SignalAsync(_setup.AdminUserId, _setup.TenantId, "switch.test");

        (await RowAsync()).Enabled.ShouldBeTrue();
        (await CountAsync(reviewer)).ShouldBe(1);
    }

    [Fact]
    public async Task Retract_and_publish_in_Elsa_Studio_switch_the_workflow_and_survive_a_restart()
    {
        (await Admin.PostAsJsonAsync($"/api/elsa/workflow-definitions/{Definition}/retract", new { }, Ct)).EnsureSuccessStatusCode();
        await app.RestartWorkflowsAsync();

        (await RowAsync()).Enabled.ShouldBeFalse();
        (await SwitchRowAsync())!.Enabled.ShouldBeFalse();

        (await Admin.PostAsJsonAsync($"/api/elsa/workflow-definitions/{Definition}/publish", new { }, Ct)).EnsureSuccessStatusCode();
        await app.RestartWorkflowsAsync();

        (await RowAsync()).Enabled.ShouldBeTrue();
        (await SwitchRowAsync())!.Enabled.ShouldBeTrue();
    }

    [Fact]
    public async Task Only_users_with_the_Elsa_permission_list_and_switch_workflows()
    {
        var viewer = app.As(await new ElsaUsers(app, _setup).CreateAsync("switch-viewer@acme.test", "Viewers", WorkflowPermissions.View), _setup.TenantId);

        (await viewer.GetAsync("/api/v1/workflows/elsa/definitions", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.PutAsJsonAsync($"/api/v1/workflows/elsa/definitions/{Definition}/enabled", new ElsaWorkflowSwitchRequest(false), Ct)).StatusCode
            .ShouldBe(HttpStatusCode.Forbidden);
        (await Admin.PutAsJsonAsync("/api/v1/workflows/elsa/definitions/Nope/enabled", new ElsaWorkflowSwitchRequest(false), Ct)).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
        (await RowAsync()).Enabled.ShouldBeTrue();
    }

    private async Task<ElsaWorkflowDto> SwitchAsync(bool enabled)
    {
        var response = await Admin.PutAsJsonAsync($"/api/v1/workflows/elsa/definitions/{Definition}/enabled", new ElsaWorkflowSwitchRequest(enabled), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ElsaWorkflowDto>(Ct))!;
    }

    private async Task<ElsaWorkflowDto> RowAsync() =>
        (await Admin.GetFromJsonAsync<ElsaWorkflowListDto>("/api/v1/workflows/elsa/definitions", Ct))!.Workflows.Single(w => w.DefinitionId == Definition);

    private Task<WorkflowSwitch?> SwitchRowAsync() =>
        app.InDbAsync(null, null, db => db.Set<WorkflowSwitch>().AsNoTracking().SingleOrDefaultAsync(s => s.DefinitionId == Definition, Ct));

    private Task<Guid> ReviewerAsync() => new ElsaUsers(app, _setup).CreateAsync($"switch-{Guid.NewGuid():N}@acme.test", "Reviewer", WorkflowPermissions.View);

    private async Task<int> CountAsync(Guid userId) => (await app.NotificationsAsync()).Count(n => n.UserId == userId && n.Title == Ran);
}
