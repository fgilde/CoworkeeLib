using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.ApiDocs;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.TestHost;

namespace Coworkee.Settings.Tests;

/// <summary>The setting Developer.PortalAccess: Public opens the API docs to visitors who are not signed in, SignedIn closes them again.</summary>
public sealed class DeveloperPortalAccessTests(SettingsApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Public_access_opens_every_reference_ui_to_visitors_without_a_sign_in_and_signed_in_closes_them()
    {
        var anonymous = app.App.GetTestClient();
        string[] pages = ["/scalar/", "/redoc/index.html", "/api-docs/docs.js", "/api/v1/api-docs"];
        foreach (var page in pages)
        {
            (await anonymous.GetAsync(page, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized, page);
        }

        await SetAsync(DeveloperPortalAccess.Public);

        foreach (var page in pages)
        {
            (await anonymous.GetAsync(page, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK, page);
        }

        (await anonymous.GetFromJsonAsync<ApiDocsDto>("/api/v1/api-docs", Ct))!.Url.ShouldBe("/scalar");
        (await anonymous.GetStringAsync("/api-docs/docs.js", Ct)).ShouldStartWith("window.coworkeeSession = false;");
        (await app.As(_setup.AdminUserId, _setup.TenantId).GetStringAsync("/api-docs/docs.js", Ct)).ShouldStartWith("window.coworkeeSession = true;");

        await SetAsync(DeveloperPortalAccess.SignedIn);

        (await anonymous.GetAsync("/scalar/", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_setting_offers_signed_in_and_public_and_starts_signed_in()
    {
        var groups = await app.As(_setup.AdminUserId, _setup.TenantId).GetFromJsonAsync<SettingGroupDto[]>("/api/v1/settings/definitions", Ct);

        var developer = groups!.Single(g => g.Name == "Developer");
        var access = developer.Settings.Single(d => d.Name == DeveloperSettings.PortalAccess);
        access.DefaultValue.ShouldBe(DeveloperPortalAccess.SignedIn);
        access.Choices.ShouldBe([DeveloperPortalAccess.SignedIn, DeveloperPortalAccess.Public]);
        // the stored value is no text to show: forms show (and translate) the label
        access.ChoiceLabels![DeveloperPortalAccess.SignedIn].ShouldBe("Signed in");
        access.Scopes.ShouldBe([SettingScope.Global]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_setting_exists_only_while_the_api_docs_are_on(bool enabled)
    {
        var context = new SettingDefinitionContext();

        new DeveloperSettingDefinitions(new AspNetCore.ApiDocsOptions(enabled, ["swagger"], "swagger")).Define(context);

        context.Definitions.Any(d => d.Name == DeveloperSettings.PortalAccess).ShouldBe(enabled);
    }

    private async Task SetAsync(string access) =>
        (await app.As(_setup.AdminUserId, _setup.TenantId).PutAsJsonAsync("/api/v1/settings/global",
            new SetSettingsRequest(new Dictionary<string, string?> { [DeveloperSettings.PortalAccess] = access }), Ct)).EnsureSuccessStatusCode();
}
