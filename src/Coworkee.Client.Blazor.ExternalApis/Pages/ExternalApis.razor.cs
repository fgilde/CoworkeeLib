using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.ExternalApis.Api;
using Coworkee.Client.Blazor.ExternalApis.Components;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.ExternalApis;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor;

namespace Coworkee.Client.Blazor.ExternalApis.Pages;

/// <summary>The jobs the user may follow; for who manages external APIs also the connections, operations and bindings. Changes show at once.</summary>
public partial class ExternalApis
{
    private IReadOnlyList<ExternalApiJobDto>? _jobs;
    private IReadOnlyList<ExternalApiConnectionDto> _connections = [];
    private IReadOnlyList<ExternalApiOperationDto> _operations = [];
    private IReadOnlyList<ExternalApiBindingDto> _bindings = [];
    private bool _manages;

    [Inject] private IExternalApisApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IAuthorizationService Authorization { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState> AuthenticationState { get; set; } = null!;

    protected override async Task OnInitializedAsync()
    {
        _manages = (await Authorization.AuthorizeAsync((await AuthenticationState).User, PermissionPolicy.For(ExternalApiPermissions.Manage))).Succeeded;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await Snackbar.RunAsync(async () =>
        {
            _jobs = await Api.GetJobsAsync(take: 200);
            if (_manages)
            {
                (_connections, _operations, _bindings) = (await Api.GetConnectionsAsync(), await Api.GetOperationsAsync(), await Api.GetBindingsAsync());
            }
        });
        _jobs ??= [];
        StateHasChanged();
    }

    private async Task EditConnectionAsync(ExternalApiConnectionDto? connection)
    {
        if (await ConnectionDialog.ShowAsync(Dialogs, L, connection) is not null)
        {
            await LoadAsync();
        }
    }

    private async Task EditOperationAsync(ExternalApiOperationDto? operation)
    {
        if (await OperationDialog.ShowAsync(Dialogs, L, operation, _connections, _operations) is not null)
        {
            await LoadAsync();
        }
    }

    private async Task ImportAsync()
    {
        if (await ImportDialog.ShowAsync(Dialogs, L, _connections) is { } result)
        {
            Snackbar.Add(L["{0} operations added, {1} updated.", result.Added, result.Updated], Severity.Success);
            await LoadAsync();
        }
    }

    private async Task EditBindingAsync(ExternalApiBindingDto? binding)
    {
        if (await BindingDialog.ShowAsync(Dialogs, L, binding, _operations) is not null)
        {
            await LoadAsync();
        }
    }

    private Task DeleteConnectionAsync(ExternalApiConnectionDto connection) =>
        DeleteAsync(connection.Title, L["Its operations and their bindings go too; jobs stay in the log."], () => Api.DeleteConnectionAsync(connection.Id));

    private Task DeleteOperationAsync(ExternalApiOperationDto operation) =>
        DeleteAsync(operation.Title, L["Its bindings go too; jobs stay in the log."], () => Api.DeleteOperationAsync(operation.Id));

    private Task DeleteBindingAsync(ExternalApiBindingDto binding) =>
        DeleteAsync(binding.Title, L["The action leaves the lists and record pages of {0}.", binding.EntitySet], () => Api.DeleteBindingAsync(binding.Id));

    private async Task DeleteAsync(string title, string message, Func<Task> delete)
    {
        if (await Dialogs.ConfirmAsync(L["Delete {0}?", title], message, L["Delete"], L["Cancel"], Icons.Material.Outlined.Delete) && await Snackbar.RunAsync(delete))
        {
            await LoadAsync();
        }
    }
}
