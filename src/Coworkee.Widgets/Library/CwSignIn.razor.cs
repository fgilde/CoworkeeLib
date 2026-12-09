using System.ComponentModel;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Widgets.Library;

/// <summary>
/// <c>cw-sign-in</c>: a button that signs the visitor in through the loader's popup and emits <see cref="SignedIn"/>; signed in, the user's name and
/// a sign-out. Every widget on the page follows the same sign-in.
/// </summary>
[WidgetCssPart("cw-sign-in__button")]
public partial class CwSignIn
{
    private bool _busy;

    [Inject] private IWidgetSession Session { get; set; } = default!;

    [Parameter, Description("The button's text; default Sign in")] public string? Text { get; set; }

    [Parameter, Description("An outlined button instead of a filled one")] public bool Outlined { get; set; }

    private async Task SignInAsync()
    {
        _busy = true;
        try
        {
            if (await RequireLoginAsync()) await Emit(new SignedIn(Session.UserName ?? ""));
        }
        finally
        {
            _busy = false;
        }
    }

    private Task SignOutAsync() => Session.LogoutAsync();
}
