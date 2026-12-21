using Coworkee.Application.Authorization;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Pdf;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Coworkee.AspNetCore;

/// <summary>
/// The PDF tools (Stirling-PDF) of the app host: its address under <c>Coworkee:Services</c> (<c>stirlingpdf-signin</c> with the auth server, else <c>stirlingpdf</c>).
/// Only while it is there the hosts define <see cref="PdfToolsPermissions.Use"/>, and <c>/api/v1/pdf-tools</c> leads users with it there
/// (<c>/api/v1/pdf-tools/open</c> names the page that takes a PDF of the app).
/// </summary>
internal static class PdfTools
{
    public const string Path = "/api/v1/pdf-tools";

    private static readonly string[] Names = ["stirlingpdf-signin", "stirlingpdf"];

    public static string? Url(IConfiguration configuration) =>
        Names.Select(n => configuration[$"{CoworkeeServicesOptions.Section}:{n}:Url"]).FirstOrDefault(u => u is { Length: > 0 });

    /// <summary>The page of Stirling that takes a PDF the app sends (<c>CoworkeeApp.StirlingPdfOpenPage</c> of the app host).</summary>
    public const string OpenPage = "coworkee-open.html";

    public static void Map(WebApplication app, string url)
    {
        // a link of the navigation editor opens Stirling itself
        app.MapGet(Path, async (IPermissionChecker permissions, CancellationToken ct) =>
            await permissions.IsGrantedAsync(PdfToolsPermissions.Use, ct) ? Results.Redirect(url) : Results.Forbid()).RequireAuthorization().ExcludeFromDescription();

        // "Open in PDF tools" of a PDF: the client opens this page and sends the document only to its origin
        var page = url.TrimEnd('/') + "/" + OpenPage;
        app.MapGet(Path + "/open", async (IPermissionChecker permissions, CancellationToken ct) =>
            await permissions.IsGrantedAsync(PdfToolsPermissions.Use, ct) ? Results.Ok(new PdfToolsPage(page)) : Results.Forbid()).RequireAuthorization().ExcludeFromDescription();
    }
}

internal sealed class PdfToolsPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(PdfToolsPermissions.GroupName, "PDF tools").Add(PdfToolsPermissions.Use, "Use the PDF tools");
}
