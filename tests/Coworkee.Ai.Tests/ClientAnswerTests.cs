using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Ai.Tests;

/// <summary>Client actions that answer (navigate, read_page...): the server waits for what the browser did and passes it to the model.</summary>
public sealed class ClientAnswerTests(AiApp app) : IAsyncLifetime
{
    private const string Opened = """{"status":"opened","href":"/x"}""";

    private static readonly JsonElement HrefSchema = JsonDocument.Parse("""{"type":"object","properties":{"href":{"type":"string"}}}""").RootElement;

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private static AiUiContext Ui(bool answers) => new(Actions: [new AiClientActionDto("navigate", "Opens a page.", HrefSchema, Answers: answers)]);

    private async Task<List<AiStreamEvent>> AskAsync(Guid session, AiUiContext ui, Func<AiClientActionCall, Task>? onAction = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/ai/sessions/{session}/messages") { Content = JsonContent.Create(new AiSendRequest("Open x", ui)) };
        using var response = await Admin.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);
        response.EnsureSuccessStatusCode();
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(Ct));
        var events = new List<AiStreamEvent>();
        while (await reader.ReadLineAsync(Ct) is { } line)
        {
            if (line.Length == 0)
            {
                continue;
            }

            var item = JsonSerializer.Deserialize<AiStreamEvent>(line, JsonSerializerOptions.Web)!;
            events.Add(item);
            if (item.Type == AiStreamEvent.ClientAction && onAction is not null)
            {
                await onAction(item.Action!);
            }
        }

        return events;
    }

    private async Task SetAsync(string name, string value) =>
        (await Admin.PutAsJsonAsync("/api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?> { [name] = value }), Ct)).EnsureSuccessStatusCode();

    private string ResultTheModelGot() => app.Claude.Requests.Last()["messages"]!.AsArray()[^1]!["content"]!.AsArray().Single()!["content"]!.GetValue<string>();

    [Fact]
    public async Task An_answering_client_action_waits_for_the_browser_and_passes_its_answer_on()
    {
        app.Claude.ToolUse(("navigate", new JsonObject { ["href"] = "/x" }));
        app.Claude.Text("Opened.");
        var session = await AiApp.NewSessionAsync(Admin);

        var events = await AskAsync(session, Ui(answers: true), async call =>
            (await Admin.PostAsJsonAsync($"/api/v1/ai/sessions/{session}/client-results", new AiClientResult(call.CallId, Opened), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent));

        events.Count(e => e.Type == AiStreamEvent.ClientAction).ShouldBe(1);
        ResultTheModelGot().ShouldBe(Opened);
        events[^1].Message!.Text.ShouldBe("Opened.");
        // the server ran nothing: no audit row for a client action
        (await app.InDbAsync(db => db.Set<AiToolCall>().CountAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task Answering_client_actions_wait_their_own_time_not_the_local_read_timeout()
    {
        // a page that opens and settles takes longer than a local read: the short read timeout does not cut it off
        await SetAsync(AiSettings.LocalQueryTimeout, "1");
        app.Claude.ToolUse(("navigate", new JsonObject { ["href"] = "/x" }));
        app.Claude.Text("Opened.");
        var session = await AiApp.NewSessionAsync(Admin);

        await AskAsync(session, Ui(answers: true), async call =>
        {
            await Task.Delay(TimeSpan.FromSeconds(2.5), Ct);
            (await Admin.PostAsJsonAsync($"/api/v1/ai/sessions/{session}/client-results", new AiClientResult(call.CallId, Opened), Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        });

        ResultTheModelGot().ShouldBe(Opened);
    }

    [Fact]
    public async Task Without_an_answer_in_time_the_model_gets_requested()
    {
        app.Claude.ToolUse(("navigate", new JsonObject { ["href"] = "/x" }));
        app.Claude.Text("Asked.");
        var timer = Stopwatch.StartNew();

        var events = await AskAsync(await AiApp.NewSessionAsync(Admin), Ui(answers: true));

        events.Count(e => e.Type == AiStreamEvent.ClientAction).ShouldBe(1);
        ResultTheModelGot().ShouldBe(AiUiPrompt.Requested);
        timer.Elapsed.ShouldBeGreaterThan(AiChat.ClientActionTimeout - TimeSpan.FromSeconds(0.5));
        events[^1].Message!.Text.ShouldBe("Asked.");
    }

    [Fact]
    public async Task Actions_that_do_not_answer_are_not_waited_for()
    {
        await SetAsync(AiSettings.LocalQueryTimeout, "30");
        app.Claude.ToolUse(("navigate", new JsonObject { ["href"] = "/x" }));
        app.Claude.Text("Asked.");
        var session = await AiApp.NewSessionAsync(Admin);
        var timer = Stopwatch.StartNew();

        var events = await AskAsync(session, Ui(answers: false), async call =>
            // nobody waits: the answer is refused
            (await Admin.PostAsJsonAsync($"/api/v1/ai/sessions/{session}/client-results", new AiClientResult(call.CallId, Opened), Ct)).IsSuccessStatusCode.ShouldBeFalse());

        ResultTheModelGot().ShouldBe(AiUiPrompt.Requested);
        timer.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
    }
}
