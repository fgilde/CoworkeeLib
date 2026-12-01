namespace Coworkee.Contracts.Cms;

/// <summary>
/// A payload-free signal "a page changed" (created, edited, deleted, access changed) that every signed-in user of the tenant follows, so open pages,
/// navigation, header and footer reload; <c>type:CmsPage</c> reaches only the holders of <see cref="CmsPermissions.Manage"/>.
/// </summary>
public static class CmsTopics
{
    public const string Changed = "tenant:cms-pages";
}
