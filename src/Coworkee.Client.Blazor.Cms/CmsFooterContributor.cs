using Coworkee.Client.Blazor.Navigation;

namespace Coworkee.Client.Blazor.Cms;

/// <summary>The pages marked for the footer that the current user may open (signed out: the anonymous ones, e.g. the imprint), by their footer order.</summary>
public sealed class CmsFooterContributor(CmsNavigationTargets pages) : IFooterContributor
{
    public async Task<IReadOnlyList<FooterLink>> LinksAsync(CancellationToken ct = default) =>
        [.. (await pages.VisibleAsync(ct)).Where(p => p.InFooter).OrderBy(p => p.FooterOrder).Select(p => new FooterLink(p.Title, pages.Href(p), p.FooterOrder))];

    // the same signals as the navigation entries
    public event Action? Changed
    {
        add => pages.Changed += value;
        remove => pages.Changed -= value;
    }
}
