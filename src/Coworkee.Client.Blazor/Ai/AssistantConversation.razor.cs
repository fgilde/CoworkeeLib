using System.Text;
using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// One conversation with the assistant: its messages, the answer as it streams in, confirmations of tools that change data, client actions, and the
/// composer with files for the model. Conversations live on the server: the first message creates one (<see cref="SessionChanged"/>), and the
/// conversation follows changes from other tabs through the realtime hub. The assistant window and the AI chats of the chat page show it.
/// </summary>
public partial class AssistantConversation : IAsyncDisposable
{
    /// <summary>The most files of one message, as the server takes them.</summary>
    public const int MaxFiles = 10;

    /// <summary>The largest file.</summary>
    public const long MaxFileBytes = 10 * 1024 * 1024;

    /// <summary>The most bytes of all files of one message.</summary>
    public const long MaxTotalBytes = 20 * 1024 * 1024;

    private readonly CancellationTokenSource _closed = new();
    private readonly List<AiMessageDto> _messages = [];
    private readonly List<AiToolCallDto> _streamCalls = [];
    private readonly List<AssistantActionResult> _streamNotes = [];
    private readonly List<AiFileDto> _files = [];
    // the client actions ran here only, so their notes live in this conversation, by the id of the answer they belong to
    private readonly Dictionary<Guid, IReadOnlyList<AssistantActionResult>> _notes = [];
    private AiSessionDto? _loaded;
    private StringBuilder? _streaming;
    private string? _input;
    private bool _busy;
    private bool _scroll;
    private bool _focus;
    private ElementReference _scroller;
    private ElementReference _textarea;
    private IJSObjectReference? _module;
    private DotNetObjectReference<AssistantConversation>? _self;
    private IAsyncDisposable? _subscription;

    [Inject] private IAssistantApi Api { get; set; } = null!;

    [Inject] private RealtimeClient Realtime { get; set; } = null!;

    [Inject] private AssistantUiContext Ui { get; set; } = null!;

    [Inject] private IEnumerable<IAssistantClientAction> Actions { get; set; } = null!;

    [Inject] private CoworkeeClientOptions Options { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    /// <summary>The conversation to show; null for a new one, created with its first message.</summary>
    [Parameter] public AiSessionDto? Session { get; set; }

    /// <summary>With no <see cref="Session"/>: the id the first message creates the conversation with (a draft the page shows already).</summary>
    [Parameter] public Guid? DraftId { get; set; }

    /// <summary>The conversation was created or changed here (a new title after the first answer).</summary>
    [Parameter] public EventCallback<AiSessionDto> SessionChanged { get; set; }

    /// <summary>An answer starts or ends: the parent may lock what would disturb it.</summary>
    [Parameter] public EventCallback<bool> BusyChanged { get; set; }

    /// <summary>Puts the input in focus once it shows.</summary>
    [Parameter] public bool AutoFocus { get; set; } = true;

    public bool IsBusy => _busy;

    private AiMessageDto Streamed => new(Guid.Empty, "assistant", _streaming?.ToString() ?? string.Empty, [.. _streamCalls], [], null, DateTimeOffset.Now);

    protected override async Task OnInitializedAsync()
    {
        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        if (ClientUser.From(user).TryGetUserId(out var me))
        {
            _subscription = await Realtime.SubscribeAsync(RealtimeTopics.User(me), envelope => InvokeAsync(() => ReceiveAsync(envelope)));
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        if (Session?.Id == _loaded?.Id)
        {
            return;
        }

        _loaded = Session;
        _messages.Clear();
        _notes.Clear();
        _files.Clear();
        if (Session is { } session && !_busy)
        {
            await LoadAsync(session.Id);
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            _self = DotNetObjectReference.Create(this);
            _module = await JS.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/coworkee.js");
            await _module.InvokeVoidAsync("submitOnEnter", _textarea, _self);
            if (AutoFocus)
            {
                await _module.InvokeVoidAsync("focus", _textarea);
            }
        }

        if (_scroll && _module is not null)
        {
            _scroll = false;
            await _module.InvokeVoidAsync("scrollToEnd", _scroller);
        }

        // the input was disabled while the answer streamed in and lost the focus
        if (_focus && _module is not null)
        {
            _focus = false;
            await _module.InvokeVoidAsync("focus", _textarea);
        }
    }

    [JSInvokable]
    public Task SubmitFromEnter() => InvokeAsync(SendAsync);

    /// <summary>Puts <paramref name="text"/> into the input, e.g. a question from the command palette.</summary>
    public void SetInput(string text)
    {
        _input = text;
        _focus = true;
        StateHasChanged();
    }

    public async ValueTask DisposeAsync()
    {
        await _closed.CancelAsync();
        _closed.Dispose();
        if (_subscription is not null)
        {
            await _subscription.DisposeAsync();
        }

        _self?.Dispose();
    }

    // another tab sent a message or the server saved an answer that went on without this tab
    private async Task ReceiveAsync(RealtimeEnvelope envelope)
    {
        if (EntityChangedPayload.From(envelope) is { EntityType: "AiChatSession", IsDeleted: false } change && !_busy && _loaded?.Id.ToString() == change.EntityId)
        {
            await LoadAsync(_loaded.Id);
            StateHasChanged();
        }
    }

    private async Task LoadAsync(Guid id)
    {
        await Snackbar.RunAsync(async () =>
        {
            var detail = await Api.GetSessionAsync(id, _closed.Token);
            if (_loaded?.Id != id)
            {
                return;
            }

            _loaded = new AiSessionDto(detail.Id, detail.Title, detail.UpdatedAt);
            _messages.Clear();
            _messages.AddRange(detail.Messages);
            _scroll = true;
        });
    }

    private async Task PickedAsync(InputFileChangeEventArgs args)
    {
        foreach (var file in args.GetMultipleFiles(MaxFiles + 1))
        {
            if (_files.Count >= MaxFiles)
            {
                Snackbar.Add(L["At most {0} files per message.", MaxFiles], Severity.Warning);
                break;
            }

            var total = _files.Sum(f => f.Data.Length / 4L * 3) + file.Size;
            if (file.Size > MaxFileBytes || total > MaxTotalBytes)
            {
                Snackbar.Add(L["{0} is too large: at most {1} MB per file and {2} MB per message.", file.Name, MaxFileBytes / 1024 / 1024, MaxTotalBytes / 1024 / 1024], Severity.Warning);
                continue;
            }

            try
            {
                using var content = new MemoryStream();
                await using var stream = file.OpenReadStream(MaxFileBytes, _closed.Token);
                await stream.CopyToAsync(content, _closed.Token);
                _files.Add(new AiFileDto(file.Name, string.IsNullOrEmpty(file.ContentType) ? "application/octet-stream" : file.ContentType, Convert.ToBase64String(content.ToArray())));
            }
            catch (IOException)
            {
                Snackbar.Add(L["{0} could not be read.", file.Name], Severity.Error);
            }
        }
    }

    private async Task SendAsync()
    {
        var text = _input?.Trim() ?? string.Empty;
        if ((text.Length == 0 && _files.Count == 0) || _busy)
        {
            return;
        }

        // a coach mark of the last answer goes when the user asks the next question
        if (Services.GetService<GuideSpotlight>() is { } spotlight)
        {
            try
            {
                await spotlight.DismissAsync();
            }
            catch (JSException)
            {
            }
        }

        List<AiFileDto> files = [.. _files];
        var shown = files.Count == 0 ? text : $"{text}\n\n📎 {string.Join(", ", files.Select(f => f.Name))}".TrimStart();
        _input = null;
        _files.Clear();
        var question = new AiMessageDto(Guid.NewGuid(), "user", shown, [], [], null, DateTimeOffset.Now);
        await StreamAsync(
            async () => (_loaded ??= await CreateAsync()).Id,
            (id, ui) => Api.SendAsync(id, text, ui, files.Count == 0 ? null : files, _closed.Token),
            question,
            () =>
            {
                _input = text;
                _files.AddRange(files);
            });
    }

    private async Task<AiSessionDto> CreateAsync()
    {
        var session = await Api.CreateSessionAsync(DraftId, _closed.Token);
        _loaded = session;
        await SessionChanged.InvokeAsync(session);
        return session;
    }

    private Task DecideAsync(bool approve) =>
        _loaded is { } session
            ? StreamAsync(() => Task.FromResult(session.Id), (id, ui) => Api.ConfirmAsync(id, approve, ui, _closed.Token), null, () => { })
            : Task.CompletedTask;

    private IReadOnlyList<AssistantActionResult> NotesOf(Guid messageId) => _notes.TryGetValue(messageId, out var notes) ? notes : [];

    // an action of the app may fail in any way; the answer goes on and shows it
    private async Task<AssistantActionResult> RunActionAsync(AiClientActionCall call)
    {
        if (Actions.FirstOrDefault(a => a.Name == call.Name) is not { } action)
        {
            return new AssistantActionResult(false, L["Unknown action: {0}", call.Name]);
        }

        try
        {
            using var arguments = JsonDocument.Parse(call.Arguments);
            return await action.RunAsync(arguments.RootElement, _closed.Token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new AssistantActionResult(false, L["The action {0} failed.", call.Name]);
        }
    }

    /// <summary>
    /// Answers a read of the assistant from the local copy (client entities), as the server's query_data would; the server waits for it and runs the
    /// read itself when this cannot answer (null) or fails.
    /// </summary>
    private async Task AnswerLocallyAsync(Guid session, AiClientActionCall call)
    {
        string? output = null;
        try
        {
            var query = JsonSerializer.Deserialize<LocalQuery>(call.Arguments, Contracts.CoworkeeJson.Web);
            if (query is { EntitySet.Length: > 0 } && Services.GetService<Data.IClientDataCache>() is { } cache
                && await cache.QueryLocallyAsync(query.EntitySet, new Data.ODataQuery
                {
                    // as query_data: at most 50 rows
                    Filter = query.Filter, OrderBy = query.OrderBy, Select = query.Select, Top = Math.Clamp(query.Top ?? 20, 1, 50), Skip = Math.Max(0, query.Skip ?? 0),
                }, _closed.Token) is { } rows)
            {
                output = JsonSerializer.Serialize(rows, Contracts.CoworkeeJson.Web);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            output = null;
        }

        try
        {
            await Api.SendClientResultAsync(session, new AiClientResult(call.CallId, output), _closed.Token);
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // the server runs the read itself once it stops waiting
        }
    }

    /// <summary>Tells the waiting server what an answering client action did; it goes on with "requested" when this does not arrive.</summary>
    private async Task AnswerAsync(Guid session, AiClientActionCall call, AssistantActionResult done)
    {
        var answer = JsonSerializer.SerializeToNode(done.Answer ?? new { done.Succeeded, done.Note }, Contracts.CoworkeeJson.Web);
        var output = answer is System.Text.Json.Nodes.JsonObject ? answer.ToJsonString() : new System.Text.Json.Nodes.JsonObject { ["result"] = answer }.ToJsonString();
        try
        {
            await Api.SendClientResultAsync(session, new AiClientResult(call.CallId, output), _closed.Token);
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // the server goes on with "requested" once it stops waiting
        }
    }

    private sealed record LocalQuery(string? EntitySet, string? Filter, string? OrderBy, int? Top, int? Skip, string? Select);

    private async Task SetBusyAsync(bool busy)
    {
        _busy = busy;
        await BusyChanged.InvokeAsync(busy);
    }

    /// <summary>Shows the answer as it streams in and runs the client actions it asks for; on failure the question goes back into the input.</summary>
    private async Task StreamAsync(Func<Task<Guid>> session, Func<Guid, AiUiContext, IAsyncEnumerable<AiStreamEvent>> stream, AiMessageDto? question, Action restore)
    {
        await SetBusyAsync(true);
        _streaming = new StringBuilder();
        _streamCalls.Clear();
        _streamNotes.Clear();
        if (question is not null)
        {
            _messages.Add(question);
        }

        _scroll = true;
        StateHasChanged();
        string? failure = null;
        try
        {
            var id = await session();
            await foreach (var item in stream(id, await Ui.BuildAsync(_closed.Token)))
            {
                switch (item.Type)
                {
                    case AiStreamEvent.Delta:
                        _streaming.Append(item.Text);
                        break;
                    case AiStreamEvent.Tool when item.ToolCall is not null:
                        _streamCalls.Add(item.ToolCall);
                        break;
                    case AiStreamEvent.ClientAction when item.Action is not null:
                        var done = await RunActionAsync(item.Action);
                        _streamNotes.Add(done);
                        if (Actions.FirstOrDefault(a => a.Name == item.Action.Name) is { Answers: true })
                        {
                            await AnswerAsync(id, item.Action, done);
                        }

                        break;
                    case AiStreamEvent.ClientQuery when item.Action is not null:
                        await AnswerLocallyAsync(id, item.Action);
                        break;
                    case AiStreamEvent.Done when item.Message is not null:
                        _messages.Add(item.Message);
                        if (_streamNotes.Count > 0)
                        {
                            _notes[item.Message.Id] = [.. _streamNotes];
                        }

                        break;
                    case AiStreamEvent.Error:
                        failure = item.Text;
                        break;
                }

                _scroll = true;
                StateHasChanged();
            }
        }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested)
        {
            return;
        }
        catch (ApiException exception)
        {
            failure = SnackbarApiExtensions.Describe(exception);
        }
        catch (HttpRequestException)
        {
            failure = L["The assistant did not answer. Try again."];
        }
        finally
        {
            _streaming = null;
            await SetBusyAsync(false);
        }

        if (failure is not null)
        {
            if (question is not null)
            {
                _messages.Remove(question);
            }

            restore();
            Snackbar.Add(failure, Severity.Error);
            StateHasChanged();
        }

        if (failure is null && _loaded is { } current)
        {
            await LoadAsync(current.Id);
            if (_loaded is { } reloaded)
            {
                await SessionChanged.InvokeAsync(reloaded);
            }
        }

        // also when Enter sent it: calls from JavaScript do not render on their own
        _focus = true;
        StateHasChanged();
    }
}
