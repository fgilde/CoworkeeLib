using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Components.Mail;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Mailing;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Pages.Admin;

public partial class MailLog : IDisposable
{
    private static readonly string[] SearchFields = [nameof(OutgoingMailDto.To), nameof(OutgoingMailDto.Subject)];
    private CoworkeeDataTable<OutgoingMailDto>? _table;
    private HashSet<OutgoingMailDto> _selected = [];
    private bool _canManage;
    private bool _busy;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private Security.PermissionStore Permissions { get; set; } = null!;

    [SupplyParameterFromQuery(Name = "campaign")] private Guid? Campaign { get; set; }

    // the server sends only failed mails again; the selection may hold others
    private List<Guid> SelectedFailed => _selected.Where(m => m.Status == OutgoingMailStatus.Failed).Select(m => m.Id).ToList();

    protected override async Task OnInitializedAsync()
    {
        Permissions.Changed += OnPermissionsChanged;
        _canManage = await Permissions.HasAsync(MailPermissions.Log.Manage);
    }

    private void OnPermissionsChanged() => _ = InvokeAsync(async () =>
    {
        _canManage = await Permissions.HasAsync(MailPermissions.Log.Manage);
        StateHasChanged();
    });

    private void ClearCampaign() => Navigation.NavigateTo(Links.Href("/admin/mail/log")!);

    private void Select(HashSet<OutgoingMailDto> selected) => _selected = selected;

    // the mail as the sender handed it to the provider, in the sandboxed frame of the template preview (no scripts of the mail run)
    private async Task ShowAsync(OutgoingMailDto mail)
    {
        RenderedMailDto? rendered = null;
        if (await Snackbar.RunAsync(async () => rendered = await Api.GetOutgoingMailAsync(mail.Id)) && rendered is not null)
        {
            var preview = new MailPreview();
            preview.Show(rendered, []);
            await Dialogs.ShowExAsync<MailPreviewSheet>(L["Mail to {0}", mail.To], new DialogParameters<MailPreviewSheet> { { s => s.Preview, preview } },
                EditDialogExtensions.RightSheet());
        }
    }

    private Task RetrySelectedAsync() => RetryAsync(SelectedFailed);

    private async Task RetryAllAsync()
    {
        if (await Dialogs.ConfirmAsync(L["Retry all failed"], L["Send every failed mail of this list again? Mails that reached the provider may arrive twice."], L["Retry"],
                L["Cancel"], Icons.Material.Outlined.Replay))
        {
            await RetryAsync(null);
        }
    }

    private async Task RetryAsync(IReadOnlyList<Guid>? ids)
    {
        _busy = true;
        try
        {
            var count = 0;
            if (await Snackbar.RunAsync(async () => count = await Api.RetryOutgoingMailsAsync(new RetryOutgoingMailsRequest(ids, Campaign))))
            {
                Snackbar.Add(count == 0 ? L["No failed mails to send again."] : L["{0} mails queued again.", count], count == 0 ? Severity.Info : Severity.Success);
                if (_table is not null)
                {
                    await _table.ReloadAsync();
                }
            }
        }
        finally
        {
            _busy = false;
        }
    }

    private static Color ColorFor(OutgoingMailStatus status) => status switch
    {
        OutgoingMailStatus.Sent => Color.Success,
        OutgoingMailStatus.Failed => Color.Error,
        _ => Color.Default,
    };

    public void Dispose() => Permissions.Changed -= OnPermissionsChanged;
}
