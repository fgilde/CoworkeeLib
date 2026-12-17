using System.Text.RegularExpressions;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Coworkee.Contracts.Theming;
using Coworkee.Core.Results;
using Microsoft.Extensions.Options;

namespace Coworkee.Theming;

/// <summary>
/// A sign-in template an app ships in code: the Razor layout Pages/_Design{Name}.cshtml on the auth server (in the host or a library it references) and
/// what the admin page shows of it. A design uses it with <see cref="SignInLook.Layout"/> = <see cref="Name"/>.
/// </summary>
public sealed record SignInTemplateRegistration(string Name, string DisplayName)
{
    public string? Description { get; init; }

    /// <summary>A picture for the admin page: a path on the auth server (e.g. /_content/MyApp.Auth/realtime.png) or an https address.</summary>
    public string? ThumbnailUrl { get; init; }

    /// <summary>The built-in layout the Keycloak theme and the admin preview tiles use for this template.</summary>
    public string BaseLayout { get; init; } = SignInLayouts.Card;

    /// <summary>The blocks of a design the template shows; the admin editor hides the others.</summary>
    public SignInBlocks Supports { get; init; } = SignInBlockSets.WithBrand;

    /// <summary>
    /// <paramref name="design"/> as this template shows it: a copy without the blocks it does not support (<see cref="Supports"/>; the admin editor hides
    /// them, so stored values of them could not be cleared) and without a media side (the editor offers none for a template).
    /// </summary>
    public SignInDesign Shown(SignInDesign design)
    {
        var shown = design.With(design);
        bool Has(SignInBlocks block) => (Supports & block) != 0;
        if (!Has(SignInBlocks.PageBackground))
        {
            (shown.BackgroundUrl, shown.PageFill) = (null, null);
        }

        if (!Has(SignInBlocks.BackgroundVideo))
        {
            shown.BackgroundVideoUrl = null;
        }

        if (!Has(SignInBlocks.Panel))
        {
            (shown.MediaUrl, shown.PanelFill) = (null, null);
        }

        shown.MediaSide = null;
        shown.Surface = Has(SignInBlocks.Surface) ? shown.Surface : null;
        shown.Animation = Has(SignInBlocks.Animation) ? shown.Animation : null;
        shown.BackgroundDim = Has(SignInBlocks.Dim) ? shown.BackgroundDim : null;
        shown.Tilt = Has(SignInBlocks.Tilt) ? shown.Tilt : null;
        shown.LogoSize = Has(SignInBlocks.LogoSize) ? shown.LogoSize : null;
        if (!Has(SignInBlocks.Logo))
        {
            (shown.LogoUrl, shown.LogoPlacement) = (null, null);
        }

        shown.CardLogoUrl = Has(SignInBlocks.CardLogo) ? shown.CardLogoUrl : null;
        shown.CardLogoDarkUrl = Has(SignInBlocks.CardLogo) ? shown.CardLogoDarkUrl : null;
        if (!Has(SignInBlocks.Font))
        {
            (shown.Font, shown.FontUrl) = (null, null);
        }

        shown.Corners = Has(SignInBlocks.Corners) ? shown.Corners : null;
        shown.FieldStyle = Has(SignInBlocks.FieldStyle) ? shown.FieldStyle : null;
        shown.Accent = Has(SignInBlocks.Accent) ? shown.Accent : null;
        shown.LanguageSwitch = Has(SignInBlocks.LanguageSwitch) ? shown.LanguageSwitch : null;
        if (!Has(SignInBlocks.ProviderButtons))
        {
            (shown.ProviderButtons, shown.ProviderButtonColors, shown.ProviderPlacement) = (null, null, null);
        }

        return shown;
    }
}

/// <summary>The registered sign-in templates (<see cref="Microsoft.Extensions.DependencyInjection.SignInTemplateServiceCollectionExtensions.AddSignInTemplate"/>).</summary>
public sealed class SignInTemplateOptions
{
    public List<SignInTemplateRegistration> Templates { get; } = [];
}

/// <summary>The app does not start with a template that has a bad name, a name twice, an unknown base layout or a thumbnail that is neither a path nor https.</summary>
internal sealed partial class SignInTemplateOptionsValidation : IValidateOptions<SignInTemplateOptions>
{
    public ValidateOptionsResult Validate(string? name, SignInTemplateOptions options)
    {
        var errors = new List<string>();
        foreach (var template in options.Templates)
        {
            if (!Name().IsMatch(template.Name))
            {
                errors.Add($"Sign-in template '{template.Name}': the name takes letters and digits and starts with a letter (at most 41).");
            }
            else if (SignInLayouts.All.Contains(template.Name, StringComparer.OrdinalIgnoreCase) || SignInLayouts.IsFormer(template.Name))
            {
                errors.Add($"'{template.Name}' is a built-in layout; choose another template name.");
            }

            if (options.Templates.Count(t => string.Equals(t.Name, template.Name, StringComparison.OrdinalIgnoreCase)) > 1)
            {
                errors.Add($"Sign-in template '{template.Name}' is registered more than once.");
            }

            if (!SignInLayouts.All.Contains(template.BaseLayout, StringComparer.Ordinal))
            {
                errors.Add($"Sign-in template '{template.Name}': base layout '{template.BaseLayout}' is none of {string.Join(", ", SignInLayouts.All)}.");
            }

            if (template.ThumbnailUrl is { } thumbnail && !IsPath(thumbnail)
                && !(Uri.TryCreate(thumbnail, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps))
            {
                errors.Add($"Sign-in template '{template.Name}': the thumbnail is a path (/...) or an https address.");
            }
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors.Distinct());
    }

    internal static bool IsPath(string url) => url is ['/', ..] && !url.StartsWith("//", StringComparison.Ordinal) && !url.Contains('\\');

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9]{0,40}$")]
    private static partial Regex Name();
}

/// <summary>The registered sign-in templates for the admin editor; thumbnail paths become addresses on the auth server.</summary>
[RequiresPermission(SettingsPermissions.Manage)]
public sealed record GetSignInTemplates : IQuery<Result<IReadOnlyList<SignInTemplateDto>>>;

internal sealed class GetSignInTemplatesHandler(IOptions<SignInTemplateOptions> templates, IOptions<AccountOptions> account)
    : IHandler<GetSignInTemplates, Result<IReadOnlyList<SignInTemplateDto>>>
{
    public Task<Result<IReadOnlyList<SignInTemplateDto>>> HandleAsync(GetSignInTemplates query, CancellationToken cancellationToken)
    {
        var auth = account.Value.PublicAuthUrl.TrimEnd('/');
        IReadOnlyList<SignInTemplateDto> list = [.. templates.Value.Templates.Select(t => new SignInTemplateDto(t.Name, t.DisplayName, t.Description,
            t.ThumbnailUrl is { } thumbnail && SignInTemplateOptionsValidation.IsPath(thumbnail) ? auth + thumbnail : t.ThumbnailUrl, t.BaseLayout, t.Supports))];
        return Task.FromResult(Result<IReadOnlyList<SignInTemplateDto>>.Success(list));
    }
}
