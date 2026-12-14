using Coworkee.Cli.Spec;

namespace Coworkee.Ide.Pages;

/// <summary>
/// The template options of the app by group with their current values. A change runs <c>coworkee add|remove</c> as a dry run first,
/// shows the plan and runs it after the confirmation; when the CLI refuses, the control shows the old value again.
/// </summary>
public partial class Options
{
    private Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);
    private bool _inferred;
    private IReadOnlyList<string> _corrected = [];
    private string? _search;

    // remounts the controls: a refused or cancelled change shows the old value again
    private int _version;

    // git only matters for coworkee new
    private IEnumerable<IGrouping<string, CliOption>> Groups => OptionCatalog.All
        .Where(o => o.Id != "git")
        .Where(o => string.IsNullOrWhiteSpace(_search) || o.Id.Contains(_search, StringComparison.OrdinalIgnoreCase)
            || L[o.Title].Contains(_search, StringComparison.OrdinalIgnoreCase) || L[o.Description].Contains(_search, StringComparison.OrdinalIgnoreCase))
        .GroupBy(o => o.Group);

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Load();
    }

    private void Load()
    {
        (var spec, _inferred) = ExistingApp.Read(Backend.Root, out _corrected);
        _values = SpecOptions.Resolve(spec);
        _version++;
    }

    private string? Value(CliOption option) => _values.GetValueOrDefault(option.Id);

    private IReadOnlyList<string> Selected(CliOption option) => Value(option) is { } list ? SpecOptions.List(list) : OptionCatalog.Unlisted(option.Id);

    // languages are named in their own language
    private string Describe(CliOption option, OptionChoice choice) => OptionCatalog.LanguageOptions.Contains(option.Id) ? choice.Description : L[choice.Description];

    private Task SwitchAsync(CliOption option, bool on) =>
        ChangeAsync(L.Format(on ? "Turn on {0}" : "Turn off {0}", L[option.Title]), on ? "add" : "remove", option.Id);

    private Task ChooseAsync(CliOption option, string? value) => string.IsNullOrEmpty(value)
        ? ChangeAsync(L.Format("Reset {0}", L[option.Title]), "remove", option.Id)
        : ChangeAsync(L.Format("Set {0} to {1}", L[option.Title], value), "add", $"{option.Id}={value}");

    private Task ToggleAsync(CliOption option, string value, bool on) => on
        ? ChangeAsync(L.Format("Remove {0} from {1}", value, L[option.Title]), "remove", $"{option.Id}={value}")
        : ChangeAsync(L.Format("Add {0} to {1}", value, L[option.Title]), "add", $"{option.Id}={value}");

    private Task SetAsync(CliOption option, string? value) =>
        value == Value(option) ? Task.CompletedTask
        : string.IsNullOrWhiteSpace(value) ? ChooseAsync(option, null)
        : ChooseAsync(option, value.Trim());

    private async Task ChangeAsync(string title, string verb, string word)
    {
        if (await DryRunAsync(title, Backend.Cli(verb, word, "--dry-run")) is { } plan
            && await ConfirmAsync(title, L["The template's changes are merged into these files, then a migration is added."], plan, L["Apply"], destructive: verb == "remove"))
        {
            await RunAsync(title, Backend.Cli(verb, word), new OperationOptions(TrackChanges: true));
        }

        // the app's state after the change, or the old values again
        Load();
    }
}
