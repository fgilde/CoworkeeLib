using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.DynamicEntities;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>
/// The edit dialog of a record: the library's side sheet over a row of the set, with the properties of the record's version in the groups and the
/// grouping style of the schema. It saves inside the dialog: what the server refuses shows at its property and the dialog stays open.
/// </summary>
public sealed class DynamicEditDialog(IDialogService dialogs, DynamicEntitiesClient client, PermissionStore permissions, CoworkeeLocalizer l, ISnackbar snackbar)
{
    private const string Conflict = "concurrency.conflict";

    /// <param name="row">The record to change (read again from the server, with its concurrency token); null: a new one.</param>
    /// <param name="ownerId">A new record: the record it belongs to. Without it a schema that belongs to another asks for it in the dialog.</param>
    /// <param name="version">A new record: the version it gets, when its owner pins one. Null: the current version of the schema.</param>
    /// <returns>Whether a record was saved.</returns>
    public async Task<bool> ShowAsync(DynamicSet set, DynamicRow? row, Guid? ownerId = null, int? version = null)
    {
        var name = set.Schema.EntitySet;
        DynamicRecordDto? record = null;
        if (row is not null)
        {
            try
            {
                record = await client.Api.GetRecordAsync(name, row.Id);
            }
            catch (ApiException exception)
            {
                snackbar.Add(l[exception.Message], Severity.Error);
                return false;
            }

            if (set.Schema.Versions.All(v => v.Number != record.SchemaVersion))
            {
                // published a moment ago: the record's version is one the store has not seen yet
                await client.Store.ReloadAsync();
                set = await client.SetAsync(name) ?? set;
            }
        }

        var model = client.Row(set, record, ownerId, version);
        var described = set.Version(model.SchemaVersion);
        // a new record starts with the defaults of its schema: one of them emptied is sent as "no value", else the server would put the default back
        var defaults = record is null ? client.Values(model, described.Number).Where(v => v.Value.ValueKind != JsonValueKind.Null).Select(v => v.Key).ToHashSet() : [];
        var readOnly = new HashSet<Guid>();
        foreach (var property in described.Definition.Properties.Where(p => p.WritePermission is { Length: > 0 }))
        {
            if (!await permissions.HasAsync(property.WritePermission!))
            {
                readOnly.Add(property.Id);
            }
        }

        var errors = new DynamicEditErrors();
        // formulas and time series follow what is typed: the server computes them as the save will
        DynamicCompute? compute = null;
        if (described.Definition.Properties.Any(p => p.Formula is { Length: > 0 } || p.Type == DynamicPropertyType.TimeSeries))
        {
            compute = new DynamicCompute(client.Values(model, described.Number), (values, token) =>
                client.Api.ComputeAsync(set.Schema.EntitySet, new DynamicComputeRequest(Written(described, values), record?.Id, record?.OwnerId ?? ownerId), token));
            _ = compute.AskAsync(TimeSpan.Zero);
        }

        DynamicRecordDto? saved = null;
        var again = false;
        var title = DynamicTexts.Title(set.Schema, l);
        var done = await dialogs.ShowEditAsync<object>(
            record?.Display is { Length: > 0 } display ? display : title,
            model,
            async edited =>
            {
                try
                {
                    saved = await SaveAsync(set, described, (DynamicRow)edited, record, ownerId, errors, defaults);
                }
                catch (ApiException exception) when (exception.Code == Conflict && record is not null)
                {
                    // someone else saved the record meanwhile: never over it. The user chooses: the record as it is now (what was typed here is
                    // lost), or stay in the dialog with what was typed (to copy it; saving keeps answering the conflict)
                    again = await dialogs.ConfirmAsync(l["Load the record again?"], l["Someone else changed this record meanwhile. Loading it again discards what you changed here."],
                        l["Reload"], l["Cancel"], Icons.Material.Outlined.Refresh);
                    if (!again)
                    {
                        throw;
                    }
                }
            },
            meta => DynamicEditMeta.Configure(meta, set, described.Number, l, errors, readOnly, chooseOwner: record is not null ? false : ownerId is null ? true : null, compute),
            DynamicEditMeta.Grouping(set.Schema.GroupingStyle));
        if (again)
        {
            // the dialog closed without a save: the same record, read again
            return await ShowAsync(set, row, ownerId, version);
        }

        foreach (var warning in done ? saved?.Warnings ?? [] : [])
        {
            // saved all the same: the record lacks what its schema asks for with a warning
            snackbar.Add($"{Title(described, warning.Name)}: {l[warning.Message]}", Severity.Warning);
        }

        return done;
    }

    private async Task<DynamicRecordDto> SaveAsync(DynamicSet set, DynamicSchemaVersionDescriptionDto version, DynamicRow edited, DynamicRecordDto? record, Guid? ownerId, DynamicEditErrors errors,
        HashSet<string> defaults)
    {
        errors.Set([]);
        var values = Written(version, client.Values(edited, version.Number));
        // a new record: what has no value is not named, so its default applies; what had its default and was emptied is named as empty
        var request = record is null
            ? new DynamicRecordRequest(values.Where(v => v.Value.ValueKind != JsonValueKind.Null || defaults.Contains(v.Key)).ToDictionary(), ownerId)
            : new DynamicRecordRequest(values);
        Task<DynamicRecordDto> SendAsync() => record is null
            ? client.Api.CreateRecordAsync(set.Schema.EntitySet, request)
            : client.Api.UpdateRecordAsync(set.Schema.EntitySet, record.Id, request, record.ConcurrencyToken);
        try
        {
            try
            {
                return await SendAsync();
            }
            catch (ApiException exception) when (exception.Code == IDynamicEntitiesApi.SchemaChanged)
            {
                // the server's schemas changed under the request: follow them, then the same save once more (a record keeps the names of its version)
                await client.Store.ReloadAsync();
                return await SendAsync();
            }
        }
        catch (ApiException exception) when (exception.Code == IDynamicEntitiesApi.SchemaChanged)
        {
            throw new ApiException(exception.Status, exception.Code, null, l["The schema changed while you were editing. Close the dialog and open the record again."]);
        }
        catch (ApiException exception) when (exception.Errors is { Count: > 0 } problems)
        {
            // at its property, and in the dialog's message with the property's title
            errors.Set(problems.Select(p => KeyValuePair.Create(p.Key, string.Join(' ', p.Value.Select(m => l[m])))));
            throw new ApiException(exception.Status, exception.Code,
                problems.ToDictionary(p => p.Key, p => p.Value.Select(m => $"{Title(version, p.Key)}: {l[m]}").ToArray()), exception.Title);
        }
        catch (ApiException exception) when (exception.Title is { Length: > 0 } message)
        {
            throw new ApiException(exception.Status, exception.Code, null, l[message]);
        }
    }

    // what the formulas compute is the server's: never sent
    private static Dictionary<string, JsonElement> Written(DynamicSchemaVersionDescriptionDto version, IReadOnlyDictionary<string, JsonElement> values)
    {
        var computed = version.Definition.Properties.Where(p => p.Formula is { Length: > 0 }).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return values.Where(v => !computed.Contains(v.Key)).ToDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private string Title(DynamicSchemaVersionDescriptionDto version, string? property) =>
        version.Definition.Properties.FirstOrDefault(p => string.Equals(p.Name, property, StringComparison.OrdinalIgnoreCase)) is { } named ? DynamicTexts.Title(named, l) : property ?? string.Empty;
}
