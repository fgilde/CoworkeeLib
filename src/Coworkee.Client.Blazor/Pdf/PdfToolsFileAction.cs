using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Pdf;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Pdf;

/// <summary>
/// "Open in PDF tools" for a PDF of a file display: offered while the app host runs Stirling-PDF (only then <see cref="PdfToolsPermissions.Use"/> exists)
/// to users who hold it. The document opens in Stirling itself, in a new tab (its page <c>coworkee-open.html</c> takes it), no viewer of the app's own.
/// </summary>
public sealed class PdfToolsFileAction(IJSRuntime js, IAuthorizationService authorization, AuthenticationStateProvider authentication, Localization.CoworkeeLocalizer localizer)
{
    public const string Icon = MudBlazor.Icons.Material.Outlined.PictureAsPdf;

    /// <summary>The text of the action (translated in the language files of the library).</summary>
    public string Title => localizer["Open in PDF tools"];

    public static bool IsPdf(string? contentType, string? fileName) =>
        string.Equals(contentType?.Split(';')[0].Trim(), "application/pdf", StringComparison.OrdinalIgnoreCase)
        || (string.IsNullOrEmpty(contentType) || contentType.StartsWith("application/octet-stream", StringComparison.OrdinalIgnoreCase))
            && fileName?.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Whether a file display offers the action for this file.</summary>
    public async Task<bool> AppliesToAsync(string? contentType, string? fileName) =>
        IsPdf(contentType, fileName)
        && (await authorization.AuthorizeAsync((await authentication.GetAuthenticationStateAsync()).User, PermissionPolicy.For(PdfToolsPermissions.Use))).Succeeded;

    /// <summary>Opens the file (an address of the app the browser may read with its session) in Stirling in a new tab; false when the browser blocked the tab.</summary>
    public async Task<bool> OpenAsync(string url, string fileName)
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/pdf-tools.js");
        return await module.InvokeAsync<bool>("open", url, fileName, localizer["Opening the document…"]);
    }
}
