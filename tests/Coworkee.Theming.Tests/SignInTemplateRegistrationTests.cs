using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Theming;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Theming.Tests;

public sealed class SignInTemplateRegistrationTests(ThemeApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_template_is_listed_with_its_absolute_thumbnail()
    {
        var templates = (await app.As(_setup.AdminUserId, _setup.TenantId).GetFromJsonAsync<SignInTemplateDto[]>("/api/v1/themes/sign-in-templates", Ct))!;

        var template = templates.ShouldHaveSingleItem();
        template.Name.ShouldBe("Realtime");
        template.DisplayName.ShouldBe("Realtime");
        template.ThumbnailUrl.ShouldBe("https://auth.test/_content/App/realtime.png");
        template.Supports.ShouldBe(SignInBlockSets.WithBrand);
        template.BaseLayout.ShouldBe("Card");
    }

    [Fact]
    public async Task Only_sign_in_administrators_list_templates()
    {
        (await app.As(Guid.NewGuid(), _setup.TenantId).GetAsync("/api/v1/themes/sign-in-templates", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await app.Anonymous().GetAsync("/api/v1/themes/sign-in-templates", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("Card", null, null, "'Card' is a built-in layout")]
    [InlineData("glass", null, null, "'glass' is a built-in layout")]
    [InlineData("1x", null, null, "Sign-in template '1x'")]
    [InlineData("Twice", null, null, "Sign-in template 'Twice' is registered more than once")]
    [InlineData("Frame", "Nope", null, "Sign-in template 'Frame': base layout 'Nope'")]
    [InlineData("Frame", "Card", "javascript:x", "Sign-in template 'Frame': the thumbnail")]
    [InlineData("Frame", "Card", "//evil.test/x.png", "Sign-in template 'Frame': the thumbnail")]
    public void Startup_names_a_bad_registration(string name, string? baseLayout, string? thumbnail, string message)
    {
        var services = new ServiceCollection();
        services.AddSignInTemplate(name, name, thumbnail: thumbnail, baseLayout: baseLayout ?? SignInLayouts.Card);
        if (name == "Twice")
        {
            services.AddSignInTemplate("twice", "Twice again");
        }

        using var provider = services.BuildServiceProvider();

        Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IOptions<SignInTemplateOptions>>().Value).Message.ShouldContain(message);
    }

    [Fact]
    public void A_good_registration_starts()
    {
        var services = new ServiceCollection();
        services.AddSignInTemplate("Frame", "Frame", "A frame", "https://cdn.test/frame.png", SignInLayouts.Split, SignInBlocks.Font);
        using var provider = services.BuildServiceProvider();

        var template = provider.GetRequiredService<IOptions<SignInTemplateOptions>>().Value.Templates.ShouldHaveSingleItem();
        template.ShouldBe(new SignInTemplateRegistration("Frame", "Frame")
        {
            Description = "A frame", ThumbnailUrl = "https://cdn.test/frame.png", BaseLayout = SignInLayouts.Split, Supports = SignInBlocks.Font,
        });
    }

    [Fact]
    public void A_template_shows_only_the_blocks_it_supports()
    {
        var template = new SignInTemplateRegistration("Frame", "Frame") { Supports = SignInBlocks.Font | SignInBlocks.CardLogo };
        var design = new SignInDesign
        {
            Layout = "Frame", Font = "Inter", CardLogoUrl = "/word.svg", CardLogoDarkUrl = "/word-dark.svg", BackgroundVideoUrl = "/v/sky.mp4", Accent = "#002c61", MediaSide = SignInMediaSide.Left,
            ProviderPlacement = SignInProviderPlacement.Below, ShowAppName = false, Texts = new SignInTexts { Title = "Hi" },
        };

        var shown = template.Shown(design);

        (shown.Layout, shown.Font, shown.CardLogoUrl, shown.CardLogoDarkUrl, shown.ShowAppName).ShouldBe(("Frame", "Inter", "/word.svg", "/word-dark.svg", false));
        new SignInTemplateRegistration("Bare", "Bare") { Supports = SignInBlocks.Font }.Shown(design).CardLogoDarkUrl.ShouldBeNull();
        shown.Texts.ShouldBeSameAs(design.Texts);
        (shown.BackgroundVideoUrl, shown.Accent, shown.MediaSide, shown.ProviderPlacement).ShouldBe((null, null, null, null));
        design.BackgroundVideoUrl.ShouldBe("/v/sky.mp4");
    }

    // a flags enum as "Font, CardLogo" would be a string clients split; the list of names is what the OpenAPI document describes
    [Fact]
    public void Supported_blocks_travel_as_a_list_of_names()
    {
        var dto = new SignInTemplateDto("Frame", "Frame", null, null, SignInLayouts.Card, SignInBlocks.Font | SignInBlocks.CardLogo);

        var json = System.Text.Json.JsonSerializer.Serialize(dto, System.Text.Json.JsonSerializerOptions.Web);

        json.ShouldContain("\"supports\":[\"CardLogo\",\"Font\"]");
        System.Text.Json.JsonSerializer.Deserialize<SignInTemplateDto>(json, System.Text.Json.JsonSerializerOptions.Web)!.Supports.ShouldBe(dto.Supports);
        System.Text.Json.JsonSerializer.Deserialize<SignInBlocks>("\"Font, CardLogo\"").ShouldBe(dto.Supports);
        System.Text.Json.JsonSerializer.Serialize(SignInBlocks.None).ShouldBe("[]");
    }
}
