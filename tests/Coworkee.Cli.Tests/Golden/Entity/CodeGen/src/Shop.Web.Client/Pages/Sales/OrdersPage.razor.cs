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

public partial class OrdersPage
{
    private static readonly string[] SearchFields = [nameof(OrderDto.Number), nameof(OrderDto.Contact), nameof(OrderDto.Mail), nameof(OrderDto.Site), nameof(OrderDto.Note), nameof(OrderDto.Code)];
    private CoworkeeDataTable<OrderDto> _table = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IOrdersApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    private Task CreateAsync() => EditAsync(null, new AddEditOrderRequest());

    private Task EditAsync(OrderDto item) =>
        EditAsync(item.Id, new AddEditOrderRequest { Number = item.Number, CustomerId = item.CustomerId, Status = item.Status, Total = item.Total, Weight = item.Weight, Count = item.Count, Due = item.Due, Pickup = item.Pickup, ShippedAt = item.ShippedAt, Contact = item.Contact, Mail = item.Mail, Site = item.Site, Note = item.Note, Gift = item.Gift, Express = item.Express, Code = item.Code, Tag = item.Tag });

    private async Task EditAsync(Guid? id, AddEditOrderRequest model)
    {
        if (await Dialogs.ShowEditAsync(L[id is null ? "New order" : "Edit order"], model, saved => Api.SaveAsync(id, saved), Configure))
        {
            Snackbar.Add(L["Order saved"], Severity.Success);
        }
    }

#pragma warning disable BL0005 // MudEx configures the wrapping grid items through these instances
    private void Configure(ObjectEditMeta<AddEditOrderRequest> meta)
    {
        meta.Property(p => p.Number).WithLabel(L["Number"]).WithOrder(0);
        meta.Property(p => p.CustomerId).WithLabel(L["Customer"]).WithOrder(1)
            .RenderWith<ODataPicker, Guid>(p => p.Value)
            .WithAdditionalAttribute(nameof(ODataPicker.EntitySet), "Customers")
            .WithAdditionalAttribute(nameof(ODataPicker.TextProperty), "Name")
            .WithAdditionalAttribute(nameof(ODataPicker.Required), true);
        meta.Property(p => p.Status).WithLabel(L["Status"]).WithOrder(2);
        meta.Property(p => p.Total).WithLabel(L["Total"]).WithOrder(3);
        meta.Property(p => p.Weight).WithLabel(L["Weight"]).WithOrder(4);
        meta.Property(p => p.Count).WithLabel(L["Count"]).WithOrder(5);
        meta.Property(p => p.Due).WithLabel(L["Due date"]).WithOrder(6);
        meta.Property(p => p.Pickup).WithLabel(L["Pickup"]).WithOrder(7);
        meta.Property(p => p.ShippedAt).WithLabel(L["Shipped at"]).WithOrder(8);
        meta.Property(p => p.Contact).WithLabel(L["Contact"]).WithOrder(9);
        meta.Property(p => p.Mail).WithLabel(L["Mail"]).WithOrder(10);
        meta.Property(p => p.Site).WithLabel(L["Site"]).WithOrder(11);
        meta.Property(p => p.Note).WithLabel(L["Note"]).WithOrder(12).WithAdditionalAttribute("Lines", 4).WrapInMudItem(i => i.md = 12);
        meta.Property(p => p.Gift).WithLabel(L["Gift"]).WithOrder(13);
        meta.Property(p => p.Express).WithLabel(L["Express"]).WithOrder(14);
        meta.Property(p => p.Code).WithLabel(L["Code"]).WithOrder(15);
        meta.Property(p => p.Tag).WithLabel(L["Tag"]).WithOrder(16);
    }
#pragma warning restore BL0005

    private Task DeleteAsync(IReadOnlyCollection<OrderDto> items) => Snackbar.RunAsync(() => Api.DeleteAsync([.. items.Select(i => i.Id)]));
}
