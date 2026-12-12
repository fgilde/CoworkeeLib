namespace Coworkee.Ide.Tests;

/// <summary>Records the commands the UI runs; <see cref="Handler"/> answers them (default: exit 0, no output).</summary>
internal sealed class FakeLauncher
{
    private readonly Lock _gate = new();
    private readonly List<IReadOnlyList<string>> _commands = [];

    public Func<IReadOnlyList<string>, Action<string>, CancellationToken, Task<int>> Handler { get; set; } = (_, _, _) => Task.FromResult(0);

    public IReadOnlyList<IReadOnlyList<string>> Commands
    {
        get
        {
            lock (_gate)
            {
                return [.. _commands];
            }
        }
    }

    /// <summary>The commands without the leading "coworkee", joined by spaces.</summary>
    public IReadOnlyList<string> Texts => [.. Commands.Select(c => string.Join(' ', c.Skip(1)))];

    public ProcessLauncher Launcher => (command, _, line, cancellationToken) =>
    {
        lock (_gate)
        {
            _commands.Add(command);
        }

        return Handler(command, line, cancellationToken);
    };

    /// <summary>Answers every command with <paramref name="lines"/> and <paramref name="exitCode"/>.</summary>
    public void Answer(int exitCode, params string[] lines) => Handler = (_, line, _) =>
    {
        foreach (var text in lines)
        {
            line(text);
        }

        return Task.FromResult(exitCode);
    };
}
