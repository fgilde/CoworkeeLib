namespace Coworkee.Contracts.Theming;

/// <summary>The parts of a sign-in design a layout or template shows; the admin editor hides the others.</summary>
[Flags]
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<SignInBlocks>))]
public enum SignInBlocks
{
    None = 0,
    PageBackground = 1,
    BackgroundVideo = 2,
    Panel = 4,
    Surface = 8,
    Animation = 16,
    Dim = 32,
    Tilt = 64,
    LogoSize = 128,
    Logo = 256,
    CardLogo = 512,
    Font = 1024,
    Corners = 2048,
    FieldStyle = 4096,
    Accent = 8192,
    LanguageSwitch = 16384,
    ProviderButtons = 32768,
}

/// <summary>Sets of <see cref="SignInBlocks"/>: what every layout shares, what a template supports by default, and what a layout or template shows.</summary>
public static class SignInBlockSets
{
    /// <summary>The blocks of the shared page frame (_Layout).</summary>
    public const SignInBlocks Shared = SignInBlocks.PageBackground | SignInBlocks.BackgroundVideo | SignInBlocks.Animation | SignInBlocks.Dim | SignInBlocks.Logo
        | SignInBlocks.Font | SignInBlocks.Corners | SignInBlocks.FieldStyle | SignInBlocks.Accent | SignInBlocks.ProviderButtons;

    /// <summary>The blocks of a template that renders _Brand: <see cref="Shared"/> plus card logo and language switch; the default of a template.</summary>
    public const SignInBlocks WithBrand = Shared | SignInBlocks.CardLogo | SignInBlocks.LanguageSwitch;

    private const SignInBlocks BuiltIn = SignInBlocks.PageBackground | SignInBlocks.BackgroundVideo | SignInBlocks.Logo | SignInBlocks.CardLogo | SignInBlocks.Font
        | SignInBlocks.Corners | SignInBlocks.FieldStyle | SignInBlocks.Accent | SignInBlocks.LanguageSwitch | SignInBlocks.ProviderButtons;

    /// <summary>What <paramref name="layout"/> shows: a template's own <see cref="SignInTemplateDto.Supports"/>, else the built-in layout's options.</summary>
    public static SignInBlocks For(string? layout, IReadOnlyList<SignInTemplateDto> templates)
    {
        if (templates.FirstOrDefault(t => string.Equals(t.Name, layout, StringComparison.OrdinalIgnoreCase)) is { } template)
        {
            return template.Supports;
        }

        var options = SignInLayoutOptions.For(layout);
        return BuiltIn
            | (options.PanelBackground is null ? 0 : SignInBlocks.Panel)
            | (options.Surface ? SignInBlocks.Surface : 0)
            | (options.Animation ? SignInBlocks.Animation : 0)
            | (options.Dim ? SignInBlocks.Dim : 0)
            | (options.Tilt ? SignInBlocks.Tilt : 0)
            | (options.LogoSize ? SignInBlocks.LogoSize : 0);
    }
}

/// <summary>A sign-in template an app registered in code: its name (the design's layout), what the admin shows and the blocks it supports.</summary>
public sealed record SignInTemplateDto(string Name, string DisplayName, string? Description, string? ThumbnailUrl, string BaseLayout, SignInBlocks Supports);
