using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Workflows;
using Elsa.Common.Models;
using Elsa.Workflows.Management;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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

    [Fact]
    public async Task Switching_on_again_publishes_the_version_that_ran_not_a_newer_draft()
    {
        var definitionId = $"versioned-{Guid.NewGuid():N}";
        await InElsaAsync(async services =>
        {
            var publisher = services.GetRequiredService<IWorkflowDefinitionPublisher>();
            var definition = publisher.New(new global::Elsa.Workflows.Activities.Sequence());
            (definition.DefinitionId, definition.Name) = (definitionId, "Versioned");
            await publisher.PublishAsync(definition, Ct);
            await publisher.SaveDraftAsync((await publisher.GetDraftAsync(definitionId, VersionOptions.Latest, Ct))!, Ct);
        });

        await SwitchAsync(false, definitionId);
        var on = await SwitchAsync(true, definitionId);

        (on.Version, on.PublishedVersion, on.Enabled).ShouldBe((2, (int?)1, true));
    }

    [Fact]
    public async Task Publishing_in_Studio_reloads_the_workflow_pages_also_when_no_switch_changes()
    {
        var definitionId = $"published-{Guid.NewGuid():N}";
        RecordingRealtimePublisher.Published.Clear();

        await InElsaAsync(async services =>
        {
            var publisher = services.GetRequiredService<IWorkflowDefinitionPublisher>();
            var definition = publisher.New(new global::Elsa.Workflows.Activities.Sequence());
            definition.DefinitionId = definitionId;
            await publisher.PublishAsync(definition, Ct);
        });

        RecordingRealtimePublisher.Published.ShouldContain((_setup.TenantId, "type:WorkflowSwitch"));
        (await SwitchRowAsync(definitionId)).ShouldBeNull();
    }

    [Fact]
    public async Task Without_the_table_the_page_warns_and_switching_in_Studio_still_works()
    {
        await RenameTableAsync("WorkflowSwitches", "WorkflowSwitchesGone");
        try
        {
            var list = (await Admin.GetFromJsonAsync<ElsaWorkflowListDto>("/api/v1/workflows/elsa/definitions", Ct))!;
            var retract = await Admin.PostAsJsonAsync($"/api/elsa/workflow-definitions/{Definition}/retract", new { }, Ct);
            var publish = await Admin.PostAsJsonAsync($"/api/elsa/workflow-definitions/{Definition}/publish", new { }, Ct);

            list.SwitchesStored.ShouldBeFalse();
            (retract.StatusCode, publish.StatusCode).ShouldBe((HttpStatusCode.OK, HttpStatusCode.OK));
        }
        finally
        {
            await RenameTableAsync("WorkflowSwitchesGone", "WorkflowSwitches");
        }

        (await Admin.GetFromJsonAsync<ElsaWorkflowListDto>("/api/v1/workflows/elsa/definitions", Ct))!.SwitchesStored.ShouldBeTrue();
    }

    [Fact]
    public void Only_a_missing_table_counts_as_missing()
    {
        Switches.ElsaWorkflowSwitches.IsMissingTable(new InvalidOperationException("x", new Microsoft.Data.Sqlite.SqliteException("SQLite Error 1: 'no such table: WorkflowSwitches'.", 1)))
            .ShouldBeTrue();
        Switches.ElsaWorkflowSwitches.IsMissingTable(new Npgsql.PostgresException("relation does not exist", "ERROR", "ERROR", "42P01")).ShouldBeTrue();
        Switches.ElsaWorkflowSwitches.IsMissingTable(new Microsoft.Data.Sqlite.SqliteException("SQLite Error 5: 'database is locked'.", 5)).ShouldBeFalse();
        Switches.ElsaWorkflowSwitches.IsMissingTable(new TimeoutException()).ShouldBeFalse();
    }

    private async Task InElsaAsync(Func<IServiceProvider, Task> action)
    {
        using var actor = Core.Security.CurrentUserScope.Begin(new Core.Security.ImpersonatedUser(_setup.AdminUserId, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    private Task RenameTableAsync(string from, string to) => app.InDbAsync(null, null, db => app.Provider switch
    {
        Contracts.Configuration.DatabaseProviders.Sqlite => db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"{from}\" RENAME TO \"{to}\"", Ct),
        Contracts.Configuration.DatabaseProviders.SqlServer => db.Database.ExecuteSqlRawAsync($"EXEC sp_rename 'cw.{from}', '{to}'", Ct),
        _ => db.Database.ExecuteSqlRawAsync($"ALTER TABLE cw.\"{from}\" RENAME TO \"{to}\"", Ct),
    });

    private async Task<ElsaWorkflowDto> SwitchAsync(bool enabled, string definitionId)
    {
        var response = await Admin.PutAsJsonAsync($"/api/v1/workflows/elsa/definitions/{definitionId}/enabled", new ElsaWorkflowSwitchRequest(enabled), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ElsaWorkflowDto>(Ct))!;
    }

    private Task<WorkflowSwitch?> SwitchRowAsync(string definitionId) =>
        app.InDbAsync(null, null, db => db.Set<WorkflowSwitch>().AsNoTracking().SingleOrDefaultAsync(s => s.DefinitionId == definitionId, Ct));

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
