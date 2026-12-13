namespace Coworkee.Settings;

/// <summary>A check of a setting's value that needs more than the value itself (the database, other services); <see cref="SettingWriter"/> runs it before storing.</summary>
public interface ISettingWriteCheck
{
    /// <summary>The setting it checks.</summary>
    string Name { get; }

    /// <summary>Why the value is refused, null when it may be stored; a null value removes the stored one.</summary>
    Task<string?> CheckAsync(string? value, CancellationToken cancellationToken);
}
