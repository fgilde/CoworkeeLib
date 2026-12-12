using Coworkee.Cli.Spec;

namespace Coworkee.Ide.Tests;

internal sealed class FakeBackend(string root) : IIdeBackend
{
    public string Root => root;

    public string AppName => "Shop";

    public string? Version { get; set; } = "0.1.56";

    public string? Latest { get; set; } = "0.1.57";

    public List<KnownEntity> EntityList { get; } = [];

    public List<string> EnumList { get; } = [];

    /// <summary>The properties per "Module.Entity"; missing = not in the generated shape.</summary>
    public Dictionary<string, List<PropertySpec>> PropertyMap { get; } = [];

    public List<DocsHit> Hits { get; } = [];

    public string? CoworkeeVersion() => Version;

    public Task<string?> LatestCoworkeeVersionAsync(CancellationToken cancellationToken) => Task.FromResult(Latest);

    public IReadOnlyList<KnownEntity> Entities() => EntityList;

    public IReadOnlyList<string> Enums() => EnumList;

    public IReadOnlyList<PropertySpec>? Properties(string module, string entity) => PropertyMap.GetValueOrDefault($"{module}.{entity}");

    public Task<IReadOnlyList<DocsHit>> SearchDocsAsync(string query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DocsHit>>([.. Hits.Where(h => h.Title.Contains(query, StringComparison.OrdinalIgnoreCase) || h.Snippet.Contains(query, StringComparison.OrdinalIgnoreCase))]);

    public IReadOnlyList<string> Cli(params string[] args) => ["coworkee", .. args];
}
