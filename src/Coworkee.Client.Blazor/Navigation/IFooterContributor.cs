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

/// <summary>A footer link; <paramref name="Title"/> is shown as given (localize it in the contributor), <paramref name="NewTab"/> opens it in a new tab.</summary>
public sealed record FooterLink(string Title, string Href, int Order = 0, bool NewTab = false);
