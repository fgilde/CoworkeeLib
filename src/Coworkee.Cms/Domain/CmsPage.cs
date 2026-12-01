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

    public CmsAccess Access { get; set; } = CmsAccess.SignedIn;

    public List<Guid> RoleIds { get; set; } = [];

    public List<Guid> GroupIds { get; set; } = [];

    public bool InFooter { get; set; }

    public int FooterOrder { get; set; }

    /// <summary>The number of the latest <see cref="CmsPageVersion"/>.</summary>
    public int Version { get; set; }

    // visitors without Cms.Manage may not follow type:CmsPage; this reaches every signed-in user of the tenant without saying what changed
    public IEnumerable<string> RealtimeSignals => [CmsTopics.Changed];
}
