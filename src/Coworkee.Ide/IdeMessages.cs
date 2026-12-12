using System.Text.Json;

namespace Coworkee.Ide;

/// <summary>The lines the host writes to the IDE shell: one JSON object per line.</summary>
public static class IdeMessages
{
    public static string Url(string url) => JsonSerializer.Serialize(new { url });
}
