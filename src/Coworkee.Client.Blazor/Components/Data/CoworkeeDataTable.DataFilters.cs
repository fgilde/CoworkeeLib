using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Data;

namespace Coworkee.Client.Blazor.Components.Data;

public partial class CoworkeeDataTable<T>
{
    // data filters of the set narrow other users' rows but not this user's (an administrator): a hint with a switch to apply them anyway
    private bool _exempt;

    private DataFilterSwitch? FilterSwitch => Services.GetService(typeof(DataFilterSwitch)) as DataFilterSwitch;

    private async Task CheckExemptionAsync()
    {
        if (DataSource is not null || EntitySet.Length == 0 || FilterSwitch is null || Services.GetService(typeof(ICoworkeeApi)) is not ICoworkeeApi api)
        {
            return;
        }

        try
        {
            _exempt = await api.GetDataFilterExemptionAsync(EntitySet) is { Exempt: true };
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // the hint is extra: without an answer the table stays as it is
            _exempt = false;
        }
    }

    private void SetFilterSwitch(bool apply) => FilterSwitch?.Set(apply);

    // every open table follows the switch, the one it was turned in too
    private void FollowFilterSwitch() => _ = InvokeAsync(async () =>
    {
        if (!_disposed)
        {
            await ReloadAsync();
            StateHasChanged();
        }
    });
}
