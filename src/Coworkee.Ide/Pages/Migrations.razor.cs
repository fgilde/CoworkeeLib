using System.Globalization;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Ide.Pages;

/// <summary>
/// The migrations: the files at once, then in the background what the database says (<c>dotnet ef migrations list</c>) and whether the model has changes
/// without a migration; <c>coworkee migrations add</c>.
/// </summary>
public partial class Migrations
{
    private IReadOnlyList<MigrationRow> _rows = [];
    private MudTextField<string>? _nameField;
    private bool _checking;
    private bool _hint;
    private bool _pendingModel;
    private bool _needsRestore;

    [Inject] private ProcessLauncher Launcher { get; set; } = null!;

    [SupplyParameterFromQuery(Name = "name")]
    public string? Name { get; set; }

    private string? NameError => Name?.Trim() is { Length: > 0 } name && !Names.IsIdentifier(name) ? "Letters, digits and _ only, not starting with a digit." : null;

    private string Infrastructure => Path.Combine(Backend.Root, "src", $"{Backend.AppName}.Infrastructure", $"{Backend.AppName}.Infrastructure.csproj");

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _rows = MigrationList.Rows(Backend.Root, Backend.AppName);
    }

    protected override Task OnAfterRenderAsync(bool firstRender) => firstRender ? CheckAsync() : Task.CompletedTask;

    // both build the infrastructure project: one after the other, the second without its own build
    private async Task CheckAsync()
    {
        (_checking, _hint) = (true, false);
        StateHasChanged();
        try
        {
            var output = new List<string>();
            var listed = await Launcher(["dotnet", "ef", "migrations", "list", "--project", Infrastructure, "--startup-project", Infrastructure, "--json"], Backend.Root, Collect(output), PageClosed);
            var rows = listed == 0 ? MigrationList.ParseEf(string.Join('\n', output)) : null;
            _rows = rows ?? MigrationList.Rows(Backend.Root, Backend.AppName);
            _hint = rows is null || rows.All(r => r.Applied is null);
            // a fresh clone: ef reads the project before it builds and needs the restore first
            _needsRestore = output.Any(l => l.Contains("NETSDK1004", StringComparison.Ordinal));
            if (!_needsRestore)
            {
                var check = new List<string>();
                var pending = await Launcher(["dotnet", "ef", "migrations", "has-pending-model-changes", "--project", Infrastructure, "--startup-project", Infrastructure, "--no-build"], Backend.Root, Collect(check), PageClosed);
                _pendingModel = pending != 0 && check.Any(l => l.Contains("Changes have been made to the model", StringComparison.OrdinalIgnoreCase));
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            // no dotnet: the files stay
            _hint = true;
        }

        _checking = false;
        await InvokeAsync(StateHasChanged);
    }

    private async Task RestoreAsync()
    {
        if (await RunAsync(L["Restore packages"], ["dotnet", "restore"]) == 0)
        {
            await CheckAsync();
        }
    }

    private static Action<string> Collect(List<string> lines) => line =>
    {
        lock (lines)
        {
            lines.Add(line);
        }
    };

    private async Task FocusName()
    {
        Name ??= "ModelChanges";
        if (_nameField is not null)
        {
            await _nameField.FocusAsync();
        }
    }

    private async Task AddAsync()
    {
        if (Name?.Trim() is not { Length: > 0 } name || NameError is not null || Busy)
        {
            return;
        }

        if (await RunAsync(L.Format("Add migration {0}", name), Backend.Cli("migrations", "add", name), new OperationOptions(TrackChanges: true)) == 0)
        {
            (Name, _pendingModel) = (null, false);
            _rows = MigrationList.Rows(Backend.Root, Backend.AppName);
            await CheckAsync();
        }
    }

    // 20261212101010_AddOrders -> 2026-12-12 10:10
    private static string Created(string id) =>
        id.Length >= 14 && DateTime.TryParseExact(id[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var created)
            ? created.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : string.Empty;
}
