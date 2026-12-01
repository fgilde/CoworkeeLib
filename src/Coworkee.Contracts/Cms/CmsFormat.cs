using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Cms;

/// <summary>The source format of a page; both render to the same sanitized HTML on the server.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CmsFormat>))]
public enum CmsFormat
{
    Markdown,
    Html,
}
