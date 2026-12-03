namespace Coworkee.Contracts.Cms;

/// <param name="Slug">The page's address below the pages path, e.g. <c>imprint</c> or <c>help/getting-started</c>.</param>
/// <param name="Icon">A font icon name or plain SVG shapes (see <see cref="Navigation.IconMarkup"/>); other markup is refused.</param>
/// <param name="Access">Who may open the page. Required (null answers 400): an update that leaves it out must not widen a restricted page.</param>
/// <param name="RoleIds">The roles of <see cref="CmsAccess.Roles"/>.</param>
/// <param name="GroupIds">The groups of <see cref="CmsAccess.Groups"/>.</param>
/// <param name="WithLayout">False shows only the content: no app bar, navigation or footer.</param>
/// <param name="ExpectedVersion">On an update: the version the editor started from; another save in between answers 409 Conflict. Null skips the check.</param>
public sealed record SaveCmsPageRequest(
    string Slug,
    string Title,
    CmsFormat Format,
    string Content,
    string? Icon = null,
    bool WithLayout = true,
    CmsAccess? Access = null,
    IReadOnlyList<Guid>? RoleIds = null,
    IReadOnlyList<Guid>? GroupIds = null,
    bool InFooter = false,
    int FooterOrder = 0,
    int? ExpectedVersion = null)
{
    public const int SlugLength = 200;
    public const int TitleLength = 200;
    public const int ContentLength = 200_000;
    /// <summary>Room for the SVG of any MudBlazor icon the picker writes (the longest has about 2,900 characters).</summary>
    public const int IconLength = 4000;
    public const int MaxRoles = 100;
    public const int MaxGroups = 100;

    /// <summary>The message of the 409 when <see cref="ExpectedVersion"/> is no longer the newest version.</summary>
    public const string ChangedMeanwhile = "This page was changed by someone else. Load the newest version, then save again.";

    /// <summary>Lower-case words of letters and digits joined by hyphens, in segments separated by slashes.</summary>
    public const string SlugPattern = "^[a-z0-9]+(-[a-z0-9]+)*(/[a-z0-9]+(-[a-z0-9]+)*)*$";
}
