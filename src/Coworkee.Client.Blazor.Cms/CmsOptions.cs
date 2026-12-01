namespace Coworkee.Client.Blazor.Cms;

public sealed class CmsOptions
{
    /// <summary>
    /// Where the pages live, without slashes (default <c>pages</c>): a page opens at <c>/{BasePath}/{slug}</c>. An app that needs <c>/pages</c> for
    /// something else hosts them under another path.
    /// </summary>
    public string BasePath { get; set; } = "pages";

    /// <summary>A path below <see cref="BasePath"/>, relative to the app's base address: <c>Path(slug)</c> is a page.</summary>
    public string Path(string? rest = null) => string.IsNullOrEmpty(rest) ? BasePath.Trim('/') : $"{BasePath.Trim('/')}/{rest}";
}
