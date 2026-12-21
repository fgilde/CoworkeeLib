using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Pages.Admin;

/// <summary>
/// One schema: its properties in groups, its settings, its versions and its jobs. Every change of a property or a group saves the draft; a change
/// that needs no new version is live at once, the others wait for Publish (which shows first what it does). The page follows what other
/// administrators change; a save that meets their change is not sent over it but told, with a way to load the schema again.
/// </summary>
public partial class SchemaEditor
{
    private DynamicSchemaDetailDto? _detail;
    private IReadOnlyList<string> _schemas = [];
    private SchemaJobs? _jobs;
    private bool _missing;
    private bool _conflict;
    private bool _cosmetic;
    private bool _saving;
    private bool _missed;
    private int _tab;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private FileDownloader Downloads { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private CoworkeePages Links { get; set; } = null!;

    /// <summary>The key of the schema from the address.</summary>
    [Parameter] public string Key { get; set; } = string.Empty;

    protected override async Task OnParametersSetAsync()
    {
        if (_detail?.Schema.Key != Key)
        {
            (_detail, _missing, _conflict, _cosmetic) = (null, false, false, false);
            await LoadAsync();
        }
    }

    private string Title => DynamicTexts.Of(_detail!.Schema.Titles, L, _detail.Schema.EntitySet);

    private DynamicSchemaDefinition? Current => _detail!.Versions.FirstOrDefault(v => v.Number == _detail.Schema.CurrentVersion)?.Definition;

    /// <summary>What is being edited: the draft, else the current version.</summary>
    private DynamicSchemaDefinition Definition => _detail!.Schema.Draft ?? Current ?? DynamicSchemaDefinition.Empty;

    private bool ReadOnly => _detail!.Schema.ArchivedAt is not null || Definition.IsNewer;

    // a property the code of the app declares (its id is a UUID of version 8, made from key and name): the server refuses to remove or retype it,
    // and the next seed writes it back as the code says, so it is shown only
    private bool Declared(DynamicPropertyDefinition property) => _detail!.Schema.Source == DynamicSchemaSource.Code && property.Id.Version == 8;

    private string State => _detail!.Schema.Draft is not null ? "draft" : _cosmetic ? "cosmetic" : "clean";

    private string StateText => (State, _detail!.Schema.CurrentVersion) switch
    {
        ("draft", 0) => "Nothing is published yet. Publish the schema to create records.",
        ("draft", _) => "The draft has changes that need a publish.",
        ("cosmetic", _) => "Cosmetic changes are live.",
        _ => "No changes",
    };

    private IReadOnlyList<string> TemplateNames => [.. Definition.Properties.Where(p => p.Type != DynamicPropertyType.Files).OrderBy(p => p.Order).Select(p => p.Name)];

    private async Task LoadAsync()
    {
        try
        {
            _detail = await Api.GetSchemaAsync(Key);
            // the keys a reference can name; without them the target is typed
            _schemas = [.. (await Api.GetSchemasAsync()).Where(s => s.ArchivedAt is null).Select(s => s.Key).Order(StringComparer.Ordinal)];
        }
        catch (ApiException exception) when (exception.Status == 404)
        {
            (_detail, _missing) = (null, true);
        }
        catch (ApiException exception)
        {
            Snackbar.Add(SchemaTexts.Describe(exception, L), Severity.Error);
            _missing = _detail is null;
        }
        catch (HttpRequestException)
        {
            // no answer at all: what is shown stays, a first load has nothing to show
            Snackbar.Add(L["The connection to the server was lost."], Severity.Error);
            _missing = _detail is null;
        }
    }

    // a signal of the schemas: this one, or another. What this page saved itself has the token it already shows.
    private async Task FollowAsync()
    {
        if (_saving)
        {
            // an own change is on its way (or its dialog is open): whether this signal is its own shows once it is through
            _missed = true;
            return;
        }

        if (_conflict)
        {
            return;
        }

        var shown = _detail?.Schema.ConcurrencyToken;
        await LoadAsync();
        if (shown is not null && _detail is not null && _detail.Schema.ConcurrencyToken != shown)
        {
            _cosmetic = false;
            Snackbar.Add(L["Another administrator changed this schema. It was loaded again."], Severity.Info);
            _ = _jobs?.ReloadAsync();
        }
    }

    private async Task ReloadAsync()
    {
        (_conflict, _cosmetic) = (false, false);
        await LoadAsync();
    }

    /// <summary>
    /// Saves the draft. <paramref name="token"/> is the state <paramref name="definition"/> was made from: read together with it, where the change
    /// began (a dialog opened, the board rendered). A definition made from an older state then meets the conflict of the server instead of
    /// replacing what another administrator saved meanwhile. False when it was refused; <paramref name="rethrow"/> leaves a refusal that is no
    /// conflict to the caller (a dialog shows it at its input).
    /// </summary>
    private async Task<bool> SaveAsync(DynamicSchemaDefinition definition, uint token, bool rethrow = false)
    {
        if (_saving)
        {
            // one change at a time: a second one would send the token of the first
            return false;
        }

        _saving = true;
        try
        {
            var saved = await Api.SaveDraftAsync(Key, definition, token);
            // no draft in the answer: nothing of it needs a version, the current one has the change already
            _cosmetic = saved is { Draft: null, CurrentVersion: > 0 };
            _detail = _detail! with { Schema = saved };
            if (_cosmetic)
            {
                await LoadAsync();
            }

            return true;
        }
        catch (ApiException exception) when (SchemaTexts.IsConflict(exception))
        {
            _conflict = true;
            return false;
        }
        catch (ApiException exception) when (!rethrow)
        {
            Snackbar.Add(SchemaTexts.Describe(exception, L), Severity.Error);
            return false;
        }
        finally
        {
            await DoneAsync();
        }
    }

    // the own change is through: a signal that came meanwhile was its own (the token is the one shown) or a change of someone else
    private async Task DoneAsync()
    {
        _saving = false;
        if (_missed)
        {
            _missed = false;
            await FollowAsync();
        }
    }

    private async Task EditPropertyAsync(DynamicPropertyDefinition? property, string? group)
    {
        // the definition and its token as one: what is saved from this dialog was made from this state
        var (definition, token) = (Definition, _detail!.Schema.ConcurrencyToken);
        var parameters = new DialogParameters<PropertyDialog>
        {
            { d => d.Definition, definition },
            { d => d.Property, property },
            { d => d.Group, group },
            { d => d.PublishedAs, property is null ? null : Current?.Properties.FirstOrDefault(p => p.Id == property.Id) },
            { d => d.Schemas, _schemas },
            { d => d.SchemaKey, Key },
            { d => d.Disabled, ReadOnly || _conflict || (property is not null && Declared(property)) },
            { d => d.PicturesDisabled, ReadOnly || _conflict },
            // a conflict closes the dialog: the page says what happened and offers to load the schema again
            { d => d.Save, changed => SaveAsync(definition with { Properties = property is null ? [.. definition.Properties, changed] : [.. definition.Properties.Select(p => p.Id == changed.Id ? changed : p)] }, token, rethrow: true) },
        };
        await PropertyDialog.ShowAsync(Dialogs, L, parameters);
        StateHasChanged();
    }

    private void SavedAsync(DynamicSchemaDto saved)
    {
        _detail = _detail! with { Schema = saved };
        if (saved.Key != Key)
        {
            Nav.NavigateTo(Schemas.Href(Links, saved.Key), replace: true);
        }
    }

    private Task PublishAsync() => OwnAsync(async () =>
    {
        if (await PublishDialog.ShowAsync(Dialogs, L, Key, Title, _detail!.Schema.ConcurrencyToken))
        {
            Snackbar.Add(L["Published"], Severity.Success);
            _cosmetic = false;
            await LoadAsync();
            _ = _jobs?.ReloadAsync();
        }
        else
        {
            // a publish refused because the schema changed left the dialog with its message: the page shows the schema as it is now
            await LoadAsync();
        }
    });

    /// <summary>
    /// A change of this page up to its own reload: the signal of it arrives before or after the answer and is no change of "another administrator".
    /// What someone else saved meanwhile is in the reload (and a conflict for the change itself).
    /// </summary>
    private async Task OwnAsync(Func<Task> change)
    {
        _saving = true;
        try
        {
            await change();
        }
        finally
        {
            await DoneAsync();
        }
    }

    private Task DiscardAsync() => OwnAsync(async () =>
    {
        if (await Dialogs.ConfirmAsync(L["Discard the draft?"], L["The changes since the current version are lost."], L["Discard"], L["Cancel"], Icons.Material.Outlined.Undo)
            && await RunAsync(() => Api.DiscardDraftAsync(Key, _detail!.Schema.ConcurrencyToken)))
        {
            await ReloadAsync();
        }
    });

    private Task ArchiveAsync() => OwnAsync(async () =>
    {
        if (await Dialogs.ConfirmAsync(L["Archive {0}?", Title], L["The records stay, but nobody sees or changes them until the schema is restored."], L["Archive"], L["Cancel"],
                Icons.Material.Outlined.Archive)
            && await RunAsync(() => Api.ArchiveAsync(Key, _detail!.Schema.ConcurrencyToken)))
        {
            await ReloadAsync();
        }
    });

    // the job deletes it; the list shows it until then and loads again on the signal of the schemas
    private Task DeleteAsync() => OwnAsync(async () =>
    {
        if (await DeleteSchemaDialog.ShowAsync(Dialogs, L, Key, Title) is not null)
        {
            Snackbar.Add(L["{0} is being deleted.", Title], Severity.Info);
            Nav.NavigateTo(Schemas.Href(Links));
        }
    });

    private Task RestoreAsync() => OwnAsync(async () =>
    {
        if (await RunAsync(() => Api.RestoreAsync(Key, _detail!.Schema.ConcurrencyToken)))
        {
            await ReloadAsync();
        }
    });

    private Task RemoveColumnsAsync() => OwnAsync(async () =>
    {
        if (await UnusedColumnsDialog.ShowAsync(Dialogs, L, Key))
        {
            Snackbar.Add(L["The columns are removed."], Severity.Success);
            await LoadAsync();
            _ = _jobs?.ReloadAsync();
        }
    });

    // saves and changed lists or constants compute by themselves; what they do not follow (a referenced record changed) is computed here, in a job
    private async Task RecomputeAsync()
    {
        if (await RunAsync(() => Api.RecomputeAsync(Key)))
        {
            Snackbar.Add(L["The formulas of every record are computed again."], Severity.Success);
            _ = _jobs?.ReloadAsync();
        }
    }

    private async Task ExportAsync()
    {
        DynamicSchemaExport? export = null;
        if (await RunAsync(async () => export = await Api.ExportAsync([Key])) && export is { Schemas.Count: > 0 })
        {
            await Downloads.DownloadAsync($"schema-{Key}.json", "application/json", JsonSerializer.Serialize(export, CoworkeeJson.Web));
        }
        else if (export?.Skipped is { Count: > 0 } skipped)
        {
            Snackbar.Add(L[skipped[0].Message], Severity.Warning);
        }
    }

    private async Task<bool> RunAsync(Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (ApiException exception) when (SchemaTexts.IsConflict(exception))
        {
            _conflict = true;
            return false;
        }
        catch (ApiException exception)
        {
            Snackbar.Add(SchemaTexts.Describe(exception, L), Severity.Error);
            return false;
        }
    }
}
