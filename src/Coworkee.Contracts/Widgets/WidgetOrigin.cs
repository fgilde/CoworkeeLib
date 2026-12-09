namespace Coworkee.Contracts.Widgets;

public static class WidgetOrigin
{
    /// <summary>
    /// <c>scheme://host[:port]</c> of an http(s) address in lower case, without default port, path, query or fragment; null for null, <c>*</c>,
    /// <c>null</c>, addresses with user info and anything else.
    /// </summary>
    public static string? Normalize(string? value) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && uri.UserInfo.Length == 0 && uri.Host.Length > 0
            ? uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant()
            : null;
}
