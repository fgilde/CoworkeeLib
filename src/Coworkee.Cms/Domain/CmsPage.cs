using Coworkee.Contracts.Cms;
using Coworkee.Domain;

namespace Coworkee.Cms.Domain;

/// <summary>A page an admin writes; <see cref="Content"/> is the source, <see cref="RenderedHtml"/> what visitors get.</summary>
[Realtime(CmsPermissions.Manage)]
public sealed class CmsPage : AuditedEntity, IMultiTenant, IHasRealtimeSignals
{
    public Guid TenantId { get; set; }

    public required string Slug { get; set; }

    public required string Title { get; set; }

    public CmsFormat Format { get; set; }

    public required string Content { get; set; }

    /// <summary>Sanitized HTML of <see cref="Content"/>, written on every save.</summary>
    public required string RenderedHtml { get; set; }

    public string? Icon { get; set; }

    public bool WithLayout { get; set; } = true;

    /// <summary>The content uses the whole width of the window instead of a readable column.</summary>
    public bool FullWidth { get; set; }

    public CmsAccess Access { get; set; } = CmsAccess.SignedIn;

    public List<Guid> RoleIds { get; set; } = [];

    public List<Guid> GroupIds { get; set; } = [];

    /// <summary>Only requests from these networks find the page (<c>203.0.113.0/24</c>); empty is any address.</summary>
    public List<string> AllowedIpRanges { get; set; } = [];

    /// <summary>Only requests for these host names find the page (<c>tracking.example.com</c>, lower case); empty is any host.</summary>
    public List<string> AllowedDomains { get; set; } = [];

    public bool InFooter { get; set; }

    public int FooterOrder { get; set; }

    /// <summary>The page in other languages; <see cref="Title"/> and <see cref="Content"/> show in every language without one. Null in rows saved before the column existed.</summary>
    public List<CmsPageTranslation> Translations { get; set; } = [];

    /// <summary>Culture and title of each of <see cref="Translations"/>, for the navigation, header and footer lists without reading the content. Null in rows saved before the column existed.</summary>
    public List<CmsPageTitle> TranslatedTitles { get; set; } = [];

    /// <summary>The number of the latest <see cref="CmsPageVersion"/>.</summary>
    public int Version { get; set; }

    // visitors without Cms.Manage may not follow type:CmsPage; this reaches every signed-in user of the tenant without saying what changed
    public IEnumerable<string> RealtimeSignals => [CmsTopics.Changed];
}
