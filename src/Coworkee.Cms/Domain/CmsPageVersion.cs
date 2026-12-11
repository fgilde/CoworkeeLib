using Coworkee.Contracts.Cms;
using Coworkee.Domain;

namespace Coworkee.Cms.Domain;

/// <summary>What a page looked like after one save; removed with the page.</summary>
public sealed class CmsPageVersion : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public Guid PageId { get; set; }

    public int Number { get; set; }

    public required string Title { get; set; }

    public CmsFormat Format { get; set; }

    public required string Content { get; set; }

    /// <summary>The translations of the page at this save, without their HTML.</summary>
    public List<CmsPageTranslation> Translations { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The author; the library replaces it when the user is erased, like every CreatedBy column.</summary>
    public Guid? CreatedBy { get; set; }
}
