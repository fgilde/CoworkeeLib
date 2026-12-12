using Coworkee.Cli.Apps;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Generation;
using Coworkee.Cli.Mcp;
using Coworkee.Cli.Spec;
using Coworkee.Ide;

namespace Coworkee.Cli.Ide;

/// <summary>The IDE UI's reads through the CLI's own code.</summary>
internal sealed class IdeBackend(Solution solution) : IIdeBackend
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public string Root => solution.Root;

    public string AppName => solution.Name;

    public string? CoworkeeVersion() => OptionApplier.Version(solution.Root);

    public async Task<string?> LatestCoworkeeVersionAsync(CancellationToken cancellationToken)
    {
        try
        {
            return UpdateCommand.Latest(await ToolUpdates.FetchVersionsAsync("Coworkee.Core", cancellationToken), false);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or CliException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public IReadOnlyList<KnownEntity> Entities() => ExistingModel.Entities(solution);

    public IReadOnlyList<string> Enums() => ExistingModel.Enums(solution);

    public IReadOnlyList<PropertySpec>? Properties(string module, string entity)
    {
        try
        {
            return ExistingEntity.Read(solution, module, entity).Properties;
        }
        catch (CliException)
        {
            return null;
        }
    }

    public Task<IReadOnlyList<DocsHit>> SearchDocsAsync(string query, CancellationToken cancellationToken) => DocsSearch.HitsAsync(query, Http, cancellationToken);

    public IReadOnlyList<string> Cli(params string[] args) => [.. Shell.Self, .. args];
}
