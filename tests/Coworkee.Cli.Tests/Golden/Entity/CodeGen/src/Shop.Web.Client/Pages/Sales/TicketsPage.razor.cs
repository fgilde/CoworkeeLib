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

public partial class TicketsPage
{
    private static readonly string[] SearchFields = [nameof(TicketDto.Title), nameof(TicketDto.Status)];
    private CoworkeeDataTable<TicketDto> _table = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ITicketsApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    private Task CreateAsync() => EditAsync(null, new AddEditTicketRequest());

    private Task EditAsync(TicketDto item) =>
        EditAsync(item.Id, new AddEditTicketRequest { Title = item.Title });

    private async Task EditAsync(Guid? id, AddEditTicketRequest model)
    {
        if (await Dialogs.ShowEditAsync(L[id is null ? "New ticket" : "Edit ticket"], model, saved => Api.SaveAsync(id, saved), Configure))
        {
            Snackbar.Add(L["Ticket saved"], Severity.Success);
        }
    }

#pragma warning disable BL0005 // MudEx configures the wrapping grid items through these instances
    private void Configure(ObjectEditMeta<AddEditTicketRequest> meta)
    {
        meta.Property(p => p.Title).WithLabel(L["Title"]).WithOrder(0);
    }
#pragma warning restore BL0005

    private Task DeleteAsync(IReadOnlyCollection<TicketDto> items) => Snackbar.RunAsync(() => Api.DeleteAsync([.. items.Select(i => i.Id)]));
}
