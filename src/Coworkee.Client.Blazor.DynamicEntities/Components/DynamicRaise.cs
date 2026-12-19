using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>
/// Raises a record to the current version of its schema: shows what changes, asks, starts the job and waits for it. A record the version
/// refuses is not raised: the user is told what it lacks.
/// </summary>
public sealed class DynamicRaise(IDialogService dialogs, IDynamicEntitiesApi api, CoworkeeLocalizer l, ISnackbar snackbar)
{
    /// <summary>How often the job is asked for, half a second apart, before the user is left to the list.</summary>
    internal int Patience { get; set; } = 120;

    /// <returns>Whether records were raised.</returns>
    public async Task<bool> RunAsync(string set, Guid id)
    {
        try
        {
            var preview = await api.PreviewRaiseAsync(set, id);
            if (preview.Problems.Count > 0)
            {
                snackbar.Add(l["The record does not fit version {0}: {1}", preview.To, string.Join(", ", preview.Problems.Select(p => $"{p.Name} ({l[p.Message]})"))], Severity.Warning);
                return false;
            }

            static string Names(IReadOnlyList<string> names) => names.Count == 0 ? "-" : string.Join(", ", names);
            if (!await dialogs.ConfirmAsync(
                l["Raise version"],
                l["Raise this record to version {0}? Appears: {1}. Disappears: {2}. Computed from now on, a stored value stays: {3}. Everything that belongs to the record is raised with it, also records you cannot see.",
                    preview.To, Names(preview.Appear), Names(preview.Disappear), Names(preview.Computed)],
                l["Raise version"], l["Cancel"], Icons.Material.Outlined.Upgrade))
            {
                return false;
            }

            var job = await api.RaiseAsync(set, id);
            for (var asked = 0; asked < Patience; asked++)
            {
                var state = await api.GetJobAsync(job);
                if (state.Status is DynamicSchemaJobStatus.Completed or DynamicSchemaJobStatus.Failed)
                {
                    if (state.Failed > 0 || state.Status == DynamicSchemaJobStatus.Failed)
                    {
                        snackbar.Add(state.Message is { Length: > 0 } message ? l[message] : l["{0} records could not be raised and stay as they are.", state.Failed], Severity.Warning);
                    }
                    else
                    {
                        snackbar.Add(l["The version was raised."], Severity.Success);
                    }

                    return state.Processed > 0;
                }

                await Task.Delay(500);
            }

            // still running: the table loads again when the job tells its set
            return true;
        }
        catch (ApiException exception)
        {
            snackbar.Add(l[exception.Title ?? exception.Message], Severity.Error);
            return false;
        }
    }
}
