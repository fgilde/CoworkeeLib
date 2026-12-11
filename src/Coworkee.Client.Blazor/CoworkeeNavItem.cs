namespace Coworkee.Client.Blazor;

/// <summary>
/// A link of the navigation; hidden without <paramref name="Permission"/>, while the bool <paramref name="Feature"/> is off or when <paramref name="Visible"/> answers false
/// (asked whenever the menu builds, after sign-in and permission changes: keep it cheap). <paramref name="HostOnly"/> ones show only to users of the system organisation.
/// <paramref name="Description"/> tells the assistant what the page is for (a sentence, keywords welcome); a translation key works too.
/// <paramref name="FormerHrefs"/> are addresses the link had before: the administrator's saved arrangement and <see cref="Navigation.NavigationMenuOptions"/>
/// (hidden, placed) under such an address still apply to it. <paramref name="OpenMode"/> is how it opens unless the administrator chose otherwise:
/// <see cref="Contracts.Settings.NavOpenMode.Default"/> is in the layout (a <paramref name="ForceLoad"/> page of the server in a frame there).
/// </summary>
public sealed record CoworkeeNavItem(
    string Title, string Href, string Icon, string? Permission = null, bool ForceLoad = false, string? Group = null, int Order = 0, string? Feature = null, bool HostOnly = false,
    Func<IServiceProvider, Task<bool>>? Visible = null, string? Description = null, IReadOnlyList<string>? FormerHrefs = null,
    Contracts.Settings.NavOpenMode OpenMode = Contracts.Settings.NavOpenMode.Default);
