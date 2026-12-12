using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions.Components.ObjectEdit;
using MudBlazor.Extensions.Components.ObjectEdit.Options;
using Shop.Contracts.Sales;
using Shop.Web.Client.Api;

namespace Shop.Web.Client.Pages.Sales;

public partial class TagsPage
{
    private static readonly string[] SearchFields = [];
    private CoworkeeDataTable<TagDto> _table = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ITagsApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    private Task CreateAsync() => EditAsync(null, new AddEditTagRequest());

    private Task EditAsync(TagDto item) =>
        EditAsync(item.Id, new AddEditTagRequest { Weight = item.Weight });

    private async Task EditAsync(Guid? id, AddEditTagRequest model)
    {
        if (await Dialogs.ShowEditAsync(L[id is null ? "New tag" : "Edit tag"], model, saved => Api.SaveAsync(id, saved), Configure))
        {
            Snackbar.Add(L["Tag saved"], Severity.Success);
        }
    }

#pragma warning disable BL0005 // MudEx configures the wrapping grid items through these instances
    private void Configure(ObjectEditMeta<AddEditTagRequest> meta)
    {
        meta.Property(p => p.Weight).WithLabel(L["Weight"]).WithOrder(0);
    }
#pragma warning restore BL0005

    private Task DeleteAsync(IReadOnlyCollection<TagDto> items) => Snackbar.RunAsync(() => Api.DeleteAsync([.. items.Select(i => i.Id)]));
}
