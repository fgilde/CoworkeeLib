using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Coworkee.Cli.Spec;
using Coworkee.Cli.Spec.Assistant;
using Coworkee.Studio.Cli;
using Coworkee.Studio.Localization;

namespace Coworkee.Studio.ViewModels;

/// <summary>
/// The assistant panel: a chat with an AI coding tool installed on this machine (Claude Code, Codex, Gemini CLI), connected to <c>coworkee mcp</c>.
/// With an app open it works in the app's folder and Studio reads the app again when a turn changed its files (asking first when the wizard holds
/// changes of its own); while a new app is designed it gets the spec and answers with a changed one, which the wizard takes over (it can not change
/// files or call a Coworkee tool that writes then).
/// </summary>
public sealed partial class AssistantViewModel(MainViewModel main) : ObservableObject
{
    private CancellationTokenSource? _cancel;
    private string? _session;
    private Task _turn = Task.CompletedTask;

    /// <summary>Finds the installed tools; tests put fakes in.</summary>
    public Func<IReadOnlyList<InstalledTool>> Detect { get; set; } = AssistantTool.Detect;

    /// <summary>Runs one turn; tests put a fake in, so no real tool (and no cost) is involved.</summary>
    public AssistantRun Run { get; set; } = AssistantRunner.RunAsync;

    /// <summary>Brings the tool's events to the UI thread; tests run them directly.</summary>
    public Action<Action> Dispatch { get; set; } = action => Dispatcher.UIThread.Post(action);

    /// <summary>
    /// The folder a new app is designed in (spec.json): a new one of this user per conversation (only the user may read it on Unix), created at the
    /// first turn and deleted with a new conversation and when Studio closes; tests set their own.
    /// </summary>
    public string? DesignFolder { get; set; }

    public IReadOnlyList<AssistantTool> Known => AssistantTool.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTools), nameof(HasChoice), nameof(NoTools))]
    public partial IReadOnlyList<InstalledTool> Installed { get; set; } = [];

    // false until the panel was opened once: then the tools are looked for
    private bool _detected;

    // the folder of the conversation: another app starts a new one
    private string? _folder;

    public bool HasTools => Installed.Count > 0;

    public bool NoTools => _detected && Installed.Count == 0;

    public bool HasChoice => Installed.Count > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuotaNote))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial InstalledTool? Tool { get; set; }

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string Prompt { get; set; } = string.Empty;

    /// <summary>
    /// "May change the app": off by default, the tool then only reads files and calls the Coworkee tools that write nothing (<c>coworkee mcp --read-only</c>).
    /// Only for an open app: while a new app is designed it is always off.
    /// </summary>
    [ObservableProperty]
    public partial bool AllowChanges { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand), nameof(NewConversationCommand))]
    public partial bool IsRunning { get; set; }

    public bool IsIdle => !IsRunning;

    /// <summary>The app the last turn changed while the wizard held changes of its own: Studio asks before it reads the app again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingReload))]
    public partial string? PendingReload { get; set; }

    public bool HasPendingReload => PendingReload is not null;

    /// <summary>An app is open: the assistant may change it when allowed.</summary>
    public bool HasApp => AppFolder() is not null;

    public ObservableCollection<AssistantMessage> Messages { get; } = [];

    public bool HasMessages => Messages.Count > 0;

    public string QuotaNote => Tool is null ? string.Empty : L.Format("Runs {0} on your own account and quota.", Tool.Tool.Name);

    /// <summary>What the assistant works on: the open app or the design of a new one.</summary>
    public string ContextText => AppFolder() is { } folder ? L.Format("Works in {0}", folder) : L.Get("Helps to design the new app");

    partial void OnIsOpenChanged(bool value)
    {
        if (value)
        {
            main.IsHelpOpen = false;
            if (!_detected)
            {
                Refresh();
            }

            OnPropertyChanged(nameof(ContextText));
            OnPropertyChanged(nameof(HasApp));
        }
    }

    [RelayCommand]
    public void Toggle() => IsOpen = !IsOpen;

    /// <summary>Another page or app: the context line follows, a conversation about another app ends.</summary>
    public void ContextChanged()
    {
        OnPropertyChanged(nameof(ContextText));
        OnPropertyChanged(nameof(HasApp));
        if (PendingReload is not null && !string.Equals(AppFolder(), PendingReload, StringComparison.OrdinalIgnoreCase))
        {
            PendingReload = null;
        }

        if (!IsRunning && HasMessages && !string.Equals(AppFolder(), _folder, StringComparison.OrdinalIgnoreCase))
        {
            NewConversation();
        }
    }

    /// <summary>Looks for the tools again (after installing one).</summary>
    [RelayCommand]
    public void Refresh()
    {
        _detected = true;
        Installed = Detect();
        Tool = Installed.FirstOrDefault(t => t.Tool.Id == Tool?.Tool.Id) ?? Installed.FirstOrDefault();
        OnPropertyChanged(nameof(NoTools));
    }

    [RelayCommand]
    public void OpenLink(string url) => main.Dialogs.Open(url);

    [RelayCommand(CanExecute = nameof(CanStartNew))]
    public void NewConversation()
    {
        Messages.Clear();
        _session = null;
        PendingReload = null;
        DeleteDesign();
        OnPropertyChanged(nameof(HasMessages));
    }

    private bool CanStartNew() => !IsRunning;

    [RelayCommand]
    public void Cancel() => _cancel?.Cancel();

    /// <summary>
    /// Studio closes: a running tool ends with its children (<c>coworkee mcp</c>), waiting up to <paramref name="wait"/> so it removes its temp
    /// files, and the design folder goes.
    /// </summary>
    public async Task StopAsync(TimeSpan wait)
    {
        Cancel();
        await Task.WhenAny(_turn, Task.Delay(wait));
        DeleteDesign();
    }

    /// <summary>Studio exits without waiting: the tool is killed (cancelling kills it with its children right away) and the design folder goes.</summary>
    public void Stop()
    {
        Cancel();
        DeleteDesign();
    }

    /// <summary>Reads the app of <see cref="PendingReload"/> again: the wizard's own changes are dropped.</summary>
    [RelayCommand]
    public void ReloadApp()
    {
        if (PendingReload is { } app && string.Equals(AppFolder(), app, StringComparison.OrdinalIgnoreCase))
        {
            ReadAgain(app);
        }

        PendingReload = null;
    }

    /// <summary>Keeps the wizard as it is; the assistant's changes are in the app's files.</summary>
    [RelayCommand]
    public void KeepChanges() => PendingReload = null;

    private bool CanSend() => !IsRunning && Tool is not null && !string.IsNullOrWhiteSpace(Prompt);

    [RelayCommand(CanExecute = nameof(CanSend))]
    public async Task SendAsync()
    {
        var prompt = Prompt.Trim();
        var tool = Tool!;
        Messages.Add(new AssistantMessage(true) { Text = prompt });
        var answer = new AssistantMessage(false);
        Messages.Add(answer);
        OnPropertyChanged(nameof(HasMessages));
        Prompt = string.Empty;
        IsRunning = true;
        using var cancel = _cancel = new CancellationTokenSource();
        var app = _folder = AppFolder();
        PendingReload = null;
        var before = app is null ? null : ChangedFiles.Snapshot(app);
        try
        {
            var folder = app ?? Design();
            // designing: no file and no Coworkee tool that writes (create_app), the answer carries the spec
            var request = new AssistantRequest(prompt, folder, McpServer(), AllowChanges && app is not null, _session, app is null ? AssistantInstructions.Design : null);
            var turn = _turn = Run(tool, request, e => Dispatch(() => Apply(answer, e)), cancel.Token);
            await turn;
        }
        catch (OperationCanceledException)
        {
            answer.Error = L.Get("Cancelled.");
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or UnauthorizedAccessException or ArgumentException)
        {
            answer.Error = L.Format("{0} could not run: {1}", tool.Tool.Name, exception.Message);
        }
        finally
        {
            _cancel = null;
            var changed = before is not null && ChangedFiles.Diff(before, ChangedFiles.Snapshot(app!)).Count > 0;
            Dispatch(() =>
            {
                answer.Text = answer.Text.TrimEnd();
                answer.IsDone = true;
                IsRunning = false;
                Reload(app, changed, answer);
            });
        }
    }

    /// <summary>The events of the tool into the answer: text in pieces, tool calls, errors, the session for the next turn.</summary>
    private void Apply(AssistantMessage answer, AssistantEvent e)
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
                answer.Actions.Add(new AssistantAction(e.Text, e.Detail));
                break;
            case AssistantEventKind.Error:
                answer.Error = answer.Error is null ? e.Text : answer.Error + Environment.NewLine + e.Text;
                break;
        }
    }

    /// <summary>
    /// After a turn the UI shows the app as it is now: when the turn changed its files and it is still the app on screen, its overview or wizard is
    /// read again (with changes of the wizard's own only when the user says so); while designing the spec of the answer is taken over.
    /// </summary>
    private void Reload(string? app, bool changed, AssistantMessage answer)
    {
        if (app is not null)
        {
            if (!changed || !string.Equals(AppFolder(), app, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (main.Page is not AppOverviewViewModel && main.HasUnsavedChanges)
            {
                PendingReload = app;
                return;
            }

            ReadAgain(app);
            return;
        }

        if (SpecOf(answer.Text) is { } spec)
        {
            var location = main.Basics.Location;
            spec.Output = null;
            main.Load(spec, null);
            main.Basics.Location = location;
            answer.Applied = true;
            main.Status = L.Get("Took over the spec of the assistant");
        }
    }

    private void ReadAgain(string app)
    {
        if (main.Page is AppOverviewViewModel)
        {
            main.ShowApp(app);
            return;
        }

        var step = main.Current;
        main.OpenApp(app);
        main.GoTo(step);
    }

    /// <summary>The last json code block of an answer as app spec, null when there is none or it is no spec.</summary>
    public static AppSpec? SpecOf(string text)
    {
        foreach (var block in JsonBlock().Matches(text).Reverse())
        {
            try
            {
                if (SpecJson.Read(block.Groups[1].Value) is { Name.Length: > 0 } spec)
                {
                    return spec;
                }
            }
            catch (JsonException)
            {
                // another json block, not a spec
            }
        }

        return null;
    }

    /// <summary>The open app: its overview, or the wizard on it; null while a new app is designed.</summary>
    private string? AppFolder() => main.Page is AppOverviewViewModel overview ? overview.App.Path : main.ExistingApp;

    // the design of the new app as spec.json in a folder of its own, where the tool runs
    private string Design()
    {
        var folder = DesignFolder ??= Directory.CreateTempSubdirectory("coworkee-studio-design-").FullName;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "spec.json"), SpecJson.Write(main.ToSpec()));
        return folder;
    }

    private void DeleteDesign()
    {
        if (DesignFolder is not { } folder)
        {
            return;
        }

        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }

            DesignFolder = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // a tool that still holds a file: the next try removes it
        }
    }

    private IReadOnlyList<string> McpServer()
    {
        var cli = CliInvocation.Resolve(main.Settings.CliPath);
        return [cli.FileName, .. cli.Prefix, "mcp"];
    }

    [GeneratedRegex(@"```json\s*\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex JsonBlock();
}

/// <summary>A message of the conversation: the user's question, or the answer with the tool calls it made.</summary>
public sealed partial class AssistantMessage(bool isUser) : ObservableObject
{
    public bool IsUser { get; } = isUser;

    public bool IsAnswer => !IsUser;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsThinking))]
    public partial string Text { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsThinking))]
    public partial bool IsDone { get; set; }

    /// <summary>The wizard took over the spec of this answer.</summary>
    [ObservableProperty]
    public partial bool Applied { get; set; }

    public bool HasError => Error is not null;

    /// <summary>An answer that has no text yet.</summary>
    public bool IsThinking => !IsUser && !IsDone && Text.Length == 0;

    public ObservableCollection<AssistantAction> Actions { get; } = [];
}

/// <summary>A tool call of the assistant: a Coworkee MCP tool, a file read, a command.</summary>
public sealed record AssistantAction(string Name, string? Detail)
{
    public bool HasDetail => Detail is not null;
}
