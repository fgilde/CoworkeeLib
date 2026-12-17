using System.ComponentModel;
using Coworkee.Cli.Spec;
using Coworkee.Cli.Spec.Assistant;

namespace Coworkee.Ide;

/// <summary>
/// The conversation of the assistant page with an AI coding tool of this machine, in the solution's folder with <c>coworkee mcp</c>; it outlives the
/// page, so a run goes on and the chat stays while another page is open. After a run the IDE reloads changed projects, like after an operation.
/// </summary>
public sealed class AssistantSession(IIdeBackend backend, IdeChannel channel)
{
    private readonly Lock _gate = new();
    private IReadOnlyList<InstalledTool>? _installed;
    private CancellationTokenSource? _cancel;
    private string? _session;

    /// <summary>Finds the installed tools; tests put fakes in.</summary>
    public Func<IReadOnlyList<InstalledTool>> Detect { get; set; } = AssistantTool.Detect;

    /// <summary>Runs one turn; tests put a fake in, so no real tool (and no cost) is involved.</summary>
    public AssistantRun Run { get; set; } = AssistantRunner.RunAsync;

    /// <summary>The tools of this machine, looked for at the first use and on <see cref="Refresh"/>.</summary>
    public IReadOnlyList<InstalledTool> Installed => _installed ?? Refresh();

    public InstalledTool? Tool
    {
        get
        {
            _ = Installed;
            return _tool;
        }

        set => _tool = value;
    }

    private InstalledTool? _tool;

    /// <summary>"May change the app": off by default, the tool then only reads files and calls the Coworkee tools that write nothing.</summary>
    public bool AllowChanges { get; set; }

    // 1 while a run goes on: claimed atomically, the session is one for every circuit
    private int _running;

    public bool IsRunning => Volatile.Read(ref _running) == 1;

    public IReadOnlyList<AssistantChatMessage> Messages
    {
        get
        {
            lock (_gate)
            {
                return [.. _messages];
            }
        }
    }

    private readonly List<AssistantChatMessage> _messages = [];

    /// <summary>Something changed: text came in, a run started or ended.</summary>
    public event Action? Updated;

    public IReadOnlyList<InstalledTool> Refresh()
    {
        _installed = Detect();
        _tool = _installed.FirstOrDefault(t => t.Tool.Id == _tool?.Tool.Id) ?? _installed.FirstOrDefault();
        Updated?.Invoke();
        return _installed;
    }

    public void NewConversation()
    {
        if (IsRunning)
        {
            return;
        }

        lock (_gate)
        {
            _messages.Clear();
        }

        _session = null;
        Updated?.Invoke();
    }

    public void Cancel() => _cancel?.Cancel();

    /// <summary>
    /// Sends <paramref name="prompt"/> to the chosen tool; false without starting when a run is going on (also one started from another window
    /// at the same moment: that one stays and can be cancelled) or no tool is chosen.
    /// </summary>
    public async Task<bool> SendAsync(string prompt)
    {
        if (Tool is not { } tool || string.IsNullOrWhiteSpace(prompt) || Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            return false;
        }

        var answer = new AssistantChatMessage(false);
        lock (_gate)
        {
            _messages.Add(new AssistantChatMessage(true) { Text = prompt.Trim() });
            _messages.Add(answer);
        }

        using var cancel = _cancel = new CancellationTokenSource();
        Updated?.Invoke();
        var before = ChangedFiles.Snapshot(backend.Root);
        try
        {
            var request = new AssistantRequest(prompt.Trim(), backend.Root, backend.Cli("mcp"), AllowChanges, _session);
            await Run(tool, request, e => Apply(answer, e), cancel.Token);
        }
        catch (OperationCanceledException)
        {
            answer.Cancelled = true;
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or UnauthorizedAccessException or ArgumentException)
        {
            answer.Error = $"{tool.Tool.Name}: {exception.Message}";
        }
        finally
        {
            _cancel = null;
            answer.Changed = ChangedFiles.Diff(before, ChangedFiles.Snapshot(backend.Root));
            if (answer.Changed.Any(f => Path.GetExtension(f).ToLowerInvariant() is ".csproj" or ".slnx" or ".sln"))
            {
                channel.Send(IdeMessages.ReloadSolution(answer.Changed));
            }

            answer.Text = answer.Text.TrimEnd();
            answer.IsDone = true;
            Volatile.Write(ref _running, 0);
            Updated?.Invoke();
        }

        return true;
    }

    private void Apply(AssistantChatMessage answer, AssistantEvent e)
    {
        lock (_gate)
        {
            switch (e.Kind)
            {
                case AssistantEventKind.Session:
                    _session = e.Text;
                    break;
                case AssistantEventKind.Text:
                    answer.Text += e.Text;
                    break;
                case AssistantEventKind.Action:
                    answer.Actions = [.. answer.Actions, (e.Text, e.Detail)];
                    break;
                case AssistantEventKind.Error:
                    answer.Error = answer.Error is null ? e.Text : answer.Error + Environment.NewLine + e.Text;
                    break;
            }
        }

        Updated?.Invoke();
    }
}

/// <summary>A message of the conversation: the question, or the answer with its tool calls and the files the run changed.</summary>
public sealed class AssistantChatMessage(bool isUser)
{
    public bool IsUser { get; } = isUser;

    public string Text { get; set; } = string.Empty;

    public IReadOnlyList<(string Name, string? Detail)> Actions { get; set; } = [];

    public string? Error { get; set; }

    public bool IsDone { get; set; }

    public bool Cancelled { get; set; }

    public IReadOnlyList<string> Changed { get; set; } = [];
}
