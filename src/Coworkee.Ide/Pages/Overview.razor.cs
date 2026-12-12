using Coworkee.Cli.Spec;

namespace Coworkee.Ide.Pages;

/// <summary>The app at a glance: version and newest version, modules, migrations, the options that differ from the defaults, doctor.</summary>
public partial class Overview
{
    private string? _version;
    private string? _latest;
    private IReadOnlyList<(string Module, int Count)> _modules = [];
    private IReadOnlyList<string> _migrations = [];
    private IReadOnlyList<(string Id, string? Value)> _options = [];
    private bool _inferred;
    private string? _optionsError;
    private int? _doctor;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _version = Backend.CoworkeeVersion();
        _modules = [.. Backend.Entities().GroupBy(e => e.Module).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Count()))];
        _migrations = MigrationList.Names(Backend.Root, Backend.AppName);
        try
        {
            (var spec, _inferred) = ExistingApp.Read(Backend.Root);
            var values = SpecOptions.Resolve(spec);
            _options = [.. OptionCatalog.All.Where(o => values.GetValueOrDefault(o.Id) != o.Default).Select(o => (o.Id, values.GetValueOrDefault(o.Id)))];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _optionsError = L.Format("The options could not be read: {0}", exception.Message);
        }
    }

    // the newest version comes from nuget.org: later, and left out without a network
    protected override async Task OnInitializedAsync()
    {
        try
        {
            _latest = await Backend.LatestCoworkeeVersionAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            _latest = null;
        }
    }

    private async Task DoctorAsync() => _doctor = await RunAsync(L["Doctor"], Backend.Cli("doctor"));
}
