using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions.Components.ObjectEdit;
using MudBlazor.Extensions.Components.ObjectEdit.Options;

namespace Coworkee.Client.Blazor.Components;

public partial class AppConfigurationEditor<T>
    where T : class, new()
{
    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IEnumerable<ClientAppConfiguration> Registrations { get; set; } = null!;

    [Parameter, EditorRequired]
    public ClientAppConfiguration Registration { get; set; } = null!;

    /// <summary>
    /// Shows only these properties (paths below the section, "Registration" or "Texts.Title"), e.g. on a page that gathers one topic; the others keep
    /// their values and are saved unchanged. Empty shows all.
    /// </summary>
    [Parameter]
    public IReadOnlyCollection<string>? Only { get; set; }

    private T? _value;
    private ObjectEditMeta<T>? _meta;
    private IReadOnlyList<string> _changed = [];
    private IReadOnlyList<string> _locked = [];
    private IReadOnlyList<string> _protected = [];
    private IReadOnlyList<string> _hidden = [];
    private string? _error;
    private bool _busy;
    private int _revision;
    private string? _loadedSection;

    protected override async Task OnParametersSetAsync()
    {
        if (_loadedSection != Registration.Section)
        {
            _loadedSection = Registration.Section;
            await LoadAsync(() => Api.GetAppConfigurationAsync(Registration.Section));
        }
    }

    /// <summary>The meta of the registration, then what the server locks, protects or hides (a locked object locks all its properties).</summary>
    private void Configure(ObjectEditMeta<T> meta)
    {
        SettingsFormRules.Apply(meta, p => $"setting:{Registration.Section}:{p.PropertyName}");
        (Registration.Meta as Action<ObjectEditMeta<T>>)?.Invoke(meta);
        var locked = Properties(meta, _locked).ToList();
        var guarded = Properties(meta, _protected).ToList();
        foreach (var property in locked)
        {
            Lock(property);
        }

        var lockedNames = locked.Select(p => p.PropertyName).ToHashSet();
        foreach (var property in guarded.Where(p => p.Children?.Any() != true && !lockedNames.Contains(p.PropertyName)))
        {
            property.WithEditConfirmation(ConfirmationProtection.ToggleButton(L["Unlock to change; applies after a restart."]));
        }

        // an import must not reach around the lock and the unlock button
        foreach (var property in locked.Concat(guarded))
        {
            property.IgnoreOnImport();
        }

        foreach (var property in Properties(meta, _hidden))
        {
            property.Ignore().IgnoreOnExportAndImport();
        }

        if (Only is { Count: > 0 } only)
        {
            foreach (var property in meta.AllProperties.Where(p => !only.Any(o => Related(p.PropertyName, o.Replace(':', '.')))).ToList())
            {
                property.Ignore().IgnoreOnExportAndImport();
            }
        }
    }

    // the property itself, one inside it or one it lies in
    private static bool Related(string property, string path) =>
        string.Equals(property, path, StringComparison.OrdinalIgnoreCase)
        || property.StartsWith(path + ".", StringComparison.OrdinalIgnoreCase) || path.StartsWith(property + ".", StringComparison.OrdinalIgnoreCase);

    // another administrator saved this section (or another form on the page did): show what applies now
    private Task ChangedAsync(Contracts.Realtime.RealtimeEnvelope envelope) =>
        !_busy && AppConfigurationChanges.Touches(envelope, Registration.Section, Registrations)
            ? LoadAsync(() => Api.GetAppConfigurationAsync(Registration.Section))
            : Task.CompletedTask;

#pragma warning disable BL0005 // MudEx configures the lock icon through these instances
    private void Lock(ObjectEditPropertyMeta property)
    {
        property.AsReadOnly().WithAdditionalAttribute(nameof(MudBaseInput<string>.Disabled), true);
        if (property.Children?.Any() != true)
        {
            property.RenderData.WithAdditionalComponent<MudIcon>(AdditionalComponentRenderPosition.After, icon =>
            {
                icon.Icon = Icons.Material.Filled.Lock;
                icon.Size = Size.Small;
                icon.Title = L["Set in the configuration"];
                icon.Style = "margin: 20px 0 0 10px";
            });
        }
    }
#pragma warning restore BL0005

    // the server names properties like configuration keys ("Jobs:WorkerCount"), the form with dots
    private static IEnumerable<ObjectEditPropertyMeta> Properties(ObjectEditMeta<T> meta, IReadOnlyList<string> paths) =>
        paths.Select(p => meta.Property(p.Replace(':', '.'))).OfType<ObjectEditPropertyMeta>().SelectMany(WithChildren);

    private static IEnumerable<ObjectEditPropertyMeta> WithChildren(ObjectEditPropertyMeta property) =>
        [property, .. property.Children?.SelectMany(WithChildren) ?? []];

    private void Imported(ImportedData<T> imported) => _value = imported.Value;

    private async Task LoadAsync(Func<Task<AppConfigurationValuesDto>> call)
    {
        _busy = true;
        _error = null;
        try
        {
            var section = await call();
            _value = section.Values.Deserialize<T>(JsonSerializerOptions.Web) ?? new T();
            _changed = section.ChangedKeys;
            _locked = section.Locked ?? [];
            _protected = section.Protected ?? [];
            _hidden = section.Hidden ?? [];
            _meta = _value.ObjectEditMeta(Configure);
            _revision++;
        }
        catch (ApiException exception)
        {
            _error = exception.Status == 403 ? L["The app configuration is managed from the system tenant."] : exception.Message;
        }
        finally
        {
            _busy = false;
            StateHasChanged();
        }
    }

    public async Task SaveAsync()
    {
        if (_value is null)
        {
            return;
        }

        var values = JsonSerializer.SerializeToElement(_value, JsonSerializerOptions.Web);
        await LoadAsync(() => Api.SaveAppConfigurationAsync(Registration.Section, values));
        if (_error is null)
        {
            Snackbar.Add(L["{0} saved. Some values only apply after the services restart.", L[Registration.Title]], Severity.Success);
        }
    }

    private async Task ResetAsync()
    {
        if (await Dialogs.ConfirmAsync(L["Restore defaults"], L["All changes made here go away; the configured values apply again."], L["Restore"], L["Cancel"], Icons.Material.Outlined.SettingsBackupRestore))
        {
            await LoadAsync(() => Api.ResetAppConfigurationAsync(Registration.Section));
        }
    }
}
