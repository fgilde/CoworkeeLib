using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Coworkee.Client.Blazor.Pages.Admin.SignInDesignSections;

/// <summary>
/// One choice of a sign-in design as a row of tiles, each with a small picture (<see cref="SignInChoicePictures"/>). The first choice is the look before
/// the option: choosing it writes null, so a design never stores a value that means "as before".
/// </summary>
public partial class SignInChoiceTiles<T>
{
    private readonly string _labelId = "cw-choice-" + Guid.NewGuid().ToString("N")[..8];
    private ElementReference[] _buttons = [];

    [Parameter, EditorRequired] public string Label { get; set; } = string.Empty;

    /// <summary>The values with their labels; the first one is the look before the option.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<(T Value, string Label)> Choices { get; set; } = [];

    /// <summary>Null is the first choice.</summary>
    [Parameter] public T? Value { get; set; }

    [Parameter] public EventCallback<T?> ValueChanged { get; set; }

    [Parameter] public string? HelperText { get; set; }

    [Parameter] public bool Disabled { get; set; }

    [Parameter] public string? TestId { get; set; }

    private T Current => Value ?? (Choices.Count > 0 ? Choices[0].Value : default);

    protected override void OnParametersSet()
    {
        if (_buttons.Length != Choices.Count)
        {
            _buttons = new ElementReference[Choices.Count];
        }
    }

    // the parent owns the value: it comes back as a parameter
    private Task ChooseAsync(T value) =>
        ValueChanged.InvokeAsync(Choices.Count > 0 && EqualityComparer<T>.Default.Equals(value, Choices[0].Value) ? null : value);

    private async Task KeyAsync(KeyboardEventArgs e, int index)
    {
        if (Disabled || RadioGroupKeys.Target(e.Key, index, Choices.Count) is not { } target)
        {
            return;
        }

        await ChooseAsync(Choices[target].Value);
        await _buttons[target].FocusAsync();
    }
}
