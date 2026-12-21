using System.Diagnostics.CodeAnalysis;

namespace Coworkee.Contracts;

/// <summary>Absolute http(s) addresses; on Linux <c>Uri.TryCreate("/path", UriKind.Absolute)</c> succeeds with a file address, so a plain absolute check lets paths through.</summary>
public static class WebAddress
{
    public static bool IsWeb(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http";

    /// <summary>A web address or a path of the app itself (<c>/media/a.png</c>, not <c>//other.host</c>).</summary>
    public static bool IsWebOrLocalPath(string? value) =>
        IsWeb(value) || value is ['/', not '/' and not '\\', ..] || value == "/";

    /// <summary>
    /// An absolute address (any scheme) on every system: a value that starts with <c>/</c> or <c>\</c> is a path, also on Linux and in the browser,
    /// where <c>Uri.TryCreate("/x", UriKind.Absolute)</c> succeeds with <c>file:///x</c>. Use it where a path is taken below a base address.
    /// </summary>
    public static bool TryAbsolute(string? value, [NotNullWhen(true)] out Uri? uri)
    {
        uri = null;
        return value is { Length: > 0 } && value[0] is not ('/' or '\\') && Uri.TryCreate(value, UriKind.Absolute, out uri);
    }
}
