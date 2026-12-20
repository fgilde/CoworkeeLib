using Bunit;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests.Admin;

/// <summary>The schema pages over a substitute API: one schema "Move" with a published version and the providers dialogs and menus need.</summary>
public abstract class AdminTestBase : DynamicTestBase
{
    protected AdminTestBase()
    {
        Popovers = Render<MudPopoverProvider>();
        Dialogs = Render<MudDialogProvider>();
        Core.GetPermissionDefinitionsAsync(Arg.Any<CancellationToken>()).Returns([new PermissionGroupDto("Sales", "Sales", [new PermissionDto("Sales.Prices", "Prices", [])])]);
        Api.GetSchemasAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<DynamicSchemaDto>>([.. Listed]));
        Api.GetSchemaAsync("Move", Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(Detail));
        Api.GetJobsAsync(default, default).ReturnsForAnyArgs(_ => Task.FromResult<IReadOnlyList<DynamicSchemaJobDto>>([.. Jobs]));
        Listed = [Detail.Schema, Schema("Customer", version: 0, token: 2) with { Draft = DynamicSchemaDefinition.Empty }];
        Api.GetValueListsAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<DynamicValueListDto>>([.. Lists]));
        Api.GetConstantsAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<DynamicConstantDto>>([.. Constants]));
        Api.GetListValuesAsync(default!, default).ReturnsForAnyArgs(call => Task.FromResult<IReadOnlyList<DynamicListValueDto>>([.. Values.GetValueOrDefault(call.Arg<string>()) ?? []]));
    }

    /// <summary>The value lists of the installation: Countries with a rate per period.</summary>
    protected List<DynamicValueListDto> Lists { get; } =
    [
        new(Guid.NewGuid(), "Countries", new Dictionary<string, string> { ["en"] = "Countries" }, [new("Rate", DynamicAttributeType.Number, PerPeriod: true)],
            DynamicSchemaSource.Ui, 1, ["Move"], 3),
    ];

    protected Dictionary<string, List<DynamicListValueDto>> Values { get; } = new(StringComparer.Ordinal);

    protected List<DynamicConstantDto> Constants { get; } = [];

    protected IRenderedComponent<MudDialogProvider> Dialogs { get; }

    /// <summary>Where an open menu shows its items.</summary>
    protected IRenderedComponent<MudPopoverProvider> Popovers { get; }

    protected IDialogService DialogService => Services.GetRequiredService<IDialogService>();

    protected Localization.CoworkeeLocalizer L => Services.GetRequiredService<Localization.CoworkeeLocalizer>();

    protected ISnackbar Snackbar => Services.GetRequiredService<ISnackbar>();

    /// <summary>What the server answers for the schema "Move".</summary>
    protected DynamicSchemaDetailDto Detail { get; set; } = new(Schema("Move"), [new(1, Definition(), DateTimeOffset.UtcNow.AddDays(-1), null, "first")], []);

    protected List<DynamicSchemaDto> Listed { get; set; }

    protected List<DynamicSchemaJobDto> Jobs { get; } = [];

    protected static DynamicSchemaDto Schema(string key, DynamicSchemaDefinition? draft = null, int version = 1, uint token = 5, DateTimeOffset? archived = null) => new(
        Guid.NewGuid(), key, key + "s", new Dictionary<string, string> { ["en"] = key + "s" }, null, "{{Number}}", DynamicGroupingStyle.Line, DynamicPermissionMode.Own,
        DynamicSchemaSource.Ui, true, true, false, true, true, null, null, null, draft, version, archived, DateTimeOffset.UtcNow, null, token, 3);

    /// <summary>Two groups: General with Number and Volume, Dates with Day and Due.</summary>
    protected static DynamicSchemaDefinition Definition(params DynamicPropertyDefinition[] more) => new(
        [new("General", new Dictionary<string, string> { ["en"] = "General" }, 0), new("Dates", new Dictionary<string, string> { ["en"] = "Dates" }, 1)],
        [
            Schemas.Property(1, "Number", DynamicPropertyType.Text) with { Group = "General", Order = 0, Required = RequiredMode.Block },
            Schemas.Property(2, "Volume", DynamicPropertyType.Number) with { Group = "General", Order = 1 },
            Schemas.Property(3, "Day", DynamicPropertyType.Date) with { Group = "Dates", Order = 0 },
            Schemas.Property(4, "Due", DynamicPropertyType.Date) with { Group = "Dates", Order = 1 },
            .. more,
        ]);

    /// <summary>Starts something that opens a dialog and waits until the dialog shows.</summary>
    protected async Task<Task<T>> OpenAsync<T>(Func<Task<T>> show, string testId)
    {
        var shown = await Dialogs.InvokeAsync(() => Task.FromResult(show()));
        await Task.WhenAny(shown, Task.Delay(200, Xunit.TestContext.Current.CancellationToken));
        shown.Exception?.ToString().ShouldBeNull();
        Dialogs.WaitForAssertion(() => Dialogs.Find($"[data-testid='{testId}']"));
        return shown;
    }

    protected static Task<T> Done<T>(Task<T> shown) => shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
}
