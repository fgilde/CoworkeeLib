using Coworkee.Cli.Spec;

namespace Coworkee.Ide;

/// <summary>What the UI reads from the app through the CLI's own code; writes run the CLI itself (<see cref="Cli"/>).</summary>
public interface IIdeBackend
{
    /// <summary>The solution folder.</summary>
    string Root { get; }

    string AppName { get; }

    /// <summary>The Coworkee version of the app (Directory.Packages.props), null when it has none.</summary>
    string? CoworkeeVersion();

    /// <summary>The newest stable Coworkee version on nuget.org, null when it can not be read.</summary>
    Task<string?> LatestCoworkeeVersionAsync(CancellationToken cancellationToken);

    IReadOnlyList<KnownEntity> Entities();

    /// <summary>The enums of the contracts (src/App.Contracts/Enums), for enum properties.</summary>
    IReadOnlyList<string> Enums();

    /// <summary>The properties of a generated entity, null when its code is not in the generated shape.</summary>
    IReadOnlyList<PropertySpec>? Properties(string module, string entity);

    Task<IReadOnlyList<DocsHit>> SearchDocsAsync(string query, CancellationToken cancellationToken);

    /// <summary>The full command that runs this CLI with <paramref name="args"/>.</summary>
    IReadOnlyList<string> Cli(params string[] args);
}
