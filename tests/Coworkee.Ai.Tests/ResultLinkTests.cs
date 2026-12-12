using System.Text.Json;
using System.Reflection;
using System.Text.Json.Nodes;
using Coworkee.Contracts;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Identity;

namespace Coworkee.Ai.Tests;

// a tool result carries the page of what it created or returned ([EntityPage]), so the assistant can open it
public sealed class ResultLinkTests(AiApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    // the tool results of the request after the confirmed calls, by tool order
    private async Task<IReadOnlyList<JsonNode>> ConfirmedResultsAsync(string text, params (string Name, JsonObject Input)[] uses)
    {
        app.Claude.ToolUse(uses);
        var session = await AiApp.NewSessionAsync(Admin);
        await AiApp.AskAsync(Admin, session, text);
        app.Claude.Text("Done.");
        await AiApp.StreamAsync(Admin, session, new AiConfirmRequest(true), "confirm");
        return [.. app.Claude.Requests.Last()["messages"]!.AsArray()[^1]!["content"]!.AsArray().Select(r => r!)];
    }

    private static JsonObject Content(JsonNode result) => JsonNode.Parse(result["content"]!.GetValue<string>())!.AsObject();

    [Fact]
    public async Task A_result_with_an_entity_page_carries_its_link()
    {
        var result = Content((await ConfirmedResultsAsync("open the card", ("open_note_card", new JsonObject { ["title"] = "Plan" })))[0]);

        result["link"]!.GetValue<string>().ShouldBe($"/notes/{result["id"]!.GetValue<Guid>()}");
        result["title"]!.GetValue<string>().ShouldBe("Plan");
    }

    [Fact]
    public async Task A_request_with_an_entity_page_links_a_result_without_value()
    {
        var result = Content((await ConfirmedResultsAsync("note it", ("add_note", new JsonObject { ["title"] = "Big plan" })))[0]);

        Guid.TryParse(result["result"]!.GetValue<string>(), out _).ShouldBeTrue();
        result["link"]!.GetValue<string>().ShouldBe("/notes/by-title/Big%20plan");
    }

    [Fact]
    public async Task Results_without_an_entity_page_and_failed_calls_carry_no_link()
    {
        app.Claude.ToolUse(("list_notes", new JsonObject()));
        app.Claude.Text("None.");
        await AiApp.AskAsync(Admin, await AiApp.NewSessionAsync(Admin), "which notes?");
        app.Claude.Requests.Last()["messages"]!.AsArray()[^1]!["content"]!.ToJsonString().ShouldNotContain("link");

        var failed = (await ConfirmedResultsAsync("note it", ("fail_note", new JsonObject { ["title"] = "No" })))[0];
        failed["content"]!.ToJsonString().ShouldNotContain("link");
    }

    // the link is filled from what the model gets: a property a response filter removed never comes back through it
    [Fact]
    public void A_link_takes_its_values_from_the_filtered_result()
    {
        var shaped = """{"id":"7"}""";

        AiResultLinks.With(shaped, typeof(SecretCard), new OpenNoteCard("Plan")).ShouldBe(shaped);
        JsonNode.Parse(AiResultLinks.With("""{"id":"7","code":"X 1"}""", typeof(SecretCard), new OpenNoteCard("Plan")))!["link"]!.GetValue<string>().ShouldBe("/cards/X%201");
        // a bare result is {Result}; the request fills what the result does not have
        JsonNode.Parse(AiResultLinks.With("\"42\"", typeof(string), new AddNote("Big plan")))!["link"]!.GetValue<string>().ShouldBe("/notes/by-title/Big%20plan");
    }

    [EntityPage("/cards/{Code}")]
    private sealed record SecretCard(string Id, string Code);

    // open_direct_chat answers its conversation's link; the client's navigate opens /chat?c={id} (AssistantChainTests)
    [Fact]
    public void The_direct_chat_links_to_its_conversation()
    {
        typeof(ChatConversationDto).GetCustomAttribute<EntityPageAttribute>()!.Template.ShouldBe("/chat?c={Id}");
        var id = Guid.NewGuid();

        var output = AiResultLinks.With(JsonSerializer.Serialize(new { id, name = "Bob" }, JsonSerializerOptions.Web), typeof(ChatConversationDto), new object());

        JsonNode.Parse(output)!["link"]!.GetValue<string>().ShouldBe($"/chat?c={id}");
    }

    [Theory]
    [InlineData(typeof(Identity.Users.CreateUser), "/admin/users/{Id}")]
    [InlineData(typeof(Identity.Users.UpdateUser), "/admin/users/{Id}")]
    [InlineData(typeof(Identity.Roles.CreateRole), "/admin/roles/{Result}")]
    [InlineData(typeof(Identity.Roles.UpdateRole), "/admin/roles/{Id}")]
    public void Library_writes_link_to_their_page(Type type, string template) =>
        type.GetCustomAttribute<EntityPageAttribute>()!.Template.ShouldBe(template);

    [Fact]
    public async Task Creating_a_role_through_the_assistant_answers_its_page()
    {
        var result = Content((await ConfirmedResultsAsync("add a role", ("create_role", new JsonObject { ["role"] = new JsonObject { ["name"] = "Planners" } })))[0]);

        var id = Guid.Parse(result["result"]!.GetValue<string>());
        result["link"]!.GetValue<string>().ShouldBe($"/admin/roles/{id}");
    }
}
