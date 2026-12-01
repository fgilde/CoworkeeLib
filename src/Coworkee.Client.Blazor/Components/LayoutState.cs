using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Coworkee.Client.Blazor.Components;

/// <summary>
/// What the current page asks of the layout. <see cref="Bare"/>: <see cref="CoworkeeLayout"/> shows only the page, without app bar, navigation,
/// footer and assistant, as with <c>?embed=1</c> (e.g. a CMS page without layout). Going to another page resets it; another query on the same
/// page does not.
/// </summary>
public sealed class LayoutState : IDisposable
{
    private readonly NavigationManager _nav;

    // the page that asked; compared by address, so a page that asks while the address changes keeps it whatever listener runs first
    private string? _path;

    public LayoutState(NavigationManager nav)
    {
        _nav = nav;
        nav.LocationChanged += Reset;
    }

    public bool Bare { get; private set; }

    public event Action? Changed;

    public void SetBare(bool bare)
    {
        _path = PathOf(_nav.Uri);
        if (Bare != bare)
        {
            Bare = bare;
            Changed?.Invoke();
        }
    }

    public void Dispose() => _nav.LocationChanged -= Reset;

    private void Reset(object? sender, LocationChangedEventArgs args)
    {
        if (Bare && PathOf(args.Location) != _path)
        {
            Bare = false;
            Changed?.Invoke();
        }
    }

    private static string PathOf(string uri) => new Uri(uri).AbsolutePath;
}
