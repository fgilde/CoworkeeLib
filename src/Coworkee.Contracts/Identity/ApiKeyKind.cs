using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Identity;

[JsonConverter(typeof(JsonStringEnumConverter<ApiKeyKind>))]
public enum ApiKeyKind
{
    /// <summary>A secret of its user for scripts and MCP clients (<c>cwk_</c>), stored as a hash only.</summary>
    Personal,

    /// <summary>A key for web components on other sites (<c>pk_</c>): public by design, limited to its origins and to view permissions.</summary>
    Publishable,
}
