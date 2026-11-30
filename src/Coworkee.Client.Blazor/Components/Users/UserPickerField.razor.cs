using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Users;

/// <summary>
/// A form field to choose one user (<see cref="Value"/>) or several (<see cref="Multiple"/>, <see cref="Values"/>): the <see cref="CoworkeeUserSelection"/> without
/// "everyone matching" in a popup, the chosen name in the field and, for several, a removable chip per user below it. Works as a MudEx <c>RenderWith</c> editor.
/// </summary>
public partial class UserPickerField
{
    private IReadOnlyList<Guid> _ids = [];
    private Dictionary<Guid, string> _names = [];
    private bool _touched;
    private MudBlazor.Extensions.Components.MudExPicker? _picker;

    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The chosen user without <see cref="Multiple"/>.</summary>
    [Parameter] public Guid? Value { get; set; }

    [Parameter] public EventCallback<Guid?> ValueChanged { get; set; }

    /// <summary>The chosen users with <see cref="Multiple"/>.</summary>
    [Parameter] public IReadOnlyList<Guid>? Values { get; set; }

    [Parameter] public EventCallback<IReadOnlyList<Guid>> ValuesChanged { get; set; }

    [Parameter] public bool Multiple { get; set; }

    /// <summary>At least one user: <see cref="HasError"/> while nobody is chosen; the field shows the error once the user changed the choice.</summary>
    [Parameter] public bool Required { get; set; }

    /// <summary>At most this many users (with <see cref="Multiple"/>): more sets <see cref="HasError"/>.</summary>
    [Parameter] public int? Max { get; set; }

    [Parameter] public string? Label { get; set; }

    [Parameter] public bool Disabled { get; set; }

    /// <summary>An OData filter every user offered matches (e.g. <c>IsActive eq true</c>).</summary>
    [Parameter] public string? Filter { get; set; }

    /// <summary>The <c>data-testid</c> of the field.</summary>
    [Parameter] public string TestId { get; set; } = "user-picker";

    public string? Error => CoworkeeUserSelection.ErrorOf(L, Required, Max, _ids.Count);

    public bool HasError => Error is not null;

    // the picker is a form component: a MudForm (and so a MudEx edit dialog) is invalid while this says why
    private Func<object, string?> Validation => _ => Error;

    private string Summary => _ids.Count switch
    {
        0 => string.Empty,
        1 => _names.GetValueOrDefault(_ids[0]) ?? "…",
        var n => L["{0} users", n],
    };

    protected override async Task OnParametersSetAsync()
    {
        _ids = Multiple ? [.. Values ?? []] : Value is { } id && id != Guid.Empty ? [id] : [];
        await LoadNamesAsync();
    }

    private async Task ChangedAsync(IReadOnlyList<Guid> ids)
    {
        _touched = true;
        _ids = ids;
        await LoadNamesAsync();
        if (Multiple)
        {
            await ValuesChanged.InvokeAsync(ids);
        }
        else
        {
            await ValueChanged.InvokeAsync(ids.Count == 0 ? null : ids[^1]);
            if (ids.Count > 0 && _picker is not null)
            {
                await _picker.CloseAsync();
            }
        }
    }

    private Task RemoveAsync(Guid id) => ChangedAsync([.. _ids.Where(x => x != id)]);

    private async Task LoadNamesAsync()
    {
        if (_ids.Any(id => !_names.ContainsKey(id)))
        {
            await Snackbar.RunAsync(async () => _names = new Dictionary<Guid, string>(await Api.GetUserNamesAsync([.. _ids])));
        }
    }
}
