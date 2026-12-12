using Coworkee.Cli.Spec;
using MudBlazor;

namespace Coworkee.Ide.Pages;

/// <summary>
/// The texts of the app as a grid: key × language file, missing ones highlighted and filterable, a cell saves when it loses focus (only its line changes);
/// add a language and export the library texts through the CLI.
/// </summary>
public partial class Texts
{
    private IReadOnlyList<Row> _rows = [];
    private IReadOnlyList<string> _languages = [];
    private IReadOnlyList<string> _available = [];
    private string? _search;
    private bool _missingOnly;
    private string? _newLanguage;
    private string? _exportLanguage;
    private string? _keys;

    private IEnumerable<Row> Visible => _rows
        .Where(r => !_missingOnly || r.Values.Values.Any(v => v is null))
        .Where(r => string.IsNullOrWhiteSpace(_search) || r.Key.Contains(_search, StringComparison.OrdinalIgnoreCase)
            || r.Values.Values.Any(v => v?.Contains(_search, StringComparison.OrdinalIgnoreCase) == true));

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Load();
    }

    private void Load()
    {
        _rows = [.. TextTable.Load(Backend.Root, Backend.AppName).Select(r => new Row(r.Key, new Dictionary<string, string?>(r.Values)))];
        _languages = TextTable.Languages(Backend.Root, Backend.AppName);
        _available = [.. (OptionCatalog.Find("languages")?.Choices ?? []).Select(c => c.Value).Where(c => c != "en" && !_languages.Contains(c, StringComparer.OrdinalIgnoreCase))];
        _exportLanguage ??= _languages.FirstOrDefault();
    }

    private void Save(Row row, string language, string? value)
    {
        // an emptied cell stays missing: the file keeps no empty translations
        if (string.IsNullOrEmpty(value) || value == row.Values[language])
        {
            return;
        }

        var path = Path.Combine(TextTable.Folder(Backend.Root, Backend.AppName), language + ".json");
        try
        {
            var file = TextsFile.Read(path);
            file.Set(row.Key, value);
            file.Save();
            row.Values[language] = value;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Snackbar.Add(L.Format("{0} could not be saved: {1}", Path.GetFileName(path), exception.Message), Severity.Error);
        }
    }

    private async Task AddLanguageAsync()
    {
        var code = _newLanguage!;
        if (await RunAsync(L.Format("Add language {0}", code), Backend.Cli("add", $"languages={code}", "--no-migration"), new OperationOptions(TrackChanges: true)) == 0
            && await RunAsync(L.Format("Export library texts {0}", code), Backend.Cli("texts", "export", "--lang", code), new OperationOptions(TrackChanges: true)) == 0)
        {
            _newLanguage = null;
            _exportLanguage = code;
        }

        Load();
    }

    private async Task ExportAsync()
    {
        var code = _exportLanguage!;
        await RunAsync(L.Format("Export library texts {0}", code), Backend.Cli(["texts", "export", "--lang", code, .. _keys is { Length: > 0 } keys ? new[] { "--keys", keys.Trim() } : []]),
            new OperationOptions(TrackChanges: true));
        Load();
    }

    private sealed record Row(string Key, Dictionary<string, string?> Values);
}
