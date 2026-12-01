using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Cms;

/// <summary>Who may open a page.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CmsAccess>))]
public enum CmsAccess
{
    /// <summary>Everybody, also signed out.</summary>
    Anonymous,

    /// <summary>Every signed-in user of the tenant.</summary>
    SignedIn,

    /// <summary>The holders of one of the page's roles.</summary>
    Roles,

    /// <summary>The members of one of the page's groups and of the groups above them (<c>IGroupScope.ActiveAsync</c>, as report sharing).</summary>
    Groups,
}
