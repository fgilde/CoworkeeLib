namespace Coworkee.Contracts.Cms;

/// <param name="Slug">The page's address below the pages path, e.g. <c>imprint</c> or <c>help/getting-started</c>.</param>
/// <param name="Icon">A font icon name or plain SVG shapes (see <see cref="Navigation.IconMarkup"/>); other markup is refused.</param>
/// <param name="Access">Who may open the page. Required (null answers 400): an update that leaves it out must not widen a restricted page.</param>
/// <param name="RoleIds">The roles of <see cref="CmsAccess.Roles"/>.</param>
/// <param name="GroupIds">The groups of <see cref="CmsAccess.Groups"/>.</param>
/// <param name="WithLayout">False shows only the content: no app bar, navigation or footer.</param>
/// <param name="FullWidth">The content uses the whole width of the window (a map, a wide table) instead of a readable column. Null keeps the page's
/// setting on an update (off on a create).</param>
/// <param name="AllowedIpRanges">Only requests from these networks find the page (<c>203.0.113.0/24</c>, <c>2001:db8::/32</c>, or an address); empty is any
/// address. Others get 404, as for a page that does not exist. Null keeps the page's ranges on an update (none on a create).</param>
/// <param name="AllowedDomains">Only requests for these host names find the page (<c>tracking.example.com</c>, without scheme, port or path); empty is any
/// host. Others get 404. Null keeps the page's domains on an update (none on a create).</param>
/// <param name="ExpectedVersion">On an update: the version the editor started from; another save in between answers 409 Conflict. Null skips the check.</param>
/// <param name="Translations">The page in other languages, one per culture (at most <see cref="MaxTranslations"/>); <see cref="Title"/> and
/// <see cref="Content"/> are the page in every other language. Null keeps the page's translations on an update (none on a create); empty removes them.</param>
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
    int? ExpectedVersion = null,
    IReadOnlyList<string>? AllowedIpRanges = null,
    IReadOnlyList<string>? AllowedDomains = null,
    IReadOnlyList<CmsPageTranslationDto>? Translations = null,
    bool? FullWidth = null)
{
    public const int SlugLength = 200;
    public const int TitleLength = 200;
    public const int ContentLength = 200_000;
    /// <summary>Room for the SVG of any MudBlazor icon the picker writes (the longest has about 2,900 characters).</summary>
    public const int IconLength = 4000;
    public const int MaxRoles = 100;
    public const int MaxGroups = 100;
    public const int MaxAllowedIpRanges = 50;
    public const int MaxAllowedDomains = 50;
    public const int MaxTranslations = 50;
    /// <summary>The longest IP range (an IPv6 address with prefix) and host name (253 characters) fit.</summary>
    public const int AllowedEntryLength = 253;

    /// <summary>The message of the 409 when <see cref="ExpectedVersion"/> is no longer the newest version.</summary>
    public const string ChangedMeanwhile = "This page was changed by someone else. Load the newest version, then save again.";

    /// <summary>Lower-case words of letters and digits joined by hyphens, in segments separated by slashes.</summary>
    public const string SlugPattern = "^[a-z0-9]+(-[a-z0-9]+)*(/[a-z0-9]+(-[a-z0-9]+)*)*$";

    /// <summary>An allowed domain as stored: trimmed, lower case, without a trailing dot.</summary>
    public static string NormalizeDomain(string domain) => domain.Trim().TrimEnd('.').ToLowerInvariant();

    /// <summary>A host name (or IPv4 address) of at most <see cref="AllowedEntryLength"/> characters, without scheme, port or path.</summary>
    public static bool IsDomain(string? domain) =>
        domain is { Length: > 0 } && NormalizeDomain(domain) is { Length: > 0 and <= AllowedEntryLength } host
        && Uri.CheckHostName(host) is UriHostNameType.Dns or UriHostNameType.IPv4;
}
