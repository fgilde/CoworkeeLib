using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Coworkee.Application.Ai;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Ai.Tests;

/// <summary>Files for the model in AI chats, and the assistant mentioned in a chat of people (<see cref="IAiChatResponder"/>).</summary>
public sealed class AiChatFilesTests(AiApp app) : IAsyncLifetime
{
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task Ai_chats_pass_files_to_the_model_with_their_question_and_keep_only_the_names()
    {
        var session = await AiApp.NewSessionAsync(Admin);
        app.Claude.Text("A tiny picture, a plan and notes.");

        var answer = await AiApp.StreamAsync(Admin, session, new AiSendRequest("What is in these?", null,
        [
            File("dot.png", "image/png", Png),
            File("plan.pdf", "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.4 tiny")),
            File("notes.txt", "text/plain", Encoding.UTF8.GetBytes("buy milk")),
            File("archive.zip", "application/zip", [1, 2, 3]),
        ]));

        answer[^1].Message!.Text.ShouldBe("A tiny picture, a plan and notes.");
        var content = app.Claude.Requests.Single()["messages"]!.AsArray()[^1]!["content"]!.AsArray();
        content.Select(c => c!["type"]!.GetValue<string>()).ShouldBe(["text", "image", "document", "text", "text"]);
        content[0]!["text"]!.GetValue<string>().ShouldStartWith("What is in these?");
        content[1]!["source"]!["media_type"]!.GetValue<string>().ShouldBe("image/png");
        content[2]!["source"]!["media_type"]!.GetValue<string>().ShouldBe("application/pdf");
        content[3]!["text"]!.GetValue<string>().ShouldContain("buy milk");
        content[4]!["text"]!.GetValue<string>().ShouldContain("archive.zip");

        var kept = (await Admin.GetFromJsonAsync<AiSessionDetailDto>($"/api/v1/ai/sessions/{session}", Ct))!.Messages;
        kept[0].Text.ShouldBe("What is in these?\n\n📎 dot.png, plan.pdf, notes.txt, archive.zip");
        // the title is the question, not the names of its files
        (await Admin.GetFromJsonAsync<AiSessionDetailDto>($"/api/v1/ai/sessions/{session}", Ct))!.Title.ShouldBe("What is in these?");

        // the next question carries no files: the model has its answer about them
        app.Claude.Text("Yes.");
        await AiApp.AskAsync(Admin, session, "Sure?");
        app.Claude.Requests.Last()["messages"]!.AsArray().SelectMany(m => m!["content"] is JsonArray parts ? parts : [])
            .ShouldAllBe(c => c!["type"]!.GetValue<string>() == "text");
    }

    [Fact]
    public async Task A_message_with_files_only_names_them_and_bad_files_are_refused()
    {
        var session = await AiApp.NewSessionAsync(Admin);
        app.Claude.Text("A dot.");
        (await AiApp.StreamAsync(Admin, session, new AiSendRequest("", null, [File("dot.png", "image/png", Png)])))[^1].Message!.Text.ShouldBe("A dot.");
        (await Admin.GetFromJsonAsync<AiSessionDetailDto>($"/api/v1/ai/sessions/{session}", Ct))!.Messages[0].Text.ShouldBe("📎 dot.png");
        (await Admin.GetFromJsonAsync<AiSessionDetailDto>($"/api/v1/ai/sessions/{session}", Ct))!.Title.ShouldBe("📎 dot.png");

        var many = Enumerable.Range(0, AiFiles.MaxFiles + 1).Select(i => File($"{i}.png", "image/png", Png)).ToList();
        (await SendAsync(session, many)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(session, [new AiFileDto("x.png", "image/png", "not base64!")])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(session, [File("big.bin", "application/octet-stream", new byte[AiFiles.MaxBytes + 1])])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(session, [File("a.bin", "application/octet-stream", new byte[AiFiles.MaxBytes]), File("b.bin", "application/octet-stream", new byte[AiFiles.MaxBytes]),
            File("c.bin", "application/octet-stream", [1])])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var nobody = app.As(await app.UserAsync(Admin), _setup.TenantId);
        (await nobody.PostAsJsonAsync($"/api/v1/ai/sessions/{session}/messages", new AiSendRequest("hi", null, [File("dot.png", "image/png", Png)]), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        app.Claude.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Mentioned_in_a_chat_the_assistant_acts_as_the_one_who_asked_and_only_reads()
    {
        app.Claude.ToolUse(("add_note", new JsonObject { ["title"] = "planted" }), ("list_notes", new JsonObject()));
        app.Claude.Text("Hi all.");
        var deltas = new List<string>();

        var reply = await AnswerAsync(_setup.AdminUserId,
        [
            new AiChatTurn("Ada", "The March numbers are in."),
            new AiChatTurn("AI", "Noted.", FromAssistant: true),
            new AiChatTurn("Bob", "@AI hello", Files: [new AiChatFile("dot.png", "image/png", Png), new AiChatFile("huge.pdf", "application/pdf", ReadOnlyMemory<byte>.Empty)]),
        ], deltas);

        reply.ShouldBe(new AiChatReply("Hi all."));
        string.Concat(deltas).ShouldBe("Hi all.");
        var request = app.Claude.Requests.First();
        request["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ShouldNotContain("add_note");
        request["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ShouldContain("list_notes");
        request["system"]!.ToJsonString().ShouldContain("A chat of people");
        var messages = request["messages"]!.AsArray();
        messages.Select(m => m!["role"]!.GetValue<string>()).ShouldBe(["user", "assistant", "user"]);
        messages[0]!["content"]!.ToJsonString().ShouldContain("Ada: The March numbers are in.");
        var last = messages[2]!["content"]!.AsArray();
        last.Select(c => c!["type"]!.GetValue<string>()).ShouldBe(["text", "image", "text"]);
        last[0]!["text"]!.GetValue<string>().ShouldBe("Bob: @AI hello");
        last[2]!["text"]!.GetValue<string>().ShouldContain("huge.pdf");

        // the planted change never ran, the read ran as the user who asked
        (await app.InDbAsync(db => db.Set<Note>().CountAsync(Ct))).ShouldBe(0);
        (await app.InDbAsync(db => db.Set<AiToolCall>().Where(c => c.Tool == "list_notes").Select(c => c.UserId).SingleAsync(Ct))).ShouldBe(_setup.AdminUserId);
    }

    [Fact]
    public async Task Mentioned_by_someone_who_may_not_use_it_the_assistant_says_so_without_asking_the_model()
    {
        var nobody = await app.UserAsync(Admin);

        var reply = await AnswerAsync(nobody, [new AiChatTurn("Bob", "@AI hi")], []);

        reply.ShouldBe(new AiChatReply(string.Empty, "You may not use the assistant."));
        app.Claude.Requests.ShouldBeEmpty();
        await using var scope = app.App.Services.CreateAsyncScope();
        using (CurrentUserScope.Begin(new ImpersonatedUser(nobody, _setup.TenantId)))
        {
            (await scope.ServiceProvider.GetRequiredService<IAiChatResponder>().IsAvailableAsync(Ct)).ShouldBeFalse();
        }

        using (CurrentUserScope.Begin(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId)))
        {
            (await scope.ServiceProvider.GetRequiredService<IAiChatResponder>().IsAvailableAsync(Ct)).ShouldBeTrue();
        }
    }

    [Fact]
    public async Task A_model_that_cannot_read_pictures_answers_once_more_without_them_and_the_answer_says_so()
    {
        var session = await AiApp.NewSessionAsync(Admin);
        app.Claude.Refuse("This model does not support image input.");
        app.Claude.Text("The notes say: buy milk.");

        var events = await AiApp.StreamAsync(Admin, session, new AiSendRequest("What is in these?", null,
            [File("dot.png", "image/png", Png), File("notes.txt", "text/plain", Encoding.UTF8.GetBytes("buy milk"))]));

        var note = $"_{AiNotes.PicturesUnread}_";
        events.ShouldNotContain(e => e.Type == AiStreamEvent.Error);
        events[^1].Message!.Text.ShouldBe("The notes say: buy milk.\n\n" + note);
        string.Concat(events.Where(e => e.Type == AiStreamEvent.Delta).Select(e => e.Text)).ShouldBe("The notes say: buy milk.\n\n" + note);
        var retried = app.Claude.Requests.Last()["messages"]!.AsArray()[^1]!["content"]!.AsArray();
        retried.Select(c => c!["type"]!.GetValue<string>()).ShouldBe(["text", "text", "text"]);
        retried[1]!["text"]!.GetValue<string>().ShouldContain("dot.png");
        app.Claude.Requests.Count.ShouldBe(2);
        (await Admin.GetFromJsonAsync<AiSessionDetailDto>($"/api/v1/ai/sessions/{session}", Ct))!.Messages[^1].Text.ShouldEndWith(note);

        // mentioned in a chat the same
        app.Claude.Refuse("This model does not support image input.");
        app.Claude.Text("A picture I cannot see.");
        var reply = await AnswerAsync(_setup.AdminUserId, [new AiChatTurn("Bob", "@AI what is this?", Files: [new AiChatFile("dot.png", "image/png", Png)])], []);
        reply.ShouldBe(new AiChatReply("A picture I cannot see.\n\n" + note));

        // without pictures there is nothing to leave out: the failure stays
        app.Claude.Refuse("Bad request.");
        (await AnswerAsync(_setup.AdminUserId, [new AiChatTurn("Bob", "@AI hi")], [])).Error.ShouldNotBeNull();
        app.Claude.Requests.Count.ShouldBe(5);
    }

    [Fact]
    public async Task A_failed_first_question_leaves_the_conversation_as_new_with_its_title()
    {
        var session = await AiApp.NewSessionAsync(Admin);
        app.Claude.Refuse("Bad request.");

        var events = await AiApp.AskAsync(Admin, session, "Which orders are late?");

        events[^1].Type.ShouldBe(AiStreamEvent.Error);
        var kept = (await Admin.GetFromJsonAsync<AiSessionDetailDto>($"/api/v1/ai/sessions/{session}", Ct))!;
        (kept.Title, kept.Messages.Count).ShouldBe(("New conversation", 0));

        // a later failure keeps the title of the first question
        app.Claude.Text("Two.");
        await AiApp.AskAsync(Admin, session, "How many orders?");
        app.Claude.Refuse("Bad request.");
        await AiApp.AskAsync(Admin, session, "And late?");
        (await Admin.GetFromJsonAsync<AiSessionDetailDto>($"/api/v1/ai/sessions/{session}", Ct))!.Title.ShouldBe("How many orders?");
    }

    [Fact]
    public async Task A_conversation_takes_the_id_its_draft_was_shown_with_and_no_id_twice()
    {
        var id = Guid.CreateVersion7();

        var created = await (await Admin.PostAsJsonAsync("/api/v1/ai/sessions", new AiSessionRequest(null, id), Ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<AiSessionDto>(Ct);

        created!.Id.ShouldBe(id);
        (await Admin.PostAsJsonAsync("/api/v1/ai/sessions", new AiSessionRequest(null, id), Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        // of another user neither: his conversation is not taken over
        var other = app.As(await app.UserAsync(Admin, AiPermissions.Chat), _setup.TenantId);
        (await other.PostAsJsonAsync("/api/v1/ai/sessions", new AiSessionRequest(null, id), Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await other.GetAsync($"/api/v1/ai/sessions/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Admin.PostAsJsonAsync("/api/v1/ai/sessions", new AiSessionRequest(null, Guid.Empty), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var nobody = app.As(await app.UserAsync(Admin), _setup.TenantId);
        (await nobody.PostAsJsonAsync("/api/v1/ai/sessions", new AiSessionRequest(null, Guid.CreateVersion7()), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private async Task<AiChatReply> AnswerAsync(Guid userId, IReadOnlyList<AiChatTurn> history, List<string> deltas)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(userId, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IAiChatResponder>().AnswerAsync(history, text =>
        {
            deltas.Add(text);
            return Task.CompletedTask;
        }, Ct);
    }

    private Task<HttpResponseMessage> SendAsync(Guid session, IReadOnlyList<AiFileDto> files) =>
        Admin.PostAsJsonAsync($"/api/v1/ai/sessions/{session}/messages", new AiSendRequest("look", null, files), Ct);

    private static AiFileDto File(string name, string type, byte[] content) => new(name, type, Convert.ToBase64String(content));
}
