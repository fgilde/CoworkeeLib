using Coworkee.Cli.Spec;

namespace Coworkee.Ide;

/// <summary>
/// <c>coworkee run</c> of the app, next to the operations (a migration or a generator can run while the app runs):
/// its output, the dashboard login it prints and the addresses of the app's projects; stops with the host.
/// </summary>
public sealed class AppRunner(ProcessLauncher launcher, IIdeBackend backend) : IDisposable
{
    private const int MaxLines = 5000;
    private readonly Lock _gate = new();
    private readonly List<string> _lines = [];
    private CancellationTokenSource? _stop;

    public bool IsRunning { get; private set; }

    /// <summary>The app host printed that the application started.</summary>
    public bool IsStarted { get; private set; }

    /// <summary>The dashboard login the app host printed (with its token), null until then.</summary>
    public string? Dashboard { get; private set; }

    public IReadOnlyList<AppEndpoint> Endpoints { get; private set; } = [];

    /// <summary>The exit code of the last run; null while running and before the first.</summary>
    public int? ExitCode { get; private set; }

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

    public event Action? Updated;

    /// <summary>Starts the app and completes when it ended (stopped, failed or the host went away); does nothing while it runs.</summary>
    public async Task StartAsync()
    {
        lock (_gate)
        {
            if (IsRunning)
            {
                return;
            }

            (IsRunning, IsStarted, Dashboard, ExitCode) = (true, false, null, null);
            _lines.Clear();
        }

        Endpoints = AspireOutput.Endpoints(backend.Root);
        using var stop = _stop = new CancellationTokenSource();
        Updated?.Invoke();
        int exitCode;
        try
        {
            exitCode = await launcher(backend.Cli("run"), backend.Root, Add, stop.Token);
        }
        catch (OperationCanceledException)
        {
            exitCode = -1;
        }
        catch (Exception exception)
        {
            Add(exception.Message);
            exitCode = -1;
        }

        lock (_gate)
        {
            (IsRunning, IsStarted, ExitCode, _stop) = (false, false, exitCode, null);
        }

        Updated?.Invoke();
    }

    public void Stop()
    {
        try
        {
            _stop?.Cancel();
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

        Dashboard = AspireOutput.DashboardLogin(line) ?? Dashboard;
        IsStarted |= AspireOutput.IsStarted(line);
        Updated?.Invoke();
    }

    public void Dispose() => Stop();
}
