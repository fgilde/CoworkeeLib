namespace Coworkee.Contracts.Widgets;

public static class WidgetOrigin
{
    /// <summary>The cache tag of the widget origins (setting and publishable keys); code that changes keys without the change tracker removes it.</summary>
    public const string CacheTag = "coworkee:widget-origins";

    /// <summary>
    /// <c>scheme://host[:port]</c> of an http(s) address in lower case, without default port, path, query or fragment; null for null, <c>*</c>,
    /// <c>null</c>, addresses with user info and anything else.
    /// </summary>
    public static string? Normalize(string? value) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && uri.UserInfo.Length == 0 && uri.Host.Length > 0
            ? uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant()
            : null;
}
