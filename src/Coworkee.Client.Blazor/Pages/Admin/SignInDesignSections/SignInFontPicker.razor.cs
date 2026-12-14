using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Coworkee.Client.Blazor.Pages.Admin.SignInDesignSections;

/// <summary>
/// The font of a sign-in design: the theme's, one of <see cref="SignInFontFamilies.All"/> (names only: the files live on the auth server, the live
/// preview shows them) or an own file (<see cref="SignInLook.FontUrl"/>), chosen from the files or typed as an address.
/// </summary>
public partial class SignInFontPicker
{
    internal const string FontFiles = ".woff2,.woff,.ttf,.otf";

    private readonly string _labelId = "cw-font-" + Guid.NewGuid().ToString("N")[..8];
    private bool _own;

    // the theme's font, the bundled ones, an own file
    private readonly ElementReference[] _buttons = new ElementReference[SignInFontFamilies.All.Count + 2];

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public SignInLook Value { get; set; } = null!;

    /// <summary>After every change of <see cref="Value"/>.</summary>
    [Parameter] public EventCallback Changed { get; set; }

    [Parameter] public bool CanPickFiles { get; set; }

    /// <summary>Chooses a public file of the given types; null when the user cancels.</summary>
    [Parameter] public Func<string, Task<string?>>? Choose { get; set; }

    private bool Own => _own || !string.IsNullOrWhiteSpace(Value.FontUrl);

    private static string Checked(bool selected) => selected ? "true" : "false";

    private static string? Selected(bool selected) => selected ? "selected" : null;

    private static int TabIndex(bool selected) => selected ? 0 : -1;

    // the arrows choose as they move; on "Own file…" the address field opens, the file dialog waits for a click
    private async Task KeyAsync(KeyboardEventArgs e, int index)
    {
        if (RadioGroupKeys.Target(e.Key, index, _buttons.Length) is not { } target)
        {
            return;
        }

        if (target == _buttons.Length - 1)
        {
            _own = true;
        }
        else
        {
            await ChooseAsync(target == 0 ? null : SignInFontFamilies.All[target - 1]);
        }

        await _buttons[target].FocusAsync();
    }

    private Task ChooseAsync(string? family)
    {
        _own = false;
        Value.Font = family;
        Value.FontUrl = null;
        return Changed.InvokeAsync();
    }

    private async Task ChooseOwnAsync()
    {
        _own = true;
        if (CanPickFiles && string.IsNullOrWhiteSpace(Value.FontUrl))
        {
            await PickAsync();
        }
    }

    private async Task PickAsync()
    {
        if (Choose is not null && await Choose(FontFiles) is { } url)
        {
            await SetUrlAsync(url);
        }
    }

    private Task SetUrlAsync(string? url)
    {
        Value.FontUrl = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        return Changed.InvokeAsync();
    }
}
