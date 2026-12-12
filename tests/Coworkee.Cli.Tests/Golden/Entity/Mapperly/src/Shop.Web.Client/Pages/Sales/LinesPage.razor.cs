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

public partial class LinesPage
{
    private static readonly string[] SearchFields = [nameof(LineDto.Product)];
    private CoworkeeDataTable<LineDto> _table = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ILinesApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    private Task CreateAsync() => EditAsync(null, new AddEditLineRequest());

    private Task EditAsync(LineDto item) =>
        EditAsync(item.Id, new AddEditLineRequest { Product = item.Product, OrderId = item.OrderId });

    private async Task EditAsync(Guid? id, AddEditLineRequest model)
    {
        if (await Dialogs.ShowEditAsync(L[id is null ? "New line" : "Edit line"], model, saved => Api.SaveAsync(id, saved), Configure))
        {
            Snackbar.Add(L["Line saved"], Severity.Success);
        }
    }

#pragma warning disable BL0005 // MudEx configures the wrapping grid items through these instances
    private void Configure(ObjectEditMeta<AddEditLineRequest> meta)
    {
        meta.Property(p => p.Product).WithLabel(L["Product"]).WithOrder(0);
        meta.Property(p => p.OrderId).WithLabel(L["Order"]).WithOrder(1)
            .RenderWith<OptionalODataPicker, Guid?>(p => p.Value)
            .WithAdditionalAttribute(nameof(OptionalODataPicker.EntitySet), "Orders")
            .WithAdditionalAttribute(nameof(OptionalODataPicker.TextProperty), "Number");
    }
#pragma warning restore BL0005

    private Task DeleteAsync(IReadOnlyCollection<LineDto> items) => Snackbar.RunAsync(() => Api.DeleteAsync([.. items.Select(i => i.Id)]));
}
