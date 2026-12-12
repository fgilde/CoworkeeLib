namespace Coworkee.Ide;

/// <summary>The host's side of the stdio protocol with the IDE shell.</summary>
public sealed class IdeChannel(TextWriter output, IdeTheme initial)
{
    private readonly Lock _gate = new();

    /// <summary>The IDE's current colours and font.</summary>
    public IdeTheme Theme { get; private set; } = initial;

    public event Action<IdeTheme>? ThemeChanged;

    /// <summary>An app-relative path the IDE asks to show (context menus).</summary>
    public event Action<string>? NavigateRequested;

    /// <summary>Writes one protocol line; thread-safe, flushed at once.</summary>
    public void Send(string line)
    {
        lock (_gate)
        {
            output.WriteLine(line);
            output.Flush();
        }
    }

    /// <summary>Reads the IDE's lines until the input ends.</summary>
    public async Task ReadAsync(TextReader input, CancellationToken cancellationToken)
    {
        while (await input.ReadLineAsync(cancellationToken) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line) || IdeMessages.Parse(line) is not { } message)
            {
                continue;
            }

            if (message.Theme is { } theme)
            {
                Theme = Theme.With(theme);
                ThemeChanged?.Invoke(Theme);
            }

            if (message.Navigate is { } path)
            {
                NavigateRequested?.Invoke(path);
            }
        }
    }
}
