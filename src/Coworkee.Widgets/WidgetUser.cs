using System.Text;
using System.Text.Json;

namespace Coworkee.Widgets;

/// <summary>Who is signed in, compared by widgets and the realtime connection to notice that another user signed in.</summary>
internal static class WidgetUser
{
    /// <summary>The signed-in user of <paramref name="session"/> (<see cref="IWidgetSession.UserId"/>); null when signed out.</summary>
    internal static string? SignedIn(IWidgetSession session) => session.IsSignedIn ? session.UserId ?? string.Empty : null;

    /// <summary>Who a token belongs to: its <c>sub</c>; the token itself when it cannot be read (then every new token counts as another user).</summary>
    internal static string? Of(string? token)
    {
        if (token?.Split('.') is not [_, var payload, ..]) return token;
        try
        {
            var base64 = payload.Replace('-', '+').Replace('_', '/');
            using var json = JsonDocument.Parse(Convert.FromBase64String(base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=')));
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("sub", out var sub)
                && sub.ValueKind == JsonValueKind.String && sub.GetString() is { Length: > 0 } subject ? subject : token;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or DecoderFallbackException)
        {
            return token;
        }
    }
}
