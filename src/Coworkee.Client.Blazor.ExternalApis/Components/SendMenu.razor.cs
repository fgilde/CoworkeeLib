using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.ExternalApis.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.ExternalApis;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.ExternalApis.Components;

/// <summary>Sends the given records through a binding of their set, after a confirmation that names how many; the calls run as jobs on the server.</summary>
public partial class SendMenu
{
    private IReadOnlyList<ExternalApiOfferDto>? _offers;
    private string? _loaded;

    [Inject] private IExternalApisApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public string EntitySet { get; set; } = null!;

    /// <summary>The records to send: the selected rows of a list, the record of a record page.</summary>
    [Parameter] public IReadOnlyCollection<Guid> Ids { get; set; } = [];

    protected override async Task OnParametersSetAsync()
    {
        if (_loaded != EntitySet)
        {
            _loaded = EntitySet;
            await LoadAsync();
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            _offers = await Api.GetOffersAsync(EntitySet);
        }
        catch (ApiException)
        {
            _offers = [];
        }

        StateHasChanged();
    }

    private async Task SendAsync(ExternalApiOfferDto offer)
    {
        var ids = Ids.ToList();
        var message = ids.Count == 1 ? L["The record goes to {0}. This cannot be undone.", offer.Title] : L["{0} records go to {1}. This cannot be undone.", ids.Count, offer.Title];
        if (!await Dialogs.ConfirmAsync(L["Send?"], message, L["Send"], L["Cancel"], Icons.Material.Outlined.Send))
        {
            return;
        }

        await Snackbar.RunAsync(async () =>
        {
            var jobs = await Api.SendAsync(offer.Id, ids);
            Snackbar.Add(jobs.Count == 1 ? L["A job started; its result shows under External APIs."] : L["{0} jobs started; their results show under External APIs.", jobs.Count],
                Severity.Success);
        });
    }
}
