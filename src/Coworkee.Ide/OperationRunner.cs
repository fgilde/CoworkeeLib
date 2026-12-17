using Coworkee.Cli.Spec;

namespace Coworkee.Ide;

/// <summary>
/// The one CLI operation at a time of the UI (generators, update, migrations, database): its output streams to the log panel;
/// with <see cref="OperationOptions.TrackChanges"/> the written files are listed and the IDE opens the main one and reloads changed projects.
/// </summary>
public sealed class OperationRunner(ProcessLauncher launcher, IIdeBackend backend, IdeChannel channel) : IDisposable
{
    private const int MaxLines = 5000;
    private readonly Lock _gate = new();
    private readonly List<string> _lines = [];
    private CancellationTokenSource? _cancel;

    public bool IsRunning { get; private set; }

    public string? Title { get; private set; }

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_gate)
            {
                return [.. _lines];
            }
        }
    }

    /// <summary>Absolute paths of the files the last tracked operation wrote or deleted.</summary>
    public IReadOnlyList<string> Changed { get; private set; } = [];

    /// <summary>Null while running and before the first run; -1 when the command could not start.</summary>
    public int? ExitCode { get; private set; }

    public bool Cancelled { get; private set; }

    /// <summary>Whether the last run tracked its changes (the panel lists them then).</summary>
    public bool Tracked { get; private set; }

    public event Action? Updated;

    /// <summary>Runs <paramref name="command"/> in the solution; null without starting when another operation runs.</summary>
    public async Task<int?> RunAsync(string title, IReadOnlyList<string> command, OperationOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new OperationOptions();
        lock (_gate)
        {
            if (IsRunning)
            {
                return null;
            }

            IsRunning = true;
            _lines.Clear();
        }

        (Title, ExitCode, Cancelled, Tracked, Changed) = (title, null, false, options.TrackChanges, []);
        using var cancel = _cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Updated?.Invoke();
        var before = options.TrackChanges ? options.Since ?? ChangedFiles.Snapshot(backend.Root) : null;
        int exitCode;
        try
        {
            exitCode = await launcher(command, backend.Root, Add, cancel.Token);
        }
        catch (OperationCanceledException)
        {
            (exitCode, Cancelled) = (-1, true);
        }
        catch (Exception exception)
        {
            // the command did not start (not found, no access): its message instead of a blank log
            Add(exception.Message);
            exitCode = -1;
        }

        if (before is not null)
        {
            Changed = ChangedFiles.Diff(before, ChangedFiles.Snapshot(backend.Root));
            Report(options, exitCode);
        }

        lock (_gate)
        {
            (ExitCode, IsRunning, _cancel) = (exitCode, false, null);
        }

        Updated?.Invoke();
        return exitCode;
    }

    public void Cancel()
    {
        try
        {
            _cancel?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // ended meanwhile
        }
    }

    private void Add(string line)
    {
        lock (_gate)
        {
            _lines.Add(line);
            if (_lines.Count > MaxLines)
            {
                _lines.RemoveRange(0, _lines.Count - MaxLines);
            }
        }

        Updated?.Invoke();
    }

    private void Report(OperationOptions options, int exitCode)
    {
        if (exitCode == 0 && Main(options) is { } main)
        {
            channel.Send(IdeMessages.Open(main, null));
        }

        if (Changed.Any(IsProjectFile))
        {
            channel.Send(IdeMessages.ReloadSolution(Changed));
        }
    }

    private string? Main(OperationOptions options)
    {
        if (options.OpenAfter is { } relative && Path.GetFullPath(Path.Combine(backend.Root, relative)) is var path && File.Exists(path))
        {
            return path;
        }

        var src = Path.Combine(backend.Root, "src") + Path.DirectorySeparatorChar;
        return Changed.FirstOrDefault(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && f.StartsWith(src, StringComparison.OrdinalIgnoreCase) && File.Exists(f));
    }

    private static bool IsProjectFile(string path) => Path.GetExtension(path).ToLowerInvariant() is ".csproj" or ".slnx" or ".sln";

    /// <summary>The host stops: the running command stops with it.</summary>
    public void Dispose() => Cancel();
}
