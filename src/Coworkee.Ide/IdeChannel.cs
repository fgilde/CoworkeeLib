namespace Coworkee.Ide;

/// <summary>The host's side of the stdio protocol with the IDE shell.</summary>
public sealed class IdeChannel(TextWriter output, IdeTheme initial)
{
    private readonly Lock _gate = new();

    /// <summary>The IDE's current colours and font.</summary>
    public IdeTheme Theme { get; private set; } = initial;

    /// <summary>Writes one protocol line; thread-safe.</summary>
    public void Send(string line)
    {
        lock (_gate)
        {
            output.WriteLine(line);
            output.Flush();
        }
    }
}
