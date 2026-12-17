using Coworkee.Application.Authorization;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Pdf;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Coworkee.AspNetCore;

/// <summary>
/// The PDF tools (Stirling-PDF) of the app host: its address under <c>Coworkee:Services</c> (<c>stirlingpdf-signin</c> with the auth server, else <c>stirlingpdf</c>).
/// Only while it is there the hosts define <see cref="PdfToolsPermissions.Use"/>, and <c>/api/v1/pdf-tools</c> leads users with it there.
/// </summary>
internal static class PdfTools
{
    public const string Path = "/api/v1/pdf-tools";

    private static readonly string[] Names = ["stirlingpdf-signin", "stirlingpdf"];

    public static string? Url(IConfiguration configuration) =>
        Names.Select(n => configuration[$"{CoworkeeServicesOptions.Section}:{n}:Url"]).FirstOrDefault(u => u is { Length: > 0 });

    public static void Map(WebApplication app, string url) =>
        // the navigation entry PDF tools opens this in a new tab
        app.MapGet(Path, async (IPermissionChecker permissions, CancellationToken ct) =>
            await permissions.IsGrantedAsync(PdfToolsPermissions.Use, ct) ? Results.Redirect(url) : Results.Forbid()).RequireAuthorization().ExcludeFromDescription();
}

internal sealed class PdfToolsPermissionDefinitions : IPermissionDefinitionContributor
{
    public void Define(PermissionDefinitionContext context) =>
        context.Group(PdfToolsPermissions.GroupName, "PDF tools").Add(PdfToolsPermissions.Use, "Use the PDF tools");
}
