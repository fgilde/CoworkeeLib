using Coworkee.Contracts.Settings;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// Links a module puts into the footer below every page of <see cref="Components.CoworkeeLayout"/> (e.g. CMS pages such as the imprint).
/// The footer shows the links of all contributors and nothing when none has a link; it also shows for visitors who are not signed in.
/// </summary>
public interface IFooterContributor
{
    /// <summary>The links for the current user; ordered with those of the other contributors by <see cref="FooterLink.Order"/>, then title.</summary>
    Task<IReadOnlyList<FooterLink>> LinksAsync(CancellationToken ct = default);

    /// <summary>The links changed (e.g. a page added, renamed or hidden): the footer asks again.</summary>
    event Action? Changed;
}

/// <summary>
/// A footer link; <paramref name="Title"/> is shown as given (localize it in the contributor). <paramref name="OpenMode"/> is how it opens, by the rules of the
/// navigation (<see cref="Opens"/>): <see cref="NavOpenMode.Default"/> opens another site in a new tab and a page of the app in place, <see cref="NavOpenMode.Standalone"/>
/// in a new tab (a page of the app without its layout, <c>embed=1</c>), <see cref="NavOpenMode.InLayout"/> in place. A footer link has no entry for the frame page:
/// another site in place replaces the app.
/// </summary>
public sealed record FooterLink(string Title, string Href, int Order = 0, NavOpenMode OpenMode = NavOpenMode.Default)
{
    /// <summary>How the link opens: <see cref="OpenMode"/>, else by its address; never <see cref="NavOpenMode.Default"/>.</summary>
    public NavOpenMode Opens => OpenMode == NavOpenMode.Default ? NavigationItems.LinkOpenMode(Href) : OpenMode;

    /// <summary>Links written before <see cref="OpenMode"/>: <c>NewTab = true</c> is <see cref="NavOpenMode.Standalone"/>.</summary>
    [Obsolete("Use OpenMode = NavOpenMode.Standalone.")]
    public bool NewTab
    {
        init
        {
            if (value)
            {
                OpenMode = NavOpenMode.Standalone;
            }
        }
    }
}
