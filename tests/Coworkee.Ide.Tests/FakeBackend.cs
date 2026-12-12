using Coworkee.Cli.Spec;

namespace Coworkee.Ide.Tests;

internal sealed class FakeBackend(string root) : IIdeBackend
{
    public string Root => root;

    public string AppName => "Shop";

    public string? Version { get; set; } = "0.1.56";

    public string? Latest { get; set; } = "0.1.57";

    public string? CoworkeeVersion() => Version;

    public Task<string?> LatestCoworkeeVersionAsync(CancellationToken cancellationToken) => Task.FromResult(Latest);

    public IReadOnlyList<KnownEntity> Entities() => [];

    public IReadOnlyList<PropertySpec>? Properties(string module, string entity) => null;

    public Task<IReadOnlyList<DocsHit>> SearchDocsAsync(string query, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<DocsHit>>([]);

    public IReadOnlyList<string> Cli(params string[] args) => ["coworkee", .. args];
}
