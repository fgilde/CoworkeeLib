using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.Authentication;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts;
using Coworkee.Core.Modularity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.Identity;
using Coworkee.Identity.Setup;
using Coworkee.Infrastructure.Outbox;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

[assembly: AssemblyFixture(typeof(Coworkee.Ai.Tests.AiApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.Ai.Tests;

public sealed class AiApp : DatabaseFixture
{
    public WebApplication App { get; private set; } = null!;

    public FakeClaude Claude { get; } = new();

    public FakeN8n N8n { get; } = new();

    public CapturedLogs Logs { get; } = new();

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Coworkee:SetupToken"] = "token",
            ["ConnectionStrings:test"] = ConnectionString,
            ["Coworkee:Jobs:ConnectionStringName"] = "test",
            ["Coworkee:Jobs:RunServer"] = "false",
            ["Coworkee:Database:Provider"] = Provider,
            ["Coworkee:Settings:Defaults:Ai.Enabled"] = "true",
            ["Coworkee:Settings:Defaults:Ai.ApiKey"] = "test-key",
            ["Coworkee:ApiKeys:MaxActivePerUser"] = "4",
            ["Coworkee:RateLimiting:Policies:apiKeys:PermitLimit"] = "8",
            ["Coworkee:N8n:Url"] = "http://n8n.test:5678",
            ["Coworkee:N8n:ApiKey"] = FakeN8n.Key,
        });
        builder.Logging.AddProvider(Logs);
        builder.AddCoworkee<TestAiModule>();
        builder.Services.AddTestAuthentication();
        builder.Services.AddCoworkeeApiKeys();
        builder.Services.AddHttpClient(AiChat.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Claude);
        builder.Services.AddHttpClient(N8nAiCredential.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => N8n);
        App = builder.Build();
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AiTestDbContext>().Database.EnsureCreatedAsync();
        }

        App.UseCoworkee();
        App.MapGet("/test/claims", (System.Security.Claims.ClaimsPrincipal user) => user.Claims.Select(c => new[] { c.Type, c.Value })).RequireAuthorization();
        // checks Notes.View on one note: the resource path of the permission checker (InScopeAsync)
        App.MapGet("/test/tenant-notes/{id:guid}", async (Guid id, IPermissionChecker permissions, CancellationToken ct) =>
            await permissions.IsGrantedAsync(NotePermissions.View, nameof(TenantNote), id, ct) ? Results.Ok() : Results.StatusCode(403)).RequireAuthorization();
        // an app endpoint dispatching a request that checks no permission (ListNotes)
        App.MapGet("/test/notes", (IDispatcher dispatcher, CancellationToken ct) => dispatcher.SendAsync(new ListNotes(null), ct).ToHttpResult()).RequireAuthorization();
        App.MapGet("/test/notes-as-system", (ISystemDispatcher system, CancellationToken ct) => system.SendAsync(new ListNotes(null), [], ct).ToHttpResult()).RequireAuthorization();
        await App.StartAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await base.DisposeAsync();
    }

    public async Task<SetupResultDto> SetupAsync()
    {
        await ResetAsync();
        Claude.Reset();
        App.Services.GetRequiredService<SystemStateCache>().Reset();
        await App.Services.GetRequiredService<Microsoft.Extensions.Caching.Hybrid.HybridCache>().RemoveByTagAsync("coworkee:settings");
        var response = await App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    public HttpClient As(Guid userId, Guid tenantId) => App.GetTestClient().AsUser(userId, tenantId);

    /// <summary>A new user of the admin's organisation with a new role granting <paramref name="permissions"/>.</summary>
    public async Task<Guid> UserAsync(HttpClient admin, params string[] permissions)
    {
        var ct = TestContext.Current.CancellationToken;
        var user = (await (await admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest($"{Guid.NewGuid():N}@acme.test", "Passw0rd!x", "Some", "One"), ct))
            .Content.ReadFromJsonAsync<UserDto>(ct))!.Id;
        if (permissions.Length > 0)
        {
            await SetRolesAsync(admin, user, await RoleAsync(admin, permissions));
        }

        return user;
    }

    public static async Task<Guid> RoleAsync(HttpClient admin, params string[] permissions)
    {
        var ct = TestContext.Current.CancellationToken;
        var role = (await (await admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest("Role " + Guid.NewGuid().ToString("N")[..6], null), ct)).Content.ReadFromJsonAsync<Guid>(ct))!;
        (await admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), ct)).EnsureSuccessStatusCode();
        return role;
    }

    public static async Task SetRolesAsync(HttpClient admin, Guid user, params Guid[] roles) =>
        (await admin.PutAsJsonAsync($"/api/v1/identity/users/{user}/roles", new IdListRequest(roles), TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();

    /// <summary>A new session of the client's user.</summary>
    public static async Task<Guid> NewSessionAsync(HttpClient client) =>
        (await (await client.PostAsJsonAsync("/api/v1/ai/sessions", new AiSessionRequest(null), TestContext.Current.CancellationToken))
            .Content.ReadFromJsonAsync<AiSessionDto>(TestContext.Current.CancellationToken))!.Id;

    /// <summary>Sends a message (or a decision) and reads the streamed answer to its end.</summary>
    public static async Task<IReadOnlyList<AiStreamEvent>> StreamAsync(HttpClient client, Guid session, object body, string path = "messages")
    {
        var response = await client.PostAsJsonAsync($"/api/v1/ai/sessions/{session}/{path}", body, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/x-ndjson");
        var lines = (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return [.. lines.Select(l => System.Text.Json.JsonSerializer.Deserialize<AiStreamEvent>(l, System.Text.Json.JsonSerializerOptions.Web)!)];
    }

    public static Task<IReadOnlyList<AiStreamEvent>> AskAsync(HttpClient client, Guid session, string text) => StreamAsync(client, session, new AiSendRequest(text));

    public async Task<T> InDbAsync<T>(Func<AiTestDbContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var scope = App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AiTestDbContext>());
    }
}

/// <summary>Stands in for n8n's credentials API: keeps the credentials by id (PATCH of a missing one: 404), records every call, fails with <see cref="Failure"/>.</summary>
public sealed class FakeN8n : HttpMessageHandler
{
    public const string Key = "n8n_api_test-key";

    public ConcurrentDictionary<string, JsonObject> Credentials { get; } = new();

    public ConcurrentQueue<(HttpMethod Method, string Path, string? ApiKey, JsonObject? Body)> Calls { get; } = new();

    /// <summary>n8n's message of a refused PATCH or POST (400).</summary>
    public string? Failure { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken))!.AsObject();
        var path = request.RequestUri!.AbsolutePath;
        Calls.Enqueue((request.Method, path, request.Headers.TryGetValues("X-N8N-API-KEY", out var keys) ? keys.Single() : null, body));
        var id = path["/api/v1/credentials/".Length..];
        if (Failure is { } failure && request.Method != HttpMethod.Delete)
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(new JsonObject { ["message"] = failure }.ToJsonString()) };
        }

        var found = request.Method == HttpMethod.Post ? Credentials.TryAdd(body!["id"]!.GetValue<string>(), body)
            : request.Method == HttpMethod.Delete ? Credentials.TryRemove(id, out _)
            : Credentials.ContainsKey(id) && (Credentials[id] = body!) is not null;
        return new HttpResponseMessage(found ? HttpStatusCode.OK : request.Method == HttpMethod.Post ? HttpStatusCode.Conflict : HttpStatusCode.NotFound)
        {
            Content = new StringContent("{}"),
        };
    }
}

/// <summary>Stands in for the Claude API: answers with queued messages and keeps the request bodies.</summary>
public sealed class FakeClaude : HttpMessageHandler
{
    private readonly ConcurrentQueue<string> _responses = new();

    public ConcurrentQueue<JsonObject> Requests { get; } = new();

    /// <summary>Address and headers of every request, model lists included.</summary>
    public ConcurrentQueue<(Uri Uri, Dictionary<string, string> Headers)> Calls { get; } = new();

    /// <summary>The answer to GET requests (model lists).</summary>
    public string Models { get; set; } = EmptyModels;

    private const string EmptyModels = "{\"data\":[]}";

    public void Reset()
    {
        _responses.Clear();
        Requests.Clear();
        Calls.Clear();
        Models = EmptyModels;
    }

    public void Text(string text) => Enqueue("end_turn", new JsonObject { ["type"] = "text", ["text"] = text });

    /// <summary>The next request is refused as the API refuses what the model cannot take (400 invalid_request_error).</summary>
    public void Refuse(string message) => _responses.Enqueue(RefusedPrefix + message);

    private const string RefusedPrefix = "!refused:";

    public void ToolUse(params (string Name, JsonObject Input)[] uses) => ToolUseStopping("tool_use", uses);

    public void ToolUseStopping(string stopReason, params (string Name, JsonObject Input)[] uses) =>
        Enqueue(stopReason, [.. uses.Select((u, i) => new JsonObject
        {
            ["type"] = "tool_use",
            ["id"] = $"toolu_{Guid.NewGuid():N}",
            ["name"] = u.Name,
            ["input"] = u.Input,
            ["caller"] = new JsonObject { ["type"] = "direct" },
        })]);

    private void Enqueue(string stopReason, params JsonNode[] content) =>
        _responses.Enqueue(new JsonObject
        {
            ["id"] = $"msg_{Guid.NewGuid():N}",
            ["type"] = "message",
            ["role"] = "assistant",
            ["model"] = AiSettings.DefaultModel,
            ["content"] = new JsonArray(content),
            ["stop_reason"] = stopReason,
            ["stop_sequence"] = null,
            ["usage"] = new JsonObject { ["input_tokens"] = 1, ["output_tokens"] = 1 },
        }.ToJsonString());

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls.Enqueue((request.RequestUri!, request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase)));
        if (request.Method == HttpMethod.Get)
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Models, Encoding.UTF8, "application/json") };
        }

        var sent = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
        Requests.Enqueue(sent);
        if (_responses.TryDequeue(out var refused) && refused.StartsWith(RefusedPrefix, StringComparison.Ordinal))
        {
            var error = new JsonObject { ["type"] = "error", ["error"] = new JsonObject { ["type"] = "invalid_request_error", ["message"] = refused[RefusedPrefix.Length..] } };
            return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(error.ToJsonString(), Encoding.UTF8, "application/json") };
        }

        var body = refused;
        if (body is null)
        {
            return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("""{"type":"error","error":{"type":"api_error","message":"no answer queued"}}""") };
        }

        return sent["stream"]?.GetValue<bool>() == true
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ServerSentEvents(JsonNode.Parse(body)!.AsObject()), Encoding.UTF8, "text/event-stream") }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    // the message as the streaming Messages API sends it: text in two deltas, tool input as JSON deltas
    private static string ServerSentEvents(JsonObject message)
    {
        var events = new StringBuilder();
        void Event(string type, JsonObject data)
        {
            data["type"] = type;
            events.Append("event: ").Append(type).Append("\ndata: ").Append(data.ToJsonString()).Append("\n\n");
        }

        var content = message["content"]!.AsArray().Select(c => c!.DeepClone().AsObject()).ToList();
        var start = message.DeepClone().AsObject();
        start["content"] = new JsonArray();
        start["stop_reason"] = null;
        Event("message_start", new JsonObject { ["message"] = start });
        for (var index = 0; index < content.Count; index++)
        {
            var block = content[index];
            if (block["type"]!.GetValue<string>() == "text")
            {
                var text = block["text"]!.GetValue<string>();
                Event("content_block_start", new JsonObject { ["index"] = index, ["content_block"] = new JsonObject { ["type"] = "text", ["text"] = "" } });
                foreach (var part in new[] { text[..(text.Length / 2)], text[(text.Length / 2)..] })
                {
                    Event("content_block_delta", new JsonObject { ["index"] = index, ["delta"] = new JsonObject { ["type"] = "text_delta", ["text"] = part } });
                }
            }
            else
            {
                var input = block["input"]!.ToJsonString();
                block["input"] = new JsonObject();
                Event("content_block_start", new JsonObject { ["index"] = index, ["content_block"] = block });
                Event("content_block_delta", new JsonObject { ["index"] = index, ["delta"] = new JsonObject { ["type"] = "input_json_delta", ["partial_json"] = input } });
            }

            Event("content_block_stop", new JsonObject { ["index"] = index });
        }

        Event("message_delta", new JsonObject
        {
            ["delta"] = new JsonObject { ["stop_reason"] = message["stop_reason"]!.DeepClone(), ["stop_sequence"] = null },
            ["usage"] = new JsonObject { ["output_tokens"] = 1 },
        });
        Event("message_stop", []);
        return events.ToString();
    }
}

public sealed class AiTestDbContext(DbContextOptions<AiTestDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

[DependsOn(typeof(CoworkeeAiModule), typeof(CoworkeeIdentityModule), typeof(Coworkee.OData.CoworkeeODataModule))]
public sealed class TestAiModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddCoworkeeDbContext<AiTestDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test"));
        context.Services.AddCoworkeeOutboxProcessing<AiTestDbContext>();
        context.Services.AddMessagingFromAssembly(typeof(TestAiModule).Assembly);
        context.Services.AddSingleton<IModelContributor, NoteModel>();
        context.Services.AddSingleton<IPermissionDefinitionContributor, NotePermissions>();
        context.Services.AddODataEntity<TenantNote>("TenantNotes", NotePermissions.View);
        context.Services.AddAiTool<AddNote>("add_note", "Adds a note.");
        context.Services.AddAiTool<FailNote>("fail_note", "Tries to add a note and fails.");
        context.Services.AddAiTool<ListNotes>("list_notes", "Lists the notes.");
        context.Services.AddAiTool<DeleteNote>("delete_note", "Deletes a note by title.");
        context.Services.AddAiTool<OpenNoteCard>("open_note_card", "Opens a note card.");
    }
}

[NotAudited]
public sealed class Note : AggregateRoot
{
    public required string Title { get; set; }

    public Guid? CreatedBy { get; set; }
}

/// <summary>A note of one organisation, read through the OData set TenantNotes (Notes.View).</summary>
[NotAudited]
public sealed class TenantNote : AggregateRoot, IMultiTenant
{
    public Guid TenantId { get; set; }

    public required string Title { get; set; }
}

internal sealed class NoteModel : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Note>().ToTable("Notes");
        modelBuilder.Entity<TenantNote>().ToTable("TenantNotes");
    }
}

internal sealed class NotePermissions : IPermissionDefinitionContributor
{
    public const string Write = "Notes.Write";

    public const string View = "Notes.View";

    /// <summary>A view permission outside the administration that implies one inside it (Identity): no publishable key may carry it.</summary>
    public const string SharedView = "Notes.Shared.View";

    public void Define(PermissionDefinitionContext context) => context.Group("Notes", "Notes").Add(Write, "Write notes").Add(View, "View notes")
        .Add(SharedView, "View notes with their authors", IdentityPermissions.Users.View);
}

/// <summary>A note to add.</summary>
[RequiresPermission(NotePermissions.Write)]
[EntityPage("/notes/by-title/{Title}")]
public sealed record AddNote(string Title) : ICommand<Result<Guid>>;

/// <summary>Opens a note card: its result type names its page.</summary>
[RequiresPermission(NotePermissions.Write)]
public sealed record OpenNoteCard(string Title) : ICommand<Result<NoteCardDto>>;

[EntityPage("/notes/{Id}")]
public sealed record NoteCardDto(Guid Id, string Title);

[RequiresPermission(NotePermissions.Write)]
public sealed record FailNote(string Title) : ICommand<Result<Guid>>;

public sealed record ListNotes(string? Contains) : IQuery<Result<IReadOnlyList<string>>>;

/// <summary>Counts the notes, mapped from its route attribute as apps map their requests; the handler sends <see cref="ListNotes"/> in turn.</summary>
[Get("/api/v1/test/note-count")]
[RequiresPermission(NotePermissions.View)]
[AiTool(Exclude = true)]
public sealed record TallyNotes : IQuery<Result<int>>;

internal sealed class TallyNotesHandler(IDispatcher dispatcher) : IHandler<TallyNotes, Result<int>>
{
    public async Task<Result<int>> HandleAsync(TallyNotes query, CancellationToken cancellationToken) =>
        await dispatcher.SendAsync(new ListNotes(null), cancellationToken) is { IsSuccess: true } notes ? notes.Value.Count : Error.Forbidden("notes", "The inner request failed.");
}

[RequiresPermission(NotePermissions.Write)]
public sealed record DeleteNote(string Title) : ICommand<Result>;

internal sealed class NoteHandlers(CoworkeeDbContext db, ICurrentUser currentUser)
    : IHandler<AddNote, Result<Guid>>, IHandler<FailNote, Result<Guid>>, IHandler<OpenNoteCard, Result<NoteCardDto>>, IHandler<ListNotes, Result<IReadOnlyList<string>>>, IHandler<DeleteNote, Result>
{
    public async Task<Result> HandleAsync(DeleteNote command, CancellationToken cancellationToken)
    {
        db.RemoveRange(await db.Set<Note>().Where(n => n.Title == command.Title).ToListAsync(cancellationToken));
        return Result.Success();
    }

    public Task<Result<Guid>> HandleAsync(AddNote command, CancellationToken cancellationToken)
    {
        var note = new Note { Title = command.Title, CreatedBy = currentUser.UserId };
        db.Add(note);
        return Task.FromResult<Result<Guid>>(note.Id);
    }

    public Task<Result<NoteCardDto>> HandleAsync(OpenNoteCard command, CancellationToken cancellationToken) =>
        Task.FromResult<Result<NoteCardDto>>(new NoteCardDto(Guid.NewGuid(), command.Title));

    public Task<Result<Guid>> HandleAsync(FailNote command, CancellationToken cancellationToken)
    {
        db.Add(new Note { Title = command.Title, CreatedBy = currentUser.UserId });
        return Task.FromResult<Result<Guid>>(Error.Validation(nameof(command.Title), "Notes like this are not allowed."));
    }

    public async Task<Result<IReadOnlyList<string>>> HandleAsync(ListNotes query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<string>>.Success(await db.Set<Note>().Where(n => query.Contains == null || n.Title.Contains(query.Contains)).Select(n => n.Title).ToListAsync(cancellationToken));
}
