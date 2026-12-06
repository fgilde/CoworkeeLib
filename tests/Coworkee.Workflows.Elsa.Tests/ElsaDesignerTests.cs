using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Workflows;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Workflows.Elsa.Tests;

/// <summary>
/// Workflows drawn in Elsa Studio: the definition goes to Elsa's API as JSON, as Studio saves it (a flowchart, the first trigger dropped on it marked as the
/// start, inputs as literals, inputs never touched left out), and the Coworkee triggers start it like a C# workflow.
/// </summary>
public sealed class ElsaDesignerTests(ElsaApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        // changes earlier tests of the shared tenant left in the outbox (ChangeGoldenTests updates documents) would start the workflows published here
        await app.DrainOutboxAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task A_designer_workflow_with_Entity_changed_starts_on_a_new_entity_of_a_watched_type()
    {
        var reviewer = await ReviewerAsync();
        // Action left untouched in the designer: the activity's default, Created
        var definition = await PublishAsync("Designer: a new document", Trigger("Coworkee.EntityChangedTrigger", ("entityType", "Documents")));

        await app.AddDocumentAsync(_setup.TenantId);
        await app.DrainOutboxAsync();

        (await InstancesAsync(definition)).ShouldBe(1);
        (await TitlesAsync(reviewer)).ShouldContain("Designer: a new document");
    }

    [Fact]
    public async Task A_designer_workflow_with_Entity_changed_on_updates_starts_on_an_update()
    {
        var reviewer = await ReviewerAsync();
        var definition = await PublishAsync("Designer: a document changed", Trigger("Coworkee.EntityChangedTrigger", ("entityType", "Documents"), ("action", "Updated")));
        var document = await app.AddDocumentAsync(_setup.TenantId);
        await app.DrainOutboxAsync();
        (await InstancesAsync(definition)).ShouldBe(0);

        await app.InDbAsync(null, _setup.TenantId, async db =>
        {
            (await db.Set<Document>().FindAsync([document], Ct))!.Title = "Contract, signed";
            return await db.SaveChangesAsync(Ct);
        });
        await app.DrainOutboxAsync();

        (await InstancesAsync(definition)).ShouldBe(1);
        (await TitlesAsync(reviewer)).ShouldContain("Designer: a document changed");
    }

    [Fact]
    public async Task A_designer_workflow_with_Workflow_state_reached_starts_when_an_entity_reaches_the_state()
    {
        var reviewer = await ReviewerAsync();
        var definition = await PublishAsync("Designer: a document in review", Trigger("Coworkee.WorkflowStateReached", ("entityType", "Documents"), ("state", "Review")));
        var document = await app.AddDocumentAsync(_setup.TenantId);
        await app.DrainOutboxAsync();

        (await Admin.PostAsync($"/api/v1/workflows/Documents/{document}/Submit", null, Ct)).EnsureSuccessStatusCode();
        await app.DrainOutboxAsync();

        (await InstancesAsync(definition)).ShouldBe(1);
        (await TitlesAsync(reviewer)).ShouldContain("Designer: a document in review");
    }

    [Fact]
    public async Task A_trigger_not_marked_as_the_start_starts_nothing()
    {
        // hand-written JSON without customProperties.canStartWorkflow (Studio sets it on the first trigger dropped; the activity's Trigger workflow switch)
        var trigger = Trigger("Coworkee.EntityChangedTrigger", ("entityType", "Documents"));
        trigger["customProperties"] = new JsonObject();
        var definition = await PublishAsync("Designer: never started", trigger);

        await app.AddDocumentAsync(_setup.TenantId);
        await app.DrainOutboxAsync();

        (await InstancesAsync(definition)).ShouldBe(0);
    }

    [Fact]
    public async Task Publishing_Entity_changed_for_a_type_nobody_watches_warns()
    {
        // Watch<Document>("Documents") is case-sensitive like the stimulus: "documents" never starts the workflow
        var definition = await PublishAsync("Designer: unwatched", Trigger("Coworkee.EntityChangedTrigger", ("entityType", "documents")));

        app.Logs.Lines.ShouldContain(l => l.Contains($"Entity changed in the workflow {definition} names the entity type 'documents'", StringComparison.Ordinal));
        app.Logs.Lines.ShouldNotContain(l => l.Contains("names the entity type 'Documents'", StringComparison.Ordinal));
    }

    // a flowchart as Studio saves it: the trigger, then Notify for the role Reviewer, connected Done -> In
    private async Task<string> PublishAsync(string title, JsonObject trigger)
    {
        var definitionId = $"designer-{Guid.NewGuid():N}";
        var notify = Activity("Coworkee.Notify", "Notify1", ("role", "Reviewer"), ("title", title));
        var model = new JsonObject
        {
            ["definitionId"] = definitionId,
            ["name"] = title,
            ["version"] = 1,
            ["variables"] = new JsonArray(),
            ["inputs"] = new JsonArray(),
            ["outputs"] = new JsonArray(),
            ["outcomes"] = new JsonArray(),
            ["options"] = new JsonObject(),
            ["root"] = new JsonObject
            {
                ["id"] = "Flowchart1",
                ["nodeId"] = "Workflow1:Flowchart1",
                ["type"] = "Elsa.Flowchart",
                ["version"] = 1,
                ["customProperties"] = new JsonObject(),
                ["metadata"] = new JsonObject(),
                ["activities"] = new JsonArray(trigger, notify),
                ["connections"] = new JsonArray(new JsonObject
                {
                    ["source"] = new JsonObject { ["activity"] = trigger["id"]!.GetValue<string>(), ["port"] = "Done" },
                    ["target"] = new JsonObject { ["activity"] = "Notify1", ["port"] = "In" },
                    ["vertices"] = new JsonArray(),
                }),
                ["variables"] = new JsonArray(),
            },
        };

        var response = await Admin.PostAsJsonAsync("/api/elsa/workflow-definitions", new JsonObject { ["model"] = model, ["publish"] = true }, Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
        return definitionId;
    }

    private static JsonObject Trigger(string type, params (string Name, string Value)[] inputs)
    {
        var trigger = Activity(type, "Trigger1", inputs);
        trigger["customProperties"] = new JsonObject { ["canStartWorkflow"] = true };
        return trigger;
    }

    private static JsonObject Activity(string type, string id, params (string Name, string Value)[] inputs)
    {
        var activity = new JsonObject
        {
            ["id"] = id,
            ["nodeId"] = $"Workflow1:Flowchart1:{id}",
            ["name"] = id,
            ["type"] = type,
            ["version"] = 1,
            ["customProperties"] = new JsonObject(),
            ["metadata"] = new JsonObject { ["designer"] = new JsonObject { ["position"] = new JsonObject { ["x"] = 0, ["y"] = 0 } } },
        };
        foreach (var (name, value) in inputs)
        {
            activity[name] = new JsonObject { ["typeName"] = "String", ["expression"] = new JsonObject { ["type"] = "Literal", ["value"] = value } };
        }

        return activity;
    }

    private async Task<long> InstancesAsync(string definitionId)
    {
        await using var scope = app.App.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IWorkflowInstanceStore>().CountAsync(new WorkflowInstanceFilter { DefinitionId = definitionId }, Ct);
    }

    private async Task<List<string>> TitlesAsync(Guid userId) => [.. (await app.NotificationsAsync()).Where(n => n.UserId == userId).Select(n => n.Title)];

    private Task<Guid> ReviewerAsync() => new ElsaUsers(app, _setup).CreateAsync($"designer-{Guid.NewGuid():N}@acme.test", "Reviewer", WorkflowPermissions.View);
}
