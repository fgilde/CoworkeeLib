using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Net;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Developer;

/// <summary>
/// The global settings of the web components: the widget origins, whether anonymous widgets work only there, and the networks they answer.
/// Lines the server would refuse block saving; a save applies at once on every instance, and a save elsewhere reloads the panel.
/// </summary>
public partial class WidgetSettingsPanel
{
    private static readonly string[] Names = [WidgetSettingNames.Origins, WidgetSettingNames.OnlyListedOrigins, WidgetSettingNames.AllowedIpRanges];

    private SettingsModel? _model;
    private bool _saving;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    private bool Changed => _model?.Changes() is { Count: > 0 };

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        var definitions = await Api.GetSettingDefinitionsAsync(false);
        var stored = (await Api.GetSettingsAsync(SettingScope.Global)).ToDictionary(v => v.Name, StringComparer.Ordinal);
        _model = new SettingsModel(SettingsModel.Select(definitions, SettingScope.Global, new HashSet<string> { WidgetSettingNames.Group }), stored);
    }

    // saved elsewhere: show what applies now, unless this panel holds changes of its own
    private async Task ChangedAsync()
    {
        if (!_saving && !Changed)
        {
            await LoadAsync();
            StateHasChanged();
        }
    }

    // the first entry the server would refuse, split as its checks split them (IP ranges also by commas)
    private string? Problem(string name)
    {
        if (_model?.Definition(name) is null || _model.Get(name) is not string text)
        {
            return null;
        }

        return name switch
        {
            WidgetSettingNames.Origins when Entries(text, '\n', '\r').FirstOrDefault(o => WidgetOrigin.Normalize(o) is null) is { } origin =>
                L["{0} is not a site address like https://shop.example.com.", origin],
            WidgetSettingNames.AllowedIpRanges when Entries(text, '\n', '\r', ',').FirstOrDefault(r => !IpRange.TryParse(r, out _)) is { } range =>
                L["{0} is not an IP address or range like 203.0.113.0/24.", range],
            _ => null,
        };
    }

    private static string[] Entries(string text, params char[] separators) => text.Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private async Task SaveAsync()
    {
        _saving = true;
        try
        {
            await Api.SetSettingsAsync(SettingScope.Global, _model!.Changes());
            Snackbar.Add(L["Settings saved."], Severity.Success);
            await LoadAsync();
        }
        catch (ApiException exception)
        {
            Snackbar.Add(exception.Errors is { Count: > 0 } errors ? string.Join(" ", errors.SelectMany(e => e.Value)) : exception.Message, Severity.Error);
        }
        finally
        {
            _saving = false;
        }
    }
}
