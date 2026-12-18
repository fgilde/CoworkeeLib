using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Dialogs;
using MudBlazor;
using MudBlazor.Extensions;
using MudBlazor.Extensions.Components.ObjectEdit;
using MudBlazor.Extensions.Components.ObjectEdit.Options;
using MudBlazor.Extensions.Core;
using MudBlazor.Extensions.Options;

namespace Coworkee.Client.Blazor.Components.Data;

/// <summary>Edit forms as full height side sheets that slide in from the side the user clicked on.</summary>
public static class EditDialogExtensions
{
    /// <summary>Asks for the values only; the caller saves them.</summary>
    /// <param name="grouping">How the groups of the meta show (<c>WithGroup</c>); null: as the object editor shows them by default.</param>
    public static async Task<TModel?> ShowEditAsync<TModel>(this IDialogService dialogs, string title, TModel model, Action<ObjectEditMeta<TModel>>? meta = null, GroupingStyle? grouping = null)
    {
        var (cancelled, result) = await dialogs.EditObjectAsync(model, title, await SideSheetAsync(), null, Parameters(model, meta, grouping));
        return cancelled ? default : result;
    }

    /// <summary>Saves inside the dialog: it stays open with the messages of the API when saving fails.</summary>
    /// <param name="grouping">How the groups of the meta show (<c>WithGroup</c>); null: as the object editor shows them by default.</param>
    public static async Task<bool> ShowEditAsync<TModel>(
        this IDialogService dialogs, string title, TModel model, Func<TModel, Task> save, Action<ObjectEditMeta<TModel>>? meta = null, GroupingStyle? grouping = null)
    {
        var (cancelled, _) = await dialogs.EditObjectAsync(model, title, (value, _) => SaveAsync(save, value), await SideSheetAsync(), null, Parameters(model, meta, grouping));
        return !cancelled;
    }

    /// <summary>Shows any dialog component as side sheet.</summary>
    public static async Task<IMudExDialogReference<TDialog>> ShowSideSheetAsync<TDialog>(this IDialogService dialogs, string title, DialogParameters parameters, Action<DialogOptionsEx>? configure = null)
        where TDialog : Microsoft.AspNetCore.Components.ComponentBase
    {
        var options = await SideSheetAsync();
        configure?.Invoke(options);
        return await dialogs.ShowExAsync<TDialog>(title, parameters, options);
    }

    /// <summary>The side sheet options (<see cref="DialogPart.SideSheet"/>), on the side the user clicked on.</summary>
    public static async Task<DialogOptionsEx> SideSheetAsync() => CoworkeeDialogOptions.For(DialogPart.SideSheet, await DialogPlacement.ClickedLeftAsync());

    /// <summary>A narrow full height sheet that always slides in from the right, like the about dialog (<see cref="DialogPart.RightSheet"/>).</summary>
    public static DialogOptionsEx RightSheet() => CoworkeeDialogOptions.For(DialogPart.RightSheet);

    /// <summary>Asks before something that cannot be undone.</summary>
    public static Task<bool> ConfirmAsync(this IDialogService dialogs, string title, string message, string confirmText, string cancelText, string? icon = null) =>
        dialogs.ShowConfirmationDialogAsync(title, message, confirmText, cancelText, icon ?? Icons.Material.Outlined.HelpOutline, Small());

    /// <summary>Small centered dialogs such as confirmations (<see cref="DialogPart.Small"/>).</summary>
    public static DialogOptionsEx Small() => CoworkeeDialogOptions.For(DialogPart.Small);

    // two columns on wider screens like the classic forms; a page's meta can widen single fields with WrapInMudItem(i => i.md = 12)
#pragma warning disable BL0005 // MudEx configures the wrapping grid items through these instances
    private static void Column(MudItem item)
    {
        item.xs = 12;
        item.md = 6;
    }

    private static Action<ObjectEditMeta<TModel>> Grid<TModel>(Action<ObjectEditMeta<TModel>>? meta, bool existing) => m =>
    {
        m.WrapEachInMudItem(Column);
        if (!existing)
        {
            foreach (var property in m.AllProperties)
            {
                property.WithResetOptions(new PropertyResetSettings { AllowReset = false });
            }
        }

        meta?.Invoke(m);

        // RenderWith drops the grid item of a property, which would put its editor outside the grid, next to the first field
        foreach (var property in m.AllProperties.Where(p => p.RenderData?.Wrapper is null))
        {
            property.WrapInMudItem(Column);
        }
    };
#pragma warning restore BL0005

    // the meta is configured before the dialog renders: MudEx applies a MetaConfiguration only after its editors took their labels
    // a new object has nothing to go back to, so it gets no reset
    private static DialogParameters Parameters<TModel>(TModel model, Action<ObjectEditMeta<TModel>>? meta, GroupingStyle? grouping)
    {
        var existing = Exists(model);
        var parameters = new DialogParameters
        {
            { nameof(MudExObjectEditDialog<TModel>.DialogIcon), existing ? Icons.Material.Filled.Edit : Icons.Material.Filled.Add },
            { nameof(MudExObjectEditDialog<TModel>.MetaInformation), model.ObjectEditMeta(Grid(meta, existing)) },
        };
        if (!existing)
        {
            parameters.Add(nameof(MudExObjectEditDialog<TModel>.GlobalResetSettings), new GlobalResetSettings { AllowReset = false });
        }

        if (grouping is { } style)
        {
            parameters.Add(nameof(MudExObjectEditDialog<TModel>.GroupingStyle), style);
        }

        return parameters;
    }

    private static bool Exists<TModel>(TModel model) =>
        model?.GetType().GetProperty("Id")?.GetValue(model) is { } id && !Equals(id, Guid.Empty);

    private static async Task<string?> SaveAsync<TModel>(Func<TModel, Task> save, TModel value)
    {
        try
        {
            await save(value);
            return null;
        }
        catch (ApiException exception)
        {
            return exception.Errors is { Count: > 0 } errors ? string.Join(Environment.NewLine, errors.SelectMany(e => e.Value)) : exception.Title ?? exception.Message;
        }
    }
}
