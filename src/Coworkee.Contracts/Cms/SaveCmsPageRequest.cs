namespace Coworkee.Contracts.Cms;

/// <param name="Slug">The page's address below the pages path, e.g. <c>imprint</c> or <c>help/getting-started</c>.</param>
/// <param name="RoleIds">The roles of <see cref="CmsAccess.Roles"/>.</param>
/// <param name="GroupIds">The groups of <see cref="CmsAccess.Groups"/>.</param>
/// <param name="WithLayout">False shows only the content: no app bar, navigation or footer.</param>
public sealed record SaveCmsPageRequest(
    string Slug,
    string Title,
    CmsFormat Format,
    string Content,
    string? Icon = null,
    bool WithLayout = true,
    CmsAccess Access = CmsAccess.SignedIn,
    IReadOnlyList<Guid>? RoleIds = null,
    IReadOnlyList<Guid>? GroupIds = null,
    bool InFooter = false,
    int FooterOrder = 0)
{
    public const int SlugLength = 200;
    public const int TitleLength = 200;
    public const int ContentLength = 200_000;
    public const int IconLength = 200;
    public const int MaxRoles = 100;
    public const int MaxGroups = 100;

    /// <summary>Lower-case words of letters and digits joined by hyphens, in segments separated by slashes.</summary>
    public const string SlugPattern = "^[a-z0-9]+(-[a-z0-9]+)*(/[a-z0-9]+(-[a-z0-9]+)*)*$";
}
