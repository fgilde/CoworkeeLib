using System.Security.Claims;
using Bunit;
using Coworkee.Client.Blazor.Pages;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Widgets;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class ProfileTests : ClientTestBase
{
    [Fact]
    public async Task Edits_the_own_profile_and_links_to_the_sign_in_pages()
    {
        Api.GetMyProfileAsync(Arg.Any<CancellationToken>()).Returns(new ProfileDto("ada@acme.test", "Ada", null, null));
        Api.UpdateMyProfileAsync(Arg.Any<UpdateProfileRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => new ProfileDto("ada@acme.test", c.Arg<UpdateProfileRequest>().FirstName, c.Arg<UpdateProfileRequest>().LastName, c.Arg<UpdateProfileRequest>().PhoneNumber));
        var auth = AddAuthorization();
        auth.SetAuthorized("Ada");
        auth.SetClaims(new Claim("manage_url", "https://auth.test/Account/Manage"));
        var page = Render<Profile>();

        page.WaitForAssertion(() => Fields(page).Count.ShouldBe(7));
        page.FindAll("form label").Select(l => l.TextContent.Trim()).ShouldContain("Last name");
        page.FindAll("form label").Select(l => l.TextContent.Trim()).ShouldContain("City");
        Fields(page)[1].Change("Lovelace");
        Fields(page)[5].Change("London");
        await page.Find("form").SubmitAsync();

        await Api.Received(1).UpdateMyProfileAsync(
            Arg.Is<UpdateProfileRequest>(r => r.FirstName == "Ada" && r.LastName == "Lovelace" && r.Address!.City == "London"), Arg.Any<CancellationToken>());
        page.Markup.ShouldContain("Ada Lovelace");

        Render<ProfileSecurity>().FindAll("a").Select(a => a.GetAttribute("href")).ShouldContain("https://auth.test/Account/Manage/ChangePassword");
    }

    [Fact]
    public void The_route_opens_the_security_tab()
    {
        Api.GetMyProfileAsync(Arg.Any<CancellationToken>()).Returns(new ProfileDto("ada@acme.test", "Ada", null, null));
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("manage_url", "https://auth.test/Account/Manage"));

        var page = Render<Profile>(p => p.Add(x => x.Tab, "security"));

        page.WaitForAssertion(() => page.Find("[data-testid='profile-security']"));
    }

    [Fact]
    public async Task Deleting_the_account_waits_for_the_own_address_and_signs_out()
    {
        Api.GetMyProfileAsync(Arg.Any<CancellationToken>()).Returns(new ProfileDto("ada@acme.test", "Ada", null, null));
        Api.LogoutAsync(Arg.Any<CancellationToken>()).Returns(new BffLogoutDto("/signed-out"));
        var page = Render<ProfilePrivacy>();
        var delete = () => page.Find("[data-testid='delete-account']");

        page.WaitForAssertion(() => delete().HasAttribute("disabled").ShouldBeTrue());
        page.Find("input[type='email']").Input("ADA@acme.test");
        await delete().ClickAsync(new());

        await Api.Received(1).DeleteMyAccountAsync("ADA@acme.test", Arg.Any<CancellationToken>());
        await Api.Received(1).LogoutAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_sites_allowed_for_the_web_components_are_listed_live_and_revoked()
    {
        Api.GetMyProfileAsync(Arg.Any<CancellationToken>()).Returns(new ProfileDto("ada@acme.test", "Ada", null, null));
        var shop = new ClientValueDto(WidgetOrigin.ConsentKeyPrefix + "a1", "https://shop.example.com", true);
        var blog = new ClientValueDto(WidgetOrigin.ConsentKeyPrefix + "b2", "https://blog.example.com", true);
        ClientValues.GetAllAsync(Arg.Any<CancellationToken>()).Returns([shop,
            new ClientValueDto("layout.drawer", "open", true),
            // a global value is nobody's consent; a consent of an older version names no site
            new ClientValueDto(WidgetOrigin.ConsentKeyPrefix + "c3", "https://global.example.com", false),
            new ClientValueDto(WidgetOrigin.ConsentKeyPrefix + "d4", "true", true)]);
        Render<MudBlazor.MudPopoverProvider>();
        var page = Render<ProfilePrivacy>();

        page.WaitForAssertion(() => page.FindAll("[data-site]").Select(s => s.GetAttribute("data-site")).ShouldBe(["https://shop.example.com"]));
        page.Find("[data-testid='site-consents']").TextContent.ShouldContain("Sites you allowed");

        // allowed on the sign-in page of a widget in another tab: shows at once
        ClientValues.GetAllAsync(Arg.Any<CancellationToken>()).Returns([shop, blog]);
        ClientValues.Changed += Raise.Event<Action<ClientValueDto>>(blog);
        page.WaitForAssertion(() => page.FindAll("[data-site]").Select(s => s.GetAttribute("data-site")).ShouldBe(["https://blog.example.com", "https://shop.example.com"]));

        ClientValues.GetAllAsync(Arg.Any<CancellationToken>()).Returns([blog]);
        await page.Find("[data-site='https://shop.example.com'] [data-testid='site-consent-revoke']").ClickAsync(new());

        await ClientValues.Received(1).DeleteAsync(shop.Key, ClientValueScope.User, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() => page.FindAll("[data-site]").Select(s => s.GetAttribute("data-site")).ShouldBe(["https://blog.example.com"]));

        // without any, the card is gone
        ClientValues.GetAllAsync(Arg.Any<CancellationToken>()).Returns([]);
        ClientValues.Changed += Raise.Event<Action<ClientValueDto>>(blog with { Value = null });
        page.WaitForAssertion(() => page.FindAll("[data-testid='site-consents']").ShouldBeEmpty());
    }

    // first name, last name, phone, street, zip code, city, country; the object edit's own filter box is left out
    [Fact]
    public void The_tabs_carry_guide_anchors()
    {
        Api.GetMyProfileAsync(Arg.Any<CancellationToken>()).Returns(new ProfileDto("ada@acme.test", "Ada", null, null));
        AddAuthorization().SetAuthorized("Ada");

        var page = Render<Profile>();

        page.WaitForElement("[data-guide-tabs='profile']");
        page.FindAll("[data-guide-tabs='profile'] .mud-tab").Select(e => e.ClassList.Single(c => c.StartsWith("cw-guide-tab-")))
            .ShouldBe(["cw-guide-tab-profile", "cw-guide-tab-security", "cw-guide-tab-notifications", "cw-guide-tab-settings", "cw-guide-tab-privacy"]);
    }

    [Fact]
    public async Task Profile_saves_user_fields_and_hides_hidden_ones()
    {
        UserFields.GetAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<UserFieldDefinition>>(
        [
            .. BuiltInUserFields.Defaults(false).Select(f => f.Key == BuiltInUserFields.PhoneNumber ? f with { Profile = UserFieldProfile.Hidden } : f),
            new UserFieldDefinition("company", "Company", UserFieldType.Text) { Source = UserFieldSource.Code, MaxLength = 200 },
            new UserFieldDefinition("internal", "Internal note", UserFieldType.Text) { Source = UserFieldSource.Ui, Profile = UserFieldProfile.Hidden },
        ]));
        Api.GetMyProfileAsync(Arg.Any<CancellationToken>()).Returns(new ProfileDto("ada@acme.test", "Ada", "Lovelace", null));
        Api.UpdateMyProfileAsync(Arg.Any<UpdateProfileRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => new ProfileDto("ada@acme.test", "Ada", "Lovelace", null, Properties: c.Arg<UpdateProfileRequest>().Properties));
        AddAuthorization().SetAuthorized("Ada");
        var page = Render<Profile>();

        var company = page.WaitForElement("[data-field='company'] input");
        page.FindAll("form label").Select(l => l.TextContent.Trim()).ShouldNotContain("Phone");
        page.FindAll("[data-field='internal']").ShouldBeEmpty();
        await company.InputAsync(new() { Value = "Acme" });
        await page.Find("form").SubmitAsync();

        await Api.Received(1).UpdateMyProfileAsync(
            Arg.Is<UpdateProfileRequest>(r => r.Properties != null && r.Properties["company"]!.GetValue<string>() == "Acme"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_country_typed_as_country_gets_the_country_picker()
    {
        UserFields.GetAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<UserFieldDefinition>>(
        [
            .. BuiltInUserFields.Defaults(false).Select(f => f.Key == BuiltInUserFields.Country ? f with { Type = UserFieldType.Country } : f),
        ]));
        Api.GetMyProfileAsync(Arg.Any<CancellationToken>()).Returns(new ProfileDto("ada@acme.test", "Ada", "Lovelace", null, Address: new PostalAddress(null, null, null, "DE")));
        Api.UpdateMyProfileAsync(Arg.Any<UpdateProfileRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => new ProfileDto("ada@acme.test", "Ada", "Lovelace", null, Address: c.Arg<UpdateProfileRequest>().Address));
        AddAuthorization().SetAuthorized("Ada");
        var page = Render<Profile>();

        var country = page.WaitForComponent<Components.Users.CountryField>();
        country.Instance.Value.ShouldBe("DE");
        country.Instance.Label.ShouldBe("Country");
        await page.InvokeAsync(() => country.Instance.ValueChanged.InvokeAsync("FR"));
        await page.Find("form").SubmitAsync();

        await Api.Received(1).UpdateMyProfileAsync(Arg.Is<UpdateProfileRequest>(r => r.Address!.Country == "FR"), Arg.Any<CancellationToken>());
    }

    private static List<AngleSharp.Dom.IElement> Fields(IRenderedComponent<Profile> page) =>
        [.. page.FindAll("form input[type='text'], form input[type='tel']").Where(i => i.GetAttribute("placeholder") != "Filter")];
}
