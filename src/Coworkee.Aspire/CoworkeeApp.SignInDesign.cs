using System.Globalization;
using Aspire.Hosting.ApplicationModel;
using Coworkee.Contracts.Theming;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    private const string DesignPrefix = "Coworkee__Auth__Design";

    /// <summary>
    /// The auth server shows the design, the api hosts the settings that change it (and rewrites Keycloak's login theme from it): every block of the
    /// default design and of each named design, and the active one. Addresses that are paths on the web app follow in <see cref="WithDesignPaths"/>.
    /// </summary>
    private void WithSignInDesign(IResourceBuilder<ProjectResource> service)
    {
        var design = Options.SignIn;
        WithLook(service, DesignPrefix, design);
        if (design.LoadingScreen is { } loading)
        {
            service.WithEnvironment($"{DesignPrefix}__LoadingScreen", loading.ToString());
        }

        if (!design.ShowAppName)
        {
            service.WithEnvironment($"{DesignPrefix}__{nameof(design.ShowAppName)}", "false");
        }

        WithTexts(service, design.Texts);
        if (design.ActiveDesign is { Length: > 0 } active)
        {
            service.WithEnvironment($"{DesignPrefix}__ActiveDesign", active);
        }

        for (var i = 0; i < design.Designs.Count; i++)
        {
            var prefix = $"{DesignPrefix}__Designs__{i}";
            service.WithEnvironment($"{prefix}__Key", design.Designs[i].Key).WithEnvironment($"{prefix}__Name", design.Designs[i].Name);
            WithLook(service, prefix, design.Designs[i]);
        }
    }

    // the texts that are set: Title/Subtitle/Notice and the per-language dictionaries (Titles__de, ...)
    private static void WithTexts(IResourceBuilder<ProjectResource> service, SignInTexts texts)
    {
        var prefix = $"{DesignPrefix}__{nameof(SignInDesign.Texts)}";
        foreach (var (name, value) in new[] { (nameof(texts.Title), texts.Title), (nameof(texts.Subtitle), texts.Subtitle), (nameof(texts.Notice), texts.Notice) })
        {
            if (value is not null)
            {
                service.WithEnvironment($"{prefix}__{name}", value);
            }
        }

        foreach (var (name, values) in new[] { (nameof(texts.Titles), texts.Titles), (nameof(texts.Subtitles), texts.Subtitles), (nameof(texts.Notices), texts.Notices) })
        {
            foreach (var (culture, text) in values)
            {
                service.WithEnvironment($"{prefix}__{name}__{culture}", text);
            }
        }
    }

    /// <summary>The addresses of the designs that are paths (<c>/sign-in/bg.mp4</c>) as addresses of the web app, which serves them.</summary>
    private void WithDesignPaths(IResourceBuilder<ProjectResource> service, ReferenceExpression web)
    {
        foreach (var (prefix, look) in Looks())
        {
            foreach (var (name, url) in Urls(look).Where(u => IsPath(u.Url)))
            {
                service.WithEnvironment($"{prefix}__{name}", ReferenceExpression.Create($"{web}{url}"));
            }
        }
    }

    private IEnumerable<(string Prefix, SignInLook Look)> Looks() =>
        Options.SignIn.Designs.Select((d, i) => ($"{DesignPrefix}__Designs__{i}", (SignInLook)d)).Prepend((DesignPrefix, Options.SignIn));

    // every block that is set; enums by name, addresses here only when they are no path
    private static void WithLook(IResourceBuilder<ProjectResource> service, string prefix, SignInLook look)
    {
        void Set(string name, object? value)
        {
            if (value is not null)
            {
                service.WithEnvironment($"{prefix}__{name}", Convert.ToString(value, CultureInfo.InvariantCulture));
            }
        }

        Set(nameof(look.Layout), look.Layout);
        Set(nameof(look.MediaSide), look.MediaSide);
        Set(nameof(look.BackgroundDim), look.BackgroundDim);
        Set(nameof(look.Surface), look.Surface);
        Set(nameof(look.Animation), look.Animation);
        Set(nameof(look.Tilt), look.Tilt);
        Set(nameof(look.LogoSize), look.LogoSize);
        Set(nameof(look.ProviderButtons), look.ProviderButtons);
        Set(nameof(look.ProviderButtonColors), look.ProviderButtonColors);
        Set(nameof(look.FieldStyle), look.FieldStyle);
        Set(nameof(look.Font), look.Font);
        Set(nameof(look.Corners), look.Corners);
        Set(nameof(look.LogoPlacement), look.LogoPlacement);
        Set(nameof(look.Accent), look.Accent);
        Set(nameof(look.LanguageSwitch), look.LanguageSwitch);
        Set(nameof(look.ProviderPlacement), look.ProviderPlacement);
        Set(nameof(look.CardWidth), look.CardWidth);
        foreach (var (name, url) in Urls(look).Where(u => u.Url is not null && !IsPath(u.Url)))
        {
            Set(name, url);
        }

        WithFill(service, $"{prefix}__{nameof(look.PageFill)}", look.PageFill);
        WithFill(service, $"{prefix}__{nameof(look.PanelFill)}", look.PanelFill);
    }

    private static (string Name, string? Url)[] Urls(SignInLook look) =>
    [
        (nameof(look.MediaUrl), look.MediaUrl), (nameof(look.BackgroundUrl), look.BackgroundUrl), (nameof(look.BackgroundVideoUrl), look.BackgroundVideoUrl),
        (nameof(look.LogoUrl), look.LogoUrl), (nameof(look.CardLogoUrl), look.CardLogoUrl), (nameof(look.CardLogoDarkUrl), look.CardLogoDarkUrl), (nameof(look.FontUrl), look.FontUrl),
    ];

    private static bool IsPath(string? url) => url is not null && url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal);

    // a fill as configuration keys (PageFill__Gradient__Stops__0__Color, ...)
    private static void WithFill(IResourceBuilder<ProjectResource> service, string prefix, SignInFill? fill)
    {
        if (fill?.Color is { } color)
        {
            service.WithEnvironment($"{prefix}__Color", color);
        }

        if (fill?.Gradient is not { } gradient)
        {
            return;
        }

        service.WithEnvironment($"{prefix}__Gradient__Kind", gradient.Kind.ToString())
            .WithEnvironment($"{prefix}__Gradient__Angle", gradient.Angle.ToString(CultureInfo.InvariantCulture))
            .WithEnvironment($"{prefix}__Gradient__Animated", gradient.Animated ? "true" : "false");
        for (var i = 0; i < gradient.Stops.Count; i++)
        {
            service.WithEnvironment($"{prefix}__Gradient__Stops__{i}__Color", gradient.Stops[i].Color)
                .WithEnvironment($"{prefix}__Gradient__Stops__{i}__Position", gradient.Stops[i].Position.ToString(CultureInfo.InvariantCulture));
        }
    }
}
