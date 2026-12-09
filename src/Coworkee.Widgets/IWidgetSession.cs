using System.Text;
using System.Text.Json;

namespace Coworkee.Widgets;

/// <summary>
/// The sign-in state widgets share: through the loader (<see cref="LoaderWidgetSession"/>) on foreign pages, through the app's own sign-in
/// inside the app.
/// </summary>
public interface IWidgetSession
{
    string? AccessToken { get; }

    bool IsSignedIn { get; }

    string? UserName { get; }

    /// <summary>
    /// Who is signed in, as widgets and the realtime connection compare it to notice another user: through the loader the token's <c>sub</c>,
    /// inside the app the app user's id; null when signed out. Never the display name, which two users may share.
    /// </summary>
    string? UserId => IsSignedIn ? WidgetUser.Of(AccessToken) : null;

    /// <summary>The API refused the page's key (401); widgets show that the key no longer works.</summary>
    bool KeyRefused { get; }

    /// <summary>Called by <see cref="WidgetAuthHandler"/> on a 401 with a key: sets <see cref="KeyRefused"/> and raises <see cref="Changed"/>.</summary>
    void RefuseKey();

    /// <summary>Signs in (a popup through the loader); <paramref name="silent"/> only renews without asking. True when signed in.</summary>
    Task<bool> LoginAsync(bool silent = false);

    Task LogoutAsync();

    /// <summary>The sign-in state or the key state changed; widgets render again.</summary>
    event Action? Changed;
}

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
