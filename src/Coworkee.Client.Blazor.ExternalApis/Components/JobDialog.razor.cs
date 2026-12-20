using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.ExternalApis.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.ExternalApis;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.ExternalApis.Components;

/// <summary>A job with its calls (request and answer, secrets masked), and for a failed one "send again" and an AI explanation; follow-ups after success.</summary>
public partial class JobDialog
{
    private ExternalApiJobDetailDto? _job;
    private bool _busy;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IExternalApisApi Api { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public Guid Id { get; set; }

    public static async Task ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, ExternalApiJobDto job)
    {
        var dialog = await dialogs.ShowExAsync<JobDialog>(job.OperationTitle, new DialogParameters { [nameof(Id)] = job.Id }, await EditDialogExtensions.SideSheetAsync());
        await dialog.Result;
    }

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        await Snackbar.RunAsync(async () => _job = await Api.GetJobAsync(Id));
        StateHasChanged();
    }

    private Task RetryAsync() => RunAsync(() => Api.RetryAsync(Id), L["Sent again."]);

    private Task ExplainAsync() => RunAsync(() => Api.ExplainAsync(Id), null);

    private Task FollowUpAsync(ExternalApiOfferDto next) => RunAsync(() => Api.FollowUpAsync(Id, next.Id), L["{0} started.", next.Title]);

    private async Task RunAsync(Func<Task> action, string? success)
    {
        _busy = true;
        await Snackbar.RunAsync(action, success);
        _busy = false;
        await LoadAsync();
    }
}
