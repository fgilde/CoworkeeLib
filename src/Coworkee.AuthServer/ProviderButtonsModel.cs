using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Theming;

namespace Coworkee.AuthServer;

/// <summary>One sign-in provider button: <paramref name="Label"/> is plain text (the administrators' own, or "Sign in with" and the name).</summary>
public sealed record ProviderButton(string Scheme, string Label, ExternalProviderType Type, string? IconUrl);

/// <summary>What the <c>_Providers</c> partial renders; no <paramref name="Style"/> and no <paramref name="Colors"/> is the markup before the design had these options.</summary>
public sealed record ProviderButtonsModel(IReadOnlyList<ProviderButton> Buttons, ProviderButtons? Style, ProviderButtonColors? Colors)
{
    public static ProviderButtonsModel For(IEnumerable<EffectiveProvider> providers, SignInLook design, Func<string, string, string> signInWith) =>
        new([.. providers.Select(p => new ProviderButton(
                p.Scheme, string.IsNullOrWhiteSpace(p.Options.ButtonLabel) ? signInWith("Sign in with {0}", p.Options.DisplayName ?? p.Scheme) : p.Options.ButtonLabel,
                p.Options.Type, p.Options.IconUrl))],
            design.ProviderButtons, design.ProviderButtonColors);

    public bool IconOnly => Style == ProviderButtons.IconOnly;

    public bool WithIcon => Style is ProviderButtons.IconAndText or ProviderButtons.IconOnly;

    /// <summary>The brand color of the button when the design asks for it and the provider has one (not the inherited text color).</summary>
    public string? BrandColor(ProviderButton button) =>
        Colors == ProviderButtonColors.Brand && ExternalProviderBrands.For(button.Type).Color is { } color && color.StartsWith('#') ? color : null;

    /// <summary>The classes of a button, empty for the markup before the design had these options; Google's rule asks for a light button, Spotify's for dark text.</summary>
    public string Classes(ProviderButton button) => string.Join(' ', new[]
    {
        IconOnly ? "icon-only" : null,
        BrandColor(button) is null ? null : "brand",
        BrandColor(button) is null ? null : button.Type switch { ExternalProviderType.Google => "brand-light", ExternalProviderType.Spotify => "brand-ink", _ => null },
    }.OfType<string>());
}
