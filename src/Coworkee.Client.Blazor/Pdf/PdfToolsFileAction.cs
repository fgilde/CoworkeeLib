using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Pdf;
using Microsoft.JSInterop;
using MudBlazor.Extensions.Components;

namespace Coworkee.Client.Blazor.Pdf;

/// <summary>
/// "Open in PDF tools" on a PDF of every file display (<see cref="MudExFileAction"/>, registered for all of them): offered while the app host runs
/// Stirling-PDF (only then <see cref="PdfToolsPermissions.Use"/> exists) to users who hold it. The document opens in Stirling itself, in a new tab
/// (its page <c>coworkee-open.html</c> takes it), no viewer of the app's own.
/// </summary>
public sealed class PdfToolsFileAction(IJSRuntime js, PermissionStore permissions, Localization.CoworkeeLocalizer localizer)
{
    public const string Icon = MudBlazor.Icons.Material.Outlined.PictureAsPdf;

    /// <summary>The text of the action (translated in the language files of the library).</summary>
    public string Title => localizer["Open in PDF tools"];

    /// <summary>The action the file displays show in their menu.</summary>
    public MudExFileAction FileAction => new()
    {
        Label = Title,
        Icon = Icon,
        Condition = file => AppliesTo(file.ContentType, file.FileName),
        // the display has set Url: the file's address or, for a file shown from a stream, a blob address of this page; the browser reads both
        OnClick = async file =>
        {
            if (!await OpenAsync(file.Url, file.FileName))
            {
                throw new InvalidOperationException(localizer["The window could not be opened. Allow pop-ups for this site."]);
            }
        },
    };

    public static bool IsPdf(string? contentType, string? fileName) =>
        string.Equals(contentType?.Split(';')[0].Trim(), "application/pdf", StringComparison.OrdinalIgnoreCase)
        || (string.IsNullOrEmpty(contentType) || contentType.StartsWith("application/octet-stream", StringComparison.OrdinalIgnoreCase))
            && fileName?.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Whether a file display offers the action for this file: a PDF, and the user may use the PDF tools (which exist only with Stirling).</summary>
    public bool AppliesTo(string? contentType, string? fileName) => IsPdf(contentType, fileName) && permissions.HasKnown(PdfToolsPermissions.Use);

    /// <summary>Opens the file (an address the browser may read: of the app with its session, or a blob) in Stirling in a new tab; false when the browser blocked the tab.</summary>
    public async Task<bool> OpenAsync(string url, string fileName)
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/pdf-tools.js");
        return await module.InvokeAsync<bool>("open", url, fileName, localizer["Opening the document…"]);
    }
}
