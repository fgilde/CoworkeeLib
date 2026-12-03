using System.Globalization;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Webhooks;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// The webhook settings of WithAdminUI: every option with its description, a reset to the code value per setting or for all, and a warning while the
/// protection against requests into the own network is weakened. Saved settings apply live on every instance; a save elsewhere reloads the panel.
/// </summary>
public partial class WebhookSettingsPanel
{
    private const string SecurityTitle = "Network protection";

    private static readonly (string Title, string Icon, string[] Names)[] Sections =
    [
        (SecurityTitle, Icons.Material.Outlined.Shield, [WebhookSettingNames.RequireHttps, WebhookSettingNames.AllowPrivateNetworks, WebhookSettingNames.AllowedPorts]),
        ("Delivery", Icons.Material.Outlined.LocalShipping,
            [WebhookSettingNames.TimeoutSeconds, WebhookSettingNames.MaxAttempts, WebhookSettingNames.FirstRetryDelaySeconds, WebhookSettingNames.MaxRetryDelaySeconds,
                WebhookSettingNames.DisableAfterFailures]),
        ("Log and secrets", Icons.Material.Outlined.ReceiptLong, [WebhookSettingNames.LogBodyLimit, WebhookSettingNames.LogRetentionDays, WebhookSettingNames.SecretGracePeriodSeconds]),
        ("Filters", Icons.Material.Outlined.FilterAlt, [WebhookSettingNames.Filters]),
    ];

    private static readonly HashSet<string> Seconds =
        [WebhookSettingNames.TimeoutSeconds, WebhookSettingNames.FirstRetryDelaySeconds, WebhookSettingNames.MaxRetryDelaySeconds, WebhookSettingNames.SecretGracePeriodSeconds];

    private readonly HashSet<string> _reset = new(StringComparer.Ordinal);
    private SettingsModel? _model;
    private IReadOnlyDictionary<string, SettingValueDto> _stored = new Dictionary<string, SettingValueDto>();
    private bool _saving;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The security settings weaker than the safe values (https on, private networks off, no further ports).</summary>
    private List<string> Weakened =>
    [
        .. new[]
        {
            (Name: WebhookSettingNames.RequireHttps, Weak: _model?.Get(WebhookSettingNames.RequireHttps) is false),
            (Name: WebhookSettingNames.AllowPrivateNetworks, Weak: _model?.Get(WebhookSettingNames.AllowPrivateNetworks) is true),
            (Name: WebhookSettingNames.AllowedPorts, Weak: Text(WebhookSettingNames.AllowedPorts) is { Length: > 0 }),
        }.Where(w => w.Weak && _model?.Definition(w.Name) is not null).Select(w => w.Name),
    ];

    private bool AnyOverridden => _model?.Definitions.Any(d => IsOverridden(d.Name)) == true;

    // the ports as the server reads them: numbers from 1 to 65535 or ranges, comma separated
    private string? PortsProblem => (Text(WebhookSettingNames.AllowedPorts) ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Any(part => !IsPortOrRange(part))
            ? L["Enter ports from 1 to 65535 or ranges like 50000-60000, comma separated."]
            : null;

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        var definitions = await Api.GetSettingDefinitionsAsync(false);
        _stored = (await Api.GetSettingsAsync(SettingScope.Global)).ToDictionary(v => v.Name, StringComparer.Ordinal);
        _model = new SettingsModel(SettingsModel.Select(definitions, SettingScope.Global, new HashSet<string> { WebhookSettingNames.Group }), _stored);
        _reset.Clear();
    }

    // saved elsewhere: show what applies now, unless this panel holds changes of its own
    private async Task ChangedAsync()
    {
        if (!_saving && _model?.Changes() is not { Count: > 0 } && _reset.Count == 0)
        {
            await LoadAsync();
            StateHasChanged();
        }
    }

    private bool IsOverridden(string name) => !_reset.Contains(name) && (_stored.GetValueOrDefault(name)?.HasValue == true || _model?.Changes().ContainsKey(name) == true);

    private string DefaultText(string name) => _model?.Definition(name)?.DefaultValue is { Length: > 0 } value ? value : L["empty"];

    private string? Unit(string name) => Seconds.Contains(name) ? L["seconds"] : name == WebhookSettingNames.LogRetentionDays ? L["days"] : null;

    private string? Text(string name) => _model?.Get(name) as string;

    private void Reset(string name)
    {
        var definition = _model!.Definition(name)!;
        _model.Set(name, definition.Type switch
        {
            SettingType.Bool => definition.DefaultValue == "true",
            SettingType.Int => int.TryParse(definition.DefaultValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null,
            _ => definition.DefaultValue,
        });
        _reset.Add(name);
    }

    private void ResetAll()
    {
        foreach (var definition in _model!.Definitions.Where(d => IsOverridden(d.Name)).ToList())
        {
            Reset(definition.Name);
        }
    }

    private async Task SaveAsync()
    {
        var changes = new Dictionary<string, string?>(_model!.Changes(), StringComparer.Ordinal);
        foreach (var name in _reset)
        {
            changes[name] = null;
        }

        if (changes.Count == 0)
        {
            return;
        }

        _saving = true;
        try
        {
            await Api.SetSettingsAsync(SettingScope.Global, changes);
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

    private static bool IsPortOrRange(string part)
    {
        var ends = part.Split('-', 2, StringSplitOptions.TrimEntries);
        return Port(ends[0], out var from) && (ends.Length == 1 || (Port(ends[1], out var to) && to >= from));
    }

    private static bool Port(string text, out int port) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is > 0 and <= 65535;
}
