using System.Text.Json;
using Bunit;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed partial class SignInConfigurationTests
{
    [Fact]
    public async Task Name_entry_is_saved_with_the_registration()
    {
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Registration"));
        Open(page, "Registration");

        var toggle = page.WaitForComponent<MudToggleGroup<NameEntry>>();
        toggle.Instance.Value.ShouldBe(NameEntry.Separate);
        await page.InvokeAsync(() => toggle.Instance.ValueChanged.InvokeAsync(NameEntry.Single));
        await page.Find("[data-testid='sign-in-save']").ClickAsync(new());

        await Api.Received(1).SaveAppConfigurationAsync(CoworkeeAppSettings.Section, Arg.Is<JsonElement>(v =>
            v.GetProperty("registration").GetProperty("nameEntry").GetString() == "Single"
            && v.GetProperty("registration").GetProperty("requireAddress").GetBoolean()), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Registration_links_to_the_user_fields()
    {
        var page = RenderPage();
        page.WaitForAssertion(() => Tabs(page).ShouldContain("Registration"));
        Open(page, "Registration");

        page.WaitForElement("[data-testid='sign-in-edit-user-fields']").GetAttribute("href")!.ShouldEndWith("/admin/user-fields");
        page.Find("[data-testid='sign-in-user-fields']").TextContent.ShouldContain("User fields");
    }
}
