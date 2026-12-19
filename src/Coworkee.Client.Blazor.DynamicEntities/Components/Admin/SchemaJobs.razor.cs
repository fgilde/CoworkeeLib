using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>
/// The jobs of a schema (conversions, removed columns) with their progress. While one is queued or running the list asks again every
/// <see cref="Interval"/>: a job tells only the user who started it, and the server may queue a running one again.
/// </summary>
public partial class SchemaJobs
{
    private IReadOnlyList<DynamicSchemaJobDto>? _jobs;
    private CancellationTokenSource? _stop;

    /// <summary>How often the list asks again while a job is not finished.</summary>
    public static TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(3);

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public string Key { get; set; } = string.Empty;

    /// <summary>Asks again now and follows what is not finished: after a publish, or when the schema changed.</summary>
    public async Task ReloadAsync()
    {
        _stop?.Cancel();
        var stop = _stop = new CancellationTokenSource();
        try
        {
            do
            {
                _jobs = await Api.GetJobsAsync(Key, stop.Token);
                await InvokeAsync(StateHasChanged);
                if (_jobs.All(j => j.Status is DynamicSchemaJobStatus.Completed or DynamicSchemaJobStatus.Failed))
                {
                    return;
                }

                await Task.Delay(Interval, stop.Token);
            }
            while (true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // the list stays as it was; the next change of the schema asks again
            _jobs ??= [];
        }
    }

    protected override void OnInitialized() => _ = ReloadAsync();

    public void Dispose() => _stop?.Cancel();

    private static Color StatusColor(DynamicSchemaJobStatus status) => status switch
    {
        DynamicSchemaJobStatus.Completed => Color.Success,
        DynamicSchemaJobStatus.Failed => Color.Error,
        DynamicSchemaJobStatus.Running => Color.Primary,
        _ => Color.Default,
    };
}
