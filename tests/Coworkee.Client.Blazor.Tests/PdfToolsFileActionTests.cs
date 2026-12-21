using Bunit;
using Coworkee.Client.Blazor.Pdf;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Pdf;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>"Open in PDF tools": offered for PDFs to users with PdfTools.Use (which exists only while the app host runs Stirling-PDF); opens Stirling through pdf-tools.js.</summary>
public sealed class PdfToolsFileActionTests : ClientTestBase
{
    public PdfToolsFileActionTests() => Services.AddScoped<PdfToolsFileAction>();

    [Theory]
    [InlineData("application/pdf", "a.bin", true)]
    [InlineData("Application/PDF; charset=binary", null, true)]
    [InlineData("application/octet-stream", "Invoice.PDF", true)]
    [InlineData(null, "invoice.pdf", true)]
    [InlineData("image/png", "invoice.pdf", false)]
    [InlineData("application/octet-stream", "invoice.docx", false)]
    [InlineData(null, null, false)]
    public void A_pdf_is_known_by_its_content_type_or_without_one_by_its_name(string? contentType, string? fileName, bool pdf) =>
        PdfToolsFileAction.IsPdf(contentType, fileName).ShouldBe(pdf);

    [Fact]
    public async Task Only_users_with_the_permission_get_the_action_and_only_for_pdfs()
    {
        var authorization = AddAuthorization().SetAuthorized("Ada");
        var action = Services.GetRequiredService<PdfToolsFileAction>();

        (await action.AppliesToAsync("application/pdf", "a.pdf")).ShouldBeFalse();

        authorization.SetPolicies(PermissionPolicy.For(PdfToolsPermissions.Use));
        (await action.AppliesToAsync("application/pdf", "a.pdf")).ShouldBeTrue();
        (await action.AppliesToAsync("image/png", "a.png")).ShouldBeFalse();
        action.Title.ShouldBe("Open in PDF tools");
    }

    [Fact]
    public async Task Open_hands_the_address_and_name_of_the_file_to_the_script_that_opens_stirling()
    {
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/pdf-tools.js");
        module.Setup<bool>("open", "https://app.test/api/v1/files/1/content", "Invoice 42.pdf", "Opening the document…").SetResult(true);

        (await Services.GetRequiredService<PdfToolsFileAction>().OpenAsync("https://app.test/api/v1/files/1/content", "Invoice 42.pdf")).ShouldBeTrue();

        module.VerifyInvoke("open");
    }
}
