using Bunit;
using Coworkee.Client.Blazor.Pdf;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Pdf;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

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
        Api.GetMyPermissionsAsync().Returns([]);
        var action = Services.GetRequiredService<PdfToolsFileAction>();
        await Services.GetRequiredService<PermissionStore>().HasAsync(PdfToolsPermissions.Use);

        action.AppliesTo("application/pdf", "a.pdf").ShouldBeFalse();

        Api.GetMyPermissionsAsync().Returns([PdfToolsPermissions.Use]);
        Services.GetRequiredService<PermissionStore>().Reset();
        await Services.GetRequiredService<PermissionStore>().HasAsync(PdfToolsPermissions.Use);
        action.AppliesTo("application/pdf", "a.pdf").ShouldBeTrue();
        action.AppliesTo("image/png", "a.png").ShouldBeFalse();
        action.Title.ShouldBe("Open in PDF tools");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Every_file_display_offers_the_action_for_a_pdf_while_stirling_is_there(bool stirling)
    {
        // the permission exists only while the app host runs Stirling-PDF, so only then a user holds it
        Api.GetMyPermissionsAsync().Returns(stirling ? [PdfToolsPermissions.Use] : []);
        Services.AddScoped(sp => sp.GetRequiredService<PdfToolsFileAction>().FileAction);
        await Services.GetRequiredService<PermissionStore>().HasAsync(PdfToolsPermissions.Use);
        var popovers = Render<MudBlazor.MudPopoverProvider>();

        var display = Render<MudBlazor.Extensions.Components.MudExFileDisplay>(p => p
            .Add(d => d.FileName, "offer.pdf").Add(d => d.ContentType, "application/pdf").Add(d => d.Url, "http://localhost/api/v1/files/1/content"));
        // the menu moves into a toolbar of the page when there is one (a script answers); here there is none, so the display brings its own
        var move = display.FindComponent<MudBlazor.Extensions.Components.MoveContent>();
        await display.InvokeAsync(() => move.Instance.ElementFoundChanged(false));
        display.WaitForElement(".mud-ex-file-display-toolbar .mud-menu button").Click();

        popovers.WaitForAssertion(() => popovers.FindAll(".mud-ex-file-display-menu-item-action").ShouldNotBeEmpty());
        popovers.FindAll(".mud-ex-file-display-menu-item-custom").Select(i => i.TextContent.Trim()).ShouldBe(stirling ? ["Open in PDF tools"] : []);
        // no PDF, no action
        Services.GetServices<MudBlazor.Extensions.Components.MudExFileAction>().Single().Condition!(
            Substitute.For<MudBlazor.Extensions.Components.IMudExFileDisplayInfos>()).ShouldBeFalse();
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
