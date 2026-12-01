namespace Coworkee.Client.Blazor.Navigation;

/// <summary>An item of the app bar: one of the library's (<see cref="App"/> empty), an app's or an own entry of the administrator (<see cref="Link"/>).</summary>
public sealed record HeaderItem(string Id, string Title, string Icon, int Order, AppBarItem? App = null, HeaderLink? Link = null);
